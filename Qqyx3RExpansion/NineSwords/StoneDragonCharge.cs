using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Commands.Base;

namespace Qqyx3RExpansion.NineSwords;

internal static class StoneDragonCharge {
    internal const string Key="stoneMinotaurRush";
    internal static bool CanUse(UnitEntityData unit) =>
        StoneDragonContent.Grounded(unit) && unit.GetSaddledUnit()==null && unit.GetRider()==null;
    internal static void Configure() {
        NineSwordsContent.Add("stone",Key,"米尔陶诺斯式冲锋",1,0,false,
            "整轮动作。徒步进行一次冲锋；抵达后用一次冲撞检定取代武器攻击。成功时击退敌人并造成 2d6＋力量调整值的钝击伤害。此招式不会发动猛扑，移动仍按普通冲锋处理。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,canUse:CanUse,fullRound:true,nativeChargeOverride:true);
    }
    internal static void Resolve(UnitEntityData actor,UnitEntityData target) {
        if(!CanUse(actor) || target?.IsInGame!=true || target.State.IsDead || !actor.IsEnemy(target))return;
        if(!Rulebook.Trigger(new RuleCombatManeuver(actor,target,CombatManeuver.BullRush)).Success)return;
        Rulebook.Trigger(new RuleDealDamage(actor,target,new PhysicalDamage(
            new ModifiableDiceFormula(new DiceFormula(2,DiceType.D6)),actor.Stats.Strength.Bonus,PhysicalDamageForm.Bludgeoning)));
    }
}
