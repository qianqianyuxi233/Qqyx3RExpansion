using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

[TypeId("6f2f2aee56ad4793b31f77a674a418c1")]
public sealed class MartialCatalogPrerequisite : Prerequisite {
    public string Flow;
    public bool StanceOnly;
    public bool ActiveAttackOnly;
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state)
        => Has(unit?.Unit,Flow,StanceOnly,ActiveAttackOnly);
    internal static bool Has(UnitEntityData u,string flow,bool stance=false,bool attack=false) {
        if(u==null)return false;
        var known=MartialTrainingFeats.Known(u.Descriptor).ToHashSet(StringComparer.Ordinal);
        return WhiteRaven.Moves.Any(m=>(string.IsNullOrEmpty(flow)||NineSwordsIndex.Canonical(m.Flow)==NineSwordsIndex.Canonical(flow)) &&
            (!stance||m.Stance) && (!attack||!m.Stance && !m.Reactive && (m.Ability??m.SourceAbilities.Values.FirstOrDefault())?.CanTargetEnemies==true) &&
            known.Contains(m.Key));
    }
    public override string GetUITextInternal(UnitDescriptor unit) =>
        "已学会" + (NineSwordsIndex.Flows.FirstOrDefault(x=>x.Id==NineSwordsIndex.Canonical(Flow)).Title??"任意流派的") +
        (StanceOnly?"一种步法":ActiveAttackOnly?"一种攻击招式":"一种武技");
}

internal static class MartialStyleFeats {
    private static BlueprintFeature shadow,desertFire,desertDodge;
    private static BlueprintBuff mobileDodge;
    private static readonly Dictionary<string,BlueprintFeature> Meditations = new();
    private static readonly (string Flow,StatType? Skill)[] FlowSkills = {
        ("desert",StatType.SkillMobility),("sun",StatType.SkillMobility),("shadow",StatType.SkillStealth),("白鸦",StatType.SkillPersuasion),
        ("diamond",null),("iron",StatType.SkillMobility),("石龙",StatType.SkillAthletics),("devoted",StatType.SkillPersuasion),("tiger",StatType.SkillAthletics)
    };
    private sealed record Invocation(UnitEntityData User,string Flow,TargetWrapper Target);
    [ThreadStatic] private static Invocation invocation;
    private sealed class Movement { internal Vector3 Prev;internal bool Moved;internal float Length;internal bool Dodge; }
    private static readonly ConditionalWeakTable<TurnController,Movement> Travels=new();
    private sealed class DamageSeen { internal bool Desert;internal bool Meditation; }
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,DamageSeen> DamageApplications=new();
    private static BlueprintFeature Base(string key,string name,string desc,MartialCatalogPrerequisite pre,StatType? stat=null,int score=0) {
        var f=FeatureConfigurator.New("QqyxNineFeat"+key,NineSwordsContent.Id("feat."+key)).SetIcon(NineSwordsArt.Badge(key switch {"meditate.白鸦"=>"meditate.white","meditate.石龙"=>"meditate.stone",_=>key})).SetDisplayName(WhiteRaven.L("feat."+key,name))
            .SetDescription(WhiteRaven.L("feat."+key+".desc",desc)).SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat).SkipAddToSelections().AddComponent(pre);
        if(stat.HasValue) f.AddPrerequisiteStatValue(stat.Value,score);
        return f.Configure();
    }
    internal static void Configure() {
        shadow=Base("shadow-trick","阴影诡术","当前维持影手步法时，你的幻术法术豁免难度 +2；对措手不及或被你夹击的敌人，以武器命中额外造成 2 点伤害。同一击只加一次。",
            new MartialCatalogPrerequisite{Flow="shadow",StanceOnly=true});
        FeatureConfigurator.For(shadow).AddComponent(new MartialStyleCasterPrerequisite()).Configure();
        desertFire=Base("desert-fire","漠火","回合制中，本回合自愿实际移动至少 10 尺后，你用近战武器发动的漠风攻击招式首次命中附加 1d6 武器类型伤害。不计传送或被推动。",
            new MartialCatalogPrerequisite{Flow="desert",ActiveAttackOnly=true});
        desertDodge=Base("desert-dodge","漠风闪避","回合制中，本回合自愿实际移动至少 10 尺后，至下回合开始获得 +1 闪避 AC；使用漠风偏好近战武器命中时另造成 1 火焰伤害。不计传送或被推动。",
            new MartialCatalogPrerequisite{Flow="desert"},StatType.Dexterity,13);
        mobileDodge=WhiteRaven.NamedStatus(NineSwordsContent.Id("feat.desert-dodge.buff"),"QqyxNineDesertDodge","漠风闪避","防御等级 +1 闪避加值；漠风偏好近战武器命中附加 1 点火焰伤害。",icon:NineSwordsArt.Badge("desert-dodge"));
        BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs.BuffConfigurator.For(mobileDodge)
            .AddComponent(new Kingmaker.UnitLogic.FactLogic.AddStatBonus{Stat=StatType.AC,Descriptor=ModifierDescriptor.Dodge,Value=1}).Configure();

        foreach(var (flow,skill) in FlowSkills) {
            var title=NineSwordsIndex.Flows.First(x=>x.Id==flow).Title;
            var child=Base("meditate."+flow,"和谐之剑："+title,
                "以本流派偏好武器发动本派的攻击招式时，该次武器伤害 +1；本派招式施加的豁免难度 +1。"+
                (skill.HasValue?"对应技能检定 +2。":"武技专注检定 +2。"),new MartialCatalogPrerequisite{Flow=flow});
            if(skill.HasValue)FeatureConfigurator.For(child).AddComponent(new Kingmaker.UnitLogic.FactLogic.AddStatBonus {Stat=skill.Value,Descriptor=ModifierDescriptor.UntypedStackable,Value=2}).Configure();
            Meditations.Add(flow,child);
        }
        var pick=FeatureSelectionConfigurator.New("QqyxNineBladeMeditation",NineSwordsContent.Id("feat.meditate"))
            .SetIcon(NineSwordsArt.Badge("meditate")).SetDisplayName(WhiteRaven.L("feat.meditate","和谐之剑")).SetDescription(WhiteRaven.L("feat.meditate.desc","选择你已掌握武技的一个流派；获得该派的武器、技能与武技豁免难度加值。"))
            .SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat).SkipAddToSelections()
            .AddPrerequisiteStatValue(StatType.BaseAttackBonus,4).AddComponent(new MartialCatalogPrerequisite())
            .SetAllFeatures(Meditations.Values.Select(b=>(Blueprint<BlueprintFeatureReference>)b.AssetGuid.ToString()).ToArray()).Configure();
        FeatPools.AddToBasicFeats(shadow,desertFire,desertDodge,pick);
        FeatPools.AddToFighterFeats(desertFire,desertDodge,pick);
    }
    private static bool Has(UnitEntityData u,BlueprintFeature feat)=>feat!=null&&u?.HasFact(feat)==true;
    private static bool ShadowStep(UnitEntityData u)=>WhiteRaven.Moves.Any(x=>x.Stance&&x.Flow=="shadow"&&WhiteRavenRules.Has(u,x.Buff));
    private static BlueprintFeature Meditation(UnitEntityData u,string flow)=>
        Meditations.TryGetValue(NineSwordsIndex.Canonical(flow),out var feat)&&Has(u,feat)?feat:null;
    internal static int DiamondFocus(UnitEntityData u)=>Meditation(u,"diamond")!=null?2:0;

    [HarmonyPatch(typeof(NineSwordsContent),nameof(NineSwordsContent.Execute))]
    private static class Scope {
        static void Prefix(UnitEntityData unit,string key,TargetWrapper target,out Invocation __state) {
            __state=invocation;
            var move=WhiteRaven.Find(key);
            invocation=move==null?null:new Invocation(unit,move.Flow,target);
        }
        static Exception Finalizer(Exception __exception,Invocation __state) { invocation=__state; return __exception; }
    }
    [HarmonyPatch(typeof(TurnController),"TickMovement")]
    private static class CountTravel {
        static void Prefix(TurnController __instance) {
            var u=__instance.Rider;
            if(u?.View==null || !WhiteRaven.IsTb || !WhiteRaven.OwnTurn(u) ||
                !(Has(u,desertDodge)||Has(u,desertFire)) || Reactions.ReactionRuntime.IsControlTurn(__instance))return;
            var data=Travels.GetOrCreateValue(__instance); var now=u.Position;
            bool real=u.Commands.Raw.Any(c=>c is UnitMoveTo && !c.IsFinished) && u.View.IsMoving();
            var displacement=now-data.Prev; displacement.y=0;
            float d=displacement.magnitude;
            if(real&&data.Moved&&d>0&&d<Math.Max(.4f,Time.deltaTime*20f))data.Length+=d;
            data.Moved=real; data.Prev=now;
            if(!data.Dodge&&data.Length+.02f>=WhiteRavenRules.Ft(10)&&Has(u,desertDodge)) {
                data.Dodge=true; WhiteRavenRules.Buff(u,mobileDodge,u,1);
            }
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class Prepare {
        static void Prefix(TurnController __instance) {
            if(!Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))return;
            Travels.Remove(__instance); WhiteRavenRules.Remove(__instance.Rider,mobileDodge);
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Bonus {
        static void Prefix(RulePrepareDamage __instance) {
            var r=__instance.ParentRule;
            if(r?.AttackRoll is not {IsFake:false,IsHit:true,RuleAttackWithWeapon:{} a} roll ||
                a.SkipMainDamage||a.Weapon?.Blueprint.IsMelee!=true||r.Reason?.Rule!=a||
                a.Weapon!=__instance.DamageBundle.Weapon||__instance.DamageBundle.WeaponDamage is not {} damage)return;
            var u=a.Initiator; var t=a.Target; if(u==null||t==null||!u.IsEnemy(t))return;
            var category=a.Weapon.Blueprint.Category;
            if(Has(u,shadow)&&ShadowStep(u)&&
                (roll.IsTargetFlatFooted||roll.TargetIsFlanked&&WhiteRavenRules.Threatens(u,t)))
                damage.AddModifier(new Modifier(2,u.Descriptor.Progression.Features.GetFact(shadow),ModifierDescriptor.UntypedStackable));
            if(WhiteRavenRules.Has(u,mobileDodge)&&DisciplineWeapons.IsPreferred("desert",category))
                __instance.Add(new EnergyDamage(DiceFormula.Zero,1,DamageEnergyType.Fire){CriticalApplied=DamageCritApplyType.None});
            var flow=WhiteRavenRules.StrikeSchool(a) ?? WhiteRavenChargeHooks.StrikeSchool(a) ?? (IronHeartContent.OwnStrike(a)?"iron":null);
            // Scope covers the synchronous in-discipline execution, not the native White Raven
            // or deferred charge attack. Those two get attribution from the real attack ticket.
            if(flow==null && invocation is {} command && command.User==u && command.Target?.Unit==t &&
                !a.IsAttackOfOpportunity && !a.ExtraAttack)flow=command.Flow;
            if(flow==null)return;
            var flags=DamageApplications.GetOrCreateValue(a);
            if(Meditation(u,flow) is {} feat&&DisciplineWeapons.IsPreferred(flow,category)&&!flags.Meditation) {
                flags.Meditation=true; damage.AddModifier(new Modifier(1,u.Descriptor.Progression.Features.GetFact(feat),ModifierDescriptor.UntypedStackable));
            }
            if(flow=="desert"&&Has(u,desertFire)&&!flags.Desert&&WhiteRaven.IsTb&&WhiteRaven.OwnTurn(u)&&
                Game.Instance?.TurnBasedCombatController?.CurrentTurn is {} current&&
                Travels.TryGetValue(current,out var movement)&&movement.Length+.02f>=WhiteRavenRules.Ft(10)){
                flags.Desert=true;
                var extra=damage.CreateTypeDescription().CreateDamage(new DiceFormula(1,DiceType.D6),0);
                extra.CriticalApplied=DamageCritApplyType.None; __instance.Add(extra);
            }
        }
    }
    // Only a maneuver's own saving throw gets this DC bonus. Enchantments and defensive
    // rules can execute synchronously inside the same weapon attack and must retain their DC.
    internal static int ManeuverSaveBonus(UnitEntityData actor) =>
        actor != null && invocation is {} use && ReferenceEquals(actor,use.User) &&
        (Meditation(actor,use.Flow)!=null || SettingSunStunning.BonusDc(actor,use.Flow)) ? 1 : 0;
    [HarmonyPatch(typeof(RuleCalculateAbilityParams),nameof(RuleCalculateAbilityParams.OnTrigger))]
    private static class IllusionDc {
        static void Postfix(RuleCalculateAbilityParams __instance) {
            if(!__instance.IgnoreDCBonuses&&__instance.Result!=null&&__instance.Spell?.IsSpell==true&&
                __instance.Spell.School==SpellSchool.Illusion&&Has(__instance.Initiator,shadow)&&ShadowStep(__instance.Initiator))
                __instance.Result.DC+=2;
        }
    }
    private static BlueprintAbility AbilityForAny(this WhiteRavenMove move)=>move.Ability??move.SourceAbilities.Values.FirstOrDefault();
}


[TypeId("e65de6ec37a6452bbfbce8cd60163891")]
public sealed class MartialStyleCasterPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state)=>
        unit?.Spellbooks.Any(b=>b.CasterLevel>=1&&b.Blueprint!=null)==true;
    public override string GetUITextInternal(UnitDescriptor unit)=>"施法者等级 1";
}
