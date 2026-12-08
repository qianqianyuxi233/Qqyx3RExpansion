using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using Kingmaker.Controllers.Combat;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Groups;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using Pathfinding;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3TimeHop {
    internal const string Id = "time-hop", Blueprint = "d919f0bfaa0a4a549462b28162dd87b7";
    private const string AbsenceBlueprint = "70cccf3117d140df9e242403a18b230a";
    internal static BlueprintBuff Absence { get; private set; }
    internal static readonly HashSet<PsionTimeHopAbsence> Missing = new();
    internal static bool Away(UnitEntityData unit) => unit?.Get<PsionTimeHopAbsence>()?.Active == true;

    internal static bool Allows(UnitEntityData target, int addedSize) =>
        target != null && target.IsInGame && !target.Suppressed && !target.DestroyMark && !target.Destroyed
        && target.View != null && !target.State.IsDead && !Away(target)
        && target.GetRider() == null && target.GetSaddledUnit() == null
        && target.Get<UnitPartInPit>()?.IsCaptured != true && addedSize >= 0
        && (int)target.Descriptor.State.Size <= (int)Size.Medium + addedSize;

    internal static void Configure() {
        if (Absence != null) return;
        var icon = PsionPowers.RequireIcon("icon_time_hop.png");
        Absence = BuffConfigurator.New("QqyxPsionL3.TimeHopAbsence", AbsenceBlueprint)
            .SetDisplayName(PsionClass.L(Id + ".Absence.Name", "Outside Time", "暂时离场"))
            .SetDescription(PsionClass.L(Id + ".Absence.Desc", "Absent and cannot act or be affected. Existing duration clocks still pass.",
                "暂时离场，不能行动或受到效果影响；原有效果的持续时间仍流逝。"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Ignore).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 5, true, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, Id);
                return extra >= 0 && extra % 2 == 0;
            }));
        AbilityConfigurator.New("QqyxPsionL3.TimeHop", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Time Hop", "时间跳跃"))
            .SetDescription(PsionLearning.Description(Id,
                "One Medium or smaller creature vanishes for 1 round/ML. Will negates. At each of its action windows a DC 15 Wisdom check can return it early. Spend each extra 2 PP on another target or one size category; additional targets must be within 15 ft. of another chosen target. Creatures only. Existing duration clocks still pass.",
                "一名中型或更小的生物暂时离场，持续每 ML 1 轮。意志通过则无效。目标在自己的每个行动窗口进行 DC 15 感知检定，成功则提前返回。每额外投入 2 PP，可选追加一名离某个已选目标 15 英尺以内的目标，或将体型上限提高一级。仅限生物。原有效果的持续时间仍流逝。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard).SetLocalizedSavingThrow(PsionClass.L(Id + ".Save", "Will negates", "意志通过则无效"))
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.m_AutoUseIsForbidden = true;
                bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                bp.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new PsionTimeHopDelivery())
            .AddComponent(new AbilityEffectRunAction { SavingThrowType = SavingThrowType.Will,
                Actions = new ActionList { Actions = new GameAction[] { new PsionTimeHopDepart() } } })
            .Configure();
    }

    [HarmonyPatch(typeof(Game), nameof(Game.Tick))]
    private static class AbsenceScheduler {
        private static void Prefix(Game __instance) {
            if (Missing.Count == 0 || __instance.IsLoadingSave || LoadingProcess.Instance.IsLoadingInProcess || __instance.CurrentlyLoadedArea == null) return;
            bool request=(Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt))
                && (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)) && Input.GetKeyDown(KeyCode.T);
            foreach (var absence in Missing.ToArray()) {
                absence.Tick(__instance);
                if(request)absence.AttemptVoluntaryReturn(__instance.Player.GameTime);
            }
        }
    }

    [HarmonyPatch(typeof(CombatController), nameof(CombatController.StartTurn))]
    private static class NativeTargetWindow {
        private static void Prefix(UnitEntityData unit, out bool __state) {
            var state = unit?.Get<PsionTimeHopAbsence>();
            __state = state?.Active == true && state.OwnWindow(Game.Instance.Player.GameTime);
        }
        private static void Postfix(CombatController __instance, UnitEntityData unit, bool __state) {
            if (__state && __instance.CurrentTurn?.Rider == unit)
                unit.Get<PsionTimeHopAbsence>()?.SkipTurn(__instance.CurrentTurn);
        }
    }

    [HarmonyPatch(typeof(SuppressEntitiesController), "UpdateEntity")]
    private static class PreserveNativeViewIdentity {
        private static bool Prefix(EntityDataBase entity) => !Away(entity as UnitEntityData);
    }

    [HarmonyPatch(typeof(UnitCombatLeaveController), "ShouldLeaveCombat")]
    private static class PreserveExistingEncounterMembership {
        private static void Postfix(UnitGroup group, ref bool __result) {
            if (!__result || Missing.Count == 0) return;
            // Keep the started encounter alive; never pull a new creature or party into combat.
            __result = !Missing.Any(s => s.IsExistingCombatant(group));
        }
    }

    [HarmonyPatch(typeof(BuffCollection), nameof(BuffCollection.Tick))]
    private static class NonParticipantPeriodicBuffs {
        private static bool Prefix(BuffCollection __instance) => !Away(__instance.Owner?.Unit);
    }

    [HarmonyPatch(typeof(UnitTicksController), "TickOnUnit")]
    private static class NonParticipantRoundEffects {
        private static bool Prefix(UnitEntityData unit) => !Away(unit);
    }

    [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
    private static class NonParticipantDamage {
        private static bool Prefix(RuleDealDamage __instance) {
            if (!Away(__instance.Target) && !Away(__instance.Initiator)) return true;
            // Match the native Untargetable branch, including non-null result list for observers.
            __instance.ResultList = new();
            return false;
        }
    }

    [HarmonyPatch(typeof(UnitCommand), nameof(UnitCommand.CommandTargetUntargetable))]
    private static class NonParticipantCommands {
        private static bool Prefix(EntityDataBase sourceEntity, UnitEntityData targetUnit, ref bool __result) {
            if (!Away(targetUnit) && !Away(sourceEntity as UnitEntityData)) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CanTarget), typeof(TargetWrapper))]
    private static class NonParticipantAbilities {
        private static void Postfix(TargetWrapper target, ref bool __result) {
            if (__result && Away(target?.Unit)) __result = false;
        }
    }

    [HarmonyPatch(typeof(AreaEffectEntityData), "ShouldUnitBeInside")]
    private static class NonParticipantArea {
        private static bool Prefix(UnitEntityData unit, ref bool __result) {
            if (!Away(unit)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class NonParticipantHealing {
        private static bool Prefix(RuleHealDamage __instance) => !Away(__instance.Target) && !Away(__instance.Initiator);
    }

    [HarmonyPatch(typeof(RuleCanApplyBuff), nameof(RuleCanApplyBuff.OnTrigger))]
    private static class NonParticipantStatus {
        private static void Postfix(RuleCanApplyBuff __instance) {
            if (Away(__instance.Initiator)) __instance.CanApply = false;
        }
    }

    [HarmonyPatch(typeof(UnitState), "CanAct", MethodType.Getter)]
    private static class NonParticipantActions {
        private static void Postfix(UnitState __instance, ref bool __result) {
            if (__result && Away(__instance.Owner?.Unit)) __result = false;
        }
    }

    [HarmonyPatch(typeof(UnitState), "CanMove", MethodType.Getter)]
    private static class NonParticipantMovement {
        private static void Postfix(UnitState __instance, ref bool __result) {
            if (__result && Away(__instance.Owner?.Unit)) __result = false;
        }
    }

    [HarmonyPatch(typeof(CombatController), "PrepareUnitNavmeshUpdateObject")]
    private static class NonParticipantCollision {
        private static bool Prefix(CombatController.TBUnitInfo unitInfo) {
            if (!Away(unitInfo?.Unit)) return true;
            // Caller unconditionally enqueues the object; replace with a no-op rather
            // than leaving null or applying dynamic walkability at the hidden position.
            unitInfo.LastNavmeshUpdateObject = new GraphUpdateObject {
                bounds = new Bounds(unitInfo.Unit.Position, Vector3.zero),
                updatePhysics = false,
                modifyDynamicWalkability = false,
                modifyAllyBlocked = false,
                modifyTag = false,
            };
            return false;
        }
    }
}

public sealed class PsionTimeHopDelivery : AbilityDeliverEffect {
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper _) {
        if (!PsionicHarmonyPatches.TryGetPlan(context, out var plan) || plan.Power.Id != PsionL3TimeHop.Id) yield break;
        int addedSize = (plan.Cost - plan.Power.BaseCost) / 2 - plan.MenuOption;
        var selected = PsionL2Targeting.Targets(context);
        if (selected.Count != 1 + plan.MenuOption) yield break;
        foreach (var unit in selected.OrderBy(u => u == context.MaybeCaster))
            if (PsionL3TimeHop.Allows(unit, addedSize))
                yield return new AbilityDeliveryTarget(new TargetWrapper(unit));
    }
}

public sealed class PsionTimeHopDepart : ContextAction {
    public override string GetCaption() => "Temporarily remove this creature from time";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        if (cast == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || plan.Power.Id != PsionL3TimeHop.Id || Context.SavingThrow?.IsPassed != false
            || Target?.Unit is not { } unit || !PsionL3TimeHop.Allows(unit, (plan.Cost - plan.Power.BaseCost) / 2 - plan.MenuOption))
            return;
        var effect = unit.Descriptor.AddBuff(PsionL3TimeHop.Absence, Context, null);
        if (effect == null) return;
        unit.Parts.Ensure<PsionTimeHopAbsence>().Begin(effect.UniqueId, plan.Source.ManifesterLevel);
    }
}

public sealed class PsionTimeHopAbsence : UnitPart {
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(6);
    [JsonProperty] public bool Active { get; private set; }
    [JsonProperty] private string area, effectId;
    [JsonProperty] private Vector3 origin;
    [JsonProperty] private float orientation;
    [JsonProperty] private TimeSpan expires, nextWindow, lastTurn;
    [JsonProperty] private bool usedTurnBased, returnPending, wasInCombat, voluntaryFixedDuration;
    [JsonProperty] private TimeSpan nextManualCheck;
    private TurnController skippedTurn;

    public override void OnPostLoad() {
        if (Active) PsionL3TimeHop.Missing.Add(this);
    }

    internal void Begin(string factId, int ml, TimeSpan? duration = null) {
        var game = Game.Instance;
        voluntaryFixedDuration=duration.HasValue;
        nextManualCheck=game.Player.GameTime+Round;
        effectId = factId;
        area = game.CurrentlyLoadedArea?.AssetGuid.ToString();
        origin = Owner.Position;
        orientation = Owner.Orientation;
        expires = game.Player.GameTime + (duration ?? TimeSpan.FromSeconds(6d * Math.Max(1, ml)));
        usedTurnBased = CombatController.IsInTurnBasedCombat();
        float cycle = Mathf.Clamp(Owner.TimeToNextRoundTick, 0f, 6f);
        nextWindow = game.Player.GameTime + TimeSpan.FromSeconds(Math.Max(.01f, 6f - cycle));
        lastTurn = TimeSpan.MinValue;
        wasInCombat = Owner.IsInCombat;
        skippedTurn = null;
        returnPending = false;
        Active = true;
        PsionL3TimeHop.Missing.Add(this);
        // Do not interrupt our own already-delivering manifestation if self was picked.
        Owner.Commands.InterruptAll(cmd => !cmd.IsActed);
        Owner.View?.AgentASP?.Stop();
        var controller = game.TurnBasedCombatController;
        var info = controller?.FindUnitInfo(Owner);
        if (info != null && AstarPath.active != null) controller.RevertNavmeshForUnit(info);
        Owner.Suppressed = true;
    }

    private Kingmaker.UnitLogic.Buffs.Buff Effect =>
        Owner?.Buffs.Enumerable.FirstOrDefault(buff => buff.UniqueId == effectId && buff.Blueprint == PsionL3TimeHop.Absence);

    internal void Tick(Game game) {
        if (!Active || Owner == null || Owner.IsDisposed || Owner.Destroyed || Owner.DestroyMark) {
            PsionL3TimeHop.Missing.Remove(this);
            return;
        }
        if (game.CurrentlyLoadedArea.AssetGuid.ToString() != area || !Owner.IsInGame || Owner.State.IsDead) {
            End(false);
            return;
        }
        if (!Owner.Suppressed) Owner.Suppressed = true;
        var now = game.Player.GameTime;
        if (Effect == null || now >= expires || returnPending) {
            End(true);
            return;
        }
        bool tb = CombatController.IsInTurnBasedCombat();
        if (tb != usedTurnBased) {
            usedTurnBased = tb;
            nextWindow = now + Round;
        }
        if (tb) {
            var turn = game.TurnBasedCombatController.CurrentTurn;
            if (turn?.Rider == Owner && !Owner.GetAllCommands().Any(c => c is { IsRunning: true })) SkipTurn(turn);
            return;
        }
        if (now < nextWindow) return;
        // Sim time, not wall time. Pausing or extra render frames cannot add checks.
        nextWindow = now + Round;
        if (!voluntaryFixedDuration && WisdomCheck()) End(true);
    }

    internal bool OwnWindow(TimeSpan now) {
        if (now >= expires || Effect == null || returnPending) {
            End(true);
            return Active;
        }
        if (lastTurn != now) {
            lastTurn = now;
            if (!voluntaryFixedDuration && WisdomCheck()) End(true);
        }
        // The window belonged to an absent creature when it opened. A success
        // restores the creature now, but actions resume on its next window.
        return true;
    }

    internal bool IsExistingCombatant(UnitGroup group) =>
        Active && wasInCombat && Owner?.IsInCombat == true && !Owner.IsDisposed
        && Game.Instance?.CurrentlyLoadedArea?.AssetGuid.ToString() == area
        && (Owner.Group == group || (group.IsEnemy(Owner) && group.Memory.UnitsList.Any(info => info.Unit == Owner)));

    internal void SkipTurn(TurnController turn) {
        if (ReferenceEquals(turn, skippedTurn)) return;
        skippedTurn = turn;
        turn.ForceToEnd(true);
    }

    internal void AttemptVoluntaryReturn(TimeSpan now) {
        if(!Active || !voluntaryFixedDuration || Owner?.IsPlayerFaction!=true || now<nextManualCheck)return;
        nextManualCheck=now+Round;
        if(WisdomCheck())End(true);
    }

    private bool WisdomCheck() => Rulebook.Trigger(new RuleSkillCheck(Owner, StatType.Wisdom, 15)).Success;

    private void End(bool restorePosition) {
        Vector3 point = origin;
        if (restorePosition && Owner.View != null && !TryReturnPoint(out point)) {
            // Never re-create the unit inside another occupant or move it to a different area.
            returnPending = true;
            return;
        }
        Active = false;
        returnPending = false;
        PsionL3TimeHop.Missing.Remove(this);
        if (restorePosition) Owner.Translocate(point, orientation);
        Owner.Suppressed = false;
        // Missed poison/regeneration ticks are never replayed on return. Keep
        // the original expiry time; native tick handles now-expired effects.
        var now = Game.Instance.TimeController.GameTime;
        foreach (var buff in Owner.Buffs.RawFacts)
            if (buff.NextTickTime <= now) {
                var interval = buff.TickTime > TimeSpan.Zero ? buff.TickTime : Round;
                long ticks = (now - buff.NextTickTime).Ticks / interval.Ticks + 1;
                if (ticks <= (TimeSpan.MaxValue.Ticks - buff.NextTickTime.Ticks) / interval.Ticks)
                    buff.NextTickTime += TimeSpan.FromTicks(ticks * interval.Ticks);
            }
        Owner.Buffs.UpdateNextEvent();
        Effect?.Remove();
        effectId = null;
    }

    private bool TryReturnPoint(out Vector3 point) {
        point = origin;
        if (AstarPath.active == null || Owner.View == null) return false;
        var units = Game.Instance.State.Units.Where(u => u != null && u != Owner && u.IsInGame
            && !u.Suppressed && !u.State.IsDead && u.View != null).ToArray();
        bool Fits(Vector3 value) {
            var near = ObstacleAnalyzer.GetNearestNode(value);
            if (near.node == null || !near.node.Walkable || Flat(near.position - value).sqrMagnitude > .01f
                || Mathf.Abs(near.position.y - value.y) > .75f) return false;
            return units.All(u => Flat(u.Position - value).sqrMagnitude > Mathf.Pow(u.Corpulence + Owner.Corpulence, 2));
        }
        if (Fits(origin)) return true;
        // Sample closest rings first; keep deterministic bearing order and retain the original floor.
        for (int ring = 1; ring <= 32; ring++) {
            float radius = ring * .3f;
            for (int index = 0; index < 24; index++) {
                float angle = index * Mathf.PI * 2f / 24f;
                var sample = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                var near = ObstacleAnalyzer.GetNearestNode(sample);
                if (near.node == null || Mathf.Abs(near.position.y - origin.y) > .75f || !Fits(near.position)) continue;
                point = near.position;
                return true;
            }
        }
        return false;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}

