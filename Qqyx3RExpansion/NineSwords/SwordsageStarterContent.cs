using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal static class SwordsageStarterContent {
    private static BlueprintBuff burning,wind,shadow;
    private static readonly ConditionalWeakTable<RuleAttackRoll,object> FireHits=new();

    internal static void Configure() {
        burning=WhiteRaven.NamedStatus(NineSwordsContent.Id("ss.burning"),"QqyxSsBurning","燃烧之刃","本回合的近战命中附带火焰伤害。");
        wind=WhiteRaven.NamedStatus(NineSwordsContent.Id("ss.wind"),"QqyxSsWind","踏风","移动速度获得 +10 尺增强加值。");
        BuffConfigurator.For(wind).AddComponent(new AddStatBonus {Stat=StatType.Speed,Descriptor=ModifierDescriptor.Enhancement,Value=10}).Configure();
        shadow=WhiteRaven.NamedStatus(NineSwordsContent.Id("ss.shadow"),"QqyxSsClinging","缠影","你的攻击承受 20% 失手率，持续 1 轮。");
        NineSwordsContent.Add("desert","ss-burning","燃烧之刃",1,0,false,
            "迅捷动作。本回合每次近战武器命中附加 1d6＋贤者之剑武道家等级点火焰伤害。即时制持续 1 轮。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,(u,_,c)=>Apply(u,u,burning,c));
        NineSwordsContent.Add("desert","ss-wind","踏风",1,0,false,
            "迅捷动作。陆地移动速度获得 +10 尺增强加值，直到本回合结束。即时制持续 1 轮。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,(u,_,c)=>Apply(u,u,wind,c));
        NineSwordsContent.Add("shadow","ss-clinging","缠影击",1,0,false,
            "标准动作。近战攻击命中附加 1d6 武器伤害。目标强韧豁免失败时，其近战和远程攻击有 20% 失手率，持续 1 轮。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,1,attack=>{
                if(attack.Target.State.IsDead)return;
                var save=new RuleSavingThrow(attack.Target,SavingThrowType.Fortitude,11+u.Stats.Wisdom.Bonus + MartialStyleFeats.ManeuverSaveBonus(u));
                if(c!=null)c.TriggerRule(save);else Rulebook.Trigger(save);
                if(!save.IsPassed)Apply(u,attack.Target,shadow,c);
            }));
    }

    private static void Apply(UnitEntityData source,UnitEntityData unit,BlueprintBuff buff,MechanicsContext context) {
        if(context==null) {WhiteRavenRules.Buff(unit,buff,source,1);return;}
        WhiteRavenRules.Remove(unit,buff);
        unit.Descriptor.AddBuff(buff,context,TimeSpan.FromSeconds(6));
    }

    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class BurningDamage {
        static void Postfix(RulePrepareDamage __instance) {
            var roll=__instance.ParentRule?.AttackRoll;
            var u=__instance.Initiator;
            if(burning==null || roll is not {IsHit:true,IsFake:false,RuleAttackWithWeapon:not null} ||
                roll.Weapon?.Blueprint.IsMelee!=true || __instance.DamageBundle.Weapon!=roll.Weapon ||
                !ReferenceEquals(roll.Target,__instance.Target) ||
                u?.Buffs.GetBuff(burning) is not {} buff || FireHits.TryGetValue(roll,out _))return;
            FireHits.Add(roll,new object());
            __instance.Add(new EnergyDamage(new DiceFormula(1,DiceType.D6),MartialSourceDispatch.Initiator(u,MartialTrack.Swordsage),DamageEnergyType.Fire) {
                SourceFact=buff,CriticalApplied=DamageCritApplyType.None
            });
        }
    }

    [HarmonyPatch(typeof(UnitPartConcealment),nameof(UnitPartConcealment.Calculate),typeof(UnitEntityData),typeof(UnitEntityData),typeof(bool))]
    private static class ShadowMiss {
        static void Postfix(UnitEntityData initiator,UnitEntityData target,ref Concealment __result) {
            if(initiator!=null && target!=null && initiator.IsEnemy(target) &&
                WhiteRavenRules.Has(initiator,shadow) && __result<Concealment.Partial)__result=Concealment.Partial;
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.End))]
    private static class EndBoost {
        static void Prefix(TurnController __instance,out UnitEntityData __state) =>
            __state=WhiteRaven.IsTb && Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance)?__instance.Rider:null;
        static void Postfix(UnitEntityData __state,bool __runOriginal) {
            if(!__runOriginal)return;
            WhiteRavenRules.Remove(__state,burning);
            WhiteRavenRules.Remove(__state,wind);
        }
    }
}
