using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
namespace Qqyx3RExpansion.NineSwords;

internal static class SettingSunStunning {
    private static BlueprintFeature feat;
    private static BlueprintAbility native;
    private static BlueprintBuff ready, stunned;
    [ThreadStatic] private static Invocation current;
    [ThreadStatic] private static bool nativeSave;
    internal static bool InNativeSave=>nativeSave;
    private sealed class Invocation { internal UnitEntityData Actor,Enemy;internal bool Done; }
    internal static void Configure() {
        native=BlueprintTool.Get<BlueprintAbility>(AbilityRefs.StunningFistAbility.ToString());
        if(native==null)return;
        ready=WhiteRaven.NamedStatus(NineSwordsContent.Id("FallingSunAttack.on"),"QqyxFallingSunAttackReady","落日击（开启）","徒手的暮日攻击招式命中后尝试震慑。",icon:NineSwordsArt.Badge("fallingsun"));
        stunned=WhiteRaven.NamedStatus(NineSwordsContent.Id("FallingSunAttack.stun"),"QqyxFallingSunAttackStunned","落日击：震慑","未通过强韧豁免，被震慑 1 轮。",UnitCondition.Stunned,icon:NineSwordsArt.Badge("fallingsun"));
        var title=WhiteRaven.L("FallingSunAttack","落日击");
        var desc=WhiteRaven.L("FallingSunAttack.Desc","掌握震慑拳和至少一个暮日攻击招式。自由动作开关。开启后，徒手暮日攻击招式命中可消耗 1 次震慑拳，目标须通过震慑拳强韧豁免（DC +1），否则震慑 1 轮。暮日攻击招式的豁免 DC +1，不与同派和谐之剑的这一加值叠加。");
        var toggle=AbilityConfigurator.New("QqyxFallingSunAttackToggle",NineSwordsContent.Id("FallingSunAttack.toggle"))
            .SetDisplayName(title).SetDescription(desc).SetIcon(NineSwordsArt.Badge("fallingsun"))
            .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(UnitCommand.CommandType.Free).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new SettingSunStunningToggle()}}}).Configure();
        feat=FeatureConfigurator.New("QqyxFallingSunAttack",NineSwordsContent.Id("FallingSunAttack.feat"))
            .SetDisplayName(title).SetDescription(desc).SetIcon(NineSwordsArt.Badge("fallingsun")).SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat)
            .AddPrerequisiteFeature(BlueprintTool.GetRef<BlueprintFeatureReference>(FeatureRefs.StunningFist.ToString()))
            .AddComponent(new MartialCatalogPrerequisite{Flow="sun",ActiveAttackOnly=true})
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{toggle.ToReference<BlueprintUnitFactReference>()}).Configure();
    }
    internal static bool BonusDc(UnitEntityData u,string flow)=>flow=="sun"&&feat!=null&&u?.HasFact(feat)==true;
    internal static void Toggle(UnitEntityData u) {
        if(!BonusDc(u,"sun")||!u.State.CanAct)return;
        if(WhiteRavenRules.Has(u,ready))WhiteRavenRules.Remove(u,ready);
        else WhiteRavenRules.Buff(u,ready,u,-1);
    }
    [HarmonyPatch(typeof(WhiteRavenRules),nameof(WhiteRavenRules.ResolvePaidManeuver))]
    private static class Scope {
        static void Prefix(UnitEntityData unit,string key,TargetWrapper wrapper,out Invocation __state) {
            __state=current;
            current=null;
            if(BonusDc(unit,"sun")&&WhiteRavenRules.Has(unit,ready)&&WhiteRaven.Find(key) is {Flow:"sun",Stance:false}&&wrapper?.Unit is {} target&&unit.IsEnemy(target))
                current=new Invocation{Actor=unit,Enemy=target};
        }
        static Exception Finalizer(Exception __exception,Invocation __state){current=__state;return __exception;}
    }
    [HarmonyPatch(typeof(RuleCalculateAbilityParams),nameof(RuleCalculateAbilityParams.OnTrigger))]
    private static class NativeDc {
        static void Postfix(RuleCalculateAbilityParams __instance) {
            if(native!=null&&__instance.Spell==native&&__instance.Result!=null&&!__instance.IgnoreDCBonuses&&
                BonusDc(__instance.Initiator,"sun"))__instance.Result.DC+=1;
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class ActualHit {
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(current is not {Done:false} use||use.Actor!=__instance.Initiator||use.Enemy!=__instance.Target||
                __instance.Weapon?.Blueprint.Category!=WeaponCategory.UnarmedStrike||__instance.IsAttackOfOpportunity||
                __instance.AttackRoll is not {IsHit:true,IsFake:false}||use.Enemy.State.IsDead)return;
            use.Done=true;
            var data=new AbilityData(native,use.Actor.Descriptor);
            if(data.ResourceLogic?.RequiredResource is not BlueprintAbilityResource resource||use.Actor.Resources.GetResourceAmount(resource)<1)return;
            int dc=data.CalculateParams().DC;
            if(dc<1)return;
            use.Actor.Resources.Spend(resource,1);
            bool prior=nativeSave;nativeSave=true;
            try {
                var check=Rulebook.Trigger(new RuleSavingThrow(use.Enemy,SavingThrowType.Fortitude,dc));
                if(!check.IsPassed&&!use.Enemy.State.IsDead)WhiteRavenRules.Buff(use.Enemy,stunned,use.Actor,1);
            } finally {nativeSave=prior;}
        }
    }
}
[TypeId("d2ed77cfa5ca4df5ba46259722421d2e")]
public sealed class SettingSunStunningToggle:ContextAction {
    public override string GetCaption()=>"Toggle Falling Sun Attack";
    public override void RunAction()=>SettingSunStunning.Toggle(Context?.MaybeCaster);
}
