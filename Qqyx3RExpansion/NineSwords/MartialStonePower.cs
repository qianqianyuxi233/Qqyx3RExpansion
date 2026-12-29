using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialStonePower {
    private static BlueprintFeature feature;
    private static readonly BlueprintBuff[] Shields=new BlueprintBuff[6];
    private static readonly ConditionalWeakTable<UnitAttack,Ticket> NativeTickets=new();
    private sealed class Ticket { internal UnitEntityData Actor; internal int Cost; internal bool Granted; }
    [ThreadStatic] private static Ticket active;
    private static readonly HashSet<string> CompatiblePrereqs=new(StringComparer.Ordinal){"Cleave","CleaveFeature","GreatCleave","GreatCleaveFeature","CleavingFinish","CleavingFinishFeature","ImprovedCleavingFinish","ImprovedCleavingFinishFeature"};

    internal static void Configure() {
        var abilities=new List<BlueprintAbilityReference>();
        string parentId=NineSwordsContent.Id("feat.stonepower.menu");
        var parent=new BlueprintAbilityReference {deserializedGuid=BlueprintGuid.Parse(parentId)};
        for(int i=0;i<=5;i++) {
            int amount=i;
            string text=amount==0?"关闭石之力":"石之力：−"+amount;
            if(i>0) {
                var shield=WhiteRaven.NamedStatus(NineSwordsContent.Id("feat.stonepower.hp."+i),"QqyxStonePowerHP"+i,"石之力","临时生命值 +"+(2*i)+"。",icon:NineSwordsArt.Badge("stonepower"));
                Shields[i]=BuffConfigurator.For(shield).AddComponent(new AddStatBonus{Stat=StatType.TemporaryHitPoints,Descriptor=ModifierDescriptor.None,Value=i*2}).Configure();
            }
            var ab=AbilityConfigurator.New("QqyxStonePowerSet"+i,NineSwordsContent.Id("feat.stonepower.set."+i))
                .SetIcon(NineSwordsArt.Badge("stonepower")).SetDisplayName(WhiteRaven.L("feat.stonepower.set."+i,text))
                .SetDescription(WhiteRaven.L("feat.stonepower.set.desc."+i,"自由动作，选择后续攻击的石之力档位。石之力不能让攻击检定减值超过基础攻击加值。"))
                .SetType(AbilityType.Extraordinary).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
                .SetActionType(UnitCommand.CommandType.Free).OnConfigure(p=>{p.m_AutoUseIsForbidden=true;p.m_Parent=parent;})
                .AddComponent(new MartialStoneSetting{Amount=i})
                .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new MartialStoneSetAction{Amount=i}}}}).Configure();
            abilities.Add(ab.ToReference<BlueprintAbilityReference>());
        }
        var menu=AbilityConfigurator.New("QqyxStonePowerMenu",parentId)
            .SetIcon(NineSwordsArt.Badge("stonepower")).SetDisplayName(WhiteRaven.L("feat.stonepower.menu","石之力：选择档位"))
            .SetDescription(WhiteRaven.L("feat.stonepower.menu.desc","选择石之力档位，直到再次更改。"))
            .SetType(AbilityType.Extraordinary).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Free).OnConfigure(p=>p.m_AutoUseIsForbidden=true)
            .AddComponent(new AbilityVariants{m_Variants=abilities.ToArray()}).Configure();
        feature=FeatureConfigurator.New("QqyxStonePower",NineSwordsContent.Id("feat.stonepower")).SetIcon(NineSwordsArt.Badge("stonepower")).SetDisplayName(WhiteRaven.L("feat.stonepower","石之力"))
            .SetDescription(WhiteRaven.L("feat.stonepower.desc","力量 13 且已学石龙武技。自由动作选 0 至 5 档，且档位不超过基础攻击加值。在回合制中，主动近战普通攻击、全攻或石龙近战招式附上相应命中减值，并在产生真实掷骰后获得其两倍临时生命值，至下次正常回合开始。同一攻击动作只获一次；多次使用只保留更高一档。可代替猛力攻击满足原版顺势斩系列前置。"))
            .SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat).SkipAddToSelections().AddPrerequisiteStatValue(StatType.Strength,13)
            .AddComponent(new MartialCatalogPrerequisite{Flow="石龙"})
            .AddComponent(new AddFacts{m_Facts=new[]{menu.ToReference<BlueprintUnitFactReference>()}}).Configure();
        FeatPools.AddToBasicFeats(feature); FeatPools.AddToFighterFeats(feature);
    }
    internal static bool Available(UnitEntityData u,int amount)=>u!=null && u.State.CanAct&&feature!=null&&u.HasFact(feature)&&
        amount>=0&&amount<=5&&amount<=u.Stats.BaseAttackBonus;
    internal static void Set(UnitEntityData u,int amount){if(Available(u,amount))u.Ensure<MartialStoneState>().Mode=amount;}
    private static int ActiveCost(UnitEntityData u) {
        int mode=u?.Get<MartialStoneState>()?.Mode??0;
        return mode>0&&u.IsInCombat&&WhiteRaven.IsTb&&WhiteRaven.OwnTurn(u)&&Available(u,mode)?mode:0;
    }
    private static void ApplyShield(UnitEntityData u,int n) {
        int current=Enumerable.Range(1,5).LastOrDefault(i=>WhiteRavenRules.Has(u,Shields[i]));
        if(current>=n)return;
        for(int i=1;i<=5;i++)WhiteRavenRules.Remove(u,Shields[i]);
        WhiteRavenRules.Buff(u,Shields[n],u,1);
    }
    [HarmonyPatch(typeof(UnitAttack),"TriggerAttackRule")]
    private static class AttackScope {
        static void Prefix(UnitAttack __instance,out Ticket __state) {
            __state=active; active=null;
            if(__instance.IsCharge || __instance.OnlyForInspect || ActiveCost(__instance.Executor)==0)return;
            active=NativeTickets.GetValue(__instance,a=>new Ticket{Actor=a.Executor,Cost=ActiveCost(a.Executor)});
        }
        static Exception Finalizer(Exception __exception,Ticket __state){active=__state;return __exception;}
    }
    [HarmonyPatch(typeof(NineSwordsContent),nameof(NineSwordsContent.Execute))]
    private static class StoneScope {
        static void Prefix(UnitEntityData unit,string key,out Ticket __state) {
            __state=active; active=null;
            if(NineSwordsIndex.Canonical(WhiteRaven.Find(key)?.Flow)!="石龙"||ActiveCost(unit)==0)return;
            active=new Ticket{Actor=unit,Cost=ActiveCost(unit)};
        }
        static Exception Finalizer(Exception __exception,Ticket __state){active=__state;return __exception;}
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Penalty {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(active is not {} ticket||ticket.Actor!=__instance.Initiator||
                Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll r||r.IsFake||
                r.RuleAttackWithWeapon is not {} attack||attack.IsAttackOfOpportunity||attack.ExtraAttack||attack.Weapon?.Blueprint.IsMelee!=true)return;
            var fact=ticket.Actor.Descriptor.Progression.Features.GetFact(feature);
            if(fact!=null)__instance.AddModifier(-ticket.Cost,fact,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class Pay {
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(active is not {} ticket||ticket.Granted||ticket.Actor!=__instance.Initiator||__instance.AttackRoll?.IsFake!=false||
                __instance.IsAttackOfOpportunity||__instance.ExtraAttack||__instance.Weapon?.Blueprint.IsMelee!=true)return;
            ticket.Granted=true; ApplyShield(ticket.Actor,ticket.Cost);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class Expire {
        static void Prefix(TurnController __instance) {
            if(!Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))return;
            for(int i=1;i<=5;i++)WhiteRavenRules.Remove(__instance.Rider,Shields[i]);
        }
    }
    [HarmonyPatch(typeof(PrerequisiteFeature),nameof(PrerequisiteFeature.CheckInternal))]
    private static class CompatibleFeatPrerequisite {
        static void Postfix(PrerequisiteFeature __instance,UnitDescriptor unit,ref bool __result) {
            if(__result||feature==null||unit?.HasFact(feature)!=true||
                __instance.Feature?.AssetGuid.ToString()!="9972f33f977fc724c838e59641b2fca5"||
                !CompatiblePrereqs.Contains(__instance.OwnerBlueprint?.name??""))return;
            __result=true;
        }
    }
}
[TypeId("87cba36386a447f0b71c3eaa1967b840")]
public sealed class MartialStoneSetting : BlueprintComponent,IAbilityRestriction {
    public int Amount;
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>MartialStonePower.Available(ability?.Caster?.Unit,Amount);
    public string GetAbilityRestrictionUIText()=>"需求：石之力专长，本档位不超过基础攻击加值。";
}
[TypeId("186657a9a56a4fa5b703c59a2f78d7ca")]
public sealed class MartialStoneSetAction : ContextAction {
    public int Amount;
    public override string GetCaption()=>"Set Stone Power exchange";
    public override void RunAction()=>MartialStonePower.Set(Context?.MaybeCaster,Amount);
}
[JsonObject(MemberSerialization.OptIn)]
public sealed class MartialStoneState : UnitPart {
    [JsonProperty] public int Mode;
}
