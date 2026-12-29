using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2BrainLock {
    internal const string Id = "brain-lock";
    internal const string Blueprint = "68db5c05d41d48f8b165f2989876458a";
    internal const string Maintain = "754ea7f736df45c4a806d590a0b8b5b7";
    internal const string Stop = "cd451816c325485db25edef73b550003";
    internal const int MaxExtra = 4;
    private const string Effect = "16b01688fed849a089956ba1e987bf19";
    private const string Channel = "f04bc187630e42b8988730a350ef8913";
    private const string OozeFaction = "24a215bb66e34153b4d648829c088ae6", OozeDlcFaction = "85e3fd9173cb404997c6f9bc1742e117";
    internal static readonly TimeSpan Round = TimeSpan.FromSeconds(6);
    private static BlueprintFeature[] expanded, widest, excluded;
    internal static BlueprintBuff EffectBuff { get; private set; }
    internal static BlueprintBuff ChannelBuff { get; private set; }
    internal static BlueprintAbility Ability { get; private set; }
    private const SpellDescriptor Descriptor = SpellDescriptor.MindAffecting | SpellDescriptor.Compulsion;

    internal static void Configure() {
        if (Ability != null) return;
        expanded = Resolve(FeatureRefs.AnimalType.ToString(), FeatureRefs.FeyType.ToString(), FeatureRefs.GiantSubtype.ToString(),
            FeatureRefs.MagicalBeastType.ToString(), FeatureRefs.MonstrousHumanoidType.ToString());
        widest = Resolve(FeatureRefs.AberrationType.ToString(), FeatureRefs.DragonType.ToString(), FeatureRefs.SubtypeElemental.ToString(),
            FeatureRefs.OutsiderType.ToString());
        excluded = Resolve(FeatureRefs.ConstructType.ToString(), FeatureRefs.UndeadType.ToString(), FeatureRefs.PlantType.ToString(),
            "b0efed5c0c814e3486fb8c8932af3bcc", FeatureRefs.VerminType.ToString());
        var icon = PsionPowers.RequireIcon("icon_brain_lock.png");
        EffectBuff = BuffConfigurator.New("QqyxPsionL2.BrainLockEffect", Effect)
            .SetDisplayName(PsionClass.L(Id + ".Effect.Name", "Brain Lock", "脑力锁定"))
            .SetDescription(PsionClass.L(Id + ".Effect.Desc", "Dazed and unable to manifest. This does not stun or lower defenses.",
                "处于晕眩且不能显能。不算震慑，不降低防御。"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new SpellDescriptorComponent { Descriptor = Descriptor })
            .AddComponent(new AddCondition { Condition = UnitCondition.Dazed })
            .Configure();

        AbilityConfigurator.New("QqyxPsionL2.MaintainBrainLock", Maintain)
            .SetDisplayName(PsionClass.L(Id + ".Maintain.Name", "Maintain Brain Lock", "维持脑力锁定"))
            .SetDescription(PsionClass.L(Id + ".Maintain.Desc", "Spend this round's standard action to hold the existing target. No PP; no new save.",
                "花费本轮标准动作维持已有锁定。不消耗 PP，目标无需再次豁免。"))
            .SetIcon(icon).SetType(AbilityType.Special).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetSelf(true)
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(new PsionBrainLockChannelRestriction())
            .AddComponent(Actions(new PsionBrainLockChannelAction()))
            .Configure();

        AbilityConfigurator.New("QqyxPsionL2.StopBrainLock", Stop)
            .SetDisplayName(PsionClass.L(Id + ".Stop.Name", "Stop Brain Lock", "停止脑力锁定"))
            .SetDescription(PsionClass.L(Id + ".Stop.Desc", "Stop concentrating. The target remains locked for 1 round.", "停止专注，目标再受锁定 1 轮。"))
            .SetIcon(icon).SetType(AbilityType.Special).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Free).SetCanTargetSelf(true)
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(new PsionBrainLockChannelRestriction { End = true })
            .AddComponent(Actions(new PsionBrainLockChannelAction { End = true }))
            .Configure();

        ChannelBuff = BuffConfigurator.New("QqyxPsionL2.BrainLockConcentration", Channel)
            .SetDisplayName(PsionClass.L(Id + ".Channel.Name", "Concentrating on Brain Lock", "专注：脑力锁定"))
            .SetDescription(PsionClass.L(Id + ".Channel.Desc", "Maintain each round as a standard action. You can stop as a free action.",
                "每轮花费标准动作维持；也可以自由动作停止。"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddFacts { m_Facts = new[] {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(Maintain),
                BlueprintTool.GetRef<BlueprintUnitFactReference>(Stop),
            } })
            .AddComponent(new PsionBrainLockChannelEvents())
            .Configure();

        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 3, true, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 1, 0, Id);
                return extra is 0 or 2 or 4;
            }));
        Ability = AbilityConfigurator.New("QqyxPsionL2.BrainLock", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Brain Lock", "脑力锁定"))
            .SetDescription(PsionLearning.Description(Id,
                "Medium range. Will negates. Daze one humanoid, also preventing manifesting without the defensive penalties of stun. Concentration requires a standard action each round at no extra PP; the effect lasts 1 round after concentration ends. +2 PP includes animals, fey, giants, magical beasts, and monstrous humanoids. +4 PP also includes aberrations, dragons, elementals, and outsiders. Does not force flying creatures to land or swimming creatures to surface.",
                "中距，意志通过无效。使一名类人生物晕眩且无法显能，但不受震慑的防御减值。每轮花费标准动作维持，不额外消耗 PP；停止专注后再持续 1 轮。+2 PP 开放动物、精类、巨人、魔法兽和人形怪物；+4 PP 同时再开放异怪、龙、元素和异界生物。不会迫使飞行者降落或游泳者浮出水面。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Medium)
            .SetLocalizedSavingThrow(SavingThrow.WillNegates)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetEnemies(true)
            .OnConfigure(bp => { bp.SpellResistance = true; bp.m_AutoUseIsForbidden = true; bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful; })
            .AddComponent(new SpellDescriptorComponent { Descriptor = Descriptor })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new PsionBrainLockTarget())
            .AddComponent(Actions(new PsionBrainLockApply()))
            .Configure();
    }

    private static AbilityEffectRunAction Actions(GameAction action) =>
        new() { Actions = new ActionList { Actions = new[] { action } } };

    private static BlueprintFeature[] Resolve(params string[] ids) =>
        ids.Select(BlueprintTool.Get<BlueprintFeature>).Where(x => x != null).ToArray();

    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData target, UnitEntityData caster) =>
        plan != null && plan.Power.Id == Id
        && ValidTarget(plan.Cost - plan.Power.BaseCost, plan.Source.ManifesterLevel, target, caster);

    internal static bool ValidTarget(int extra, int ml, UnitEntityData target, UnitEntityData caster) {
        if (extra is not (0 or 2 or 4) || ml <= 0 || widest == null || caster == null || target == null
            || !target.IsInGame || target.State.IsDead || target == caster || !caster.IsEnemy(target)
            || excluded.Any(f => target.HasFact(f)) || target.Faction?.AssetGuid.ToString() is OozeFaction or OozeDlcFaction
            || target.Blueprint.Type?.name.StartsWith("Ooze", StringComparison.OrdinalIgnoreCase) == true)
            return false;
        if (caster.DistanceTo(target) > (100 + 10 * ml).Feet().Meters
            + (caster.View?.Corpulence ?? 0) + (target.View?.Corpulence ?? 0)) return false;
        if (widest.Any(f => target.HasFact(f))) return extra == 4;
        if (expanded.Any(f => target.HasFact(f))) return extra >= 2;
        // The game's humanoid check is the fallback for creatures with no nonhumanoid type.
        return true;
    }

    internal static TimeSpan Now => Game.Instance.TimeController.GameTime;
    internal static bool TurnBased(UnitEntityData unit) =>
        unit?.IsInCombat == true && global::TurnBased.Controllers.CombatController.IsInTurnBasedCombat();
    internal static string Area => Game.Instance?.CurrentlyLoadedArea?.AssetGuid.ToString();

    internal static bool IsMaintenance(UnitUseAbility command) =>
        command?.Ability?.Blueprint.AssetGuid.ToString() == Maintain && !command.IsFinished;

    internal static bool Locked(UnitEntityData unit) =>
        EffectBuff != null && unit?.Buffs.GetBuff(EffectBuff) is { IsSuppressed: false };
}

public sealed class PsionBrainLockTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        var choice = PsionicHarmonyPatches.TryGetFrozenChoice(caster, PsionL2BrainLock.Id, out var frozen)
            ? frozen : PsionAugmentMenu.Selection(caster, PsionL2BrainLock.Id);
        return PsionL2BrainLock.ValidTarget(choice.Extra, Psiotheurgist.PowerML(caster,PsionL2Choices.Brain), target?.Unit, caster);
    }

    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a living enemy in range of the Brain Lock targeting tier.", "请选择射程内且符合当前脑力锁定增幅的存活敌人。");
}

public sealed class PsionBrainLockApply : ContextAction {
    public override string GetCaption() => "Apply Brain Lock with sustained concentration";

    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        var unit = Target?.Unit;
        if (cast == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || !PsionL2BrainLock.ValidTarget(plan, unit, caster)) return;
        if (Context.TriggerRule(new Kingmaker.RuleSystem.Rules.RuleSavingThrow(unit, SavingThrowType.Will, plan.DifficultyClass)).IsPassed) return;

        var previous = unit.Buffs.GetBuff(PsionL2BrainLock.EffectBuff);
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = PsionL2BrainLock.EffectBuff.ToReference<BlueprintBuffReference>(),
            UseDurationSeconds = true, DurationSeconds = 6,
        }, plan.Power).RunAction();
        var applied = unit.Buffs.GetBuff(PsionL2BrainLock.EffectBuff);
        if (applied == null || ReferenceEquals(applied, previous) || applied.IsSuppressed
            || !ReferenceEquals(applied.Context?.MaybeCaster, caster)) return;
        var part = caster.Parts.Ensure<PsionBrainLockState>();
        part.Begin(unit, applied, Context);
    }
}

public sealed class PsionBrainLockState : UnitPart, ITurnBasedUnitTurnEndedHandler,
    IUnitLifeStateChanged, IUnitConditionsChanged {
    [JsonProperty] private UnitReference victim;
    [JsonProperty] private string effectId;
    [JsonProperty] private string area;
    [JsonProperty] private bool paidThisTurn;
    [JsonProperty] private TimeSpan rtDue;
    private bool stopping;

    private static TimeSpan QueuedActionGrace => TimeSpan.FromSeconds(2);
    private bool Linked => !string.IsNullOrEmpty(effectId);
    private Buff TargetBuff => !Linked ? null : victim.Value?.Buffs.Enumerable.FirstOrDefault(
        b => b.Blueprint == PsionL2BrainLock.EffectBuff && b.UniqueId == effectId);
    private bool CasterCanAct => Owner?.IsInGame == true && Owner.State.CanAct && !PsionL2BrainLock.Locked(Owner);

    internal bool CanStop => Linked;
    internal bool CanMaintain {
        get {
            if (!Linked || !CasterCanAct || PsionL2BrainLock.Area != area || TargetBuff is not { IsSuppressed: false })
                return false;
            if (PsionL2BrainLock.TurnBased(Owner)) return !paidThisTurn;
            return PsionL2BrainLock.Now <= rtDue || InFlightMaintenance() && PsionL2BrainLock.Now <= rtDue + QueuedActionGrace;
        }
    }

    internal void Begin(UnitEntityData target, Buff buff, Kingmaker.UnitLogic.Mechanics.MechanicsContext context) {
        if (Linked) End();
        victim = new UnitReference(target);
        effectId = buff.UniqueId;
        area = PsionL2BrainLock.Area;
        Paid();
        if (Owner.Buffs.AddBuff(PsionL2BrainLock.ChannelBuff, context, null) == null) End();
    }

    private void Paid() {
        paidThisTurn = true;
        rtDue = PsionL2BrainLock.Now + PsionL2BrainLock.Round;
    }

    internal void Renew() { if (CanMaintain) Paid(); }

    internal void Tick() {
        if (!Linked || stopping || Game.Instance?.IsLoadingSave != false) return;
        var currentArea = PsionL2BrainLock.Area;
        if (currentArea == null) return; // Resolve entity references after scene loading, not during it.
        var buff = TargetBuff;
        var target = victim.Value;
        if (!CasterCanAct || currentArea != area || target?.IsInGame != true || target.State.IsDead
            || Owner.Buffs.GetBuff(PsionL2BrainLock.ChannelBuff) is not { IsSuppressed: false }
            || buff is not { IsSuppressed: false }) {
            End();
            return;
        }

        if (!PsionL2BrainLock.TurnBased(Owner)) {
            var now = PsionL2BrainLock.Now;
            if (now >= rtDue && (!InFlightMaintenance() || now > rtDue + QueuedActionGrace)) {
                End();
                return;
            }
        }

        // This short lease is refreshed only while the real concentration link is
        // valid. If either entity stops ticking or the controller is removed, the
        // receiver has no unbounded/permanent condition. End resets to exactly a round.
        if (buff.TimeLeft <= TimeSpan.FromSeconds(5)) buff.SetDuration(PsionL2BrainLock.Round);
    }

    private bool InFlightMaintenance() {
        return PsionL2BrainLock.IsMaintenance(Owner.Commands.UnitUseAbility)
            || Owner.Commands.Queue.Any(c => c is UnitUseAbility use && PsionL2BrainLock.IsMaintenance(use));
    }

    internal void End(bool channelAlreadyRemoving = false) {
        if (!Linked || stopping) return;
        stopping = true;
        try {
            var buff = TargetBuff;
            effectId = null;
            area = null;
            victim = default;
            paidThisTurn = false;
            if (buff != null) buff.SetDuration(PsionL2BrainLock.Round);
            if (!channelAlreadyRemoving) Owner?.Buffs.GetBuff(PsionL2BrainLock.ChannelBuff)?.Remove();
        }
        finally { stopping = false; }
    }

    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if (!Linked || !ReferenceEquals(unit, Owner) || !PsionL2BrainLock.TurnBased(Owner)) return;
        if (!paidThisTurn) End();
        else paidThisTurn = false;
    }

    public void HandleUnitLifeStateChanged(UnitEntityData unit, UnitLifeState _) {
        if (Linked && ReferenceEquals(unit, Owner) && !CasterCanAct) End();
    }

    public void HandleUnitConditionsChanged(UnitEntityData unit, UnitCondition _) {
        if (Linked && ReferenceEquals(unit, Owner) && !CasterCanAct) End();
    }
}

public sealed class PsionBrainLockChannelRestriction : BlueprintComponent, IAbilityRestriction {
    public bool End;

    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var state = ability?.Caster?.Unit.Get<PsionBrainLockState>();
        return End ? state?.CanStop == true : state?.CanMaintain == true;
    }

    public string GetAbilityRestrictionUIText() =>
        PsionClass.Text("No Brain Lock to maintain this round.", "本轮没有可以维持的脑力锁定。");
}

public sealed class PsionBrainLockChannelAction : ContextAction {
    public bool End;
    public override string GetCaption() => End ? "End Brain Lock; leave one round" : "Spend standard action to maintain Brain Lock";
    public override void RunAction() {
        var state = Context?.MaybeCaster?.Get<PsionBrainLockState>();
        if (End) state?.End();
        else state?.Renew();
    }
}

public sealed class PsionBrainLockChannelEvents : UnitFactComponentDelegate,
    ITargetRulebookHandler<RuleDealDamage>, IRulebookHandler<RuleDealDamage>, ISubscriber, ITargetRulebookSubscriber {
    public override void OnDeactivate() => Owner?.Get<PsionBrainLockState>()?.End(channelAlreadyRemoving: true);
    public void OnEventAboutToTrigger(RuleDealDamage evt) { }
    public void OnEventDidTrigger(RuleDealDamage evt) {
        if (evt.Result <= 0 || !ReferenceEquals(Owner, evt.Target)) return;
        var state = Owner.Get<PsionBrainLockState>();
        if (state?.CanStop != true) return;
        var source = Owner.Abilities.GetAbility(PsionL2BrainLock.Ability)?.Data;
        if (source == null || !Rulebook.Trigger(new RuleCheckConcentration(Owner, source, evt) {
            CustomDC = 12 + evt.Result,
        }).Success) state.End();
    }
}

[HarmonyPatch(typeof(UnitBuffsController), nameof(UnitBuffsController.TickOnUnit))]
internal static class PsionBrainLockHeartbeat {
    private static void Postfix(UnitEntityData unit) => unit?.Get<PsionBrainLockState>()?.Tick();
}

[HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.CanStart), MethodType.Getter)]
internal static class PsionBrainLockSuppressManifesting {
    private static void Postfix(UnitUseAbility __instance, ref bool __result) {
        if (__result && PsionL2BrainLock.Locked(__instance.Executor)
            && (PsionicAbilityAdapter.Mark(__instance.Ability) != null
                || __instance.Ability?.Blueprint.GetComponent<PsionicFocusActionComponent>() != null))
            __result = false;
    }
}

[HarmonyPatch(typeof(UnitUseAbility), "OnStart")]
internal static class PsionBrainLockOtherSpell {
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(UnitUseAbility __instance, bool __runOriginal) {
        if (!__runOriginal || __instance.Cutscene || __instance.IsFinished || __instance.Ability == null) return;
        var ability = __instance.Ability;
        if (ability.Blueprint.Type is AbilityType.Spell or AbilityType.SpellLike
            || PsionicAbilityAdapter.Mark(ability) != null)
            __instance.Executor?.Get<PsionBrainLockState>()?.End();
    }
}
