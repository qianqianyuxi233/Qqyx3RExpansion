using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.Controllers.Units;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Items;
using BlueprintCore.Utils;
using Kingmaker.View;
using Kingmaker.Controllers;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal static class DesertWindContent {
    private const string Flow="desert";
    private static BlueprintBuff searing,inferno,flashing,brand;
    internal static BlueprintBuff[] Blessings;
    private static readonly ConditionalWeakTable<RuleAttackRoll,object> Added=new();
    internal static void Configure() {
        Blessings=new []{5,10,20,0}.Select(n=>{
            var b=WhiteRaven.NamedStatus(NineSwordsContent.Id("dw-blessing."+n),"QqyxDwBlessing"+n,"烈焰祝福","获得火焰抗力或免疫。",hidden:true);
            var cfg=BuffConfigurator.For(b);
            if(n==0)cfg.AddComponent(new AddEnergyDamageImmunity {EnergyType=DamageEnergyType.Fire});
            else cfg.AddComponent(new AddDamageResistanceEnergy {Type=DamageEnergyType.Fire,Value=n});
            return cfg.Configure();
        }).ToArray();
        NineSwordsContent.Add(Flow,"dw-blessing","烈焰祝福",1,0,true,
            "迅捷动作。按灵巧投入等级 1／6／11／16 分别获得火焰抗力 5／10／20／火焰免疫。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,
            configureStance:b=>BuffConfigurator.For(b).AddComponent(new DesertWindBlessing()).Configure());
        var dazzled=WhiteRaven.NamedStatus(NineSwordsContent.Id("dw-flourish.buff"),"QqyxDwFlourish","炫光挥舞","目眩。",UnitCondition.Dazzled);
        NineSwordsContent.Add(Flow,"dw-flourish","炫光挥舞",1,0,false,"标准动作。30 尺内除自己外所有生物进行强韧豁免，失败则目眩 1 分钟。友方也受影响。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Self,(u,_,c)=>{
                foreach(var v in Living(u).Where(v=>NineSwordsAreaPreview.Flourish(u,v)).ToArray()) {
                    var check=c.TriggerRule(new RuleSavingThrow(v,SavingThrowType.Fortitude,11+u.Stats.Wisdom.Bonus + MartialStyleFeats.ManeuverSaveBonus(u)));
                    if(!check.IsPassed) {WhiteRavenRules.Remove(v,dazzled); v.Descriptor.AddBuff(dazzled,c,TimeSpan.FromMinutes(1));}
                }
            });
        brand=WhiteRaven.NamedStatus(NineSwordsContent.Id("dw-brand.buff"),"QqyxDwBrand","火焰烙刃","武器触及 +5 尺；基础武器伤害改为火焰。");
        NineSwordsContent.Add(Flow,"dw-brand","火焰烙刃",2,0,false,"迅捷动作。直到本回合结束，主动近战武器触及增加 5 尺，基础武器伤害改为火焰；不改变独立附伤。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,(u,_,c)=>{
                WhiteRavenRules.Remove(u,brand);
                u.Descriptor.AddBuff(brand,c,TimeSpan.FromSeconds(6));
            });
        flashing=WhiteRaven.NamedStatus(NineSwordsContent.Id("dw-flashing.buff"),"QqyxDwFlashing","闪耀烈日","本回合攻击检定 -2。");
        NineSwordsContent.Add(Flow,"dw-flashing","闪耀烈日",2,1,false,"整轮动作。进行正常近战全攻，额外获得一次最高基本攻击加值的主手攻击；本回合攻击检定均 -2。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>{
                if(t?.Unit is not {} target)return;
                WhiteRavenRules.Buff(u,flashing,u,1);
                var attack=new UnitAttack(target){ForceFullAttack=true};
                FlashingCommands.Add(attack,new object());
                attack.Init(u);attack.IgnoreCooldown(null);u.Commands.AddToQueueFirst(attack);
            },fullRound:true);
        searing=Blade("dw-searing","灼热之刃",4,2,2);
        inferno=Blade("dw-inferno","炼狱之刃",7,0,3);
        Cone("dw-hatchling","幼龙吐焰",2,1,2);
        Cone("dw-dragon","龙之烈焰",5,2,6);
        Cone("dw-wyrm","巨龙烈焰",8,3,10);
        NineSwordsContent.Add(Flow,"dw-cloak","焚炎斗篷",3,1,true,"相邻敌人的近战攻击命中你时，若非延伸触及武器，受到 5 点火焰伤害。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
        NineSwordsContent.Add(Flow,"dw-assault","炽焰攻势",6,2,true,"每次近战武器命中附加 1d6 火焰伤害。可以和燃刃强化同时生效。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
        NineSwordsContent.Add(Flow,"dw-mark","死亡印记",3,0,false,"近战命中后，以该目标为中心爆炸，造成 6d6 火焰伤害，反射减半。敌我均受影响，使用者除外；范围随目标体型变化。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=> {
                if(t?.Unit is not {} victim)return;
                Vector3 center=victim.Position;
                int radius=NineSwordsAreaPreview.MarkFeet(victim);
                StoneDragonContent.SingleMelee(u,t,c,0,_=>Blast(u,c,center,radius,3,6,0));
            });
        NineSwordsContent.Add(Flow,"dw-charge","灼焰冲锋",4,1,false,"整轮动作。飞越步行路径直接冲向可合法落脚的敌人近旁；距离最多为两倍移动速度，保留正常冲锋和猛扑。该次冲锋每击额外 5d6 火焰伤害。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>FlyingCharge(u,t?.Unit),fullRound:true,
            canTarget:(u,t)=>Landing(u,t?.Unit).HasValue,rangeOverride:AbilityRange.Long);
        NineSwordsContent.Add(Flow,"dw-fan","扬焰",3,1,false,"标准动作，30 尺。远程接触命中造成 6d6 火焰伤害，无豁免。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>{
                if(t?.Unit is not {} target)return;
                var ray=new ItemEntityWeapon(BlueprintTool.Get<BlueprintItemWeapon>("f6ef95b1f7bb52b408a5b345a330ffe8"),null);
                var roll=c.TriggerRule(new RuleAttackRoll(u,target,ray,0){AttackType=AttackType.RangedTouch,DoNotProvokeAttacksOfOpportunity=true});
                if(roll.IsHit)Fire(u,target,c,3,6,0,false);
            },canTarget:(u,t)=>t?.Unit is {} v && u.DistanceTo(v)<=WhiteRavenRules.Ft(30)+v.Corpulence,rangeOverride:AbilityRange.Close,requiresMelee:false);
        var lingering=WhiteRaven.NamedStatus(NineSwordsContent.Id("dw-lingering.buff"),"QqyxDwLingering","余烬不熄","每轮开始受到 2d6 火焰伤害。");
        BuffConfigurator.For(lingering).AddComponent(new DesertWindLingering()).Configure();
        NineSwordsContent.Add(Flow,"dw-lingering","余烬不熄",5,2,false,"标准动作。一次近战攻击命中时额外造成 2d6 火焰伤害，随后三个回合开始时各受 2d6 火焰伤害。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,0,a=>{
                if(a.Target.State.IsDead)return;
                Fire(u,a.Target,c,5,2,0,false);
                if(a.Target.State.IsDead)return;
                foreach(var prior in a.Target.Buffs.Enumerable.Where(f=>f.Blueprint==lingering && f.Context.MaybeCaster==u).ToArray())prior.Remove();
                a.Target.Descriptor.AddBuff(lingering,c,TimeSpan.FromSeconds(25));
            }));
        NineSwordsContent.Add(Flow,"dw-phoenix","凤凰腾升",8,3,true,
            "迅捷动作。保持原有移动速度，获得飞行状态并免受困难地形和地面法术影响。回合制中，原地全攻的第一次近战攻击结算时，身旁的敌友各受 3d6 火焰伤害，自身除外。每轮只触发一次。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,
            configureStance:b=>BuffConfigurator.For(b)
                .AddComponent(new AddMechanicsFeature {m_Feature=AddMechanicsFeature.MechanicsFeatureType.Flying})
                .AddComponent(new AddConditionImmunity {Condition=UnitCondition.DifficultTerrain})
                .AddComponent(new SpellImmunityToSpellDescriptor {Descriptor=SpellDescriptor.Ground}).Configure());
        NineSwordsContent.Add(Flow,"dw-blast","炼狱爆发",9,5,false,"整轮动作。以自己为中心 60 尺内除自己外的所有生物受到 100 点火焰伤害，反射减半。会误伤队友。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Self,(u,_,c)=>Blast(u,c,u.Position,60,9,0,100),fullRound:true);
    }
    private static readonly ConditionalWeakTable<UnitAttack,UnitEntityData> FlyingCommands=new();
    [ThreadStatic] private static UnitEntityData flyingVictim;
    private static readonly ConditionalWeakTable<RuleAttackRoll,object> FlyingHits=new();
    private static Vector3? Landing(UnitEntityData u,UnitEntityData target) {
        if(u?.View==null || target?.View==null || target.State.IsDead || !u.IsEnemy(target) || !u.State.CanMove ||
            u.GetSaddledUnit()!=null || !u.HasLOS(target) || target.GetSaddledUnit()!=null)return null;
        var offset=u.Position-target.Position;offset.y=0f;
        float space=u.Corpulence+target.Corpulence;
        if(offset.magnitude<WhiteRavenRules.Ft(10) || offset.magnitude>WhiteRavenRules.Ft(u.Stats.Speed.ModifiedValue*2)+space)return null;
        var direction=offset.normalized;
        foreach(float angle in new float[]{0,30,-30,60,-60}) {
            var p=target.Position+Quaternion.Euler(0,angle,0)*direction*(space+.12f);
            if(!ObstacleAnalyzer.IsPointInsideNavMesh(p) || FogOfWarController.IsInFogOfWar(p) ||
                AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(p)))continue;
            if(Game.Instance.State.Units.Any(v=>v!=u && v!=target && v?.View!=null && v.IsInGame && !v.State.IsDead &&
                (v.Position-p).sqrMagnitude<Math.Pow(v.Corpulence+u.Corpulence,2)))continue;
            return p;
        }
        return null;
    }
    private static void FlyingCharge(UnitEntityData u,UnitEntityData target) {
        if(Landing(u,target) is not {} p)return;
        u.View.StopMoving();
        u.CombatState.PreventAttacksOfOpporunityNextFrame=true;
        u.Position=p;
        var attack=new UnitAttack(target){IsCharge=true};
        attack.Init(u);
        // The maneuver already paid its full-round cost; this is its delivery, not a new action.
        attack.IgnoreCooldown(null);
        FlyingCommands.Add(attack,target);
        u.Commands.AddToQueueFirst(attack);
    }
    [HarmonyPatch(typeof(UnitAttack),"TriggerAttackRule")]
    private static class FlyingSwap {
        static void Prefix(UnitAttack __instance,out UnitEntityData __state) {
            __state=flyingVictim;flyingVictim=FlyingCommands.TryGetValue(__instance,out var victim)?victim:null;
        }
        static Exception Finalizer(Exception __exception,UnitEntityData __state) {flyingVictim=__state;return __exception;}
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class FlyingDamage {
        static void Postfix(RulePrepareDamage __instance) {
            if(flyingVictim==null || !ReferenceEquals(flyingVictim,__instance.Target) ||
                __instance.ParentRule?.AttackRoll is not { IsHit:true,IsFake:false,RuleAttackWithWeapon:not null } roll ||
                roll.Weapon!=__instance.DamageBundle.Weapon || FlyingHits.TryGetValue(roll,out _))return;
            FlyingHits.Add(roll,new object());
            __instance.Add(new EnergyDamage(new DiceFormula(5,DiceType.D6),0,DamageEnergyType.Fire){CriticalApplied=DamageCritApplyType.None});
        }
    }    private static readonly ConditionalWeakTable<UnitAttack,object> FlashingCommands=new();
    [HarmonyPatch(typeof(UnitAttack),"InitAttacks")]
    private static class FlashingExtraAttack {
        static void Postfix(UnitAttack __instance) {
            if(!FlashingCommands.TryGetValue(__instance,out _) || !__instance.IsAttackFull ||
                __instance.AllAttacks.FirstOrDefault(h=>h.Weapon?.Blueprint.IsMelee==true) is not {} main)return;
            var attacks=__instance.AllAttacks.ToList();
            attacks.Insert(1,new AttackHandInfo(main.Hand,0));
            AccessTools.Field(typeof(UnitAttack),"m_AllAttacks").SetValue(__instance,attacks);
            FlashingCommands.Remove(__instance);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class FlashingPenalty {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(flashing!=null && __instance.Initiator?.Buffs.GetBuff(flashing) is {} buff)
                __instance.AddModifier(-2,buff,ModifierDescriptor.UntypedStackable);
        }
    }    private static bool Branded(UnitEntityData u) => u!=null && WhiteRavenRules.Has(u,brand) &&
        (!WhiteRaven.IsTb || WhiteRaven.OwnTurn(u));
    [HarmonyPatch(typeof(ItemEntityWeapon),"get_AttackRange")]
    private static class BrandReach {
        static void Postfix(ItemEntityWeapon __instance,ref Feet __result) {
            if(__instance.Blueprint.IsMelee && Branded(__instance.Wielder?.Unit))__result+=5.Feet();
        }
    }
    [HarmonyPatch(typeof(RuleCalculateDamage),nameof(RuleCalculateDamage.OnTrigger))]
    private static class BrandDamage {
        [HarmonyPriority(Priority.Last)]
        static void Prefix(RuleCalculateDamage __instance) {
            if(!Branded(__instance.Initiator) || __instance.ParentRule?.AttackRoll is not {IsHit:true,IsFake:false} roll ||
                roll.Weapon?.Blueprint.IsMelee!=true || roll.Weapon!=__instance.DamageBundle.Weapon ||
                __instance.DamageBundle.WeaponDamage is not PhysicalDamage physical)return;
            var fire=new EnergyDamage(new DiceFormula(0,DiceType.Zero),0,DamageEnergyType.Fire);
            fire.CopyFrom(physical);
            __instance.Remove(d=>ReferenceEquals(d,physical));
            __instance.AddUnsafe(fire);
        }
    }    private sealed class PhoenixTurn {internal Vector3 Start; internal bool Fired;}
    private static readonly ConditionalWeakTable<TurnController,PhoenixTurn> PhoenixRounds=new();
    [ThreadStatic] private static UnitAttack phoenixAttack;

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class PhoenixOrigin {
        static void Prefix(TurnController __instance) {
            if(__instance.Rider==null || !Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))return;
            PhoenixRounds.Remove(__instance);
            PhoenixRounds.Add(__instance,new PhoenixTurn {Start=__instance.Rider.Position});
        }
    }

    [HarmonyPatch(typeof(UnitAttack),"TriggerAttackRule")]
    private static class PhoenixScope {
        static void Prefix(UnitAttack __instance,out UnitAttack __state) {
            __state=phoenixAttack;
            phoenixAttack=__instance.IsAttackFull && !__instance.IsCharge?__instance:null;
        }
        static Exception Finalizer(Exception __exception,UnitAttack __state) {phoenixAttack=__state;return __exception;}
    }

    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class PhoenixBurst {
        static void Postfix(RuleAttackWithWeapon __instance) {
            var u=__instance.Initiator;
            if(phoenixAttack?.Executor!=u || u?.IsInCombat!=true || !WhiteRaven.IsTb ||
                __instance.Weapon?.Blueprint.IsMelee!=true || __instance.AttackRoll is not {IsFake:false} ||
                Game.Instance?.TurnBasedCombatController?.CurrentTurn is not {} turn || turn.Rider!=u ||
                Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(turn) ||
                WhiteRaven.Find("dw-phoenix")?.Buff is not {} stance ||
                u.Buffs.GetBuff(stance) is not {IsSuppressed:false} ||
                !PhoenixRounds.TryGetValue(turn,out var memory) || memory.Fired ||
                (memory.Start-u.Position).sqrMagnitude>.0025f || turn.GetTimeMoved(u)>.001f ||
                turn.GetTimeMovedInForceMode(u)>.001f || turn.GetTimeMovedByFiveFootStep(u)>.001f)return;
            memory.Fired=true;
            foreach(var v in Living(u).Where(v=>u.DistanceTo(v)<=u.Corpulence+v.Corpulence+WhiteRavenRules.Ft(5)).ToArray())
                Fire(u,v,null,8,3,0,false);
        }
    }    private static BlueprintBuff Blade(string key,string name,int rank,int pre,int dice) {
        var b=WhiteRaven.NamedStatus(NineSwordsContent.Id(key+".buff"),"Qqyx"+key,name,"近战武器命中附加火焰伤害。");
        NineSwordsContent.Add(Flow,key,name,rank,pre,false,$"迅捷动作。本回合每次近战武器命中附加 {dice}d6＋贤者之剑武道家等级点火焰伤害。各燃刃只取最高；即时制持续 1 轮。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,(u,_,c)=> {
                WhiteRavenRules.Remove(u,b);
                u.Descriptor.AddBuff(b,c,TimeSpan.FromSeconds(6));
            });
        return b;
    }
    private static void Cone(string key,string name,int rank,int pre,int dice) {
        NineSwordsContent.Add(Flow,key,name,rank,pre,false,$"标准动作。向所选方向喷出 30 尺锥形火焰，{dice}d6 火焰伤害，反射减半。会误伤队友。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Point,(u,t,c)=> {
                if(t==null)return;
                var targets=Living(u).Where(v=>NineSwordsAreaPreview.Cone(u,t.Point,v)).ToArray();
                foreach(var v in targets)Fire(u,v,c,rank,dice,0,true);
            },canTarget:(u,t)=>t!=null && (t.Point-u.Position).sqrMagnitude>=0.01f);
    }
    private static IEnumerable<UnitEntityData> Living(UnitEntityData u) =>
        (Game.Instance?.State?.Units?.AsEnumerable()??Enumerable.Empty<UnitEntityData>())
        .Where(v=>v!=u && v?.IsInGame==true && v.View!=null && !v.State.IsDead).GroupBy(v=>v.UniqueId).Select(g=>g.First());
    private static void Blast(UnitEntityData u,MechanicsContext c,Vector3 p,int radius,int rank,int dice,int flat) {
        foreach(var v in Living(u).Where(v=>NineSwordsAreaPreview.Burst(u,v,p,radius)).ToArray())
            Fire(u,v,c,rank,dice,flat,true);
    }
    // Mirrors ContextActionDealDamage's native save-for-half and Evasion branch.
    internal static bool TrySaveHalf(RuleSavingThrow r,UnitEntityData v,MechanicsContext c,out bool half) {
        bool passed=r.IsPassed;
        half=passed || r.ImprovedEvasion;
        if(!passed)return true;
        if(!r.Evasion) {
            if(r.Type is not (SavingThrowType.Fortitude or SavingThrowType.Will))return true;
            if(CrusaderCareerFeatures.Mettle is not {} m || !v.Descriptor.HasFact(m))return true;
            return !CrusaderCareerPolicy.NegatesMettleDamage(true,ReferenceEquals(r.Initiator,v),passed,true,
                !v.State.IsDead&&!v.State.IsUnconscious&&!v.State.HasCondition(UnitCondition.Sleeping),false,false);
        }
        if(c!=null)EventBus.RaiseEvent<IUnitEvasionHandler>(h=>h.HandleEffectEvaded(v,c),true);
        return false;
    }
    internal static void Fire(UnitEntityData u,UnitEntityData v,MechanicsContext c,int rank,int dice,int flat,bool save) {
        bool half=false;
        if(save) {
            var r=new RuleSavingThrow(v,SavingThrowType.Reflex,10+rank+u.Stats.Wisdom.Bonus + MartialStyleFeats.ManeuverSaveBonus(u));
            if(c!=null)c.TriggerRule(r);else Rulebook.Trigger(r);
            if(!TrySaveHalf(r,v,c,out half))return;
        }
        var dmg=new RuleDealDamage(u,v,new EnergyDamage(new DiceFormula(dice,dice==0?DiceType.Zero:DiceType.D6),flat,DamageEnergyType.Fire)){HalfBecauseSavingThrow=half};
        if(c!=null)c.TriggerRule(dmg);else Rulebook.Trigger(dmg);
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Blades {
        [HarmonyPriority(Priority.First)]
        static void Postfix(RulePrepareDamage __instance) {
            if(!WhiteRaven.Available || __instance.ParentRule?.AttackRoll is not { IsHit:true,IsFake:false,RuleAttackWithWeapon:not null } roll ||
                roll.Weapon?.Blueprint.IsMelee!=true || roll.Weapon!=__instance.DamageBundle.Weapon ||
                !ReferenceEquals(roll.Target,__instance.Target) || Added.TryGetValue(roll,out _))return;
            var u=__instance.Initiator;
            var b=u.Buffs.GetBuff(inferno)??u.Buffs.GetBuff(searing);
            int n=b?.Blueprint==inferno?3:b?.Blueprint==searing?2:0;
            // Low-rank burning blade is in SwordsageStarterContent. Keep only highest from its family.
            if(n>0) {
                var lower=WhiteRaven.Find("ss-burning");
                if(lower!=null) foreach(var f in u.Buffs.Enumerable.Where(f=>f.Blueprint.AssetGuid.ToString()==NineSwordsContent.Id("ss.burning")).ToArray()) f.Remove();
            }
            var stance=u.Buffs.GetBuff(WhiteRaven.Find("dw-assault")?.Buff);
            if(n==0 && stance==null)return;
            Added.Add(roll,new object());
            if(n>0)__instance.Add(new EnergyDamage(new DiceFormula(n,DiceType.D6),MartialSourceDispatch.Initiator(u,MartialTrack.Swordsage),DamageEnergyType.Fire){SourceFact=b,CriticalApplied=DamageCritApplyType.None});
            if(stance!=null)__instance.Add(new EnergyDamage(new DiceFormula(1,DiceType.D6),0,DamageEnergyType.Fire){SourceFact=stance,CriticalApplied=DamageCritApplyType.None});
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class Cloak {
        static void Postfix(RuleAttackWithWeapon __instance) {
            var a=__instance.Initiator;var d=__instance.Target;
            if(__instance.AttackRoll is not {IsHit:true,IsFake:false} || a?.IsEnemy(d)!=true ||
                !WhiteRavenRules.Has(d,WhiteRaven.Find("dw-cloak")?.Buff) ||
                __instance.Weapon?.Blueprint.IsMelee!=true || __instance.Weapon.AttackRange.Meters>WhiteRavenRules.Ft(5)+.02f ||
                a.DistanceTo(d)>a.Corpulence+d.Corpulence+WhiteRavenRules.Ft(5))return;
            Fire(d,a,null,3,0,5,false);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.End))]
    private static class EndBlade {
        static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal)return;
            if(!WhiteRaven.IsTb || !Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))return;
            WhiteRavenRules.Remove(__instance.Rider,searing);WhiteRavenRules.Remove(__instance.Rider,inferno);WhiteRavenRules.Remove(__instance.Rider,flashing);WhiteRavenRules.Remove(__instance.Rider,brand);
        }
    }
}

[TypeId("0aeb886480a24fbc83077826b08a51a4")]
public sealed class DesertWindLingering : UnitBuffComponentDelegate<DesertWindLingering.Memory>,ITickEachRound {
    public sealed class Memory { [Newtonsoft.Json.JsonProperty] public int Ticks; }
    public void OnNewRound() {
        if(Owner.State.IsDead || ++Data.Ticks>3){Buff.Remove();return;}
        if(!Buff.IsSuppressed && Buff.Context?.MaybeCaster is {} caster)
            DesertWindContent.Fire(caster,Owner,Buff.Context,5,2,0,false);
        if(Data.Ticks>=3)Buff.Remove();
    }
}
[TypeId("0aeb886480a24fbc83077826b08a51a5")]
public sealed class DesertWindBlessing : UnitBuffComponentDelegate, ITickEachRound {
    public override void OnActivate()=>Refresh();
    public override void OnDeactivate()=>Clear();
    public void OnNewRound()=>Refresh();
    private void Clear() {
        if(DesertWindContent.Blessings==null)return;
        foreach(var tier in DesertWindContent.Blessings)WhiteRavenRules.Remove(Owner,tier);
    }
    private void Refresh() {
        if(DesertWindContent.Blessings is not {} tiers)return;
        int rank=Owner.Stats.SkillMobility.BaseValue;
        var wanted = rank>=16?tiers[3]:rank>=11?tiers[2]:rank>=6?tiers[1]:rank>=1?tiers[0]:null;
        foreach(var tier in tiers)if(tier!=wanted)WhiteRavenRules.Remove(Owner,tier);
        if(wanted!=null && !Owner.Buffs.HasFact(wanted))
            Owner.Descriptor.AddBuff(wanted,Buff.Context,null);
    }
}