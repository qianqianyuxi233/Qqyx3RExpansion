using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Controllers.Units;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4DeathUrge {
    internal const string Id = "death-urge", Blueprint = "d3e79830a416470a964a8f16d84e39ca";
    private const string UrgeBuff = "38832b16b73b42ebb304e53bd397219c";
    private const string ForcedAction = "12e8d1b071da4903a513ce2db1ae6ca0";
    internal static BlueprintBuff Urge { get; private set; }
    internal static BlueprintAbility Impulse { get; private set; }
    private static BlueprintUnitFact undead, construct;
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon, object> SelfStrikes = new();
    private const SpellDescriptor Descriptor = SpellDescriptor.MindAffecting | SpellDescriptor.Compulsion;

    internal static void Configure() {
        if (Urge != null) return;
        undead = BlueprintTool.Get<BlueprintFeature>(FeatureRefs.UndeadType.ToString());
        construct = BlueprintTool.Get<BlueprintFeature>(FeatureRefs.ConstructType.ToString());
        var icon = PsionPowers.RequireIcon("icon_death_urge.png");
        Urge = BuffConfigurator.New("QqyxPsionL4.DeathUrgeBuff", UrgeBuff)
            .SetDisplayName(PsionClass.L(Id + ".Buff.Name", "Death Urge", "死亡冲动"))
            .SetDescription(PsionClass.L(Id + ".Buff.Desc", "Will be compelled during its next action window.",
                "在下一个行动窗口被迫行动。"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new SpellDescriptorComponent { Descriptor = Descriptor }).Configure();
        Impulse = AbilityConfigurator.New("QqyxPsionL4.DeathUrgeForcedAction", ForcedAction)
            .SetDisplayName(PsionClass.L(Id + ".Forced.Name", "Compelled Strike", "受迫自击"))
            .SetDescription(PsionClass.L(Id + ".Forced.Desc", "Death Urge's dedicated full-round action.", "死亡冲动的专用整轮动作。"))
            .SetIcon(icon).SetType(AbilityType.Special).SetRange(AbilityRange.Personal)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => { bp.SetIsFullRoundAction(true); bp.m_AutoUseIsForbidden = true; })
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] { new PsionDeathUrgeStrike() } } })
            .Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 7, true, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 1 + extra / 4, 2 * (extra / 4), Id);
                return extra >= 0 && extra % 4 == 0;
            }));
        AbilityConfigurator.New("QqyxPsionL4.DeathUrge", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Death Urge", "死亡冲动"))
            .SetDescription(PsionLearning.Description(Id,
                "Will negates. On its next turn the living target takes no other action: if armed, it strikes itself as a full-round action, hitting automatically but still subject to normal protection against critical hits; if unarmed, it moves toward the closest enemy to offer an opportunity attack. Every 4 extra PP add 1 round and +2 DC. Environmental hazards are not selected.",
                "意志通过则无效。下个回合，活物不能采取其他动作：持武器者以整轮动作攻击自身，自动命中，重击仍可被正常抵御；无武器者走向最近的敌人，使对方有机会发动借机攻击。每额外投入 4 PP，增加 1 轮以及 2 DC。不主动选择场景危险。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Medium)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetLocalizedSavingThrow(PsionClass.L(Id + ".Save", "Will negates", "意志通过则无效"))
            .OnConfigure(bp => { bp.SpellResistance = true; bp.m_AutoUseIsForbidden = true;
                bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful; bp.EffectOnAlly = AbilityEffectOnUnit.Harmful; })
            .AddComponent(new SpellDescriptorComponent { Descriptor = Descriptor })
            .AddComponent(new PsionDeathUrgeTarget())
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction { SavingThrowType = SavingThrowType.Will,
                Actions = new ActionList { Actions = new GameAction[] { new PsionDeathUrgeApply() } } })
            .Configure();
    }

    internal static bool Allows(UnitEntityData target) => target != null && target.IsInGame && !target.Suppressed
        && !target.State.IsDead && (undead == null || !target.Descriptor.HasFact(undead))
        && (construct == null || !target.Descriptor.HasFact(construct));

    internal static ItemEntityWeapon Armed(UnitEntityData unit) {
        var item = unit.GetFirstWeapon();
        return item?.Blueprint.Category != WeaponCategory.UnarmedStrike ? item : null;
    }

    internal static void Strike(UnitEntityData unit, ItemEntityWeapon weapon) {
        if (weapon == null) return;
        var rule = new RuleAttackWithWeapon(unit, unit, weapon, 0) {
            AutoHit = true, AutoCriticalThreat = true, AutoCriticalConfirmation = true,
            SkipAnimation = true, IsFirstAttack = true,
        };
        SelfStrikes.Add(rule, new object());
        try { Rulebook.Trigger(rule); }
        finally { SelfStrikes.Remove(rule); }
    }

    [HarmonyPatch(typeof(RuleAttackWithWeapon), nameof(RuleAttackWithWeapon.CreateRuleDealDamage))]
    private static class UseNormalWeaponCriticalDamage {
        private static void Prefix(RuleAttackWithWeapon __instance, ref bool enablePrecisionAndCritical) {
            if (SelfStrikes.TryGetValue(__instance, out _)) enablePrecisionAndCritical = true;
        }
    }

    [HarmonyPatch(typeof(RuleAttackRoll), nameof(RuleAttackRoll.OnTrigger))]
    private static class RespectCriticalImmunity {
        private static void Prefix(RuleAttackRoll __instance) {
            var source = __instance.RuleAttackWithWeapon;
            if (source == null || !SelfStrikes.TryGetValue(source, out _)) return;
            int fortification = __instance.Target.Get<UnitPartFortification>()?.Value ?? 0;
            if (__instance.ImmuneToCriticalHit || (fortification > 0 && RulebookEvent.Dice.D100 <= fortification))
                __instance.AutoCriticalThreat = false;
        }
        private static void Postfix(RuleAttackRoll __instance) {
            var source = __instance.RuleAttackWithWeapon;
            if (source == null || !SelfStrikes.TryGetValue(source, out _)) return;
            __instance.IsSneakAttack = false;
            __instance.PreciseStrike = 0;
            if (__instance.IsCriticalConfirmed) __instance.Result = AttackResult.CriticalHit;
        }
    }

    [HarmonyPatch(typeof(CombatController), nameof(CombatController.StartTurn))]
    private static class BeginTurnBasedWindow {
        private static void Postfix(UnitEntityData unit) => unit?.Get<PsionDeathUrgeWindow>()?.Start(true);
    }

    [HarmonyPatch(typeof(UnitTicksController), nameof(UnitTicksController.TickNextRound))]
    private static class BeginRealTimeWindow {
        private static void Postfix(UnitEntityData unit) {
            if (!CombatController.IsInTurnBasedCombat()) unit?.Get<PsionDeathUrgeWindow>()?.Start(false);
        }
    }

    [HarmonyPatch(typeof(UnitCommands), "Run", typeof(UnitCommand), typeof(bool), typeof(bool))]
    private static class NoOtherCommand {
        private static bool Prefix(UnitEntityData ___m_Owner, UnitCommand cmd) =>
            ___m_Owner?.Get<PsionDeathUrgeWindow>()?.AllowsCommand(cmd) != false;
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.CanEndTurn))]
    private static class CompulsionCannotBeSkipped {
        private static void Postfix(TurnController __instance, ref bool __result) {
            if (__result && __instance.Rider?.Get<PsionDeathUrgeWindow>()?.Waiting == true) __result = false;
        }
    }
}

public sealed class PsionDeathUrgeTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) => PsionL4DeathUrge.Allows(target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a living creature.", "请选择一个活物。");
}

public sealed class PsionDeathUrgeApply : ContextAction {
    public override string GetCaption() => "Schedule the target's compelled action on its next turn";
    public override void RunAction() {
        if (Context?.SourceAbilityContext is not { } cast || Context.SavingThrow?.IsPassed != false
            || Target?.Unit is not { } target || !PsionL4DeathUrge.Allows(target)
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan) || plan.Power.Id != PsionL4DeathUrge.Id) return;
        int rounds = 1 + (plan.Cost - plan.Power.BaseCost) / 4;
        var now = Game.Instance.TimeController.GameTime;
        var buff = target.Descriptor.AddBuff(PsionL4DeathUrge.Urge, Context, TimeSpan.FromSeconds(6d * (rounds + 2)));
        if (buff != null) target.Parts.Ensure<PsionDeathUrgeWindow>().Arm(buff.UniqueId, rounds, now);
    }
}

public sealed class PsionDeathUrgeStrike : ContextAction {
    public override string GetCaption() => "Resolve the compelled native weapon strike";
    public override void RunAction() => Context?.MaybeCaster?.Get<PsionDeathUrgeWindow>()?.ExecuteStrike();
}

public sealed class PsionDeathUrgeWindow : UnitPart, ITurnBasedUnitTurnEndedHandler, IUnitCommandEndHandler {
    [JsonProperty] private string buffId;
    [JsonProperty] private int remaining;
    [JsonProperty] private TimeSpan armedAt, rtEnd;
    [JsonProperty] private bool window, turnBased, issuedStrike;
    private UnitCommand forced;
    private UnitEntityData foe;
    private ItemEntityWeapon snapshot;
    private TurnController handledTurn;

    private Kingmaker.UnitLogic.Buffs.Buff Buff =>
        Owner?.Buffs.Enumerable.FirstOrDefault(b => b.UniqueId == buffId && b.Blueprint == PsionL4DeathUrge.Urge
            && b is { Active: true, IsSuppressed: false });

    internal bool Waiting => window && forced != null && !forced.IsFinished && Buff != null;
    internal bool AllowsCommand(UnitCommand cmd) => !window || Buff == null || ReferenceEquals(cmd, forced)
        || cmd.Cutscene || (!turnBased && Game.Instance.TimeController.GameTime >= rtEnd);

    internal void Arm(string id, int rounds, TimeSpan when) {
        buffId = id;
        remaining = rounds;
        armedAt = when;
        if (!window) handledTurn = null;
    }

    internal void Start(bool tb) {
        var now = Game.Instance.TimeController.GameTime;
        var current = Game.Instance.TurnBasedCombatController.CurrentTurn;
        if (tb && (current?.Rider != Owner || ReferenceEquals(handledTurn, current))) return;
        if (!tb && window) {
            if (now < rtEnd) return;
            Close();
        }
        if (remaining < 1 || Buff == null) return;
        if (tb) handledTurn = current;
        else if (now <= armedAt) return;
        remaining--;
        window = true;
        turnBased = tb;
        rtEnd = now + TimeSpan.FromSeconds(6);
        issuedStrike = false;
        Owner.Commands.InterruptAll(true);
        if (!Owner.State.CanAct) { Complete(); return; }
        snapshot = PsionL4DeathUrge.Armed(Owner);
        if (snapshot != null) {
            forced = new UnitUseAbility(new AbilityData(PsionL4DeathUrge.Impulse, Owner.Descriptor), new TargetWrapper(Owner));
        } else {
            foe = Game.Instance.State.Units.Where(u => u != Owner && u.IsInGame && !u.Suppressed && u.View != null
                && u.State.IsConscious && Owner.IsEnemy(u))
                .OrderBy(u => Owner.DistanceTo(u)).FirstOrDefault();
            if (foe == null || !Owner.State.CanMove) { Complete(); return; }
            float adjacent = Owner.Corpulence + foe.Corpulence + .25f;
            if (Owner.DistanceTo(foe) <= adjacent + .2f) { OfferAttack(adjacent); Complete(); return; }
            forced = new UnitMoveTo(foe.Position, adjacent);
        }
        var command = forced;
        Owner.Commands.Run(command);
        if (!Owner.Commands.ContainsOrQueued(command)) Complete();
    }

    internal void ExecuteStrike() {
        if (!window || issuedStrike || forced is not UnitUseAbility || snapshot == null || Buff == null) return;
        issuedStrike = true;
        PsionL4DeathUrge.Strike(Owner, snapshot);
    }

    private void OfferAttack(float adjacent) {
        if (foe != null && foe.IsInGame && !foe.Suppressed && !foe.State.IsDead && Owner.DistanceTo(foe) <= adjacent + .25f)
            foe.CombatState.AttackOfOpportunity(Owner);
    }

    public void HandleUnitCommandDidEnd(UnitCommand command) {
        if (Owner == null || !ReferenceEquals(command, forced)) return;
        if (command is UnitMoveTo && command.Result == UnitCommand.ResultType.Success && foe != null)
            OfferAttack(Owner.Corpulence + foe.Corpulence + .25f);
        Complete(command is UnitUseAbility && command.IsActed);
    }

    private void Complete(bool nativeFullRoundSettled = false) {
        forced = null;
        foe = null;
        snapshot = null;
        if (turnBased && Game.Instance.TurnBasedCombatController.CurrentTurn is { } turn && turn.Rider == Owner)
            turn.ForceToEnd(!nativeFullRoundSettled);
    }

    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if (unit == Owner && window && turnBased) Close();
    }

    private void Close() {
        forced = null; foe = null; snapshot = null; window = false;
        if (remaining <= 0) { Buff?.Remove(); buffId = null; }
    }
}

