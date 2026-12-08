using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Controllers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL6Support {
    internal const string Jump = Prefix + "6102", JumpBuffId = Prefix + "6112";
    internal static BlueprintBuff JumpBuff;

    private static void ConfigureLocation() {
        const string en = "For 1 minute (plus 1 round per extra PP), you may spend a swift action at the start of each of your turns to teleport up to one ordinary move to visible, clear ground. You do not take companions, provoke, or lose the remainder of your turn. The follow-up is available only in turn-based mode.";
        const string zh = "持续 1 分钟，每额外 1 PP 延长 1 轮。每个自身回合开始可用迅捷动作传送到一次普通移动范围内可见空地；不携带同伴、不引发借机、不消耗移动或标准动作。跳步仅支持回合制。";
        var icon = Icon(Location);
        PsionL4Attack.Ability(Location + ".jump", Jump, "Inconstant Location · Jump", "行踪无定·跳步",
                en, zh, icon, AbilityRange.Custom, false, UnitCommand.CommandType.Swift)
            .SetDescription(PsionClass.L(Location + ".jump.followup", "Follow-up · 0 PP\n\n" + en, "后续动作 · 0 PP\n\n" + zh))
            .SetType(AbilityType.Special).SetCanTargetPoint(true)
            .AddComponent(new PsionL6LocationGate()).AddComponent(PsionL4Attack.Run(new PsionL6LocationJump())).Configure();
        JumpBuff = BuffConfigurator.New("QqyxL6.Location.Buff", JumpBuffId)
            .SetDisplayName(PsionClass.L("inconstant-location.status", "Inconstant Location", "行踪无定"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(Jump) } }).Configure();
        Ability(Location, en, zh, AbilityRange.Personal, false)
            .SetCanTargetSelf(true).AddComponent(PsionL4Attack.Mark(Location))
            .AddComponent(PsionL4Attack.Run(new PsionL6LocationBegin())).Configure();
    }

    internal static bool JumpWindow(UnitEntityData unit, bool execute) {
        if (unit == null || JumpBuff == null || !unit.IsInCombat || unit.View == null || !unit.State.CanAct
            || !global::TurnBased.Controllers.CombatController.IsInTurnBasedCombat()
            || Game.Instance?.TurnBasedCombatController?.CurrentTurn is not {} turn || turn.Rider != unit
            || PsionL4Utility.IsAnchored(unit) || unit.GetRider() != null || unit.GetSaddledUnit() != null
            || unit.Get<UnitPartInPit>()?.IsCaptured == true
            || unit.Buffs.GetBuff(JumpBuff) is not { IsSuppressed: false }
            || unit.UsedStandardAction() || unit.CombatState.Cooldown.MoveAction > .001f
            || turn.GetTimeMoved(unit) > .001f || turn.GetTimeMovedInForceMode(unit) > .001f
            || turn.GetTimeMovedByFiveFootStep(unit) > .001f
            || (!execute && !unit.HasSwiftAction())) return false;
        return true;
    }
    internal static bool Landing(UnitEntityData unit, Vector3 desired, out Vector3 landing) {
        landing = default;
        if (!global::AstarPath.active || !PsionL4Backfill.Finite(desired) || Mathf.Abs(desired.y - unit.Position.y) > 1.25f
            || AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(unit.Position))) return false;
        float radius = Math.Max(.15f, unit.Corpulence);
        float reach = unit.CurrentSpeedMps * 3f;
        var delta = desired - unit.Position;
        if (delta.sqrMagnitude > reach * reach + .001f || new Vector2(delta.x, delta.z).sqrMagnitude < .01f
            || FogOfWarController.IsInFogOfWar(desired)
            || !Kingmaker.Designers.GameHelper.CheckLOS(unit.EyePosition, desired + Vector3.up * .6f)
            || AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(desired))) return false;
        var node = ObstacleAnalyzer.GetNearestNode(desired);
        Vector3 point = node.position;
        if (node.node == null || !node.node.Walkable || (point - desired).sqrMagnitude > .16f) return false;
        for (int i = 0; i < 8; i++) {
            var edge = point + new Vector3(Mathf.Cos(i * Mathf.PI / 4), 0, Mathf.Sin(i * Mathf.PI / 4)) * radius;
            var walk = ObstacleAnalyzer.TraceAlongNavmesh(point, edge);
            if (new Vector2(edge.x - walk.x, edge.z - walk.z).sqrMagnitude > .005f || Mathf.Abs(walk.y - point.y) > .75f) return false;
        }
        if (Game.Instance.State.Units.Any(other => other != unit && other.IsInGame && !other.State.IsDead
            && other.View != null && Mathf.Abs(other.Position.y - point.y) < 1.25f
            && new Vector2(other.Position.x - point.x, other.Position.z - point.z).sqrMagnitude
                < Mathf.Pow(radius + other.Corpulence, 2))) return false;
        if ((point - unit.Position).sqrMagnitude > reach * reach + .001f) return false;
        landing = point;
        return true;
    }
    [HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange), typeof(bool), typeof(AbilityData))]
    private static class JumpRange {
        private static void Postfix(BlueprintAbility __instance, AbilityData abilityData, ref Feet __result) {
            if (__instance.AssetGuid.ToString() == Jump && abilityData?.Caster?.Unit is {} unit)
                __result = new Feet(unit.CurrentSpeedMps * 3f / .3048f);
        }
    }
}
public sealed class PsionL6LocationGate : BlueprintComponent, IAbilityRestriction, IAbilityTargetRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) => PsionL6Support.JumpWindow(ability?.Caster?.Unit, execute: false);
    public string GetAbilityRestrictionUIText() => PsionClass.Text("Jump before moving or acting on your turn.", "只能在自身回合开始、移动或行动前跳步。");
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        caster != null && target != null && PsionL6Support.Landing(caster, target.Point, out _);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose visible, unobstructed ground within one move.", "请选择一次移动内可见的安全空地。");
}
public sealed class PsionL6LocationBegin : ContextAction {
    public override string GetCaption() => "Enable the inconstant-location follow-up";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        if (cast?.MaybeCaster is not {} unit || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)) return;
        var buff = unit.Descriptor.AddBuff(PsionL6Support.JumpBuff, Context, TimeSpan.FromSeconds(6 * plan.Effect.DurationRounds));
        if (buff != null) buff.IsFromSpell = true;
    }
}
public sealed class PsionL6LocationJump : ContextAction {
    public override string GetCaption() => "Teleport only the caster along a validated short path";
    public override void RunAction() {
        var unit = Context?.MaybeCaster;
        if (!PsionL6Support.JumpWindow(unit, execute: true) || Target == null
            || !PsionL6Support.Landing(unit, Target.Point, out var point)) return;
        unit.View.StopMoving();
        unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
        unit.Position = point;
    }
}
