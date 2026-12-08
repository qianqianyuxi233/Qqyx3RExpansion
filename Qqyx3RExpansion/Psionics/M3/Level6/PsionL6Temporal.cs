using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers.Combat;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL6Temporal {
    internal const string Id = "temporal-acceleration";
    private const string AbilityId = "be53b9d0bb9741789afa98b473020601";
    internal static readonly PsionLearning.Power[] Powers = {
        new(Id, AbilityId, "Temporal Acceleration", "时间加速", 6, 11, 4),
    };
    private static bool ready;
    private static BlueprintBuff shaken;
    private static readonly AccessTools.FieldRef<CombatController,TurnController> Current =
        AccessTools.FieldRefAccess<CombatController,TurnController>("m_CurrentTurn");
    private static readonly Action<TurnController,TurnController.TurnStatus> SetStatus =
        AccessTools.MethodDelegate<Action<TurnController,TurnController.TurnStatus>>(
            AccessTools.PropertySetter(typeof(TurnController),nameof(TurnController.Status)));
    private static readonly Action<TurnController> SelectMovement =
        AccessTools.MethodDelegate<Action<TurnController>>(
            AccessTools.Method(typeof(TurnController),"TrySelectMovementLimit"));
    private static readonly Action<TurnController,bool> SetHasControllableUnit =
        AccessTools.MethodDelegate<Action<TurnController,bool>>(
            AccessTools.PropertySetter(typeof(TurnController),"HasControllableUnit"));
    private static readonly Action<TurnController> UpdatePredictions =
        AccessTools.MethodDelegate<Action<TurnController>>(
            AccessTools.Method(typeof(TurnController),"UpdateActionPredictions"));
    private static readonly Action<TurnController> UpdateCursor =
        AccessTools.MethodDelegate<Action<TurnController>>(
            AccessTools.Method(typeof(TurnController),"InvokeCursorUpdate"));
    // Custom actions supported as self/ally buffs.
    private static readonly HashSet<string> Personal = new(StringComparer.Ordinal) {
        PsionPowers.Vigor, PsionPowers.Armor, PsionM3.Screen, PsionM3.Feedback, PsionM3.Burst,
        "body-adjustment", "body-purification", "defensive-precognition", "thicken-skin",
        "energy-adaptation", "energy-adaptation-specified", "true-seeing-psionic",
        "concealing-amorpha", "concealing-amorpha-greater",
        "mind-blank-personal", "crystal-body", "oak-body", "true-metabolism",
        PsionL3Buffs.Barrier, PsionL4Buffs.Freedom, PsionL4Buffs.Inertial, PsionL4Buffs.Planar,
        PsionL4Buffs.Fortress, PsionL5.Resistance, PsionL6Support.Energy, "mind-blank-psionic",
    };
    private sealed record Request(CombatController Controller, TurnController Outer,UnitEntityData Unit,MechanicsContext Source,int Rounds);
    private static Request pending;
    private sealed class Window {
        internal Request Request;
        internal TurnController Inner;
        internal int Remaining;
        internal bool OuterUnsubscribed;
        internal float Standard,Move,Swift;
        internal readonly HashSet<UnitEntityData> Summoned = new();
        internal readonly HashSet<UnitCommands> SummonCommands = new();
    }
    private static Window active;

    internal static void Configure() {
        if(ready)return;
        // Use the native Shaken condition, not its opponents' fear progression.
        shaken=BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs.BuffConfigurator.New(
            "QqyxPsionL6.TemporalAcceleration.Shaken","be53b9d0bb9741789afa98b473020602")
            .SetDisplayName(PsionClass.L(Id+".Shaken","Temporal Shaken","时流战栗"))
            .SetIcon(PsionL5.Icon(Id))
            .AddComponent(new Kingmaker.UnitLogic.FactLogic.AddCondition{Condition=UnitCondition.Shaken})
            .Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,11,false,false,
            (int extra,out PsionicEffect effect)=>{
                effect=new PsionicEffect(0,1,1+extra/4,0,Id);
                return extra>=0 && extra%4==0;
            }));
        var p=Powers[0];
        PsionL4Attack.Ability(Id,p.Guid,p.En,p.Zh,
            "Turn-based only. Take one private turn with its own standard, move and swift actions. You can move, cast supported buffs on or centered on yourself, and summon creatures at valid ground locations. Summons do not act until normal time resumes. Attacking, harmful areas and directly targeting other creatures are not allowed. Every extra 4 PP grants one private turn. Then resume the original turn with its remaining actions and become shaken for 1 round.",
            "仅限回合制。获得一个拥有独立标准、移动和迅捷动作的额外回合。期间可以移动、对自己施加增益、以自己为中心施展增益，也可以在有效地面位置召唤生物。召唤物等正常时间恢复后才可行动。不能攻击、制造有害范围效果或直接指定其他生物。每额外消耗 4 PP 获得一个额外回合。时间恢复后保留原回合的剩余动作，并战栗 1 轮。",
            PsionL5.Icon(Id),AbilityRange.Personal,false,UnitCommand.CommandType.Swift)
            .SetCanTargetSelf(true)
            .AddComponent(new QqyxTemporalEligibility())
            .AddComponent(PsionL4Attack.Mark(Id))
            .AddComponent(PsionL4Attack.Run(new QqyxTemporalEnter()))
            .Configure();
        ready=true;
    }
    internal static bool Eligible(UnitEntityData unit) {
        if(!ready || active!=null || pending!=null || unit?.IsInCombat!=true ||
            !unit.IsDirectlyControllable || !unit.State.CanAct || unit.GetRider()!=null ||
            unit.GetSaddledUnit()!=null || !CombatController.IsInTurnBasedCombat() || PsionL6Null.Inside(unit))return false;
        var controller=Game.Instance.TurnBasedCombatController;
        var current=controller.CurrentTurn;
        return current?.Rider==unit && current.CanEndTurn() && controller.RoundNumber>0 &&
            current.Mount==null && !unit.Descriptor.State.Prone.Active &&
            !Game.Instance.ProjectileController.HasLaunchedProjectile(unit,null);
    }
    internal static bool ValidTarget(ManifestPlan plan,UnitEntityData caster,TargetWrapper target)=>
        target?.Unit==caster && Eligible(caster);

    internal static void RequestStart(UnitEntityData unit,MechanicsContext context,int rounds) {
        if(!Eligible(unit) || rounds<1)return;
        var c=Game.Instance.TurnBasedCombatController;
        pending=new Request(c,c.CurrentTurn,unit,context,rounds);
    }
    private static bool SameCombat(Request r)=>CombatController.IsInTurnBasedCombat() &&
        Game.Instance.TurnBasedCombatController==r.Controller && r.Unit.IsInCombat;
    private static bool IsPrivate(TurnController turn)=>turn!=null && ReferenceEquals(active?.Inner,turn);

    private static void TryEnter(CombatController controller) {
        if(pending is not {} r || controller!=r.Controller)return;
        if(!SameCombat(r) || controller.CurrentTurn!=r.Outer || !r.Unit.State.CanAct) {pending=null;return;}
        if(Game.Instance.IsPaused || controller.WaitingForUI || r.Outer.HasRunningCommands || !r.Unit.Commands.Empty || Game.Instance.ProjectileController.HasLaunchedProjectile(r.Unit,null))return;
        pending=null;
        var cd=r.Unit.CombatState.Cooldown;
        var w=new Window {Request=r,Remaining=r.Rounds,Standard=cd.StandardAction,Move=cd.MoveAction,Swift=cd.SwiftAction};
        active=w;
        try {
            EventBus.Unsubscribe(r.Outer);
            w.OuterUnsubscribed=true;
            StartPrivate(w);
        } catch(Exception e) {
            Main.Log?.Error("[Psionics] Temporal Acceleration failed safely: "+e);
            Close(true);
        }
    }
    private static void StartPrivate(Window w) {
        var request=w.Request;
        var cd=request.Unit.CombatState.Cooldown;
        cd.StandardAction=0f;cd.MoveAction=0f;cd.SwiftAction=0f;
        var turn=new TurnController(request.Unit);
        w.Inner=turn;
        // The public property's setter disposes the old controller: preserve it verbatim.
        Current(request.Controller)=turn;
        turn.Start(false);
        Main.Log?.Log("[Psionics] Temporal Acceleration: began private turn ("+w.Remaining+" remaining); initiative unchanged.");
    }
    private static void FinishPrivate(TurnController turn) {
        if(!IsPrivate(turn) || turn.Status!=TurnController.TurnStatus.Ended)return;
        var w=active;
        if(--w.Remaining>0 && SameCombat(w.Request) && w.Request.Unit.State.CanAct) {
            try {
                turn.Dispose();
                w.Inner=null;
                StartPrivate(w);
            } catch(Exception e) {Main.Log?.Error("[Psionics] Temporal next window: "+e);Close(true);}
        } else Close(true);
    }
    private static void Close(bool returnOuter) {
        if(active is not {} w)return;
        active=null;
        var r=w.Request;
        if(returnOuter) {
            Current(r.Controller)=r.Outer;
            if(w.OuterUnsubscribed)EventBus.Subscribe(r.Outer);
            var cd=r.Unit.CombatState.Cooldown;
            cd.StandardAction=w.Standard;cd.MoveAction=w.Move;cd.SwiftAction=w.Swift;
        }
        try {
            w.Inner?.Dispose();
            if(!returnOuter)r.Outer.Dispose();
        }
        catch(Exception e) {Main.Log?.Error("[Psionics] Temporal cleanup: "+e);}
        if(returnOuter && SameCombat(r)) {
            if(!r.Unit.State.IsDead)r.Unit.Descriptor.AddBuff(shaken,r.Source,TimeSpan.FromSeconds(6));
            if(r.Unit.IsDirectlyControllable && r.Outer.CanEndTurn())RefreshControls(r.Outer,false);
        }
        Main.Log?.Log("[Psionics] Temporal Acceleration: "+(returnOuter?"original budget returned.":"native combat detached the private turn."));
    }
    private static void RefreshControls(TurnController turn,bool newTurn) {
        if(newTurn)SetHasControllableUnit(turn,true);
        UpdatePredictions(turn);
        turn.GetActionsStates(turn.Rider).UpdateMoveDistance(turn.Rider);
        UpdateCursor(turn);
    }
    private static bool ValidInnerAbility(AbilityData a, TargetWrapper target) {
        if (active is not { } w || a?.Caster?.Unit != w.Request.Unit || target == null) return false;
        var caster = w.Request.Unit;
        var id = PsionicAbilityAdapter.Mark(a)?.PowerId;
        if (id == Id || id == PsionL5.Temporal) return false;
        if (id == PsionL1Astral.Id) return ValidSummonGround(target);
        if (id != null) return target.Unit == caster && Personal.Contains(id);
        var bp = a.GetDeliverBlueprint(false);
        if (bp == null || a.SourceItem != null ||
            bp.Type is not (AbilityType.Spell or AbilityType.SpellLike or AbilityType.Supernatural)) return false;
        var delivery = bp.GetComponents<AbilityDeliverEffect>().ToArray();
        var selectors = bp.GetComponents<AbilitySelectTarget>().ToArray();
        var effects = bp.GetComponents<AbilityApplyEffect>().ToArray();
        if (delivery.Length != 0 || effects.Length != 1 || effects[0] is not AbilityEffectRunAction run ||
            run.SavingThrowType != Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown) return false;

        if (!target.IsUnit && ValidSummonGround(target) && bp.CanTargetPoint && selectors.Length == 0 &&
            SafeActions(run.Actions, summon: true, depth: 0, out var creates) && creates) return true;
        if (target.Unit != caster || !bp.CanTargetSelf) return false;
        // Recognize native self-centered buffs, never hostile/unknown area selectors.
        if (selectors.Length > 1 || (selectors.Length == 1 &&
            (selectors[0].GetType() != typeof(AbilityTargetsAround) ||
             ((AbilityTargetsAround)selectors[0]).Targets != TargetType.Ally))) return false;
        return SafeActions(run.Actions, summon: false, depth: 0, out var buffs) && buffs;
    }

    private static bool SafeActions(ActionList list, bool summon, int depth, out bool useful) {
        useful = false;
        if (depth > 8) return false;
        if (list?.Actions == null) return true;
        foreach (var action in list.Actions) {
            switch (action) {
                case ContextActionSpawnMonster spawn when summon && spawn.GetType()==typeof(ContextActionSpawnMonster)
                    && spawn.Blueprint != null && !spawn.DoNotLinkToCaster && spawn.TargetTransform == null:
                    if (!SafeActions(spawn.AfterSpawn, summon: false, depth + 1, out _)) return false;
                    useful = true;
                    break;
                case ContextActionApplyBuff buff when !summon &&
                    buff.GetType()==typeof(ContextActionApplyBuff) && buff.Buff?.Harmful == false &&
                    buff.Buff.GetComponent<AddAreaEffect>() == null:
                    useful = true;
                    break;
                case ContextActionRemoveBuff dispel when !summon &&
                    dispel.GetType()==typeof(ContextActionRemoveBuff) && SafeCounterBuff(dispel.Buff):
                    break;
                case Conditional condition when condition.GetType()==typeof(Conditional):
                    if (!SafeActions(condition.IfTrue, summon, depth + 1, out var yes) ||
                        !SafeActions(condition.IfFalse, summon, depth + 1, out var no)) return false;
                    useful |= yes || no;
                    break;
                default:
                    return false;
            }
        }
        return true;
    }

    // Bane and the other stock Bless counter predate the Harmful flag.
    private static bool SafeCounterBuff(BlueprintBuff buff) => buff?.Harmful == true ||
        buff?.AssetGuid.ToString() is "9277a66b27a849145a0ff5e8513c7921" or "33160c9934c1da64986136f046d782b3";

    private static bool ValidSummonGround(TargetWrapper target) {
        if (target == null || target.IsUnit || global::AstarPath.active == null || !PsionL4Backfill.Finite(target.Point) ||
            PsionL6Null.Inside(target.Point)) return false;
        var node = Kingmaker.View.ObstacleAnalyzer.GetNearestNode(target.Point);
        return node.node?.Walkable == true && Mathf.Abs(node.position.y - target.Point.y) <= 1f &&
            (node.position - target.Point).sqrMagnitude <= 2.25f;
    }
    private static bool ValidInnerMove(UnitMoveTo cmd) {
        Vector3 origin=active.Request.Unit.Position, point=cmd.Target;
        if(!PsionL4Backfill.Finite(point) || Mathf.Abs(origin.y-point.y)>1.25f || PsionL6Null.Inside(point))return false;
        // Prevent obvious crossings; for paths bending into a field the heartbeat
        // below exits the accelerated frame as soon as the field is entered.
        int samples=Math.Min(64,(int)Math.Ceiling(Vector3.Distance(origin,point)/.5f));
        for(int i=1;i<samples;i++) if(PsionL6Null.Inside(Vector3.Lerp(origin,point,i/(float)samples)))return false;
        return true;
    }

    [HarmonyPatch(typeof(CombatController),nameof(CombatController.Tick))]
    private static class TickBoundary {
        private static void Prefix(CombatController __instance) {
            if(active is {} w && w.Request.Controller==__instance &&
                (!SameCombat(w.Request) || __instance.CurrentTurn!=w.Inner))
                Close(__instance.CurrentTurn==w.Inner);
            if(active is {} inside && inside.Request.Controller==__instance && PsionL6Null.Inside(inside.Request.Unit)) {
                inside.Request.Unit.Commands.InterruptAll(true);
                Close(true);
            }
            TryEnter(__instance);
        }
    }
    [HarmonyPatch(typeof(TurnController),"ToEnd")]
    private static class WaitForPrivateBoundary {
        private static bool Prefix(TurnController __instance)=>
            pending==null || pending.Outer!=__instance || !SameCombat(pending) || !pending.Unit.State.CanAct;
    }
    [HarmonyPatch(typeof(TurnController),"Tick")]
    private static class InnerFinished {
        private static void Postfix(TurnController __instance)=>FinishPrivate(__instance);
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class IsolateNativeBegin {
        private static bool Prefix(TurnController __instance) {
            if(!IsPrivate(__instance))return true;
            // Start() populated private action/movement state. Do NOT run stock Prepare:
            // it advances round handlers, unit ticks, threats and the whole encounter's AI.
            SelectMovement(__instance);
            SetStatus(__instance,TurnController.TurnStatus.Preparing);
            RefreshControls(__instance,true);
            return false;
        }
    }
    [HarmonyPatch(typeof(TurnController),"get_CameraScrollToCurrentUnit")]
    private static class NoPrivateScroll {
        private static void Postfix(TurnController __instance,ref bool __result) {
            if(IsPrivate(__instance))__result=false;
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.CanDelay))]
    private static class NoPrivateDelay {
        private static void Postfix(TurnController __instance,ref bool __result) {
            if(IsPrivate(__instance))__result=false;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.CanTarget),typeof(TargetWrapper))]
    private static class PrivateTargetGate {
        private static void Postfix(AbilityData __instance,TargetWrapper target,ref bool __result) {
            if(active!=null && __instance.Caster?.Unit==active.Request.Unit && !ValidInnerAbility(__instance,target)) __result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommands),"Run",typeof(UnitCommand),typeof(bool),typeof(bool))]
    private static class PrivateCommandGate {
        private static bool Prefix(UnitCommands __instance,UnitCommand cmd) {
            if(active==null || cmd==null)return true;
            if(active.SummonCommands.Contains(__instance))return false;
            if(__instance!=active.Request.Unit.Commands)return true;
            return cmd is UnitUseAbility a ? ValidInnerAbility(a.Ability,a.Target) :
                cmd is UnitMoveTo m && ValidInnerMove(m);
        }
    }
    [HarmonyPatch(typeof(RuleSummonUnit),nameof(RuleSummonUnit.OnTrigger))]
    private static class TrackPrivateSummon {
        private static void Postfix(RuleSummonUnit __instance) {
            if (active is { } w && __instance.Initiator == w.Request.Unit && !__instance.DoNotLinkToCaster &&
                __instance.SummonedUnit is { } summoned) {
                w.Summoned.Add(summoned);
                w.SummonCommands.Add(summoned.Commands);
            }
        }
    }
    [HarmonyPatch(typeof(UnitCombatState),nameof(UnitCombatState.AttackOfOpportunity))]
    private static class PrivateOpportunityGate {
        private static bool Prefix(UnitCombatState __instance,UnitEntityData target,ref bool __result) {
            if(active is not { } w || (target!=w.Request.Unit && __instance.Unit!=w.Request.Unit
                && !w.Summoned.Contains(__instance.Unit) && !w.Summoned.Contains(target)))return true;
            __result=false;return false;
        }
    }
    [HarmonyPatch(typeof(CombatController),"Disable")]
    private static class SwitchCombatMode {
        private static void Prefix(CombatController __instance) {
            if(pending?.Controller==__instance)pending=null;
            if(active?.Request.Controller==__instance)Close(true);
        }
    }
    [HarmonyPatch(typeof(CombatController),"HandleCombatEnd")]
    private static class EndCombat {
        private static void Prefix(CombatController __instance) {
            if(pending?.Controller==__instance)pending=null;
            if(active?.Request.Controller==__instance)Close(true);
        }
    }
    [HarmonyPatch(typeof(SaveManager),nameof(SaveManager.IsSaveAllowed))]
    private static class SaveGate {
        private static void Postfix(ref bool __result) { if(active!=null || pending!=null)__result=false; }
    }
    [HarmonyPatch(typeof(SaveManager),nameof(SaveManager.PrepareSave))]
    private static class EmergencySerialization {
        private static void Prefix() {
            pending=null;
            if(active==null)return;
            active.Request.Unit.Commands.InterruptAll(true);
            Close(true);
        }
    }
}

public sealed class QqyxTemporalEligibility:BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>PsionL6Temporal.Eligible(ability?.Caster?.Unit);
    public string GetAbilityRestrictionUIText()=>PsionClass.Text(
        "Use on your own regular turn in turn-based combat, while unmounted.",
        "仅能在回合制战斗中自己的正常回合使用，不可骑乘。");
}
public sealed class QqyxTemporalEnter:ContextAction {
    public override string GetCaption()=> "Queue a private turn at the next safe native command boundary";
    public override void RunAction() {
        var source=Context?.SourceAbilityContext;
        if(source?.MaybeCaster is {} unit && PsionicHarmonyPatches.TryGetPlan(source,out var plan) && plan.Power.Id==PsionL6Temporal.Id)
            PsionL6Temporal.RequestStart(unit,Context,1+(plan.Cost-11)/4);
    }
}

// The native controller queues damage before resolution and later checks a standard
// command even if only its animation remains; Overchannel cost is not an interruption.
[HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.MakeConcentrationCheck))]
internal static class PsionNoLateDamageConcentration {
    private static bool Prefix(UnitUseAbility __instance, RuleDealDamage ruleDamage) {
        if (PsionicAbilityAdapter.Mark(__instance.Ability) == null) return true;
        return !__instance.IsActed &&
            !(ruleDamage != null && ruleDamage.Initiator == __instance.Executor &&
                ruleDamage.Target == __instance.Executor && PsionM4Overchannel.Feature != null &&
                ruleDamage.Reason?.Fact?.Blueprint == PsionM4Overchannel.Feature);
    }
}