using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Utility;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;
internal static class MartialUnarmedFeats {
    private static BlueprintFeature superior,snap;
    private static BlueprintBuff armed;
    private sealed class Chain { internal bool Started,Delivered; }
    private static readonly ConditionalWeakTable<UnitAttack,Chain> Chains=new();
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,object> Kicks=new();
    private static readonly ConditionalWeakTable<UnitEntityData,TurnController> Penalized=new();
    [ThreadStatic] private static UnitAttack active;
    [ThreadStatic] private static bool delivering;
    private static TurnController Turn(UnitEntityData u) =>
        WhiteRaven.IsTb && Game.Instance?.TurnBasedCombatController?.CurrentTurn is {} turn && turn.Rider==u &&
        !Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(turn) ? turn:null;
    private static bool Armed(UnitEntityData u)=>snap!=null && u?.Descriptor.HasFact(snap)==true &&
        armed!=null&&u.Buffs.GetBuff(armed) is {IsSuppressed:false};
    internal static void Toggle(UnitEntityData u) {
        if(u==null||armed==null)return;
        if(Armed(u))WhiteRavenRules.Remove(u,armed);else WhiteRavenRules.Buff(u,armed,u,-1);
    }
    internal static void Configure() {
        var prereq=BlueprintTool.GetRef<BlueprintFeatureReference>(FeatureRefs.ImprovedUnarmedStrike.ToString());
        superior=FeatureConfigurator.New("QqyxSuperiorUnarmedStrike",NineSwordsContent.Id("feat.superior.unarmed"))
            .SetIcon(NineSwordsArt.Badge("unarmed")).SetDisplayName(WhiteRaven.L("feat.superior.unarmed","卓越徒手打击"))
            .SetDescription(WhiteRaven.L("feat.superior.unarmed.desc","你的徒手伤害骰按人物等级提高。武僧用于徒手伤害时视为高 4 级（最多 20）；采用原有伤害骰和新伤害骰中较高的一方，并照常进行体型调整。不影响爪、咬等天生武器。"))
            .AddPrerequisiteFeature(prereq).AddPrerequisiteStatValue(StatType.BaseAttackBonus,3)
            .SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat).Configure();
        armed=WhiteRaven.NamedStatus(NineSwordsContent.Id("feat.snap.armed"),"QqyxSnapKickArmed","连打带踢（已开启）","每次符合条件的近战攻击动作可以追加一次踢击。",icon:NineSwordsArt.Badge("snap"));
        var id=NineSwordsContent.Id("feat.snap.toggle");
        AbilityConfigurator.New("QqyxSnapKickToggle",id).SetIcon(NineSwordsArt.Badge("snap")).SetDisplayName(WhiteRaven.L("feat.snap.toggle","开关连打带踢"))
            .SetDescription(WhiteRaven.L("feat.snap.toggle.desc","自由动作切换连打带踢。"))
            .SetType(AbilityType.Extraordinary).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Free)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new MartialSnapToggle()}}}).Configure();
        snap=FeatureConfigurator.New("QqyxSnapKick",NineSwordsContent.Id("feat.snap"))
            .SetIcon(NineSwordsArt.Badge("snap")).SetDisplayName(WhiteRaven.L("feat.snap","连打带踢"))
            .SetDescription(WhiteRaven.L("feat.snap.desc","可自由开关。在回合制的自身正常回合，普通近战攻击、全攻或冲锋时，对徒手触及内的同一目标追加一次最高基本攻击加值的踢击，伤害加一半力量调整值。本回合的攻击检定 −2。每个原生攻击动作最多一踢，借机攻击和非原生的单独武技攻击不触发。"))
            .AddPrerequisiteFeature(prereq).AddPrerequisiteStatValue(StatType.BaseAttackBonus,6)
            .SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat)
            .AddComponent(new AddFacts{m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(id)}}).Configure();
    }
    internal static DiceFormula SuperiorDice(int hd,int monk) {
        if(monk>0) return Math.Min(20,monk+4) switch {
            >=20=>new DiceFormula(2,DiceType.D10),>=16=>new DiceFormula(2,DiceType.D8),
            >=12=>new DiceFormula(2,DiceType.D6),>=8=>new DiceFormula(1,DiceType.D10),
            >=4=>new DiceFormula(1,DiceType.D8),_=>new DiceFormula(1,DiceType.D6)};
        return hd switch{
            >=16=>new DiceFormula(2,DiceType.D6),>=12=>new DiceFormula(1,DiceType.D10),
            >=8=>new DiceFormula(1,DiceType.D8),>=4=>new DiceFormula(1,DiceType.D6),_=>new DiceFormula(1,DiceType.D4)};
    }
    [HarmonyPatch(typeof(RuleCalculateWeaponStats),nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class UnarmedDice {
        static void Prefix(RuleCalculateWeaponStats __instance) {
            if(__instance.Weapon?.Blueprint.Category!=WeaponCategory.UnarmedStrike||__instance.Initiator is not {} u)return;
            if(__instance.AttackWithWeapon is {} a && Kicks.TryGetValue(a,out _))
                __instance.OverrideDamageBonus=(int)Math.Floor(u.Stats.Strength.Bonus*.5);
            if(superior==null||!u.Descriptor.HasFact(superior))return;
            var monk=BlueprintTool.Get<BlueprintCharacterClass>(CharacterClassRefs.MonkClass.ToString());
            var dice=SuperiorDice(u.Descriptor.Progression.CharacterLevel,u.Descriptor.Progression.GetClassLevel(monk));
            var original=__instance.WeaponDamageDice.ModifiedValue;
            if(dice.Rolls*(dice.Dice.Sides()+1)>original.Rolls*(original.Dice.Sides()+1))
                __instance.WeaponDamageDice=new ModifiableDiceFormula(dice);
        }
    }
    [HarmonyPatch(typeof(UnitAttack),"TriggerAttackRule")]
    private static class Scope {
        static void Prefix(UnitAttack __instance,out UnitAttack __state) {
            __state=active;active=__instance;
        }
        static Exception Finalizer(Exception __exception,UnitAttack __state){active=__state;return __exception;}
    }
    private static bool Eligible(RuleAttackWithWeapon evt) {
        var u=evt.Initiator;var target=evt.Target;var fist=u?.Body.EmptyHandWeapon;
        return active!=null && active.Executor==u && ReferenceEquals(active.LastAttackRule,evt) && Turn(u)!=null && !delivering && !evt.IsAttackOfOpportunity && !evt.ExtraAttack &&
            !evt.SkipMainDamage && evt.Weapon?.Blueprint.IsMelee==true && fist?.Blueprint.Category==WeaponCategory.UnarmedStrike &&
            target?.IsInGame==true&&!target.State.IsDead&&u.IsEnemy(target)&&
            u.DistanceTo(target)<=u.Corpulence+target.Corpulence+fist.AttackRange.Meters+.05f;
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Penalty {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            var u=__instance.Initiator;if(Turn(u) is not {} turn ||
                Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll {IsFake:false,RuleAttackWithWeapon:not null} roll)return;
            if(Armed(u)&&Eligible(roll.RuleAttackWithWeapon)){
                Chains.GetOrCreateValue(active).Started=true;
                Penalized.Remove(u);Penalized.Add(u,turn);
            }
            if(snap!=null&&Penalized.TryGetValue(u,out var used)&&ReferenceEquals(used,turn))
                __instance.AddModifier(-2,u.Descriptor.Progression.Features.GetFact(snap),ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class Deliver {
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(__instance.AttackRoll is not {IsFake:false} || !Eligible(__instance) ||
                !Chains.TryGetValue(active,out var chain) || !chain.Started || chain.Delivered)return;
            chain.Delivered=true;
            var u=__instance.Initiator;
            var kick=new RuleAttackWithWeapon(u,__instance.Target,u.Body.EmptyHandWeapon,0){ExtraAttack=true};
            Kicks.Add(kick,new object());
            delivering=true;try{Rulebook.Trigger(kick);}finally{delivering=false;}
        }
    }
}
[TypeId("6c754bcc5452417894210c9d4bc80f41")]
public sealed class MartialSnapToggle : ContextAction {
    public override string GetCaption()=>"Toggle Snap Kick";
    public override void RunAction()=>MartialUnarmedFeats.Toggle(Context?.MaybeCaster);
}
