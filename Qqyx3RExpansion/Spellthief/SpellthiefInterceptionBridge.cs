using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using QqyxCore.Reactions;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Spellthief;

/// <summary>
/// Compatibility for the public QqyxCore 1.1.0 reaction API. The ordinary Core
/// owns its native Invoke window, target selection and payment. This content
/// module owns only the exact native one-shot spell interception, not the UI.
/// No reflection into Core internals and no global ability/blueprint replacement.
/// </summary>
internal static class SpellthiefInterceptionBridge {
    private sealed record Staged(UnitEntityData Reactor, UnitUseAbility Original,
        Func<AbilityData,AbilityParams,bool> Resolve);
    private sealed class Scope {
        internal readonly UnitUseAbility Command;
        internal readonly Scope Parent;
        internal Staged Pending;
        internal Scope(UnitUseAbility command, Scope parent) {Command=command;Parent=parent;}
    }
    [ThreadStatic] private static Scope current;
    // Exact native command identity. Abandoned/collected enemy commands cannot
    // transfer their interception to a later spell of the same caster/blueprint.
    private static readonly ConditionalWeakTable<UnitUseAbility,Staged> committed=new();
    internal static bool IsCommitted(UnitCommand command)=>command is UnitUseAbility ability&&committed.TryGetValue(ability,out _);

    private static bool SameInvoke(Scope scope, UnitEntityData actor, UnitUseAbility pending) =>
        scope?.Command is {} invoking && pending!=null && invoking!=pending && actor!=null &&
        invoking.Executor==actor && invoking.Ability?.Caster?.Unit==actor && invoking.ReactionAction &&
        invoking.Ability.Blueprint==SpellthiefClass.CounterTheftAbility &&
        ReactionApi.Reactor==actor && ReferenceEquals(ReactionApi.PendingCommand,pending) &&
        ReactionApi.IsExecuting(invoking.Ability) && pending.Executor!=null && pending.Executor.IsEnemy(actor) &&
        !pending.Cutscene && !pending.IsStarted && !pending.IsFinished &&
        pending.Ability?.Blueprint?.Type==AbilityType.Spell && pending.Ability.SourceItem==null &&
        pending.Ability.SourceItemForTouch==null;

    /// <summary>Called only inside the successful reacting native RuleCastSpell postfix.
    /// Staging is not payment or a successful counter.</summary>
    internal static bool TryStage(UnitEntityData actor,UnitUseAbility pending,Func<AbilityData,AbilityParams,bool> resolve) {
        var scope=current;
        if(resolve==null||scope?.Pending!=null||!SameInvoke(scope,actor,pending)||committed.TryGetValue(pending,out _))return false;
        scope.Pending=new Staged(actor,pending,resolve);
        return true;
    }

    [HarmonyPatch(typeof(UnitUseAbility),"OnAction")]
    private static class TrackNativeInvocation {
        private static void Prefix(UnitUseAbility __instance,out Scope __state) {
            __state=null;
            if(!SpellthiefRuntime.Ready || (current==null&&!ReactionApi.InProgress&&!committed.TryGetValue(__instance,out _)))return;
            __state=new Scope(__instance,current);
            current=__state;
        }
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(UnitCommand.ResultType __result, Scope __state) {
            var pending=__state?.Pending;
            if(__result!=UnitCommand.ResultType.Success||pending==null||
               !SameInvoke(__state,pending.Reactor,pending.Original)||
               !ReactionApi.HasSwiftDebt(pending.Reactor)||committed.TryGetValue(pending.Original,out _))return;
            committed.Add(pending.Original,pending);
            Main.Log?.Log("[Spellthief] local interception committed after native reaction success and Swift debt");
        }
        private static Exception Finalizer(Exception __exception,Scope __state) {
            if(__state!=null)current=__state.Parent;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class ResolveOriginalSpell {
        private static void Prefix(RuleCastSpell __instance) {
            var command=current?.Command;
            if(command==null||!ReferenceEquals(command.Ability,__instance.Spell)||
               !ReferenceEquals(command.Target,__instance.SpellTarget)||!committed.TryGetValue(command,out var saved))return;
            // Take before content code. Exactly once, even if a later hook fails.
            committed.Remove(command);
            if(__instance.ForceFail||__instance.IsCutscene||__instance.Context?.Params==null)return;
            bool countered=false;
            try { countered=saved.Resolve(__instance.Spell,__instance.Context.Params); }
            catch(Exception e){Main.Log?.Error("[Spellthief] local interception rejected: "+e);}
            if(!countered)return;
            // Native spell-failure path spends the enemy's original spell slot
            // and action. ForceFail would incorrectly skip that normal payment.
            __instance.SpellFailureChance=101;
            try{PsionicHarmonyPatches.SettleCountered(command,__instance.Context);}
            catch(Exception e){Main.Log?.Error("[Spellthief] native counter settlement: "+e);}
        }
    }
}