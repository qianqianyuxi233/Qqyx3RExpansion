using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.NineSwords;

internal static partial class SwordsageClassFeatures {
    internal static bool IsNativeWisdomAC(BlueprintFeature f) =>
        f.AssetGuid.ToString()==FeatureRefs.MonkACBonus.ToString() ||
        f.AssetGuid.ToString()==FeatureRefs.ImitationMonkACBonus.ToString();
}

[TypeId("c7189aac90a54812beb831b1e0e6352c")]
public sealed class SwordsageDualBoostPart : UnitPart, IUnitRestHandler {
    [JsonProperty] private int spent;
    internal bool Available=>spent<3;
    internal void Spend()=>spent++;
    public void HandleUnitRest(UnitEntityData unit) { if(unit==Owner)spent=0; }
}

internal static class SwordsageDualBoost {
    private sealed record Window(string Key, int Round);
    private sealed class State {
        internal Window Open;
        internal int UsedInRound=int.MinValue;
        internal object Turn;
    }
    private static readonly ConditionalWeakTable<UnitEntityData,State> States=new();
    private static readonly Dictionary<BlueprintAbility,string> BoostKeys=new();
    private static int countAtIndex=-1;
    internal static void Reset(UnitEntityData u)=>States.Remove(u);

    [HarmonyPatch(typeof(WhiteRavenPart),nameof(WhiteRavenPart.HandleUnitRest))]
    private static class RestBoundary {
        private static void Postfix(WhiteRavenPart __instance, UnitEntityData unit) {
            if(unit==__instance.Owner)Reset(unit);
        }
    }

    private static bool CanConsider(UnitEntityData u) => SwordsageClassFeatures.Has(u,SwordsageClassFeatures.DualBoost) &&
        u.IsInCombat && u.State.CanAct && WhiteRaven.IsTb && WhiteRaven.OwnTurn(u) &&
        (u.Get<SwordsageDualBoostPart>()?.Available??true);
    private static bool IsBoost(string key) {
        var move=WhiteRaven.Find(key);
        return move?.For(MartialTrack.Swordsage)?.ActionType==UnitCommand.CommandType.Swift &&
            SwordsageClassFeatures.IsType(move,"强化");
    }
    private static int Round => Game.Instance.TurnBasedCombatController.RoundNumber;
    private static object Turn=>Game.Instance.TurnBasedCombatController.CurrentTurn;
    private static bool HasWindow(UnitEntityData u,string key) => CanConsider(u) && StateFor(u) is {} state &&
        state is { Open:{} w } && w.Round==Round && state.UsedInRound!=Round && w.Key!=key;
    private static State StateFor(UnitEntityData u) {
        var s=States.GetOrCreateValue(u);var turn=Turn;
        if(!ReferenceEquals(turn,s.Turn)){s.Open=null;s.UsedInRound=int.MinValue;s.Turn=turn;}
        return s;
    }
    private static bool TryBoostKey(BlueprintAbility b,out string k) {
        if(NineSwordsContent.Entries.Count!=countAtIndex) {
            BoostKeys.Clear();
            foreach(var move in WhiteRaven.Moves)
                if(move.For(MartialTrack.Swordsage) is {} a && a.ActionType==UnitCommand.CommandType.Swift && SwordsageClassFeatures.IsType(move,"强化"))
                    BoostKeys[a]=move.Key;
            countAtIndex=NineSwordsContent.Entries.Count;
        }
        return BoostKeys.TryGetValue(b,out k);
    }

    // No Swift cooldown is restored: only the actual second eligible Swordsage boost is read as free.
    [HarmonyPatch(typeof(AbilityData),"get_ActionType")]
    private static class FreeAction {
        private static void Postfix(AbilityData __instance,ref UnitCommand.CommandType __result) {
            if(__result!=UnitCommand.CommandType.Swift || __instance?.Blueprint==null ||
               !CanConsider(__instance.Caster?.Unit) || !TryBoostKey(__instance.Blueprint,out var key))return;
            if(HasWindow(__instance.Caster.Unit,key) && WhiteRaven.Legal(__instance.Caster.Unit,new MartialMoveSource(MartialTrack.Swordsage,key)))
                __result=UnitCommand.CommandType.Free;
        }
    }

    [HarmonyPatch(typeof(WhiteRavenRules),nameof(WhiteRavenRules.Use))]
    private static class CommitBoost {
        private static void Prefix(UnitEntityData unit,MartialMoveSource source,TargetWrapper wrapper,
            out bool? __state) {
            __state=null;
            if(source.Track!=MartialTrack.Swordsage || !CanConsider(unit) || !IsBoost(source.MoveId) ||
               !WhiteRaven.Legal(unit,source) || !WhiteRavenRules.CanResolveManeuver(unit,source.MoveId,wrapper))return;
            __state=HasWindow(unit,source.MoveId);
        }
        private static void Postfix(UnitEntityData unit,MartialMoveSource source,bool? __state) {
            if(__state==null || !CanConsider(unit) || unit.Get<WhiteRavenPart>()?.State(source.Track).Spent.Contains(source.MoveId)!=true)return;
            var s=StateFor(unit);
            if(__state.Value) {
                s.Open=null;s.UsedInRound=Round;unit.Ensure<SwordsageDualBoostPart>().Spend();
            } else if(s.UsedInRound!=Round)s.Open=new Window(source.MoveId,Round);
        }
    }
}
