#if QQYX_3R_112
using HarmonyLib;
using System.Runtime.CompilerServices;
using Kingmaker.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using CoreReactionApi = QqyxCore.Reactions.ReactionApi;
using Kingmaker;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Combat;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.TurnBasedMode;
using Kingmaker.TurnBasedMode.Controllers;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Reactions;

// A distinct, serialized action allowance; never clears native cooldowns or the
// existing immediate debt. Only the exact paid reaction burns this allowance.
internal static class LegendaryCounterCredit {
    // Old RC2 Core optionally discovers these exact methods by reflection. Its combined
    // Swift/free conversion must stay OFF: both Core 1.1.0 packages now use the explicit
    // free blueprint. Keeping the names allows RC2's existing bridge to connect safely.
    internal static bool CanUse(AbilityData ability) => false;
    internal static bool RegisterCoreCommand(UnitUseAbility command) => false;
    internal static void UnregisterCoreCommand(UnitUseAbility command) => Unregister(command);

    internal static bool Eligible(UnitEntityData unit) {
        if(!Main.ExpandedPsionicsEnabled || unit is not { IsInCombat:true } || !CombatController.IsInTurnBasedCombat())return false;
        var turn=ReactionRuntime.ImmediateContext(unit);
        if(!PsionAzataTimeActions.IsNormalTurn(turn) || !turn.IsActing || turn.Rider==unit || turn.Mount==unit)return false;
        return unit.Ensure<QqyxLegendaryCounterCredit>().Available();
    }
    internal static bool FreeEligible(AbilityData ability) => PsionL10LegendaryDispel.IsFreeCounter(ability) && Eligible(ability.Caster?.Unit);
    private sealed class Authorization { }
    private static readonly ConditionalWeakTable<UnitUseAbility,Authorization> Authorized=new();
    private static readonly ConditionalWeakTable<PsionicResourceTransaction,UnitUseAbility> Transactions=new();
    private static bool ChosenByReaction(UnitUseAbility command) {
        if(command?.Ability==null||command.Executor==null||command.TargetUnit==null)return false;
        // Public Core 1.1.0 proves exact AbilityData identity of its inserted native
        // command; the pending target and selected reactor additionally bind it to
        // that specific original enemy cast. No Core-private field or method.
        if(CoreReactionApi.IsExecuting(command.Ability) && CoreReactionApi.Reactor==command.Executor &&
            CoreReactionApi.PendingCommand is UnitUseAbility pending && !pending.IsFinished &&
            pending.Executor==command.TargetUnit)return true;
        // Maintain 3R's own older standalone UI path if Core does not own the window.
        return ReactionRuntime.Current is { Stage:ReactionRuntime.Stage.Running, Selected:{ LegendaryFree:true } selected }
            window && ReferenceEquals(window.Inserted,command) && selected.Reactor==command.Executor &&
            window.Original is UnitUseAbility original && !original.IsFinished && original.Executor==command.TargetUnit;
    }
    internal static bool ValidateNativeCounter(UnitUseAbility command) {
        if(!PsionL10LegendaryDispel.IsCounter(command?.Ability))return true;
        // A stale ordinary offer crossing into a fresh round must not consume a Swift
        // instead of the available free attempt; the same rule is checked by the filter.
        if(!PsionL10LegendaryDispel.IsFreeCounter(command.Ability))return !Eligible(command.Executor);
        if(!command.ReactionAction||command.Cutscene||command.Type!=UnitCommand.CommandType.Free||
            !FreeEligible(command.Ability)||!ChosenByReaction(command))return false;
        Authorized.GetValue(command,_=>new Authorization());return true;
    }
    internal static bool BindTransaction(UnitUseAbility command,PsionicResourceTransaction transaction) {
        if(!PsionL10LegendaryDispel.IsFreeCounter(command?.Ability))return true;
        if(transaction==null||!IsFreeCommand(command))return false;
        Transactions.Add(transaction,command);return true;
    }
    internal static void Unregister(UnitUseAbility command) { if(command!=null)Authorized.Remove(command); }
    internal static bool IsFreeCommand(UnitUseAbility command) => Main.ExpandedPsionicsEnabled && command!=null &&
        command.ReactionAction && command.Type==UnitCommand.CommandType.Free && PsionL10LegendaryDispel.IsFreeCounter(command.Ability) &&
        Authorized.TryGetValue(command,out _) && ChosenByReaction(command);

    // Bind by the native command's exact PP reservation. A second attempted payment
    // or a stale/invalid/abandoned free command cannot use this allowance, and no
    // normal manifestation can accidentally qualify on the same Power.Id.
    [HarmonyPatch(typeof(PsionicResourceTransaction),nameof(PsionicResourceTransaction.Commit))]
    private static class PaidCounter {
        private static bool Prefix(PsionicResourceTransaction __instance,UnitPartPsionicPool ___pool,
            ref bool __result,out UnitEntityData __state) {
            __state=null;
            if(!Transactions.TryGetValue(__instance,out var command))return true;
            if(__instance.State!=PsionicSettlement.Pending || __instance.Plan.Power.Id!=PsionL10LegendaryDispel.Id ||
                !IsFreeCommand(command)||command.Executor.Get<UnitPartPsionicPool>()!=___pool ||
                !PsionicHarmonyPatches.IsTransactionForCommand(command,__instance)||!FreeEligible(command.Ability)) {
                __result=false;return false;
            }
            __state=command.Executor;return true;
        }
        private static void Postfix(bool __result,UnitEntityData __state) {
            if(__result&&__state!=null)__state.Ensure<QqyxLegendaryCounterCredit>().Consume();
        }
    }
}

// Core evaluates IReactionTriggerFilter both at offer creation and acceptance.
// A free option does not consult or clear the old Swift debt; the normal variant
// returns only once this natural round's paid free counter is unavailable.
[TypeId("adf19bc239df46639638fbeae76064c8")]
public sealed class LegendaryCounterVariantGate : BlueprintComponent,IReactionTriggerFilter,IAbilityRestriction {
    public bool Free;
    public bool MatchesReactionTrigger(UnitCommand command,UnitEntityData reactor,ReactionTrigger observed)=>
        observed==ReactionTrigger.EnemySpell && (Free?LegendaryCounterCredit.Eligible(reactor):!LegendaryCounterCredit.Eligible(reactor));
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        // Outside combat Core's checking path can show the profile for configuration,
        // while QqyxCounterspellOnly still forbids ordinary casting. During actual
        // combat all free attempts must pass natural-round eligibility again.
        if(!Free)return true;
        var unit=ability?.Caster?.Unit;
        return Main.ExpandedPsionicsEnabled && unit!=null && (!unit.IsInCombat||LegendaryCounterCredit.Eligible(unit));
    }
    public string GetAbilityRestrictionUIText()=>ReactionSpells.L("Your once-per-natural-round free counter is not available.","本自然轮的免费反制不可用。");
}
[TypeId("9c5bbfe8edb642ab829ce688cf45a9d2")]
public sealed class QqyxLegendaryCounterCredit : UnitPart, IUnitCombatHandler, ITurnBasedModeEnabledHandler {
    [JsonProperty] private bool spent;
    [JsonProperty] private int spentRound;
    [JsonProperty] private long spentRoundStart;
    [JsonProperty] private long lastSpendAt;
    [JsonProperty] private long lockedUntil;
    [JsonProperty] private bool leftCombat;
    [JsonProperty] private bool changedMode;
    private static long Now=>Game.Instance.TimeController.GameTime.Ticks;
    private static long Six=>TimeSpan.FromSeconds(6).Ticks;
    internal bool Available() {
        if(!spent)return true;
        var now=Now;
        if(now<lockedUntil || now<lastSpendAt)return false;
        var controller=Game.Instance.TurnBasedCombatController;
        // A mode transition, reload/reset, or combat re-entry is not a fresh
        // round by itself; retain a real six-game-second barrier in those cases.
        if(changedMode || leftCombat || controller.RoundNumber<spentRound)
            return now>=lastSpendAt+Six && controller.RoundStartTime.Ticks!=spentRoundStart;
        return controller.RoundNumber!=spentRound && controller.RoundStartTime.Ticks!=spentRoundStart;
    }
    internal void Consume() {
        var controller=Game.Instance.TurnBasedCombatController;
        spent=true;spentRound=controller.RoundNumber;spentRoundStart=controller.RoundStartTime.Ticks;
        lastSpendAt=Now;leftCombat=changedMode=false;lockedUntil=0;
    }
    public void HandleUnitJoinCombat(UnitEntityData unit) {
        if(unit==Owner && spent && leftCombat)lockedUntil=Math.Max(lockedUntil,lastSpendAt+Six);
    }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {
        if(unit==Owner && spent)leftCombat=true;
    }
    public void HandleTurnBasedModeStateChanged(bool enabled) {
        if(spent) {changedMode=true;lockedUntil=Math.Max(lockedUntil,Now+Six);}
    }
    public void UpdateMandatoryTurnBasedModeState(){}
}
#endif

