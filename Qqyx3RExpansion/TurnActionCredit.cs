#if QQYX_3R_112
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.Controllers.Units;
using Qqyx3RExpansion.Psionics;
using Kingmaker.View;
using Qqyx3RExpansion.Reactions;
using TurnBased.Controllers;

namespace Qqyx3RExpansion;

// An extra action bank for the existing native turn, never a new turn. It runs
// before the normal bank, so it can pay for a real full attack or full-round
// spell even when the wearer already moved in their normal bank.
internal static class TurnActionCredit {
    internal enum Kind { Standard, Move, FullRound }
    private sealed class Bank {
        internal UnitEntityData Unit;
        internal Kind Kind; internal bool MartialOnly;
        internal float Standard, Move;
    }
    private static readonly ConditionalWeakTable<TurnController,Bank> Banks=new();

    private static TurnController OwnTurn(UnitEntityData unit) {
        if(unit?.IsInCombat!=true || !unit.IsDirectlyControllable || !unit.State.CanAct ||
           unit.View==null || unit.IsSurprising() || !CombatController.IsInTurnBasedCombat())return null;
        var turn=Game.Instance?.TurnBasedCombatController?.CurrentTurn;
        return turn?.Rider==unit && turn.Mount==null && turn.Status==TurnController.TurnStatus.Acting &&
            !ReactionRuntime.IsControlTurn(turn) ? turn : null;
    }

    internal static bool CanGrant(UnitEntityData unit) => CanGrant(unit,Kind.FullRound);

    internal static bool CanGrant(UnitEntityData unit,Kind kind) {
        var turn=OwnTurn(unit);
        return turn!=null && !Banks.TryGetValue(turn,out _) && !unit.View.IsMoving() &&
            (kind==Kind.Move || !unit.IsStandardActionRestricted()) &&
            (kind==Kind.Standard || !unit.IsMoveActionRestricted());
    }

    internal static bool Grant(UnitEntityData unit,Kind kind,bool martialOnly=false) {
        if(!CanGrant(unit,kind))return false;
        var turn=OwnTurn(unit);
        var cd=unit.CombatState.Cooldown;
        Banks.Add(turn,new Bank { Unit=unit,Kind=kind,MartialOnly=martialOnly,Standard=cd.StandardAction,Move=cd.MoveAction });
        cd.StandardAction=kind==Kind.Move ? 6f : 0f;
        cd.MoveAction=kind==Kind.Standard ? 3f : 0f;
        Refresh(turn,unit);
        return true;
    }

    // Native TB action debits: 6 standard, 3 per move. A standard paired
    // with a completed move or two moves pay the entire full-round bank.
    internal static bool Spent(Kind kind,float standard,float move) => kind switch {
        Kind.Standard => standard>0f || move>=6f,
        Kind.Move => move>=3f,
        _ => standard>0f ? move>=3f : move>=6f,
    };

    private static void Restore(TurnController turn,Bank bank,bool refresh) {
        Banks.Remove(turn);
        var cd=bank.Unit.CombatState.Cooldown;
        cd.StandardAction=bank.Standard;
        cd.MoveAction=bank.Move;
        if(refresh)Refresh(turn,bank.Unit);
    }

    private static void Refresh(TurnController turn,UnitEntityData unit) {
        turn.m_NeedNewPredictions=true;
        turn.GetActionsStates(unit).UpdateMoveDistance(unit);
    }

    private static bool Forbids(AbilityData ability) {
        if (ability?.Caster?.Unit is not {} unit || Game.Instance?.TurnBasedCombatController?.CurrentTurn is not {} turn ||
            !Banks.TryGetValue(turn,out var bank) || bank.Unit!=unit || !bank.MartialOnly)
            return false;
        return ability.Blueprint.Type is AbilityType.Spell or AbilityType.SpellLike ||
            PsionicAbilityAdapter.Mark(ability)!=null;
    }

    [HarmonyPatch(typeof(AbilityData),"get_IsAvailableForCast")]
    private static class MartialAvailability {
        private static void Postfix(AbilityData __instance,ref bool __result) {
            if(__result && Forbids(__instance))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommandController),"ShouldStartCommand")]
    private static class MartialCommand {
        private static void Postfix(Kingmaker.UnitLogic.Commands.Base.UnitCommand command,ref bool __result) {
            if(__result && command is UnitUseAbility use && !command.IsStarted && Forbids(use.Ability)) {
                __result=false;
                command.Interrupt(true);
            }
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Tick))]
    private static class ContinueNativeTurn {
        private static void Prefix(TurnController __instance) {
            if(!Banks.TryGetValue(__instance,out var bank) || bank.Unit.View==null ||
                Game.Instance?.TurnBasedCombatController?.CurrentTurn!=__instance || bank.Unit.View.IsMoving())return;
            var cd=bank.Unit.CombatState.Cooldown;
            if(Spent(bank.Kind,cd.StandardAction,cd.MoveAction))Restore(__instance,bank,true);
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.HasExtraAction))]
    private static class PreventPrematureAutoEnd {
        private static void Postfix(TurnController __instance,UnitEntityData unit,ref bool __result) {
            if(!__result && Banks.TryGetValue(__instance,out var bank) && bank.Unit==unit &&
               (bank.Standard<=0f && bank.Move<=3f || bank.Move<(bank.Standard>0f ? 3f : 6f)))
                __result=true;
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Dispose))]
    private static class CloseNativeTurn {
        private static void Prefix(TurnController __instance) {
            // Dispose may follow a normal turn reset. Restore only when this
            // exact turn is still current and has not ended.
            if(!Banks.TryGetValue(__instance,out var bank))return;
            if(Game.Instance?.TurnBasedCombatController?.CurrentTurn==__instance &&
               __instance.Status!=TurnController.TurnStatus.Ended)Restore(__instance,bank,false);
            else Banks.Remove(__instance);
        }
    }
}
#endif
