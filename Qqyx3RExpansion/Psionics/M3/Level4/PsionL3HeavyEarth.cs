using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3HeavyEarth {
    internal const string Id = "heavy-earth", Blueprint = "6d970ee1678640e39ef9b4dbd721ebf0";
    internal static BlueprintBuff Slow { get; private set; }
    private const string SlowGuid = "0bc608c3f2b548b44b7146b7530613ac", DwarfRace = "c4faf439f0e70bd40b5e36ee80d06be7";

    internal static void Configure() {
        if (Slow != null) return;
        Slow = BlueprintTool.Get<BlueprintBuff>(SlowGuid);
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 5, false, true,
            (int extra, out PsionicEffect effect) => { effect = new PsionicEffect(0, 1, 1, 0, Id); return extra == 0; }));
        AbilityConfigurator.New("QqyxPsionL3.HeavyEarth", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Heavy Earth", "沉重大地"))
            .SetDescription(PsionLearning.Description(Id,
                "A 20-foot burst around you slows all affected creatures for 1 round. Those that fail their Fortitude save also fall prone and remain slowed until 1 round after getting up. Creatures already prone can fail and remain slowed. Dwarven stability and bonuses to resist being tripped can aid the save.",
                "以自己为中心、20 英尺内的生物均缓慢 1 轮。强韧未通过者还会倒地，缓慢延续至起身后再过 1 轮。已倒地的生物也可因失败而持续缓慢。矮人的稳定性及抵抗绊摔的加值可帮助这次豁免。"))
            .SetIcon(PsionPowers.RequireIcon("icon_heavy_earth.png"))
            .SetType(AbilityType.SpellLike).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetSelf(true).SetCanTargetFriends(true).SetCanTargetEnemies(true)
            .SetLocalizedSavingThrow(PsionClass.L(Id + ".Save", "Fortitude partial", "强韧部分生效"))
            .OnConfigure(bp => { bp.SpellResistance = true; bp.m_AutoUseIsForbidden = true;
                bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful; bp.EffectOnAlly = AbilityEffectOnUnit.Harmful; })
            .AddComponent(new AbilityTargetsAround { m_Radius = 20.Feet(), m_TargetType = TargetType.Any,
                m_Condition = new ConditionsChecker { Conditions = Array.Empty<Condition>() } })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] { new PsionHeavyEarthEffect() } } })
            .Configure();
    }

    internal static int Stability(UnitEntityData caster, UnitEntityData target) {
        // Read only native conditional Trip defence, never a creature's full CMD
        // or unrelated AC/saves. The tabletop dwarf bonus has no stock anatomy flag.
        var cmd = Rulebook.Trigger(new RuleCalculateCMD(caster, target, CombatManeuver.Trip));
        var native = cmd.AllBonuses.Where(mod => mod.Value > 0 && mod.Fact != null
            && mod.Fact.Blueprint.ComponentsArray.Any(c =>
                c is ManeuverDefenceBonus { Type: CombatManeuver.Trip }
                || (c is CMDBonusAgainstManeuvers specific && specific.Maneuvers?.Contains(CombatManeuver.Trip) == true)))
            .GroupBy(mod => mod.Fact).Sum(group => group.Max(mod => mod.Value));
        return Math.Max(native, target.Descriptor.Progression.Race?.AssetGuid.ToString() == DwarfRace ? 4 : 0);
    }
}

public sealed class PsionHeavyEarthEffect : ContextAction {
    public override string GetCaption() => "Resolve one target's Heavy Earth saving throw";
    public override void RunAction() {
        if (Context?.MaybeCaster is not { } caster || Target?.Unit is not { } target
            || target.State.IsDead || Context.SourceAbilityContext is not { } cast
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan) || plan.Power.Id != PsionL3HeavyEarth.Id) return;
        var save = new RuleSavingThrow(target, SavingThrowType.Fortitude, Context.Params.DC) {
            Reason = Context, SuccessBonus = PsionL3HeavyEarth.Stability(caster, target),
        };
        bool passed = Context.TriggerRule(save).IsPassed;
        bool canProne = !target.State.HasConditionImmunity(UnitCondition.Prone)
            && !target.State.HasCondition(UnitCondition.Petrified) && target.View != null;
        bool down = target.State.Prone.Active;
        if (!passed && canProne && !down) {
            target.State.Prone.ShouldBeActive = true;
            target.Wake(1f, false);
            down = true;
        }
        var existing = target.Buffs.Enumerable.FirstOrDefault(b => b.Blueprint == PsionL3HeavyEarth.Slow && b.Active);
        var now = Game.Instance.TimeController.GameTime;
        var state = target.Get<PsionHeavyEarthProne>();
        if (passed || !down) {
            if (existing == null || existing.EndTime < now + PsionHeavyEarthProne.Round)
                target.Descriptor.AddBuff(PsionL3HeavyEarth.Slow, Context, PsionHeavyEarthProne.Round);
            return;
        }
        if (state?.Tracks(existing) == true) return;
        if (existing?.EndTime == TimeSpan.MaxValue) return; // do not shorten an independent indefinite Slow
        var slow = target.Descriptor.AddBuff(PsionL3HeavyEarth.Slow, Context, null);
        if (slow != null)
            target.Parts.Ensure<PsionHeavyEarthProne>().Begin(slow, existing?.EndTime ?? TimeSpan.Zero);
    }
}

public sealed class PsionHeavyEarthProne : UnitPart, IUnitGetUpHandler {
    internal static readonly TimeSpan Round = TimeSpan.FromSeconds(6);
    [JsonProperty] private string buffId;
    [JsonProperty] private TimeSpan previousMinimum;

    internal void Begin(Buff buff, TimeSpan keepUntil) {
        buffId = buff.UniqueId;
        previousMinimum = keepUntil;
    }

    internal bool Tracks(Buff buff) => buff != null && buffId != null && buff.UniqueId == buffId;

    public void HandleUnitWillGetUp(UnitEntityData unit) {
        if (unit != Owner || string.IsNullOrEmpty(buffId)) return;
        var slow = unit.Buffs.Enumerable.FirstOrDefault(b => b.UniqueId == buffId && b.Blueprint == PsionL3HeavyEarth.Slow);
        if (slow != null) {
            TimeSpan now = Game.Instance.TimeController.GameTime;
            slow.SetDuration(previousMinimum > now + Round ? previousMinimum - now : Round);
        }
        buffId = null;
        previousMinimum = TimeSpan.Zero;
    }
}

