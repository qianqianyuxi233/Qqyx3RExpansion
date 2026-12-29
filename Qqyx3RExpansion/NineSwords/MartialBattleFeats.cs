using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Alignments;
using BlueprintCore.Blueprints.Configurators.Classes;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.ElementsSystem;
using TurnBased.Controllers;
namespace Qqyx3RExpansion.NineSwords;
internal static class MartialBattleFeats {
    private static BlueprintFeature defense,aura,bulwark,rapid,avenging;
    private static BlueprintBuff bulwarkBuff,avengingBuff;
    internal static bool Good(UnitEntityData u)=>u?.Descriptor.Alignment.ValueRaw.HasComponent(AlignmentComponent.Good)==true;
    internal static bool Known(UnitEntityData u,string school,bool stance) =>
        MartialCatalogPrerequisite.Has(u,school,stance);
    private static BlueprintFeature Make(string n,string title,string desc,string school=null,bool stance=false,bool combat=false,Action<FeatureConfigurator> edit=null) {
        var f=FeatureConfigurator.New("QqyxMartialFeat"+n,NineSwordsContent.Id("feat."+n))
            .SetIcon(NineSwordsArt.Badge(n)).SetDisplayName(WhiteRaven.L("feat."+n,title)).SetDescription(WhiteRaven.L("feat."+n+".desc",desc))
            .SetGroups(combat?new[]{FeatureGroup.Feat,FeatureGroup.CombatFeat}:new[]{FeatureGroup.Feat});
        if(school!=null) f.AddComponent(new MartialBattleFeatRequirement{School=school,Stance=stance});
        edit?.Invoke(f); return f.Configure();
    }
    internal static void Configure() {
        defense=Make("RavenDefense","白鸦防御","维持白鸦步法且有相邻队友时，AC +1。你手持白鸦偏好武器时，相邻队友也获得 AC +1。措手不及时不享受。", "white",true,true);
        aura=Make("IronheartAura","铁心灵气","维持铁心步法时，相邻队友的豁免获得 +2 士气加值。","iron",true);
        bulwark=Make("DevotedBulwark","虔诚壁垒","受到敌人造成的实际伤害后，AC 获得 +1 士气加值，持续至你的下回合开始。","devoted");
        rapid=Make("RapidAssault","快速突击","战斗首轮，近战武器命中额外造成 1d6 伤害。仅在回合制生效。",combat:true,edit:f=>f.AddPrerequisiteStatValue(StatType.BaseAttackBonus,1));
        bulwarkBuff=WhiteRaven.NamedStatus(NineSwordsContent.Id("feat.bulwark.buff"),"QqyxMartialBulwark","虔诚壁垒","防御等级 +1。",icon:NineSwordsArt.Badge("DevotedBulwark"));
        avengingBuff=WhiteRaven.NamedStatus(NineSwordsContent.Id("feat.avenging.buff"),"QqyxMartialAvengingBuff","复仇","本轮对邪恶异界生物的下一次近战攻击获得魅力加值。",icon:NineSwordsArt.Badge("AvengingStrike"));
        var rid=NineSwordsContent.Id("feat.avenging.resource");
        AbilityResourceConfigurator.New("QqyxMartialAvengingResource",rid).SetMaxAmount(ResourceAmountBuilder.New(0).IncreaseByStat(StatType.Charisma)).OnConfigure(r=>r.m_Min=1).Configure();
        var id=NineSwordsContent.Id("feat.avenging.ability");
        AbilityConfigurator.New("QqyxMartialAvengingAbility",id).SetIcon(NineSwordsArt.Badge("AvengingStrike")).SetDisplayName(WhiteRaven.L("feat.avenging.arm","复仇"))
            .SetDescription(WhiteRaven.L("feat.avenging.desc","迅捷动作。对下一次符合条件的近战攻击，命中和伤害各加正魅力调整值。"))
            .SetType(AbilityType.Supernatural).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Swift).AddAbilityResourceLogic(amount:1,isSpendResource:true,requiredResource:rid)
            .AddComponent(new MartialAvengingRestriction()).AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new MartialAvengingAction()}}}).Configure();
        avenging=Make("AvengingStrike","复仇","善良。迅捷动作，强化本轮对邪恶异界生物的下一次近战攻击，命中和伤害各加正魅力调整值。每日次数等于魅力调整值，至少一次。",
            edit:f=>f.AddComponent(new MartialBattleFeatRequirement{RequireGood=true}).AddComponent(new AddFacts{m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(id)}}).AddAbilityResources(resource:rid,restoreAmount:true));
    }
    internal static void Arm(UnitEntityData u){if(Good(u)&&u.IsInCombat)WhiteRavenRules.Buff(u,avengingBuff,u,1);}
    private static Kingmaker.EntitySystem.EntityFact Fact(UnitEntityData u,BlueprintFeature f)=>f==null?null:u?.Descriptor.Progression.Features.GetFact(f);
    private static bool On(UnitEntityData u,string school)=>WhiteRaven.Moves.Any(m=>m.Stance && NineSwordsIndex.Canonical(m.Flow)==NineSwordsIndex.Canonical(school)&& m.Buff!=null && u.Buffs.GetBuff(m.Buff) is {IsSuppressed:false});
    private static IEnumerable<UnitEntityData> Nearby(UnitEntityData u)=>Game.Instance.State.Units.Where(x=>x!=null && x!=u && x.IsInGame&&!x.State.IsDead&&u.IsAlly(x)&&u.DistanceTo(x)<=u.Corpulence+x.Corpulence+WhiteRavenRules.Ft(5));
    private static bool Preferred(UnitEntityData u)=>new[]{u.Body.PrimaryHand.Weapon,u.Body.SecondaryHand.Weapon}.Any(w=>w?.Blueprint.IsMelee==true&&DisciplineWeapons.IsPreferred("white",w.Blueprint.Category));
    [HarmonyPatch(typeof(RuleCalculateAC),nameof(RuleCalculateAC.OnTrigger))]
    private static class AC {
        static void Prefix(RuleCalculateAC __instance) {
            var u=__instance.Target;if(u==null||!u.IsInCombat||__instance.Initiator==null)return;
            if(bulwarkBuff!=null&&u.Buffs.GetBuff(bulwarkBuff) is {IsSuppressed:false} b)__instance.AddModifier(1,b,ModifierDescriptor.Morale);
            if(defense==null)return;
            var close=Nearby(u).ToArray();
            var source=close.Length>0&&On(u,"white")?Fact(u,defense):null;
            source??=close.Where(x=>Fact(x,defense)!=null&&Preferred(x)&&On(x,"white")).Select(x=>Fact(x,defense)).FirstOrDefault();
            if(source!=null&&!Rulebook.Trigger(new RuleCheckTargetFlatFooted(__instance.Initiator,u)).IsFlatFooted)__instance.AddModifier(1,source,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleSavingThrow),nameof(RuleSavingThrow.OnTrigger))]
    private static class Save {
        static void Prefix(RuleSavingThrow __instance) {
            var u=__instance.Initiator;if(aura==null||u?.IsInCombat!=true)return;
            var f=Nearby(u).Where(x=>Fact(x,aura)!=null&&On(x,"iron")).Select(x=>Fact(x,aura)).FirstOrDefault();
            if(f!=null)__instance.AddModifier(2,f,ModifierDescriptor.Morale);
        }
    }
    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class Hurt {
        static void Postfix(RuleDealDamage __instance) {
            var u=__instance.Target;
            if(!__instance.IsFake && __instance.Result>0 && u?.IsInCombat==true && !u.State.IsDead &&
                __instance.Initiator?.IsEnemy(u)==true && Fact(u,bulwark)!=null)WhiteRavenRules.Buff(u,bulwarkBuff,u,1);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class Expire {
        static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal)return;
            if(Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))WhiteRavenRules.Remove(__instance.Rider,bulwarkBuff);
        }
    }
    private sealed class Strike {internal int Cha;}
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RuleAttackWithWeapon,Strike> Charges=new();
    private static bool EvilOutsider(UnitEntityData t)=>t!=null &&
        t.Descriptor.Alignment.ValueRaw.HasComponent(AlignmentComponent.Evil) &&
        t.HasFact(BlueprintTool.Get<BlueprintFeature>("9054d3988d491d944ac144e27b6bc318"));
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class AvengingStart {
        static void Postfix(RuleAttackWithWeapon __instance) {
            var u=__instance.Initiator;
            if(__instance.AttackRoll is {IsFake:false} && __instance.Weapon?.Blueprint.IsMelee==true &&
                avengingBuff!=null&&u?.Buffs.GetBuff(avengingBuff)!=null&&Good(u)&&EvilOutsider(__instance.Target))
                WhiteRavenRules.Remove(u,avengingBuff);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Accuracy {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            var u=__instance.Initiator;
            if(avengingBuff==null||u?.Buffs.GetBuff(avengingBuff) is not {IsSuppressed:false} b||!Good(u)||!EvilOutsider(__instance.Target)||
                Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll {IsFake:false,RuleAttackWithWeapon:not null} roll ||
                roll.Weapon?.Blueprint.IsMelee!=true) return;
            int val=Math.Max(0,u.Stats.Charisma.Bonus);
            Charges.GetOrCreateValue(roll.RuleAttackWithWeapon).Cha=val;
            if(val>0)__instance.AddModifier(val,b,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Damage {
        static void Prefix(RulePrepareDamage __instance) {
            if(__instance.ParentRule?.AttackRoll is not {IsFake:false,IsHit:true,RuleAttackWithWeapon:not null} r ||
                r.RuleAttackWithWeapon.SkipMainDamage || r.Weapon?.Blueprint.IsMelee!=true ||
                __instance.ParentRule.Reason?.Rule!=r.RuleAttackWithWeapon || __instance.DamageBundle.Weapon!=r.Weapon ||
                __instance.DamageBundle.WeaponDamage is not BaseDamage primary)return;
            if(Charges.TryGetValue(r.RuleAttackWithWeapon,out var mark)&&mark.Cha>0)
                primary.AddModifier(new Modifier(mark.Cha,Fact(r.Initiator,avenging),ModifierDescriptor.UntypedStackable));
            if(Fact(r.Initiator,rapid)!=null&&r.Initiator.IsInCombat&&WhiteRaven.IsTb&&Game.Instance.TurnBasedCombatController.RoundNumber==1)
                __instance.Add(primary.CreateTypeDescription().CreateDamage(new DiceFormula(1,DiceType.D6),0));
        }
    }
}
[TypeId("4199ddba4ea442f5ad0fe4acff42df9c")]
public sealed class MartialBattleFeatRequirement : Prerequisite {
    public string School;
    public bool Stance,RequireGood;
    public override bool CheckInternal(FeatureSelectionState s,UnitDescriptor u,LevelUpState l) =>
        RequireGood?u?.Alignment.ValueRaw.HasComponent(AlignmentComponent.Good)==true:MartialBattleFeats.Known(u?.Unit,School,Stance);
    public override string GetUITextInternal(UnitDescriptor u) =>RequireGood?"善良阵营":($"至少掌握一项{(Stance?"对应流派的步法":"对应流派的武技")}");
}
[TypeId("36909653ca4a436086dde5fd34d57ec5")]
public sealed class MartialAvengingAction : ContextAction {
    public override string GetCaption()=> "Arm Avenging Strike";
    public override void RunAction()=>MartialBattleFeats.Arm(Context?.MaybeCaster);
}



[TypeId("ecfaa01cc4c543039ffadbfb9bb012ff")]
public sealed class MartialAvengingRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData a) => a?.Caster?.Unit is {IsInCombat:true} u && MartialBattleFeats.Good(u);
    public string GetAbilityRestrictionUIText() => "须处于战斗中且为善良阵营。";
}
