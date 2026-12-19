using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using System.Runtime.CompilerServices;

namespace Qqyx3RExpansion.NineSwords;

internal static class CrusaderCareerFeatures {
    private const string DiehardId="86669ce8759f9d7478565db69b8c19ad";
    private const string GraceId="8a5b5e272e5c34e41aa8b4facbb746d3";
    internal static BlueprintFeature Soul {get;private set;}
    internal static BlueprintFeature Zeal => null; // Deferred until the save can pause after the original die and before outcome.
    internal static BlueprintFeature Smite {get;private set;}
    internal static BlueprintFeature Diehard {get;private set;}
    internal static BlueprintFeature Mettle {get;private set;}
    internal static BlueprintFeature SmiteGreater {get;private set;}
    private static BlueprintBuff armed;
    private static BlueprintAbilityResource resource;
    private static BlueprintFeature grace;

    private static FeatureConfigurator Feature(string key,string name,string description) =>
        FeatureConfigurator.New("QqyxCrusaderCareer"+key,NineSwordsContent.Id("cr.career."+key))
            .SetIsClassFeature(true).SetRanks(1)
            .SetIcon(NineSwordsArt.Badge("cr-"+(key=="smite2"?"smite":key))).SetDisplayName(WhiteRaven.L("cr.career."+key,name))
            .SetDescription(WhiteRaven.L("cr.career."+key+".desc",description));

    internal static void Configure(string crusaderClassGuid) {
        if(Soul!=null)return;
        var smiteId=NineSwordsContent.Id("cr.career.smite.ability");
        var resourceId=NineSwordsContent.Id("cr.career.smite.resource");
        var art=NineSwordsArt.Badge("cr-smite");
        grace=BlueprintTool.Get<BlueprintFeature>(GraceId);
        Diehard=BlueprintTool.Get<BlueprintFeature>(DiehardId);
        Soul=Feature("indomitable","不屈之魂","你的正魅力调整值加到意志豁免上，与神恩对意志的加值不叠加。").Configure();
        resource=AbilityResourceConfigurator.New("QqyxCrusaderSmiteUses",resourceId)
            .SetMaxAmount(ResourceAmountBuilder.New(1)).Configure();
        armed=WhiteRaven.NamedStatus(NineSwordsContent.Id("cr.career.smite.armed"),"QqyxCrusaderSmiteArmed",
            "信念重击","下一次实际进行的近战武器攻击将使用信念重击。",icon:art);
        AbilityConfigurator.New("QqyxCrusaderSmiteAbility",smiteId)
            .SetIcon(art).SetDisplayName(WhiteRaven.L("cr.career.smite.arm","信念重击"))
            .SetDescription(WhiteRaven.L("cr.career.smite.arm.desc","在战斗中以自由动作准备或取消信念重击。下次实际进行的近战武器攻击消耗一次使用次数，攻击骰加正魅力调整值，命中时的武器伤害加天诛之剑职业等级。"))
            .SetType(AbilityType.Extraordinary).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Free)
            .AddAbilityResourceLogic(amount:1,isSpendResource:false,requiredResource:resourceId)
            .AddComponent(new CrusaderSmiteRestriction())
            .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new CrusaderSmiteAction()}}})
            .Configure();
        Smite=Feature("smite","信念重击","在战斗中以自由动作为下一次近战武器攻击准备信念重击。攻击骰加正魅力调整值；命中时，武器伤害加天诛之剑职业等级。落空也消耗使用次数。长休恢复，每天一次；18级起每天两次。")
            .AddComponent(new AddFacts{m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(smiteId)}})
            .AddAbilityResources(resource:resourceId,restoreAmount:true).Configure();
        SmiteGreater=Feature("smite2","信念重击（两次）","每次长休后可使用两次信念重击。")
            .SetIcon(art).AddIncreaseResourceAmount(resource:resourceId,value:1).Configure();
        Mettle=Feature("mettle","坚毅","清醒时，你在原本只能以成功豁免把伤害减半的效果中，成功通过强韧或意志豁免即可完全免受该次伤害。").Configure();
    }

    private static EntityFact Fact(UnitEntityData u,BlueprintFeature f)=>f==null?null:u?.Descriptor.Progression.Features.GetFact(f);
    internal static bool CanArm(UnitEntityData u)=>u?.IsInCombat==true&&Fact(u,Smite)!=null&&
        (u.Buffs.GetBuff(armed)!=null || u.Resources.GetResourceAmount(resource)>0);
    internal static void Toggle(UnitEntityData u) {
        if(!CanArm(u))return;
        if(u.Buffs.GetBuff(armed)!=null){Clear(u);return;}
        u.Ensure<CrusaderSmitePart>();
        WhiteRavenRules.Buff(u,armed,u,-1);
    }
    internal static void Clear(UnitEntityData u){if(armed!=null)WhiteRavenRules.Remove(u,armed);}

    [HarmonyPatch(typeof(RuleSavingThrow),nameof(RuleSavingThrow.OnTrigger))]
    private static class SoulSave {
        static void Prefix(RuleSavingThrow __instance) {
            var u=__instance.Initiator;
            if(__instance.Type!=SavingThrowType.Will || Fact(u,Soul) is not {} fact)return;
            var native=grace==null?0:u.Stats.SaveWill.Modifiers.Where(m=>m.Source?.Blueprint==grace)
                .Select(m=>m.ModValue).DefaultIfEmpty(0).Max();
            int bonus=CrusaderCareerPolicy.SoulBonus(u.Stats.Charisma.Bonus,native);
            if(bonus>0)__instance.AddModifier(bonus,fact,ModifierDescriptor.UntypedStackable);
        }
    }

    // Cancel only the explicitly half-on-save damage action, not the spell/action
    // list, nor a different target's packet. Do not publish a synthetic evasion.
    [HarmonyPatch(typeof(ContextActionDealDamage),nameof(ContextActionDealDamage.RunAction))]
    private static class MettleDamage {
        static bool Prefix(ContextActionDealDamage __instance) {
            if(!__instance.HalfIfSaved)return true;
            var scope=ContextData<MechanicsContext.Data>.Current;
            var u=scope?.CurrentTarget?.Unit;
            var s=scope?.Context?.SavingThrow;
            if(s==null||u==null||Fact(u,Mettle)==null)return true;
            if(!CrusaderCareerPolicy.NegatesMettleDamage(__instance.HalfIfSaved,ReferenceEquals(s.Initiator,u),
                s.IsPassed,s.Type is SavingThrowType.Will or SavingThrowType.Fortitude,
                !u.State.IsDead&&!u.State.IsUnconscious&&!u.State.HasCondition(UnitCondition.Sleeping),
                s.Evasion,__instance.WriteCriticalToSharedValue))return true;
            if(__instance.WriteResultToSharedValue)scope.Context[__instance.ResultSharedValue]=0;
            return false;
        }
    }

    private sealed class Strike {internal int Cha,Level;}
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,Strike> Marked=new();
    [HarmonyPatch(typeof(RuleAttackRoll),nameof(RuleAttackRoll.OnTrigger))]
    private static class CommitSmite {
        static void Prefix(RuleAttackRoll __instance) {
            var u=__instance.Initiator;
            if(__instance.IsFake||__instance.RuleAttackWithWeapon is not {} w||
                __instance.Weapon?.Blueprint.IsMelee!=true||u?.IsInCombat!=true||
                armed==null||u.Buffs.GetBuff(armed) is not {IsSuppressed:false}||Fact(u,Smite)==null)return;
            var level=MartialSourceDispatch.ClassLevel(u,MartialTrack.Crusader);
            if(!CrusaderCareerPolicy.CanSpendSmite(true,true,true,Marked.TryGetValue(w,out _),
                level,u.Resources.GetResourceAmount(resource)))return;
            u.Resources.Spend(resource,1);
            Marked.Add(w,new Strike{Cha=Math.Max(0,u.Stats.Charisma.Bonus),Level=level});
            Clear(u);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Accuracy {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll {IsFake:false,RuleAttackWithWeapon:not null} r &&
                ReferenceEquals(r.Initiator,__instance.Initiator)&&ReferenceEquals(r.Target,__instance.Target)&&
                Marked.TryGetValue(r.RuleAttackWithWeapon,out var mark)&&mark.Cha>0&&Fact(r.Initiator,Smite) is {} fact)
                __instance.AddModifier(mark.Cha,fact,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Damage {
        static void Prefix(RulePrepareDamage __instance) {
            if(__instance.ParentRule?.AttackRoll is not {IsFake:false,IsHit:true,RuleAttackWithWeapon:not null} r ||
                r.RuleAttackWithWeapon.SkipMainDamage ||
                __instance.ParentRule.Reason?.Rule!=r.RuleAttackWithWeapon || __instance.DamageBundle.Weapon!=r.Weapon ||
                __instance.DamageBundle.WeaponDamage is not BaseDamage primary)return;
            if(Marked.TryGetValue(r.RuleAttackWithWeapon,out var mark)&&Fact(r.Initiator,Smite) is {} fact)
                primary.AddModifier(new Modifier(mark.Level,fact,ModifierDescriptor.UntypedStackable));
        }
    }
}

[TypeId("eeb53d542fb04ed08b14c4b76d87ade0")]
public sealed class CrusaderSmiteRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData a)=>CrusaderCareerFeatures.CanArm(a?.Caster?.Unit);
    public string GetAbilityRestrictionUIText()=>"需要处于战斗，且有可用的信念重击次数。";
}

[TypeId("6581bee5a3094257940bd7c2c93a1884")]
public sealed class CrusaderSmiteAction : ContextAction {
    public override string GetCaption()=>"Toggle Crusader Smite";
    public override void RunAction()=>CrusaderCareerFeatures.Toggle(Context?.MaybeCaster);
}

[TypeId("471cddee604547b6bf523abe67c07ee8")]
public sealed class CrusaderSmitePart : UnitPart,IUnitCombatHandler {
    public void HandleUnitJoinCombat(UnitEntityData unit){}
    public void HandleUnitLeaveCombat(UnitEntityData unit){if(unit==Owner)CrusaderCareerFeatures.Clear(unit);}
}