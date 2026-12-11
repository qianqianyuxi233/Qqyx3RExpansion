#if QQYX_3R_112
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Clicks;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.EntitySystem.Persistence;
using Pathfinding;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Qqyx3RExpansion.Psionics;
using Qqyx3RExpansion.Counterspells;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Reactions;

internal static partial class ReactionRuntime {
    private static readonly AccessTools.FieldRef<CombatController,TurnController> ControlTurnRef =
        AccessTools.FieldRefAccess<CombatController,TurnController>("m_CurrentTurn");
    private static readonly Action<TurnController,TurnController.TurnStatus> ControlStatus =
        AccessTools.MethodDelegate<Action<TurnController,TurnController.TurnStatus>>(
            AccessTools.PropertySetter(typeof(TurnController),nameof(TurnController.Status)));
    private static readonly Action<TurnController,bool> SetControllable =
        AccessTools.MethodDelegate<Action<TurnController,bool>>(
            AccessTools.PropertySetter(typeof(TurnController),"HasControllableUnit"));
    private static readonly Action<TurnController> ControlSelectMovement =
        AccessTools.MethodDelegate<Action<TurnController>>(AccessTools.Method(typeof(TurnController),"TrySelectMovementLimit"));
    private static readonly Action<TurnController> ControlPredictions =
        AccessTools.MethodDelegate<Action<TurnController>>(AccessTools.Method(typeof(TurnController),"UpdateActionPredictions"));
    private static readonly Action<TurnController> ControlCursor =
        AccessTools.MethodDelegate<Action<TurnController>>(AccessTools.Method(typeof(TurnController),"InvokeCursorUpdate"));

    private static readonly Action<CombatController,CombatController.TBUnitInfo> ControlRevertNavmesh =
        AccessTools.MethodDelegate<Action<CombatController,CombatController.TBUnitInfo>>(
            AccessTools.Method(typeof(CombatController),"RevertNavmeshForUnit"));
    private static readonly Action<CombatController,CombatController.TBUnitInfo> ControlPrepareNavmesh =
        AccessTools.MethodDelegate<Action<CombatController,CombatController.TBUnitInfo>>(
            AccessTools.Method(typeof(CombatController),"PrepareUnitNavmeshUpdateObject"));
    private static readonly Action<CombatController> ControlUpdateNavTags =
        AccessTools.MethodDelegate<Action<CombatController>>(AccessTools.Method(typeof(CombatController),"UpdateNavigationGridTags"));

    internal static bool IsControlTurn(TurnController turn)=>turn!=null && ReferenceEquals(Current?.Inner,turn);
    internal static TurnController ImmediateContext(UnitEntityData unit) =>
        Current is { Inner:not null, Selected:not null } w && w.Selected.Reactor==unit && Turn==w.Inner ? w.Turn : Turn;

    private static bool EnterControl(Window w) {
        var unit=w.Selected.Reactor;
        var controller=Game.Instance.TurnBasedCombatController;
        if(!Holds(w) || controller.CurrentTurn!=w.Turn || !unit.Commands.Empty || unit.GetSaddledUnit()!=null)return false;
        w.Controller=controller;
        w.BeforeSelection=Game.Instance.SelectionCharacter.SingleSelectedUnit;
        var cd=unit.CombatState.Cooldown;
        w.BeforeActions=(cd.StandardAction,cd.MoveAction,cd.SwiftAction);
        var move=w.Selected.Source.Budget==ReactionActionBudget.Move;
        try {
            EventBus.Unsubscribe(w.Turn);
            w.OuterDetached=true;
            cd.StandardAction=move?6f:0f;
            cd.MoveAction=move?0f:3f;
            cd.SwiftAction=6f;
            var inner=new TurnController(unit);
            w.Inner=inner;
            w.Stage=Stage.Control;
            ControlTurnRef(controller)=inner; // the public setter disposes the interrupted controller
            if(move) RefreshControlNavigation(controller);
            inner.Start(false);
            Main.Log?.Log("[Reaction] control "+(move?"move ":"standard ")+unit.CharacterName);
            return true;
        } catch(Exception ex) {
            Main.Log?.Error("[Reaction] could not safely give direct control: "+ex);
            End(false,true);
            return false;
        }
    }
    private static void CloseControl(Window w) {
        if(w.Controller==null)return;
        bool stillCurrent=w.Inner!=null && ReferenceEquals(w.Controller.CurrentTurn,w.Inner);
        bool outerStillCurrent=ReferenceEquals(w.Controller.CurrentTurn,w.Turn);
        var u=w.Selected.Reactor;
        try {
            if(stillCurrent) {
                // Restore the exact controller and command, not a newly constructed turn.
                ControlTurnRef(w.Controller)=w.Turn;
            }
            if(w.OuterDetached) {
                if(stillCurrent || outerStillCurrent)EventBus.Subscribe(w.Turn);
                else w.Turn.Dispose();
            }
            var cd=u.CombatState.Cooldown;
            (cd.StandardAction,cd.MoveAction,cd.SwiftAction)=w.BeforeActions;
            if(stillCurrent && w.Selected.Source.Budget==ReactionActionBudget.Move && Combat)
                RefreshControlNavigation(w.Controller);
            if(stillCurrent && w.BeforeSelection?.IsInGame==true && w.BeforeSelection.IsDirectlyControllable)
                Game.Instance.SelectionCharacter.SetSelected(w.BeforeSelection);
        } finally {
            w.Inner?.Dispose();
        }
    }

    private static void RefreshControlNavigation(CombatController controller) {
        // Same local graph rebase as the native actor switch, without calling StartTurn.
        // Restore it for the original rider on exit so each actor gets its own collision tags.
        var astar=AstarPath.active;
        var current=controller.CurrentTurn;
        var rider=current?.Rider;
        if(astar==null || rider?.View?.AgentASP==null)return;
        foreach(var member in controller.SortedUnits.ToArray()) {
            if(member==null || member.View?.AgentASP==null)continue;
            var info=controller.FindUnitInfo(member);
            if(info==null)continue;
            ControlRevertNavmesh(controller,info);
            if(member==rider || member==current.Mount || rider.View.AgentASP.AvoidanceDisabled || member.State.IsDead)continue;
            ControlPrepareNavmesh(controller,info);
            astar.UpdateGraphs(info.LastNavmeshUpdateObject);
        }
        ControlUpdateNavTags(controller);
    }

    private static bool NativeControlAction(Window w,UnitCommand cmd,bool simulation) {
        if(w?.Selected==null || cmd==null || cmd.Cutscene || w.Stage!=Stage.Control)return false;
        var u=w.Selected.Reactor;
        var action=w.Selected.Source.Budget;
        if(action==ReactionActionBudget.Move) {
            if(cmd is not UnitMoveTo movement)return false;
            var p=movement.Target;
            float d=Vector3.Distance(u.Position,p);
            return d>=.05f && d<=u.CurrentSpeedMps*3f+.05f;
        }
        if(action!=ReactionActionBudget.Standard)return false;
        if(cmd is UnitAttack attack) {
            if(attack.IsCharge || !MayAttack(u) || (w.Selected.Choice!=null && !w.Selected.Attack) ||
                attack.TargetUnit==null || !u.IsEnemy(attack.TargetUnit))return false;
            attack.ForceFullAttack=false;
            attack.IsSingleAttack=true;
        } else if(cmd is UnitUseAbility cast) {
            if(CounterspellContent.IsDispelCounterVariant(cast.Ability.Blueprint) &&
                (!CanUseCounterVariant(cast.Ability) || !IsCounterTarget(u,cast.TargetUnit)))return false;
            if(w.Selected.Attack || !NativeStandard(cast.Ability) ||
                PsionicAbilityAdapter.Mark(cast.Ability)?.PowerId==PsionL6Temporal.Id ||
                (w.Selected.Choice!=null &&
                 w.Selected.Choice.Blueprint!=cast.Ability.Blueprint))return false;
        } else return false;
        if(simulation)return true; // let the native cursor's temporary queues calculate predictions without spending
        try {
            if(cmd.Executor==null)cmd.Init(u);
            return cmd.Executor==u && cmd.IsUnitCloseEnough();
        } catch(Exception e) {
            Main.Log?.Log("[Reaction] cannot start selection: "+e.Message);
            return false;
        }
    }

    private static bool HasJointSpellBudget(Window w,AbilityData follow) {
        var source=w.Selected.Source;
        var immediate=source.Armed?null:source.Ability;
        var book=immediate?.Spellbook;
        if(book==null || follow?.Spellbook!=book || follow.SaveSpellbookSlot || follow.CheckStatForSpellFool.HasValue)
            return true;
        // AbilityData.SpendFromSpellbook spends through the source of a converted
        // spell and can consume more than one slot. Match native spending's level.
        var payment=follow;
        while(payment.ConvertedFrom!=null)payment=payment.ConvertedFrom;
        if(payment.Spellbook!=book)return true;
        int level=book.GetSpellLevel(immediate);
        if(level<1 || level!=book.GetSpellLevel(payment))return true;
        int need=1+Math.Max(0,follow.SpellSlotCost);
        if(book.Blueprint.Spontaneous)return book.GetSpontaneousSlots(level)>=need;
        if(!immediate.Equals(payment))return true; // distinct prepared spells do not share a slot
        return book.GetMemorizedSpells(level).Count(slot=>slot.Available && immediate.Equals(slot.SpellShell))>=need;
    }

    private static bool CanCommitControl(Window window) {
        var selected=window.Selected;
        return selected.Source.Armed
            ? Readied.TryGetValue(selected.Reactor,out var entry) && entry.Source==selected.Source
            : CanActivate(selected.Source);
    }
    private static bool CommitControl(Window window) {
        var selected=window.Selected;
        var source=selected.Source;
        var unit=selected.Reactor;
        if(!CanCommitControl(window))return false;
        if(source.Armed)return Readied.Remove(unit);
        if(!SpendGrant(source))return false;
        if(source.Rules.UsesSwiftDebt && !ImmediateActionDebt.Commit(unit)) {
            // CanCommitControl just checked the identical original turn and debt.
            // No retry or generic refund: native resources were already spent.
            Main.Log?.Error("[Reaction] source cost committed but immediate debt rejected");
        }
        return true;
    }

    // Redirect input by changing only the controller used for UI and command processing.
    // Do not run stock Prepare: it fires round/turn-start subscribers and resets the whole budget.
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class PrepareControl {
        private static bool Prefix(TurnController __instance) {
            if(!IsControlTurn(__instance))return true;
            ControlSelectMovement(__instance);
            SetControllable(__instance,true);
            ControlStatus(__instance,TurnController.TurnStatus.Acting);
            ControlPredictions(__instance);
            __instance.GetActionsStates(__instance.Rider).UpdateMoveDistance(__instance.Rider);
            ControlCursor(__instance);
            return false;
        }
    }
    [HarmonyPatch(typeof(TurnController),"get_CameraScrollToCurrentUnit")]
    private static class ControlNoScroll {
        private static void Postfix(TurnController __instance,ref bool __result) {
            if(IsControlTurn(__instance))__result=false;
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.CanDelay))]
    private static class ControlNoDelay {
        private static void Postfix(TurnController __instance,ref bool __result) {
            if(IsControlTurn(__instance))__result=false;
        }
    }
    [HarmonyPatch(typeof(TurnController),"Tick")]
    private static class ControlTerminal {
        private static void Postfix(TurnController __instance) {
            if(IsControlTurn(__instance) && __instance.Status==TurnController.TurnStatus.Ended)
                End(Current?.Stage==Stage.Running,true);
        }
    }
    [HarmonyPatch(typeof(SaveManager),nameof(SaveManager.IsSaveAllowed))]
    private static class ControlSaving {
        private static void Postfix(ref bool __result) { if(Current!=null)__result=false; }
    }
    [HarmonyPatch(typeof(SaveManager),nameof(SaveManager.PrepareSave))]
    private static class ControlSerialization {
        private static void Prefix() {
            if(Current!=null)End(Current.Stage==Stage.Running,true);
        }
    }
    [HarmonyPatch(typeof(CombatController),"Disable")]
    private static class ControlModeChange {
        private static void Prefix(CombatController __instance) {
            if(Current!=null && Game.Instance?.TurnBasedCombatController==__instance)End(Current.Stage==Stage.Running,true);
        }
    }
    [HarmonyPatch(typeof(CombatController),"HandleCombatEnd")]
    private static class ControlCombatEnd {
        private static void Prefix(CombatController __instance) {
            if(Current!=null && Game.Instance?.TurnBasedCombatController==__instance)End(Current.Stage==Stage.Running,true);
        }
    }
    [HarmonyPatch(typeof(UnitCommands),"Run",typeof(UnitCommand),typeof(bool),typeof(bool))]
    private static class GateControlCommand {
        private static bool Prefix(UnitCommands __instance,UnitCommand cmd,out Window __state) {
            __state=null;
            var w=Current;
            if(w?.Inner==null || !ReferenceEquals(__instance,w.Selected.Reactor.Commands))return true;
            bool simulation=PointerController.SimulatingClick;
            if(!NativeControlAction(w,cmd,simulation)) {
                if(!simulation && w.Stage==Stage.Control)
                    w.Error=ReactionSpells.L("That action is outside the granted budget or its target is out of range.",
                        "该动作不在本次反应额度内，或目标超出范围。");
                return false;
            }
            if(cmd is UnitUseAbility follow && !HasJointSpellBudget(w,follow.Ability)) {
                if(!simulation)
                    w.Error=ReactionSpells.L("The reaction and this spell need another slot of the same level.",
                        "反应与所选法术共用同环法术位，剩余法术位不足。");
                return false;
            }
            if(simulation)return true;
            if(!CanCommitControl(w)) {
                w.Error=ReactionSpells.L("The reaction source is no longer available.","本次反应的能力或资源已不可用。");
                return false;
            }
            cmd.ReactionAction=true;
            __state=w;
            return true;
        }
        private static void Postfix(UnitCommands __instance,UnitCommand cmd,Window __state) {
            if(__state==null || Current!=__state || !__instance.Contains(cmd))return;
            var w=__state;
            if(!CommitControl(w)) {
                cmd.Interrupt(true);
                w.Error=ReactionSpells.L("The reaction source could not be committed.","本次反应未能提交。");
                return;
            }
            w.Inserted=cmd;
            w.Stage=Stage.Running;
            w.Deadline=Time.unscaledTime+25f;
            Main.Log?.Log("[Reaction] native command queued "+cmd.GetType().Name+" on "+w.Selected.Reactor.CharacterName);
        }
    }
}
#endif
