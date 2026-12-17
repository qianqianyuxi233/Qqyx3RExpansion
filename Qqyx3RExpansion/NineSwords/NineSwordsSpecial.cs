using System.Runtime.CompilerServices;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Qqyx3RExpansion.Reactions;
using TurnBased.Controllers;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Commands.Base;

namespace Qqyx3RExpansion.NineSwords;

internal static class NineSwordsImmediate {
    private sealed class Allowance { internal int Round = -1; }
    private static readonly ConditionalWeakTable<UnitEntityData,Allowance> Credits = new();
    internal static void Clear(UnitEntityData u) => Credits.Remove(u);

    private static bool Free(UnitEntityData u) {
        if(u==null || !WhiteRaven.IsTb || !WhiteRavenRules.Has(u,WhiteRaven.Find("dmStanceAlacrity")?.Buff))return false;
        int round=Game.Instance.TurnBasedCombatController.RoundNumber;
        return !Credits.TryGetValue(u,out var c) || c.Round!=round;
    }
    internal static bool CanUse(UnitEntityData u) =>
        u?.IsInCombat==true && u.State.CanAct && WhiteRaven.IsTb &&
        (Free(u) || (WhiteRaven.OwnTurn(u)?u.HasSwiftAction():ImmediateActionDebt.CanUse(u)));
    internal static bool Commit(UnitEntityData u) {
        if(!CanUse(u))return false;
        if(Free(u)) {
            Credits.GetOrCreateValue(u).Round=Game.Instance.TurnBasedCombatController.RoundNumber;
            return true;
        }
        if(!WhiteRaven.OwnTurn(u))return ImmediateActionDebt.Commit(u);
        u.CombatState.Cooldown.SwiftAction=Math.Max(6f,u.CombatState.Cooldown.SwiftAction);
        return true;
    }
}

internal static class NineSwordsSpecial {
    internal static void Configure() {
        NineSwordsContent.Add("diamond","dmStanceAlacrity","神速体",8,3,true,
            "步法。每轮第一次实际发动的直觉武技不花迅捷动作，也不占下轮的迅捷动作。招式仍会消耗。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
        NineSwordsContent.Add("diamond","dmTimeStandsStill","时间静止",9,3,false,
            "自由动作。获得一个额外整轮动作。用这份动作时可正常移动和攻击，但不能施展法术、类法术或灵能。仅限回合制。",
            UnitCommand.CommandType.Free,NineSwordsTarget.Self,
            (u,_,__)=>TurnActionCredit.Grant(u,TurnActionCredit.Kind.FullRound,martialOnly:true),
            u=>TurnActionCredit.CanGrant(u,TurnActionCredit.Kind.FullRound));
    }
}
