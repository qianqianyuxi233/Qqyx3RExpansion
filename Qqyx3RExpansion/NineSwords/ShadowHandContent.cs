using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.RuleSystem.Rules.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers;
using Kingmaker.Controllers.Combat;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.PubSubSystem;
using Kingmaker.Enums.Damage;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal static class ShadowHandContent {
    private sealed class BladeRoll { public bool Extra; public bool Applied; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RuleAttackWithWeapon,BladeRoll> BladeAttacks=new();
    const string Island="shIsland", Moth="shMoth";
    internal static BlueprintBuff SkyFlying;
    static BlueprintBuff childCover,cloak,veil,flat,paralyze,stun,halt,weak,drainHp;
    static void Add(string key,string name,int rank,int pre,string desc,UnitCommand.CommandType action,NineSwordsTarget target,
        Action<UnitEntityData,TargetWrapper,MechanicsContext> effect,Func<UnitEntityData,TargetWrapper,bool> valid=null) =>
        NineSwordsContent.Add("shadow",key,name,rank,pre,false,desc,action,target,effect,canTarget:valid);
    static readonly UnitCommand.CommandType Std=UnitCommand.CommandType.Standard, Swift=UnitCommand.CommandType.Swift;
    static BlueprintBuff Status(string key,string title,string desc,params BlueprintComponent[] components) {
        var b=WhiteRaven.NamedStatus(NineSwordsContent.Id(key),"QqyxShadow"+key,title,desc);
        var cfg=BuffConfigurator.For(b);
        foreach(var c in components)cfg.AddComponent(c);
        return cfg.Configure();
    }
    static AddCondition Condition(UnitCondition value)=>new(){Condition=value};
    static AddStatBonus Stat(StatType stat,int value)=>new(){Stat=stat,Value=value,Descriptor=ModifierDescriptor.UntypedStackable};
    static void Stance(string key,string name,int rank,int pre,string desc,Action<BlueprintBuff> build) =>
        NineSwordsContent.Add("shadow",key,name,rank,pre,true,desc,Swift,NineSwordsTarget.Self,configureStance:build);
    internal static void Configure(){
        cloak=Status("shCloakBuff","惑影斗篷","获得高等隐形，直至本回合结束。",Condition(UnitCondition.Invisible),Condition(UnitCondition.GreaterInvisibility));
        flat=Status("shFlat","影绞","措手不及，直至自己的下回合开始。",Condition(UnitCondition.LoseDexterityToAC));
        paralyze=Status("shPara","死亡之手","麻痹。",Condition(UnitCondition.Paralyzed));
        stun=Status("shStun","影索","眩晕。",Condition(UnitCondition.Stunned));
        veil=Status("shVeil","蔽影幕","近战与远程攻击有 50% 失手率。");
        halt=Status("shHalt","五影蚀冰：双腿","不能移动。",Condition(UnitCondition.CantMove));
        weak=Status("shWeak","五影蚀冰：双臂","攻击与专注检定受到 −6 减值。",Stat(StatType.AdditionalAttackBonus,-6));
        drainHp=Status("shDrainHp","蚀能影击","由汲取的负向等级获得临时生命。",
            new TemporaryHitPointsFromAbilityValue { Value=new ContextValue { ValueType=ContextValueType.Shared, ValueShared=AbilitySharedValue.StatBonus },
                Descriptor=ModifierDescriptor.UntypedStackable },new ShadowEndCombatBuff());
        childCover=Status("shChildCover","影之子","本回合主动移动达 10 尺，获得隐蔽。");
        Stance("shChild","影之子",1,0,"回合制战斗中，主动移动累计 10 尺即获得 20% 隐蔽，直至下回合开始。传送及强制位移不计入。",null);
        Stance(Island,"刃之孤岛",1,0,"使用者对已被夹击的目标进行近战攻击时，额外获得 +2 命中。",null);
        Stance("shAssassin","刺客步法",3,1,"偷袭伤害增加 2d6。",b=>BuffConfigurator.For(b).AddComponent(Stat(StatType.SneakAttack,2)).Configure());
        Stance("shSpider","蛛行之舞",3,0,"移速提高 20 尺。",b=>BuffConfigurator.For(b).AddComponent(Stat(StatType.Speed,20)).Configure());
        Stance(Moth,"踏蛾步",5,2,"获得游戏内飞行状态，移速变为 20 尺。",b=>BuffConfigurator.For(b).AddMechanicsFeature(AddMechanicsFeature.MechanicsFeatureType.Flying).AddComponent(new ShadowMothSpeed()).Configure());
        SkyFlying=Status("shSkyFlying","凌空平衡","保持一只空手时获得飞行状态，移速不变。");
        BuffConfigurator.For(SkyFlying).AddMechanicsFeature(AddMechanicsFeature.MechanicsFeatureType.Flying).Configure();
        var drift=AbilityConfigurator.New("QqyxShadowSkyStep",NineSwordsContent.Id("shSkyStep.ability"))
            .SetDisplayName(WhiteRaven.L("shSkyStep","凌空越障"))
            .SetDescription(WhiteRaven.L("shSkyStep.desc","移动动作。在凌空平衡步法下，留出一只空手，可以移至距离不超过自身当前移速的可见地面。不可穿过阻断视线的障碍，且不增加额外动作。"))
            .SetIcon(NineSwordsArt.Get("skyStep"))
            .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(UnitCommand.CommandType.Move).SetRange(AbilityRange.Long)
            .SetCanTargetPoint(true).SetCanTargetEnemies(false).SetCanTargetSelf(false)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new ShadowSkyRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[]{new ShadowSkyTraverse()} } })
            .Configure();
        Stance("shSky","凌空平衡",8,3,"留出一只空手时获得飞行状态，保持原移速，并可用一个移动动作凌空越障。",b=>
            BuffConfigurator.For(b).AddFacts(new List<Blueprint<BlueprintUnitFactReference>> { drift.AssetGuid.ToString() })
                .AddComponent(new ShadowSkyHands()).Configure());
        Add("shCloak","惑影斗篷",2,0,"迅捷动作。获得高等隐形，直到本回合结束。",Swift,NineSwordsTarget.Self,(u,_,c)=>Apply(cloak,u,u,c));
        Teleport("shJaunt","影遁",2,Std,"标准");
        Teleport("shStride","影步",5,UnitCommand.CommandType.Move,"移动");
        Teleport("shBlink","影闪",7,Swift,"迅捷");
        StatStrike("shDrain","汲取活力",2,1,StatType.Constitution,2,0);
        StatStrike("shStrength","蚀力击",3,1,StatType.Strength,4,2);
        StatStrike("shBlood","放血击",5,2,StatType.Constitution,4,2);
        Add("shBlade","影刃术",1,0,"标准动作。一次近战攻击掷两次 d20；若低骰能够命中，则用低骰且额外造成 1d6 寒冷伤害，否则取高骰。同点时命中也附加寒冷伤害。",Std,NineSwordsTarget.Enemy,(u,t,c)=>{
            var w=u.Body.PrimaryHand.Weapon??u.Body.EmptyHandWeapon;
            var attack=new RuleAttackWithWeapon(u,t.Unit,w,0);
            BladeAttacks.Add(attack,new BladeRoll());
            c.TriggerRule(attack);
        });
        Hit("shObscure","蔽影幕",4,2,"命中后额外造成 5d6 伤害；强韧失败还会使目标的近战及远程攻击有 50% 失手率，持续 1 轮。",5,(u,t,c)=>{if(!Save(u,t,4,c))Apply(veil,u,t,c);});
        Add("shDeathDark","暗中之死",7,0,"标准动作。攻击措手不及的敌人；命中且目标不免疫重击时额外造成 15d6 伤害，强韧成功仅受 5d6。",
            Std,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,0,a=>{
                if(!a.AttackRoll.ImmuneToCriticalHit&&!a.Target.State.IsDead)Damage(u,a.Target,c,Save(u,a.Target,7,c)?5:15);
            }),(u,t)=>IsFlat(u,t?.Unit));
        Hit("shEnervate","蚀能影击",8,3,"命中后强韧失败会获得 1d4 个负向等级，持续 24 小时；每施加一级，你获得 5 点临时生命，直至战斗结束。",0,(u,t,c)=>{
            if(Save(u,t,8,c))return;
            var drain=c.TriggerRule(new RuleDrainEnergy(u,t,EnergyDrainType.Temporary,TimeSpan.FromHours(24),new DiceFormula(1,DiceType.D4),0){ParentContext=c});
            if(drain.Result>0) {
                WhiteRavenRules.Remove(u,drainHp);
                var previous=c[AbilitySharedValue.StatBonus];
                c[AbilitySharedValue.StatBonus]=drain.Result*5;
                try {u.Descriptor.AddBuff(drainHp,c,null);}
                finally {c[AbilitySharedValue.StatBonus]=previous;}
            }
        });
        Hit("shFive","五影蚀冰击",9,5,"命中附加 15d6 伤害，并随机蚀伤双腿、双臂或心脏；强韧成功将主要属性伤害减半并取消附加效果。",15,Five);
        Add("shGhost","鬼刃",6,3,"标准动作。进行一次近战攻击，目标只对这一次攻击视为措手不及。",Std,NineSwordsTarget.Enemy,(u,t,c)=>{
            var w=u.Body.PrimaryHand.Weapon??u.Body.EmptyHandWeapon;
            c.TriggerRule(new RuleAttackWithWeapon(u,t.Unit,w,0){ForceFlatFooted=true});
        });
        Add("shDeathHand","死亡之手",4,0,"标准动作。只可对措手不及的近旁敌人使用；近战接触命中后，强韧失败则麻痹 1d3 轮。",Std,NineSwordsTarget.Enemy,(u,t,c)=>{
            var w=u.Body.PrimaryHand.Weapon??u.Body.EmptyHandWeapon;
            var roll=c.TriggerRule(new RuleAttackRoll(u,t.Unit,w,0){AttackType=AttackType.Touch});
            if(roll.IsHit&&!Save(u,t.Unit,4,c))Apply(paralyze,u,t.Unit,c,(RulebookEvent.Dice.D6+1)/2);
        },(u,t)=>IsFlat(u,t?.Unit)&&u.DistanceTo(t.Unit)<=WhiteRavenRules.Ft(5)+u.Corpulence+t.Unit.Corpulence);
        Touch("shGarrote","影绞",3,5,false);
        Touch("shNoose","影索",6,8,true);
    }
    static void Teleport(string key,string name,int rank,UnitCommand.CommandType action,string label) =>
        Add(key,name,rank,0,label+"动作。传送至 50 尺内可见且未被占据的有效地面。",action,NineSwordsTarget.Point,
            (u,t,_)=>{if(ValidTeleport(u,t)){u.View.StopMoving();u.CombatState.PreventAttacksOfOpporunityNextFrame=true;u.Position=t.Point;}},ValidTeleport);
    internal static bool HasFreeHand(UnitEntityData u) {
        if(u?.Body?.PrimaryHand==null||u.Body.SecondaryHand==null)return false;
        return u.Body.PrimaryHand.MaybeItem==null ||
            (u.Body.SecondaryHand.MaybeItem==null && u.Body.PrimaryHand.MaybeWeapon?.HoldInTwoHands!=true);
    }
    internal static bool CanSky(UnitEntityData u) => HasFreeHand(u) && WhiteRavenRules.Has(u,WhiteRaven.Find("shSky")?.Buff);
    internal static bool ValidSky(UnitEntityData u,TargetWrapper t) =>
        CanSky(u)&&ValidTeleport(u,t,u.Stats.Speed.ModifiedValue);
    internal static void ShiftSky(UnitEntityData u,TargetWrapper t){
        if(!ValidSky(u,t))return;
        u.View.StopMoving();
        u.CombatState.PreventAttacksOfOpporunityNextFrame=true;
        u.Position=t.Point;
    }
    static bool ValidTeleport(UnitEntityData u,TargetWrapper t)=>ValidTeleport(u,t,50);
    static bool ValidTeleport(UnitEntityData u,TargetWrapper t,int feet) {
        if(u?.View==null || !u.State.CanMove || t==null || t.IsUnit || Reactions.QqyxShadowCloakDestination.SaddlePartner(u)!=null)return false;
        var p=t.Point;
        if((p-u.Position).sqrMagnitude>WhiteRavenRules.Ft(feet)*WhiteRavenRules.Ft(feet) || (p-u.Position).sqrMagnitude<=.0025f ||
            !ObstacleAnalyzer.IsPointInsideNavMesh(p) || FogOfWarController.IsInFogOfWar(p) || AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(t))return false;
        // Use the engine's grid walk line as a conservative barrier check.
        if(!Kingmaker.Designers.GameHelper.CheckLOS(u.EyePosition,p+UnityEngine.Vector3.up*.6f))return false;
        return !(Game.Instance?.State?.Units?.Any(o=>o!=null&&o!=u&&o.View!=null&&o.IsInGame&&!o.State.IsDead&&
            (o.Position-p).sqrMagnitude<(o.Corpulence+u.Corpulence)*(o.Corpulence+u.Corpulence))??true);
    }
    static void Hit(string key,string name,int rank,int pre,string desc,int dice,Action<UnitEntityData,UnitEntityData,MechanicsContext> other,
        Func<UnitEntityData,TargetWrapper,bool> valid=null) =>
        Add(key,name,rank,pre,"标准动作。"+desc,Std,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,dice,a=>{
            if(a.Target?.State.IsDead==false)other?.Invoke(u,a.Target,c);
        }),valid);
    static void StatStrike(string key,string name,int rank,int pre,StatType stat,int fail,int pass) =>
        Hit(key,name,rank,pre,$"一次近战攻击；命中后额外造成 {fail} 点{(stat==StatType.Strength?"力量":"体质")}伤害，成功通过强韧豁免时为 {pass} 点。",0,
            (u,t,c)=>StatDamage(u,t,c,stat,Save(u,t,rank,c)?pass:fail));
    static bool IsFlat(UnitEntityData u,UnitEntityData t)=>u!=null&&t!=null&&Rulebook.Trigger(new RuleCheckTargetFlatFooted(u,t)).IsFlatFooted;
    static bool Save(UnitEntityData u,UnitEntityData t,int rank,MechanicsContext c)=>
        c.TriggerRule(new RuleSavingThrow(t,SavingThrowType.Fortitude,10+rank+u.Stats.Wisdom.Bonus + MartialStyleFeats.ManeuverSaveBonus(u)){Reason=c}).IsPassed;
    static void Damage(UnitEntityData u,UnitEntityData t,MechanicsContext c,int dice)=>
        c.TriggerRule(new RuleDealDamage(u,t,new DirectDamage(new DiceFormula(dice,DiceType.D6))){SourceAbility=c.SourceAbility});
    static void StatDamage(UnitEntityData u,UnitEntityData t,MechanicsContext c,StatType stat,int n) {
        if(n>0)c.TriggerRule(new RuleDealStatDamage(u,t,stat,DiceFormula.Zero,n){Reason=c});
    }
    static void Apply(BlueprintBuff b,UnitEntityData u,UnitEntityData t,MechanicsContext c,int rounds=1) {
        WhiteRavenRules.Remove(t,b);
        if(c==null)WhiteRavenRules.Buff(t,b,u,rounds);
        else t.Descriptor.AddBuff(b,c,TimeSpan.FromSeconds(6*rounds));
    }
    static void Five(UnitEntityData u,UnitEntityData t,MechanicsContext c){
        int branch=RulebookEvent.Dice.D20;
        bool saved=Save(u,t,9,c);
        int Attr()=>(RulebookEvent.Dice.D6+RulebookEvent.Dice.D6)/(saved?2:1);
        if(branch<=7 || branch>=15)StatDamage(u,t,c,StatType.Dexterity,Attr());
        if(branch>=8)StatDamage(u,t,c,StatType.Strength,Attr());
        if(saved || t.State.IsDead)return;
        if(branch>=15)StatDamage(u,t,c,StatType.Constitution,Attr());
        else Apply(branch<=7?halt:weak,u,t,c,RulebookEvent.Dice.D6);
    }
    static void Touch(string key,string name,int rank,int dice,bool noose) {
        NineSwordsContent.Add("shadow",key,name,rank,0,false,
            $"标准动作。对 60 尺内{(noose?"措手不及且":"")}存活的敌人做远程接触攻击。命中造成 {dice}d6 伤害，强韧失败则{(noose?"眩晕 1 轮":"措手不及至其下回合")}。",
            Std,NineSwordsTarget.Enemy,(u,t,c)=>{
                var foe=t.Unit;
                var roll=c.TriggerRule(new RuleAttackRoll(u,foe,new Kingmaker.Items.ItemEntityWeapon(BlueprintTool.Get<Kingmaker.Blueprints.Items.Weapons.BlueprintItemWeapon>(ItemWeaponRefs.RayItem.ToString())),0));
                if(!roll.IsHit)return;
                Damage(u,foe,c,dice);
                if(!foe.State.IsDead&&!Save(u,foe,rank,c))Apply(noose?stun:flat,u,foe,c);
            },canTarget:(u,t)=>u?.View!=null&&t?.Unit is {} foe&&foe.View!=null&&!foe.State.IsDead&&u.IsEnemy(foe)&&
                !foe.Descriptor.IsUndead&&!foe.HasFact(BlueprintTool.Get<Kingmaker.Blueprints.Facts.BlueprintUnitFact>("fd389783027d63343b4a5634bd81645f"))&&u.DistanceTo(foe)<=WhiteRavenRules.Ft(60)&&(!noose||IsFlat(u,foe)), rangeOverride:AbilityRange.Long,requiresMelee:false);
    }
    [HarmonyPatch(typeof(RuleAttackRoll),nameof(RuleAttackRoll.OnTrigger))]
    static class BladeDice {
        static readonly System.Reflection.MethodInfo Source=AccessTools.Method(typeof(RulebookEvent.Dice),nameof(RulebookEvent.Dice.GenerateD20));
        static readonly System.Reflection.MethodInfo ChooseMethod=AccessTools.Method(typeof(BladeDice),nameof(Choose));
        static readonly Func<RuleAttackRoll,int,bool> Succeeds=AccessTools.MethodDelegate<Func<RuleAttackRoll,int,bool>>(
            AccessTools.Method(typeof(RuleAttackRoll),"IsSuccessRoll"));
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> codes) {
            bool replaced=false;
            foreach(var c in codes) {
                if(!replaced&&c.Calls(Source)) {
                    replaced=true;
                    var push=new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                    push.labels.AddRange(c.labels); c.labels.Clear();
                    yield return push;
                    c.operand=ChooseMethod;
                }
                yield return c;
            }
        }
        static RuleRollD20 Choose(bool fake,RuleAttackRoll attack) {
            var first=RulebookEvent.Dice.GenerateD20(fake);
            if(fake||attack.RuleAttackWithWeapon==null||!BladeAttacks.TryGetValue(attack.RuleAttackWithWeapon,out var stamp))return first;
            var second=RulebookEvent.Dice.GenerateD20(false);
            var low=first.Result<=second.Result?first:second;
            var high=ReferenceEquals(low,first)?second:first;
            stamp.Extra=low.Result==high.Result||Succeeds(attack,low.Result);
            Main.Log?.Log($"[Nine Swords] Shadow Blade Technique: {first.Result}/{second.Result}, selected {(stamp.Extra?low.Result:high.Result)}");
            return stamp.Extra?low:high;
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    static class BladeCold {
        static void Postfix(RulePrepareDamage __instance) {
            var roll=__instance.ParentRule?.AttackRoll;
            if(roll is not {IsHit:true,IsFake:false,RuleAttackWithWeapon:not null}||
                __instance.DamageBundle.Weapon!=roll.Weapon||roll.Target!=__instance.Target||
                !BladeAttacks.TryGetValue(roll.RuleAttackWithWeapon,out var stamp)||!stamp.Extra||stamp.Applied)return;
            stamp.Applied=true;
            __instance.Add(new EnergyDamage(new DiceFormula(1,DiceType.D6),0,DamageEnergyType.Cold){CriticalApplied=DamageCritApplyType.None});
        }
    }
    [HarmonyPatch(typeof(UnitPartConcealment),nameof(UnitPartConcealment.Calculate),typeof(UnitEntityData),typeof(UnitEntityData),typeof(bool))]
    static class VeilMiss {
        static void Postfix(UnitEntityData initiator,UnitEntityData target,ref Concealment __result) {
            if(initiator!=null&&target!=null&&initiator.IsEnemy(target)&&WhiteRavenRules.Has(initiator,veil))__result=Concealment.Total;
            if(__result<Concealment.Partial&&WhiteRavenRules.Has(target,childCover)&&WhiteRavenRules.Has(target,WhiteRaven.Find("shChild")?.Buff))__result=Concealment.Partial;
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    static class IslandBonus {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll r || r.Weapon?.Blueprint.IsMelee!=true ||
               r.Target?.CombatState.IsFlanked!=true)return;
            var stance=WhiteRaven.Find(Island)?.Buff;
            if(stance!=null && r.Initiator.Buffs.GetBuff(stance) is {} source)
                __instance.AddModifier(2,source,ModifierDescriptor.UntypedStackable);
        }
    }
    private sealed class ChildWalk { public TurnController Turn; public float Distance; public bool Earned; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData,ChildWalk> ChildWalks=new();
    [HarmonyPatch(typeof(UnitMovementAgent),nameof(UnitMovementAgent.TickMovement))]
    static class ChildMotion {
        static void Prefix(UnitMovementAgent __instance,out UnityEngine.Vector3 __state)=>__state=__instance.transform.position;
        static void Postfix(UnitMovementAgent __instance,UnityEngine.Vector3 __state,UnityEngine.Vector3 __result) {
            var u=__instance.Unit?.EntityData;
            if(!WhiteRaven.IsTb || u==null || !WhiteRaven.OwnTurn(u) ||
                Game.Instance.TurnBasedCombatController.CurrentTurn is not {} turn || Reactions.ReactionRuntime.IsControlTurn(turn) ||
                !WhiteRavenRules.Has(u,WhiteRaven.Find("shChild")?.Buff) ||
                u.Commands.GetCommand(UnitCommand.CommandType.Move) is not Kingmaker.UnitLogic.Commands.UnitMoveTo { IsRunning:true })return;
            var walk=ChildWalks.GetOrCreateValue(u);
            if(walk.Turn!=turn){walk.Turn=turn;walk.Distance=0;walk.Earned=false;}
            if(walk.Earned)return;
            var delta=__result-__state;delta.y=0;
            walk.Distance+=delta.magnitude;
            if(walk.Distance+.01f<WhiteRavenRules.Ft(10))return;
            walk.Earned=true;
            WhiteRavenRules.Buff(u,childCover,u,1);
        }
    }
    [HarmonyPatch(typeof(RuleCheckConcentration),nameof(RuleCheckConcentration.OnTrigger))]
    static class WeakConcentration {
        static void Prefix(RuleCheckConcentration __instance) {
            if(weak!=null && __instance.Initiator?.Buffs.GetBuff(weak) is {} b)
                __instance.AddModifier(-6,b,ModifierDescriptor.Penalty);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Start))]
    static class Start {
        static void Postfix(TurnController __instance){
            if(WhiteRaven.IsTb&&Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance)){WhiteRavenRules.Remove(__instance.Rider,flat);WhiteRavenRules.Remove(__instance.Rider,childCover);if(__instance.Rider!=null)ChildWalks.Remove(__instance.Rider);}
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.End))]
    static class End {
        static void Prefix(TurnController __instance,out UnitEntityData __state)=>__state=WhiteRaven.IsTb&&Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance)?__instance.Rider:null;
        static void Postfix(UnitEntityData __state,bool __runOriginal){if(__runOriginal)WhiteRavenRules.Remove(__state,cloak);}
    }
}

[TypeId("77ab3d70df5d4a43ac4995720575bb0f")]
public sealed class ShadowMothSpeed : UnitFactComponentDelegate {
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData, HashSet<object>> Active=new();
    internal static bool On(UnitEntityData u)=>u!=null&&Active.TryGetValue(u,out var set)&&set.Count>0;
    public override void OnTurnOn(){if(Owner!=null&&Active.GetOrCreateValue(Owner).Add(Fact))Owner.Stats.Speed.UpdateValue();}
    public override void OnTurnOff(){if(Owner!=null&&Active.TryGetValue(Owner,out var set)&&set.Remove(Fact))Owner.Stats.Speed.UpdateValue();}
    [HarmonyPatch(typeof(ModifiableValueSpeed),"OnUpdate")]
    static class Cap {
        static readonly AccessTools.FieldRef<ModifiableValue,int> Value=AccessTools.FieldRefAccess<ModifiableValue,int>("<ModifiedValue>k__BackingField");
        static void Postfix(ModifiableValueSpeed __instance){if(On(__instance.Owner?.Unit))Value(__instance)=20;}
    }
}

[TypeId("e1bb8755f50244d59192f3e68ca1808a")]
public sealed class ShadowEndCombatBuff : UnitBuffComponentDelegate, IUnitCombatHandler {
    public void HandleUnitJoinCombat(UnitEntityData unit){}
    public void HandleUnitLeaveCombat(UnitEntityData unit){if(Owner==unit)Buff.Remove();}
}

[TypeId("7592e84947a22947a23a6b88ff83a906")]
public sealed class ShadowSkyRestriction : BlueprintComponent,IAbilityRestriction,IAbilityTargetRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData a)=>ShadowHandContent.CanSky(a?.Caster?.Unit);
    public string GetAbilityRestrictionUIText()=>"需维持凌空平衡，并留出一只空手。";
    public bool IsTargetRestrictionPassed(UnitEntityData c,TargetWrapper t)=>ShadowHandContent.ValidSky(c,t);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData c, TargetWrapper t)=>"目标必须是当前移速内可见、无阻挡且可站立的地面。";
}
[TypeId("7592e84947a22947a23a6b88ff83a907")]
public sealed class ShadowSkyTraverse : Kingmaker.UnitLogic.Mechanics.Actions.ContextAction {
    public override string GetCaption()=>"Shadow Hand: Balance on the Sky move action";
    public override void RunAction()=>ShadowHandContent.ShiftSky(Context?.MaybeCaster,Target);
}
[TypeId("7592e84947a22947a23a6b88ff83a908")]
public sealed class ShadowSkyHands : UnitBuffComponentDelegate,IUnitEquipmentHandler,IUnitActiveEquipmentSetHandler {
    private void Refresh() {
        if(Owner==null||ShadowHandContent.SkyFlying==null)return;
        bool want=ShadowHandContent.HasFreeHand(Owner);
        var flying=Owner.Buffs.GetBuff(ShadowHandContent.SkyFlying);
        if(want && flying==null)Owner.Descriptor.AddBuff(ShadowHandContent.SkyFlying,Buff.Context,null);
        if(!want && flying!=null)flying.Remove();
    }
    public override void OnTurnOn()=>Refresh();
    public override void OnTurnOff()=>WhiteRavenRules.Remove(Owner,ShadowHandContent.SkyFlying);
    public void HandleEquipmentSlotUpdated(ItemSlot slot,ItemEntity previousItem)=>Refresh();
    public void HandleUnitChangeActiveEquipmentSet(UnitDescriptor unit){if(Owner?.Descriptor==unit)Refresh();}
}