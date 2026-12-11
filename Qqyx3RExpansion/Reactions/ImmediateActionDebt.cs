#if QQYX_3R_112
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Combat;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Commands.Base;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Reactions;

/// <summary>
/// An off-turn immediate action borrows the next normal turn's swift action.
/// Does not affect synchronized/readied actions paid for on an earlier turn.
/// </summary>
internal static class ImmediateActionDebt {
    private static readonly Func<TurnController,bool> IsPrivateTurn =
        AccessTools.MethodDelegate<Func<TurnController,bool>>(
            AccessTools.Method(typeof(PsionL6Temporal),"IsPrivate"));

    internal static bool CanUse(UnitEntityData unit) {
        if(unit?.IsInCombat!=true || !CombatController.IsInTurnBasedCombat())return false;
        var turn=ReactionRuntime.ImmediateContext(unit);
        return turn?.IsActing==true && turn.Rider!=unit && turn.Mount!=unit &&
               !IsPrivateTurn(turn) && unit.Get<QqyxImmediateDebtPart>()?.Reserved!=true;
    }

    // Only call after revalidating the source/target and committing the immediate ability's native resource.
    internal static bool Commit(UnitEntityData unit) {
        if(!CanUse(unit))return false;
        unit.Ensure<QqyxImmediateDebtPart>().Reserve();
        Main.Log?.Log("[Reaction] Reserved next swift action for "+unit.CharacterName);
        return true;
    }

    private static QqyxImmediateDebtPart OwnTurnDebt(UnitEntityData unit) {
        if(unit?.IsInCombat!=true || !CombatController.IsInTurnBasedCombat())return null;
        var turn=Game.Instance?.TurnBasedCombatController?.CurrentTurn;
        if(turn==null || (turn.Rider!=unit && turn.Mount!=unit) || IsPrivateTurn(turn) || ReactionRuntime.IsControlTurn(turn))return null;
        var debt=unit.Get<QqyxImmediateDebtPart>();
        return debt?.IsSpendingTurn(turn)==true?debt:null;
    }

    // Prepare is where vanilla clears the normal cooldown budget. After that reset,
    // debit its actual SwiftAction value just as a native Swift spend does.
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class DebitAfterNativeReset {
        private static void Prefix(TurnController __instance) {
            if(!CombatController.IsInTurnBasedCombat() || IsPrivateTurn(__instance) || ReactionRuntime.IsControlTurn(__instance))return;
            // Prepare itself computes cached action-bar predictions after the reset.
            // Mark the debt before that computation; then write the cooldown afterward.
            __instance.Rider?.Get<QqyxImmediateDebtPart>()?.StartSpendingTurn(__instance);
            __instance.Mount?.Get<QqyxImmediateDebtPart>()?.StartSpendingTurn(__instance);
        }
        private static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal || !CombatController.IsInTurnBasedCombat() || IsPrivateTurn(__instance) || ReactionRuntime.IsControlTurn(__instance))return;
            __instance.Rider?.Get<QqyxImmediateDebtPart>()?.DebitSwift(__instance);
            __instance.Mount?.Get<QqyxImmediateDebtPart>()?.DebitSwift(__instance);
        }
    }
    // Dispose also happens when delaying a turn or switching controller, so it isn't enough.
    // This is the normal engine end path, including a turn spent dazed.
    [HarmonyPatch(typeof(TurnController),"End")]
    private static class ClearAfterOwnTurn {
        private static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal || IsPrivateTurn(__instance) || ReactionRuntime.IsControlTurn(__instance))return;
            __instance.Rider?.Get<QqyxImmediateDebtPart>()?.FinishSpendingTurn(__instance);
            __instance.Mount?.Get<QqyxImmediateDebtPart>()?.FinishSpendingTurn(__instance);
        }
    }

    // UI and command budget use these native queries. Reassert the debt even if the
    // game recalculated its cooldown on reload or another normal action grants time.
    [HarmonyPatch(typeof(UnitEntityData),nameof(UnitEntityData.HasSwiftAction))]
    private static class SwiftUi {
        private static void Postfix(UnitEntityData __instance,ref bool __result) {
            if(__result && OwnTurnDebt(__instance)!=null)__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCombatState),nameof(UnitCombatState.HasCooldownForCommand),typeof(UnitCommand.CommandType))]
    private static class SwiftCooldown {
        private static void Postfix(UnitCombatState __instance,UnitCommand.CommandType commandType,ref bool __result) {
            if(!__result && commandType==UnitCommand.CommandType.Swift && OwnTurnDebt(__instance.Unit)!=null)
                __result=true;
        }
    }
}

public sealed class QqyxImmediateDebtPart : UnitPart,IUnitCombatHandler {
    [JsonProperty] internal bool Reserved { get;private set; }
    [JsonProperty] private bool spending;
    [JsonIgnore] private TurnController spendingTurn;

    internal void Reserve() {
        Reserved=true;
        spending=false;
        spendingTurn=null;
    }
    internal void StartSpendingTurn(TurnController turn) {
        if(!Reserved)return;
        spending=true;
        spendingTurn=turn;
    }
    internal void DebitSwift(TurnController turn) {
        if(!IsSpendingTurn(turn))return;
        var cooldown=Owner.CombatState.Cooldown;
        cooldown.SwiftAction=Math.Max(cooldown.SwiftAction,6f);
    }
    internal bool IsSpendingTurn(TurnController turn) {
        if(!Reserved || !spending)return false;
        // The native controller object is recreated by the save system. Only the
        // persisted "already started" flag may bind to the loaded current owner turn.
        return spendingTurn==null ? ReferenceEquals(Game.Instance?.TurnBasedCombatController?.CurrentTurn,turn)
                                  : ReferenceEquals(spendingTurn,turn);
    }
    internal void FinishSpendingTurn(TurnController turn) {
        if(!IsSpendingTurn(turn))return;
        Clear();
        Owner.Get<QqyxCelerityAftermath>()?.Release();
    }
    private void Clear() {
        Reserved=false;
        spending=false;
        spendingTurn=null;
    }
    public void HandleUnitJoinCombat(UnitEntityData unit) { }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {
        if(unit==Owner)Clear();
    }
}
#endif
