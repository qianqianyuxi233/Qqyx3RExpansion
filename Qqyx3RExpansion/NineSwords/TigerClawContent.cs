using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers;
using Kingmaker.Controllers.Combat;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using Kingmaker.View;
using UnityEngine;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal static class TigerClawContent {
    private const string Flow = "tiger";
    internal const string PounceKey = "tigerPouncingCharge";
    private const string Blood = "tigerBloodInWater", Leap = "tigerSuddenLeap";
    private const string DragonStance = "tigerLeapingDragon", Wolverine = "tigerWolverine", WolfPack = "tigerWolfPack";
    private const string Fang = "tigerWolfFang", Moon = "tigerClawMoon", Wolf = "tigerRabidWolf", Bear = "tigerRabidBear",
        Ripper = "tigerFleshRipper", Raptor = "tigerSoaringRaptor";
    private static BlueprintBuff reckless, ripped, slowed, slowedHalf;
    private sealed class BloodState { internal TimeSpan Until; internal int Count; }
    private sealed record Strike(int Dice, int Accuracy, int Confirm, UnitEntityData Source, UnitEntityData Target);
    private static readonly ConditionalWeakTable<UnitEntityData,BloodState> BloodCounts=new();
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,Strike> Strikes=new();
    private static readonly ConditionalWeakTable<RulePrepareDamage,object> PaidDamage=new();
    private static readonly object Paid=new();

    internal static void Configure() {
        reckless=Status("Reckless","狂攻破绽","防御等级降低 4 点，直到你的下个回合。","7818c291085c4eac900702efb6ef0f90",
            new AddStatBonus { Stat=StatType.AC, Descriptor=ModifierDescriptor.Penalty, Value=-4 });
        ripped=Status("Ripped","撕裂","攻击和防御等级降低 4 点。","7818c291085c4eac900702efb6ef0f91",
            new AddStatBonus { Stat=StatType.AC, Descriptor=ModifierDescriptor.Penalty, Value=-4 },
            new AddStatBonus { Stat=StatType.AdditionalAttackBonus, Descriptor=ModifierDescriptor.Penalty, Value=-4 });
        slowed=Status("Slowed","断筋","移动速度降低 10 尺。","7818c291085c4eac900702efb6ef0f92",
            new AddStatBonus { Stat=StatType.Speed, Descriptor=ModifierDescriptor.Penalty, Value=-10 });
        slowedHalf=Status("SlowedHalf","断筋","移动速度降低 5 尺。","7818c291085c4eac900702efb6ef0f93",
            new AddStatBonus { Stat=StatType.Speed, Descriptor=ModifierDescriptor.Penalty, Value=-5 });
        Stance(Blood,"嗜血",1,1,"对敌人确认重击后，命中和伤害各获得可累加的 +1 加值；连续 1 分钟未确认重击时清零。");
        Stance(DragonStance,"腾龙势",3,1,"运动检定 +10；不能与其他虎爪运动步法叠加，只取最高。");
        Stance(Wolverine,"狼獾势",3,1,"运动检定 +15；不能与其他虎爪运动步法叠加，只取最高。");
        Stance(WolfPack,"群狼战术",8,2,"运动检定 +30；不能与其他虎爪运动步法叠加，只取最高。");
        NineSwordsContent.Add(Flow,Leap,"猛跃",1,1,false,"迅捷动作。跃到 30 尺内未被占据的可站立地点。不引发借机攻击。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Point,(u,t,_)=>DoLeap(u,t),
            u=>u?.State.CanMove==true && Qqyx3RExpansion.Reactions.QqyxShadowCloakDestination.SaddlePartner(u)==null,
            canTarget:ValidLeap);
        StrikeEntry(Fang,"狼咬",1,0,"持两把近战武器，或以空出的副手徒手攻击。对同一名敌人各攻击一次，两次命中均承受 -2 减值。若首击击倒目标，不再进行第二击。",
            (u,t,_)=>DoFang(u,t.Unit),u=>WeaponsForFang(u,out _,out _));
        StrikeEntry(Moon,"月之爪",2,0,"运动检定对抗敌人的防御等级。成功时附加 2d6 伤害，并在本次攻击的重击确认检定上获得 +4；失败时仍进行一次普通近战攻击。",
            (u,t,_)=>{ bool success=Check(u,t.Unit.Stats.AC.ModifiedValue).Success;Hit(u,t.Unit,Primary(u),success?2:0,0,success?4:0); });
        StrikeEntry(Wolf,"狼抓",2,0,"一次近战攻击获得 +4 命中并附加 2d6 伤害；自身防御等级 -4，直到下个回合。",
            (u,t,_)=>DoReckless(u,t.Unit,2));
        StrikeEntry(Ripper,"撕裂",3,2,"近战命中后，易受重击的敌人进行强韧豁免（DC 13＋力量调整值）；失败则攻击和防御等级各 -4，持续 1 轮，重击时持续轮数等于武器重击倍率。",
            DoRipper);
        StrikeEntry(Raptor,"猛禽击",3,1,"仅对体型至少大一级的敌人使用。运动检定成功时进行一次近战攻击，命中 +4，附加 6d6 伤害；失败不攻击。",
            (u,t,_)=>{if(Check(u,t.Unit.Stats.AC.ModifiedValue).Success) Hit(u,t.Unit,Primary(u),6,4);},
            canTarget:(u,t)=>u!=null && t?.Unit is {} a && (int)a.State.Size>(int)u.State.Size);
        NineSwordsContent.Add(Flow,"tigerDancingMongoose","猫鼬之舞",5,2,false,
            "迅捷动作。选择一个触及范围内的敌人，以你持用的近战武器各进行一次额外攻击（最多两次），各按最高基本攻击加值结算。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Enemy,(u,t,_)=>DoMongoose(u,t.Unit),
            u=>u?.Body.PrimaryHand.Weapon?.Blueprint.IsMelee==true,canTarget:(u,t)=>InReach(u,t?.Unit));
        NineSwordsContent.Add(Flow,PounceKey,"猛扑冲锋",5,2,false,"整轮动作。发动一次正常冲锋，冲锋后以全力攻击替代单次攻击；整套攻击均享有冲锋加值。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,fullRound:true,
            canTarget:(u,t)=>WhiteRaven.CanNativeCharge(u,t?.Unit));
        StrikeEntry(Bear,"巨熊击",6,2,"一次近战攻击获得 +4 命中并附加 10d6 伤害；自身防御等级 -4，直到下个回合。",
            (u,t,_)=>DoReckless(u,t.Unit,10));
        StrikeEntry("tigerHamstring","断筋",7,3,"近战命中后造成 1d8 点敏捷伤害，并使敌人的移动速度降低 10 尺，持续 1 分钟。强韧豁免成功则两项减半（DC 17＋力量调整值）。",DoHamstring);
    }
    private static void Stance(string key,string name,int rank,int prereq,string description) =>
        NineSwordsContent.Add(Flow,key,name,rank,prereq,true,description,UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
    private static void StrikeEntry(string key,string name,int rank,int prereq,string description,
        Action<UnitEntityData,TargetWrapper,MechanicsContext> effect,Func<UnitEntityData,bool> usable=null,
        Func<UnitEntityData,TargetWrapper,bool> canTarget=null) =>
        NineSwordsContent.Add(Flow,key,name,rank,prereq,false,description,UnitCommand.CommandType.Standard,
            NineSwordsTarget.Enemy,effect,usable,canTarget:(u,t)=>InReach(u,t?.Unit) && (canTarget?.Invoke(u,t)??true));
    private static BlueprintBuff Status(string key,string title,string desc,string id,params AddStatBonus[] stats) {
        var b=BuffConfigurator.New("QqyxTiger"+key,id)
            .SetDisplayName(WhiteRaven.L("tigerBuff"+key,title)).SetDescription(WhiteRaven.L("tigerBuffDesc"+key,desc));
        foreach(var stat in stats)b.AddComponent(stat);
        return b.Configure();
    }

    // Called by the common registry while creating the native stance buff.
    internal static void ConfigureStanceBuff(string key,BlueprintBuff buff) {
        int value=key==DragonStance?10:key==Wolverine?15:key==WolfPack?30:0;
        if(value==0 || buff==null)return;
        var stat=new AddStatBonus {name="$TigerClawAthletics",OwnerBlueprint=buff,Stat=StatType.SkillAthletics, Descriptor=ModifierDescriptor.Competence, Value=value};
        buff.ComponentsArray=(buff.ComponentsArray ?? Array.Empty<Kingmaker.Blueprints.BlueprintComponent>()).Append(stat).ToArray();
    }

    private static bool Active(UnitEntityData u,string key)=>WhiteRaven.Available && WhiteRavenRules.Has(u,WhiteRaven.Find(key)?.Buff);
    private static Kingmaker.EntitySystem.EntityFact BloodFact(UnitEntityData u)=>u?.Buffs.GetBuff(WhiteRaven.Find(Blood)?.Buff);
    private static TimeSpan Now=>Game.Instance.TimeController.GameTime;
    private static int BloodBonus(UnitEntityData u) => Active(u,Blood) && BloodCounts.TryGetValue(u,out var b) && b.Until>Now?b.Count:0;
    private static RuleSkillCheck Check(UnitEntityData u,int dc)=>Rulebook.Trigger(new RuleSkillCheck(u,StatType.SkillAthletics,dc));
    private static ItemEntityWeapon Primary(UnitEntityData u)=>u?.Body.PrimaryHand.Weapon??u?.Body.EmptyHandWeapon;
    private static bool InReach(UnitEntityData u,UnitEntityData target) =>
        u?.View!=null && target?.View!=null && target.IsInGame && !target.State.IsDead && u.IsEnemy(target)
        && Primary(u) is {} w && w.Blueprint.IsMelee && u.DistanceTo(target)<=w.AttackRange.Meters+target.Corpulence+u.Corpulence+.1f;
    private static int Strength(UnitEntityData u)=>u.Stats.Strength.Bonus;

    internal static bool ValidLeap(UnitEntityData u,TargetWrapper t) {
        if(u?.View==null || u.State.CanMove!=true || t==null || t.IsUnit ||
            Qqyx3RExpansion.Reactions.QqyxShadowCloakDestination.SaddlePartner(u)!=null)return false;
        var pt=t.Point;
        if((pt-u.Position).sqrMagnitude>WhiteRavenRules.Ft(30)*WhiteRavenRules.Ft(30)
            || (pt-u.Position).sqrMagnitude<=.0025f || !ObstacleAnalyzer.IsPointInsideNavMesh(pt)
            || FogOfWarController.IsInFogOfWar(pt) || AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(t))return false;
        return !(Game.Instance?.State?.Units?.Any(other=>other!=null && other!=u && other.IsInGame && !other.State.IsDead &&
            other.View!=null && (pt-other.Position).sqrMagnitude<(u.Corpulence+other.Corpulence)*(u.Corpulence+other.Corpulence))??true);
    }
    private static void DoLeap(UnitEntityData u,TargetWrapper t) {
        if(!ValidLeap(u,t))return;
        u.View.StopMoving();
        u.CombatState.PreventAttacksOfOpporunityNextFrame=true;
        u.Position=t.Point;
    }
    private static bool WeaponsForFang(UnitEntityData u,out ItemEntityWeapon main,out ItemEntityWeapon off) {
        main=Primary(u);
        off=u?.Body.SecondaryHand.MaybeWeapon;
        if(u==null || main?.Blueprint.IsMelee!=true || u.Body.SecondaryHand.HasShield)return false;
        if(off==null && !main.HoldInTwoHands && main!=u.Body.EmptyHandWeapon)off=u.Body.EmptyHandWeapon;
        return off?.Blueprint.IsMelee==true;
    }
    private static void DoFang(UnitEntityData u,UnitEntityData target) {
        if(!WeaponsForFang(u,out var main,out var off))return;
        Hit(u,target,main,0,-2);
        if(target.State.IsConscious && target.HPLeft>0)Hit(u,target,off,0,-2);
    }
    private static void DoMongoose(UnitEntityData u,UnitEntityData target) {
        var main=u.Body.PrimaryHand.Weapon;
        var off=u.Body.SecondaryHand.MaybeWeapon;
        if(main?.Blueprint.IsMelee!=true)return;
        Hit(u,target,main);
        if(off!=null && off!=main && !u.Body.SecondaryHand.HasShield && target.State.IsConscious && target.HPLeft>0)
            Hit(u,target,off);
    }
    private static void DoReckless(UnitEntityData u,UnitEntityData target,int dice) {
        Hit(u,target,Primary(u),dice,4);
        WhiteRavenRules.Buff(u,reckless,u,1);
    }
    private static void DoRipper(UnitEntityData u,TargetWrapper t,MechanicsContext ctx) {
        var target=t.Unit;var hit=Hit(u,target,Primary(u));
        if(hit?.AttackRoll is not { IsHit:true, ImmuneToCriticalHit:false } roll || target.State.IsDead)return;
        if(ctx.TriggerRule(new RuleSavingThrow(target,SavingThrowType.Fortitude,13+Strength(u)){Reason=ctx}).IsPassed)return;
        WhiteRavenRules.Buff(target,ripped,u,roll.IsCriticalConfirmed&&!roll.FortificationNegatesCriticalHit?Math.Max(1,hit.WeaponStats.CriticalMultiplier):1);
    }
    private static void DoHamstring(UnitEntityData u,TargetWrapper t,MechanicsContext ctx) {
        var target=t.Unit;var hit=Hit(u,target,Primary(u));
        if(hit?.AttackRoll?.IsHit!=true || target.State.IsDead)return;
        var passed=ctx.TriggerRule(new RuleSavingThrow(target,SavingThrowType.Fortitude,17+Strength(u)){Reason=ctx}).IsPassed;
        int rolled=UnityEngine.Random.Range(1,9);
        int dealt=passed?rolled/2:rolled;
        if(dealt>0)ctx.TriggerRule(new RuleDealStatDamage(u,target,StatType.Dexterity,DiceFormula.Zero,dealt){Reason=ctx});
        if(!passed)WhiteRavenRules.Remove(target,slowedHalf);
        if(!passed || !WhiteRavenRules.Has(target,slowed))WhiteRavenRules.Buff(target,passed?slowedHalf:slowed,u,10);
    }
    private static RuleAttackWithWeapon Hit(UnitEntityData u,UnitEntityData target,ItemEntityWeapon weapon,int dice=0,int accuracy=0,int confirm=0) {
        if(!InReach(u,target) || weapon?.Blueprint.IsMelee!=true || u.DistanceTo(target)>weapon.AttackRange.Meters+target.Corpulence+u.Corpulence+.1f)return null;
        var hit=new RuleAttackWithWeapon(u,target,weapon,0);
        Strikes.Add(hit,new Strike(dice,accuracy,confirm,u,target));
        return Rulebook.Trigger(hit);
    }
    private static Strike Tagged(RuleAttackRoll roll) => roll?.RuleAttackWithWeapon is {} weapon && Strikes.TryGetValue(weapon,out var s)?s:null;

    [HarmonyPatch(typeof(RuleAttackRoll),nameof(RuleAttackRoll.OnTrigger))]
    private static class Confirmation {
        private static void Prefix(RuleAttackRoll __instance) {
            var strike=Tagged(__instance);
            if(strike!=null && strike.Confirm!=0)__instance.CriticalConfirmationBonus+=strike.Confirm;
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Accuracy {
        private static void Prefix(RuleCalculateAttackBonus __instance) {
            var actor=__instance.Initiator;
            if(Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll roll && Tagged(roll) is {} strike &&
                actor==strike.Source && __instance.Target==strike.Target && strike.Accuracy!=0 && WhiteRavenRules.Fact(actor) is {} source)
                __instance.AddModifier(strike.Accuracy,source,ModifierDescriptor.UntypedStackable);
            var blood=BloodBonus(actor);
            if(blood>0 && BloodFact(actor) is {} f && __instance.Target!=null && actor.IsEnemy(__instance.Target))
                __instance.AddModifier(blood,f,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Damage {
        private static void Prefix(RulePrepareDamage __instance) {
            var roll=__instance.ParentRule.AttackRoll;
            var attack=roll?.RuleAttackWithWeapon;
            if(attack==null || attack.SkipMainDamage || __instance.ParentRule.Reason?.Rule!=attack ||
                __instance.DamageBundle.Weapon!=attack.Weapon || roll.IsHit!=true || roll.IsFake ||
                __instance.Target==null || !__instance.Initiator.IsEnemy(__instance.Target) ||
                PaidDamage.TryGetValue(__instance,out _) || __instance.DamageBundle.FirstOrDefault() is not {} baseDamage)return;
            int dice=Tagged(roll)?.Dice??0;
            int blood=BloodBonus(__instance.Initiator);
            if(dice<=0 && blood<=0)return;
            PaidDamage.Add(__instance,Paid);
            if(dice>0)__instance.Add(baseDamage.CreateTypeDescription().CreateDamage(new DiceFormula(dice,DiceType.D6),0));
            if(blood>0 && BloodFact(__instance.Initiator) is {} f)
                baseDamage.AddModifier(new Modifier(blood,f,ModifierDescriptor.UntypedStackable));
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class CriticalStack {
        private static void Postfix(RuleAttackWithWeapon __instance) {
            var actor=__instance.Initiator;var target=__instance.Target;
            if(!Active(actor,Blood) || target==null || !actor.IsEnemy(target) ||
                __instance.AttackRoll is not { IsFake:false, IsHit:true, IsCriticalConfirmed:true, FortificationNegatesCriticalHit:false })return;
            var b=BloodCounts.GetValue(actor,_=>new BloodState());
            var now=Now;
            b.Count=b.Until>now?b.Count+1:1;
            b.Until=now+TimeSpan.FromMinutes(1);
        }
    }
    [HarmonyPatch(typeof(WhiteRavenRules),nameof(WhiteRavenRules.Switch))]
    private static class ResetBlood {
        private static void Postfix(UnitEntityData u,bool __result) {
            if(__result && !Active(u,Blood))BloodCounts.Remove(u);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class ResetReckless {
        private static void Postfix(TurnController __instance) {
            if(Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(__instance))return;
            WhiteRavenRules.Remove(__instance.Rider,reckless);
        }
    }
}
