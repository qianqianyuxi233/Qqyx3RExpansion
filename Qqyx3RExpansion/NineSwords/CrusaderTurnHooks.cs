using System.Runtime.CompilerServices;
using HarmonyLib;
using TurnBased.Controllers;
using Kingmaker.UnitLogic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker;

namespace Qqyx3RExpansion.NineSwords;

internal static class CrusaderTurnHooks {
    private sealed class Ticket { public bool Ended, Delaying; }
    private static readonly ConditionalWeakTable<TurnController,Ticket> Tickets=new();
    private static bool IsCrusader(UnitEntityData unit) =>
        unit!=null && MartialSourceDispatch.ClassLevel(unit,MartialTrack.Crusader)>0;
    private static bool Native(TurnController turn) =>
        turn!=null && WhiteRaven.Available && WhiteRaven.IsTb &&
        Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(turn) &&
        ReferenceEquals(Game.Instance?.TurnBasedCombatController?.CurrentTurn,turn) &&
        (IsCrusader(turn.Rider) || IsCrusader(turn.Mount));

    private static void BeginFor(UnitEntityData unit) {
        if(IsCrusader(unit))unit.Ensure<WhiteRavenPart>().BeginCrusaderIfNeeded();
    }
    private static void EndFor(UnitEntityData unit,long round) {
        if(!IsCrusader(unit))return;
        CrusaderResolve.EndTurn(unit,round);
        try { DevotedSpiritRemaining.TyrannyTurnEnd(unit,round); }
        catch(Exception ex) { Main.Log?.Error("[NineSwords] Tyranny turn-end payment failed: "+ex); }
        var part=unit.Ensure<WhiteRavenPart>();
        part.BeginCrusaderIfNeeded();
        part.EndCrusaderTurn(round);
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class Start {
        static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal || !Native(__instance))return;
            Tickets.Remove(__instance);
            Tickets.Add(__instance,new Ticket());
            BeginFor(__instance.Rider);
            if(__instance.Mount!=__instance.Rider)BeginFor(__instance.Mount);
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.DelayInitiaive))]
    private static class Delay {
        static void Prefix(TurnController __instance) {
            if(Native(__instance))Tickets.GetOrCreateValue(__instance).Delaying=true;
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.End))]
    private static class End {
        static void Prefix(TurnController __instance,out long __state) => __state=Native(__instance)?Game.Instance.TurnBasedCombatController.RoundNumber:-1;
        static void Postfix(TurnController __instance,long __state,bool __runOriginal) {
            if(!__runOriginal || __state<0)return;
            var ticket=Tickets.GetOrCreateValue(__instance);
            if(ticket.Ended || ticket.Delaying)return;
            ticket.Ended=true;
            EndFor(__instance.Rider,__state);
            if(__instance.Mount!=__instance.Rider)EndFor(__instance.Mount,__state);
        }
    }
}
