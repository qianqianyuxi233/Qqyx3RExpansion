using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker;
using Newtonsoft.Json;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.View;
using UnityEngine;
using Kingmaker.Armies.TacticalCombat;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.Utility;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;

namespace Qqyx3RExpansion.NineSwords;

internal static class DevotedSpiritRemaining {
    private sealed class Marker {
        internal int Dice;
        internal DiceType Die;
        internal int Damage;
    }
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,Marker> Attacks = new();
    private static readonly ConditionalWeakTable<RulePrepareDamage,object> Prepared = new();
    private static BlueprintBuff entangled, shaken, castigated, rebuke, provoked;
    [ThreadStatic] private static bool inRebuke;
    internal static bool Different(UnitEntityData u,UnitEntityData t) =>
        t!=null && u.IsEnemy(t) && t.Descriptor.Alignment.ValueRaw!=u.Descriptor.Alignment.ValueRaw;
    private static bool Active(UnitEntityData u,string key)=>WhiteRavenRules.Has(u,WhiteRaven.Find(key)?.Buff);
    private static BlueprintBuff Status(string key,string name,string desc)=>WhiteRaven.NamedStatus(
        NineSwordsContent.Id(key),"QqyxNineSwords"+key,name,desc);
    internal static void Configure(){
        entangled=Status("DevotedSlow","缚足之刃","移速降低 20 尺。");
        BuffConfigurator.For(entangled).AddComponent(new AddStatBonus {Stat=StatType.Speed,Descriptor=ModifierDescriptor.Penalty,Value=-20}).Configure();
        castigated=Status("DevotedCastigated","斥罚","命中降低 2。");
        BuffConfigurator.For(castigated).AddComponent(new AddStatBonus {Stat=StatType.AdditionalAttackBonus,Descriptor=ModifierDescriptor.Penalty,Value=-2}).Configure();

        Add("devotedRevitalize","振元打击",3,1,"近战命中阵营不同的敌人，治疗 10 尺内自己或一名队友 3d6 ＋武道家等级（加值最多 10）。",
            (u,t,c)=>HealStrike(u,t,c,10,false));
        Add("devotedRally","集结打击",6,2,"近战命中阵营不同的敌人，你和 30 尺内队友恢复 3d6 ＋武道家等级（加值最多 15）。",
            (u,t,c)=>HealStrike(u,t,c,15,true));
        Add("devotedSurge","神力涌击",4,1,"一次近战攻击，命中额外造成 8d8 伤害。",
            (u,t,c)=>Attack(u,t,c,8,DiceType.D8));
        Add("devotedEntangle","缚足之刃",4,1,"近战命中附加 2d6 伤害，且目标移速 −20 尺。不会令飞行单位跌落。",
            (u,t,c)=> {if(Attack(u,t,c,2,DiceType.D6)!=null && !t.State.IsDead)WhiteRavenRules.Buff(t,entangled,u,1);});
        Add("devotedDaunting","震慑之击",5,1,"近战命中后目标需通过意志豁免，DC 等于此击造成的伤害，否则战栗 1 分钟。",
            (u,t,c)=> {
                if(Attack(u,t,c,0,DiceType.D6) is not {} attack || t.State.IsDead || !Attacks.TryGetValue(attack,out var mark)||mark.Damage<=0)return;
                if(!Save(u,t,c,SavingThrowType.Will,mark.Damage))WhiteRavenRules.Buff(t,shaken,u,10);
            });
        Add("devotedCastigate","斥罚之击",7,2,"近战命中阵营不同的敌人时，主目标额外 8d6 伤害，强韧失败命中 −2。其 30 尺内的其他敌人额外 5d6 伤害并受同一减值，强韧成功半伤并免减值；减值持续 1 分钟。",
            (u,t,c)=>Castigate(u,t,c));
        Stance("devotedTriumph","凯旋光环",6,2,"你或 10 尺内盟友近战命中邪恶敌人时，你和参与配对的一名盟友各回复 4 点生命。");
        Charge("devotedDoom","末日冲锋",AlignmentComponent.Evil,"需邪恶阵营。对善良目标冲锋附加 6d6，命中获得 DR 10/— 至下回合。");
        Charge("devotedLaw","律法载体",AlignmentComponent.Lawful,"需守序阵营。对混乱目标冲锋额外命中 +8、伤害 4d6；命中获得 AC 和豁免 +5 至下回合。");
        Charge("devotedRadiant","辉耀冲锋",AlignmentComponent.Good,"需善良阵营。对邪恶目标冲锋附加 6d6，命中获得 DR 10/— 至下回合。");
        Charge("devotedChaos","混沌奔流",AlignmentComponent.Chaotic,"需混乱阵营。对守序目标冲锋额外命中 +8、伤害 4d6；命中获得全隐蔽至下回合。");
        Add("devotedRighteous","正气复苏斩",9,3,"近战命中阵营不同的敌人，使 10 尺内你或一名队友获得按人物等级计算的医疗术效果。",
            (u,t,c)=>Righteous(u,t,c));
        rebuke=Status("DevotedRebukeOwner","防御责难","近战命中为敌人附上防御责难。");
        provoked=Status("DevotedRebukeEnemy","受到防御责难","用近战攻击标记者之外的目标时，将引发标记者的借机攻击。");
        provoked.Stacking=Kingmaker.UnitLogic.Buffs.Blueprints.StackingType.Stack;
        NineSwordsContent.Add("devoted","devotedRebuke","防御责难",3,1,false,"迅捷动作。你本轮近战命中的敌人若攻击别人，会引发你正常的借机攻击；每次近战分别判定。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,(u,_,_)=>WhiteRavenRules.Buff(u,rebuke,u,1));
        surgeExposed=WhiteRaven.NamedStatus(NineSwordsContent.Id("devotedSurgeExposed"),"QqyxDevotedSurgeExposed","高等神力涌击：破绽","失去敏捷防御。",UnitCondition.LoseDexterityToAC);
        Add("devotedGreaterSurge","高等神力涌击",8,2,"整轮动作，近战命中附加 6d8；在九剑页面选付体伤（至多武道家等级，且不得降至 0）。每实付 1 体质伤害本击额外命中 +1、伤害 +2d8。用后自己措手不及至下一回合。",
            GreaterSurge,true);
        ConfigureLate();
        ConfigureAuras();
        NineSwordsContent.Add("devoted","devotedImmortal","不朽刚毅",8,3,true,"伤害本要令你达到 0 或负生命时，作强韧豁免，DC 等于预期负生命的绝对值；成功保留 1 点生命。每次进入步法最多尝试三次。不能防无伤害即死、石化、麻痹或无助时的攻击。",UnitCommand.CommandType.Swift,NineSwordsTarget.Self,canUse:_=>CrusaderResolve.DamageHookInstalled,canLearn:_=>CrusaderResolve.DamageHookInstalled,configureStance:b=>BuffConfigurator.For(b).AddComponent(new DevotedImmortalCounter()).Configure());
        Stance("devotedTyranny","暴政光环",6,2,"正常回合结束时，步法页中自愿且处于 10 尺内的可控同伴各受 2 点伤害；每位实际损失生命的同伴让你回复 1 点；不选宠物和召唤物，也不会让同伴降到 0。默认无人参加，重新加载存档后需要重新选择。");
        Stance("devotedThicket","剑刃荆棘",3,1,"已被你威胁的敌人在实际走动时引发你的借机攻击，包括短移；仍遵守原生借机免疫、灵巧规避和次数限制。");
    }
    private static void Add(string key,string name,int rank,int pre,string desc,Action<UnitEntityData,UnitEntityData,MechanicsContext> effect,bool full=false) =>
        NineSwordsContent.Add("devoted",key,name,rank,pre,false,desc,UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>effect(u,t?.Unit,c),fullRound:full);
    private static void Stance(string key,string name,int rank,int pre,string desc) =>
        NineSwordsContent.Add("devoted",key,name,rank,pre,true,desc,UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
    private sealed class Cost { internal int Value; }
    private static readonly ConditionalWeakTable<UnitEntityData,Cost> Costs=new();
    private static BlueprintBuff surgeExposed;
    internal static int SurgeMaxCost(UnitEntityData u)=>u==null?0:Math.Max(0,
        Math.Min(MartialSourceDispatch.Initiator(u,MartialTrack.Crusader),Math.Min(u.Stats.Constitution.ModifiedValue,u.Stats.Constitution.ModifiedValueRaw)-1));
    internal static int SurgeCost(UnitEntityData u)=>u!=null&&Costs.TryGetValue(u,out var cost)
        ? Math.Max(0,Math.Min(cost.Value,SurgeMaxCost(u))):0;
    internal static void SetSurgeCost(UnitEntityData u,int cost){if(u!=null)Costs.GetOrCreateValue(u).Value=Math.Max(0,Math.Min(cost,SurgeMaxCost(u)));}
    private static void GreaterSurge(UnitEntityData u,UnitEntityData t,MechanicsContext c){
        int cost=SurgeCost(u), paid=0;
        if(cost>0){
            var damage=new RuleDealStatDamage(u,u,StatType.Constitution,DiceFormula.Zero,cost){MinStatScoreAfterDamage=Math.Max(1,u.Stats.Constitution.ModifiedValue-cost)};
            if(c!=null)c.TriggerRule(damage);else Rulebook.Trigger(damage);
            paid=Math.Max(0,damage.Result);
        }
        if(!u.State.IsDead && u.State.CanAct)Attack(u,t,c,6+2*paid,DiceType.D8,paid);
        if(!u.State.IsDead)WhiteRavenRules.Buff(u,surgeExposed,u,1);
    }
    private static bool Save(UnitEntityData u,UnitEntityData t,MechanicsContext c,SavingThrowType type,int dc){
        var save=new RuleSavingThrow(t,type,dc + MartialStyleFeats.ManeuverSaveBonus(u));
        if(c!=null)c.TriggerRule(save);else Rulebook.Trigger(save);
        return save.IsPassed;
    }
    private static RuleAttackWithWeapon Attack(UnitEntityData u,UnitEntityData t,MechanicsContext c,int dice,DiceType die,int attackBonus=0){
        var weapon=u.Body.PrimaryHand.Weapon??u.Body.EmptyHandWeapon;
        if(t?.IsInGame!=true||t.State.IsDead||!u.IsEnemy(t)||weapon?.Blueprint.IsMelee!=true)return null;
        var attack=new RuleAttackWithWeapon(u,t,weapon,-attackBonus); // Divine Surge grants a bonus; the native parameter is a penalty.
        Attacks.Add(attack,new Marker{Dice=dice,Die=die});
        if(c!=null)c.TriggerRule(attack);else Rulebook.Trigger(attack);
        return attack.AttackRoll is {IsHit:true,IsFake:false}?attack:null;
    }
    private static bool Near(UnitEntityData u,UnitEntityData t,int ft)=>u==t||u.DistanceTo(t)<=WhiteRavenRules.Ft(ft);
    internal static IEnumerable<UnitEntityData> Allies(UnitEntityData u,int ft) =>
        DevotedSpiritContent.Team(u).Where(t=>!t.Descriptor.IsUndead&&Near(u,t,ft));
    private static void HealStrike(UnitEntityData u,UnitEntityData t,MechanicsContext c,int cap,bool group){
        if(Attack(u,t,c,0,DiceType.D6)==null||!Different(u,t))return;
        int bonus=Math.Min(cap,MartialSourceDispatch.Initiator(u,MartialTrack.Crusader));
        foreach(var x in (group?Allies(u,30):new[]{DevotedSpiritContent.HealTarget(u,10)}).Where(x=>x!=null))
            Rulebook.Trigger(new RuleHealDamage(u,x,new DiceFormula(3,DiceType.D6),bonus));
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class AddDamage {
        static void Prefix(RulePrepareDamage __instance){
            var parent=__instance.ParentRule;
            var roll=parent?.AttackRoll;
            if(roll?.RuleAttackWithWeapon is not {} attack ||parent.Reason?.Rule!=attack||!roll.IsHit||

                __instance.DamageBundle.FirstOrDefault() is not BaseDamage baseDamage||Prepared.TryGetValue(__instance,out _))return;
            Prepared.Add(__instance,new object());
            var chargeDice=WhiteRavenChargeHooks.DevotedDice(attack); if(chargeDice>0)__instance.Add(baseDamage.CreateTypeDescription().CreateDamage(new DiceFormula(chargeDice,DiceType.D6),0)); if(Attacks.TryGetValue(attack,out var mark)&&mark.Dice>0)__instance.Add(baseDamage.CreateTypeDescription().CreateDamage(new DiceFormula(mark.Dice,mark.Die),0));
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class Triumph {
        static void Prefix(RuleAttackWithWeapon __instance){
            var enemy=__instance.Initiator;var target=__instance.Target;
            if(inRebuke||!WhiteRaven.Available||enemy?.IsInCombat!=true||target==null||
                __instance.Weapon?.Blueprint.IsMelee!=true||!enemy.IsEnemy(target)||provoked==null)return;
            inRebuke=true;
            try{
                foreach(var owner in enemy.Buffs.Enumerable.Where(x=>x.Blueprint==provoked).Select(x=>x.Context?.MaybeCaster)
                    .Where(x=>x!=null&&x!=target&&x.State.CanAct&&x.IsEnemy(enemy)&&WhiteRavenRules.Has(x,rebuke)
                        &&WhiteRavenRules.Threatens(x,enemy)).Distinct().ToArray())
                    owner.CombatState.AttackOfOpportunity(enemy);
            }finally{inRebuke=false;}
        }
        static void Postfix(RuleAttackWithWeapon __instance){
            var actor=__instance.Initiator;var foe=__instance.Target;
            if(!WhiteRaven.Available||actor?.IsInCombat!=true||foe==null||!actor.IsEnemy(foe)||
                __instance.Weapon?.Blueprint.IsMelee!=true||__instance.AttackRoll is not {IsHit:true,IsFake:false})return;
            if(rebuke!=null && provoked!=null && WhiteRavenRules.Has(actor,rebuke) && !foe.State.IsDead && !foe.Buffs.Enumerable.Any(x=>x.Blueprint==provoked&&x.Context?.MaybeCaster==actor))foe.Buffs.AddBuff(provoked,actor,TimeSpan.FromSeconds(6));
            if(!foe.Descriptor.Alignment.ValueRaw.HasComponent(AlignmentComponent.Evil))return;
            var owner=Active(actor,"devotedTriumph")?actor:Allies(actor,10).FirstOrDefault(x=>Active(x,"devotedTriumph"));
            if(owner==null)return;
            var friend=owner!=actor?actor:Allies(owner,10).Where(x=>x!=owner&&x.HPLeft<x.MaxHP).OrderBy(x=>x.HPLeft).FirstOrDefault();
            if(!owner.Descriptor.IsUndead)Rulebook.Trigger(new RuleHealDamage(owner,owner,4));
            if(friend!=null&&!friend.Descriptor.IsUndead)Rulebook.Trigger(new RuleHealDamage(owner,friend,4));
        }
    }
    internal static bool IsCharge(string key)=>key is "devotedDoom" or "devotedLaw" or "devotedRadiant" or "devotedChaos";
    internal static bool AlignmentRequirement(UnitEntityData unit,string key)=>!IsCharge(key)||
        unit?.Descriptor.Alignment.ValueRaw.HasComponent(key switch{
            "devotedDoom"=>AlignmentComponent.Evil,"devotedLaw"=>AlignmentComponent.Lawful,
            "devotedRadiant"=>AlignmentComponent.Good,_=>AlignmentComponent.Chaotic})==true;
    internal static bool ChargeMatches(string key,UnitEntityData target) =>
        target!=null&&target.Descriptor.Alignment.ValueRaw.HasComponent(key switch{
            "devotedDoom"=>AlignmentComponent.Good,"devotedLaw"=>AlignmentComponent.Chaotic,
            "devotedRadiant"=>AlignmentComponent.Evil,_=>AlignmentComponent.Lawful});
    private static BlueprintBuff protection, lawful, chaotic;
    private static void Charge(string key,string name,AlignmentComponent requirement,string desc)=>
        NineSwordsContent.Add("devoted",key,name,5,1,false,desc,UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,
            canUse:u=>AlignmentRequirement(u,key),fullRound:true,nativeChargeOverride:true,canLearn:u=>AlignmentRequirement(u,key));

    internal static void ChargeHit(WhiteRavenChargeHooks.Charge charge){
        var buff=charge.DevotedKey switch{"devotedLaw"=>lawful,"devotedChaos"=>chaotic,_=>protection};
        WhiteRavenRules.Buff(charge.Actor,buff,charge.Actor,1);
    }
    private static void ConfigureLate(){
        shaken=Status("DevotedShaken","战栗","因震慑之击而战栗。");
        BuffConfigurator.For(shaken).AddComponent(new AddCondition{Condition=UnitCondition.Shaken}).Configure();
        protection=Status("DevotedChargeDR","天诛冲锋防护","伤害减免 10/—。");
        BuffConfigurator.For(protection).AddComponent(new AddDamageResistancePhysical {Value=10,UsePool=false}).Configure();
        lawful=Status("DevotedChargeLaw","律法之力","AC 和豁免 +5。");
        BuffConfigurator.For(lawful).AddComponent(new AddStatBonus{Stat=StatType.AC,Descriptor=ModifierDescriptor.UntypedStackable,Value=5})
            .AddComponent(new AddStatBonus{Stat=StatType.SaveFortitude,Descriptor=ModifierDescriptor.UntypedStackable,Value=5})
            .AddComponent(new AddStatBonus{Stat=StatType.SaveReflex,Descriptor=ModifierDescriptor.UntypedStackable,Value=5})
            .AddComponent(new AddStatBonus{Stat=StatType.SaveWill,Descriptor=ModifierDescriptor.UntypedStackable,Value=5}).Configure();
        chaotic=Status("DevotedChargeChaos","混沌防护","获得全隐蔽。");
        BuffConfigurator.For(chaotic).AddComponent(new AddConcealment{Concealment=Concealment.Total,Descriptor=ConcealmentDescriptor.Fog}).Configure();
    }
    private static void Righteous(UnitEntityData u,UnitEntityData t,MechanicsContext c) {
        if(c?.SourceAbility is not {} source || Attack(u,t,c,0,DiceType.D6)==null||!Different(u,t))return;
        var x=DevotedSpiritContent.HealTarget(u,10)??Allies(u,10).FirstOrDefault(a=>a==u);
        if(x==null)return;
        var heal=BlueprintTool.Get<BlueprintAbility>(AbilityRefs.Heal.ToString());
        var actions=heal?.GetComponent<AbilityEffectRunAction>();
        if(actions==null)return;
        var target=new TargetWrapper(x);
        var par=c.Params.Clone();
        par.CasterLevel=u.Descriptor.Progression.CharacterLevel;
        var healContext=new AbilityExecutionContext(new AbilityData(source,u.Descriptor),par,target,null,u);
        using(healContext.GetDataScope(target))actions.Actions.Run();
    }
    internal static bool CastigateVictim(UnitEntityData u,UnitEntityData t,UnitEntityData x) =>
        x?.IsInGame==true && !x.State.IsDead && u.IsEnemy(x) && Near(t,x,30);
    private static void Castigate(UnitEntityData u,UnitEntityData t,MechanicsContext c){
        bool extra=Different(u,t);
        var victims=extra?(Game.Instance?.State?.Units?.AsEnumerable()??Enumerable.Empty<UnitEntityData>()).Where(x=>x!=t&&CastigateVictim(u,t,x)).ToArray():null;
        if(Attack(u,t,c,extra?8:0,DiceType.D6)==null||!extra)return;
        int dc=17+u.Stats.Charisma.Bonus;
        if(!t.State.IsDead&&!Save(u,t,c,SavingThrowType.Fortitude,dc))WhiteRavenRules.Buff(t,castigated,u,10);
        foreach(var x in victims){
            if(x.State.IsDead)continue;
            var save=new RuleSavingThrow(x,SavingThrowType.Fortitude,dc + MartialStyleFeats.ManeuverSaveBonus(u));
            if(c!=null)c.TriggerRule(save);else Rulebook.Trigger(save);
            bool saved=save.IsPassed;
            if(DesertWindContent.TrySaveHalf(save,x,c,out var half)) {
                var hit=new DirectDamage(new DiceFormula(5,DiceType.D6));
                var damage=new RuleDealDamage(u,x,hit){HalfBecauseSavingThrow=half};
                if(c!=null)c.TriggerRule(damage);else Rulebook.Trigger(damage);
            }
            if(!saved&&!x.State.IsDead)WhiteRavenRules.Buff(x,castigated,u,10);
        }
    }
    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class TrackDamage {
        static void Postfix(RuleDealDamage __instance){
            if(!__instance.IsFake && __instance.Result>0 && __instance.AttackRoll?.RuleAttackWithWeapon is {} e &&
                __instance.Reason?.Rule==e && Attacks.TryGetValue(e,out var mark))mark.Damage+=__instance.Result;
        }
    }
    private static BlueprintBuff orderArmed;
    private sealed class TyrannyConsent { internal readonly HashSet<string> Volunteers=new(StringComparer.Ordinal); internal int LastRound=-1; }
    private static readonly ConditionalWeakTable<UnitEntityData,TyrannyConsent> Volunteers=new();
    internal static bool TyrannyOffered(UnitEntityData owner,UnitEntityData friend)=>
        owner!=null&&friend!=null&&Volunteers.TryGetValue(owner,out var consent)&&consent.Volunteers.Contains(friend.UniqueId);
    internal static void ToggleTyrannyOffer(UnitEntityData owner,UnitEntityData friend){
        if(owner==null||friend?.IsDirectlyControllable!=true||owner==friend||friend.State.IsDead||friend.IsPet||friend.IsSummoned()||
            !DevotedSpiritContent.Team(owner).Contains(friend))return;
        var list=Volunteers.GetOrCreateValue(owner).Volunteers;
        if(!list.Remove(friend.UniqueId))list.Add(friend.UniqueId);
    }
    internal static void TyrannyTurnEnd(UnitEntityData owner,long round){
        if(!Active(owner,"devotedTyranny")||owner?.State.IsDead!=false||!Volunteers.TryGetValue(owner,out var consent)||
            consent.LastRound==round)return;
        consent.LastRound=(int)round;
        int paid=0;
        foreach(var ally in Allies(owner,10).Where(x=>x!=owner&&x.IsDirectlyControllable&&!x.IsPet&&!x.IsSummoned()&&x.HPLeft>2&&consent.Volunteers.Contains(x.UniqueId)).ToArray()){
            int before=ally.HPLeft;
            Rulebook.Trigger(new RuleDealDamage(owner,ally,new DirectDamage(DiceFormula.Zero,2)){MinHPAfterDamage=1});
            if(before>ally.HPLeft)paid++;
        }
        if(paid>0&&!owner.Descriptor.IsUndead)Rulebook.Trigger(new RuleHealDamage(owner,owner,paid));
    }

    private sealed class OrderUse { internal int Round=-1; }
    private static readonly ConditionalWeakTable<UnitEntityData,OrderUse> OrderUses=new();
    internal static void ClearAuraRound(UnitEntityData u) {
        if(u==null)return;
        OrderUses.Remove(u);
        if(Volunteers.TryGetValue(u,out var consent))consent.LastRound=-1;
        if(WhiteRavenRules.Has(u,orderArmed))WhiteRavenRules.Remove(u,orderArmed);
    }
    internal static bool OrderAvailable(UnitEntityData u) => u?.IsInCombat==true && WhiteRaven.IsTb &&
        Active(u,"devotedOrder") && u.State.CanAct &&
        (!OrderUses.TryGetValue(u,out var used)||used.Round!=Game.Instance.TurnBasedCombatController.RoundNumber);
    internal static void ArmOrder(UnitEntityData u){
        if(!OrderAvailable(u))return;
        if(WhiteRavenRules.Has(u,orderArmed))WhiteRavenRules.Remove(u,orderArmed);
        else WhiteRavenRules.Buff(u,orderArmed,u,1);
    }
    private static void ConfigureAuras(){
        Stance("devotedExplode","混沌光环",6,2,"你的近战攻击伤害骰每次掷出最大值，该骰再掷并累加；再掷满则继续。固定伤害和未掷骰伤害不受影响。");
        orderArmed=Status("DevotedOrderArmed","取十一：已准备","你的下一次真实 d20 取 11。");
        var order=AbilityConfigurator.New("QqyxDevotedOrderArm",NineSwordsContent.Id("devoted.order.arm"))
            .SetDisplayName(WhiteRaven.L("orderArm","取十一"))
            .SetDescription(WhiteRaven.L("orderArm.desc","自由动作。准备或取消：本轮下一次真实 d20 在掷骰前固定为 11。仅回合制；每轮实际生效一次。"))
            .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Free).OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new DevotedOrderRestriction())
            .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new DevotedOrderAction()}}}).Configure();
        NineSwordsContent.Add("devoted","devotedOrder","完美秩序光环",6,2,true,"每轮可免费准备一次，让你下一次真实 d20 在掷前固定为 11。仅回合制。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,
            configureStance:b=>BuffConfigurator.For(b).AddComponent(new AddFacts{m_Facts=new[]{order.ToReference<BlueprintUnitFactReference>()}}).Configure());
    }
    [HarmonyPatch(typeof(RuleRollDice),nameof(RuleRollDice.OnTrigger))]
    private static class FixedD20 {
        static void Prefix(RuleRollDice __instance){
            if(__instance is not RuleRollD20 || __instance.IsFake || __instance.Result>0
                || __instance.Initiator is not {} u || !OrderAvailable(u)||!WhiteRavenRules.Has(u,orderArmed))return;
            OrderUses.GetOrCreateValue(u).Round=Game.Instance.TurnBasedCombatController.RoundNumber;
            WhiteRavenRules.Remove(u,orderArmed);
            __instance.Override(11);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateDamage),"Roll")]
    private static class ExplodingDice {
        static bool Prefix(RuleCalculateDamage __instance,DiceFormula damageFormula,DamageCalculationType calculationType,ref int __result){
            var atk=__instance.ParentRule?.AttackRoll?.RuleAttackWithWeapon;
            if(atk==null||__instance.ParentRule.Reason?.Rule!=atk||atk.AttackRoll is not {IsHit:true,IsFake:false}||
                atk.Weapon?.Blueprint.IsMelee!=true||!Active(atk.Initiator,"devotedExplode")||
                calculationType!=DamageCalculationType.Normal||TacticalCombatHelper.IsActive||damageFormula.Rolls<=0)return true;
            int max=damageFormula.Dice.Sides();
            if(max<=1)return true;
            int total=0;
            for(int i=0;i<damageFormula.Rolls;i++){
                for(int chain=0;chain<128;chain++){
                    int roll=RulebookEvent.Dice.D(new DiceFormula(1,damageFormula.Dice));
                    total+=roll;
                    if(roll!=max)break;
                }
            }
            __result=total;
            return false;
        }
    }

    [ThreadStatic] private static bool checkingImmortalFortitude;

    // Used after native HP deductions (including deferral) and again for the
    // separate, already-resolved repayment. Does not re-enter damage resolution.
    internal static int LimitByImmortalFortitude(UnitEntityData target,int nextDamage,RuleReason reason) {
        if(checkingImmortalFortitude || !WhiteRaven.Available || target==null ||
           target.State.IsDead || target.State.IsHelpless ||
           nextDamage<=target.Damage || nextDamage<target.MaxHP ||
           WhiteRaven.Find("devotedImmortal")?.Buff is not {} bp ||
           target.Buffs.GetBuff(bp) is not {Active:true,IsSuppressed:false} fact)return nextDamage;

        checkingImmortalFortitude=true;
        try {
            if(DevotedImmortalCounter.TryUse(fact,out int attempts)) {
                var save=Rulebook.Trigger(new RuleSavingThrow(target,SavingThrowType.Fortitude,nextDamage-target.MaxHP){Reason=reason});
                if(save.IsPassed)nextDamage=Math.Max(0,target.MaxHP-1);
                if(attempts>=3)WhiteRavenRules.Remove(target,bp);
            }
        } finally { checkingImmortalFortitude=false; }
        return nextDamage;
    }

    [HarmonyPatch(typeof(UnitMovementAgent),nameof(UnitMovementAgent.TickMovement))]
    private static class ThicketMotion {
        private sealed class Segment { internal object Path; internal readonly HashSet<UnitEntityData> Triggered=new(); }
        private static readonly ConditionalWeakTable<UnitMovementAgent,Segment> Segments=new();
        static void Postfix(UnitMovementAgent __instance,Vector3 __result,bool ___m_IsInForceMode){
            if(!WhiteRaven.Available||___m_IsInForceMode||__instance.Unit?.Data is not {} mover||!mover.IsInCombat||mover.State.IsDead)return;
            if(!__instance.IsReallyMoving&&(__result-__instance.transform.position).sqrMagnitude<0.000001f){Segments.Remove(__instance);return;}
            if((__result-__instance.transform.position).sqrMagnitude<0.000001f)return;
            var segment=Segments.GetOrCreateValue(__instance);
            if(!ReferenceEquals(segment.Path,__instance.Path)){segment.Path=__instance.Path;segment.Triggered.Clear();}
            foreach(var defender in mover.CombatState.EngagedBy.ToArray()){
                if(segment.Triggered.Contains(defender)||!defender.IsEnemy(mover)||!Active(defender,"devotedThicket")||
                    !WhiteRavenRules.Threatens(defender,mover))continue;
                segment.Triggered.Add(defender);
                // At this point the movement was computed but has not yet been applied. Native AoO still
                // checks immunity, movement protections, Mobility, reach hand, consciousness and uses.
                if(defender.CombatState.AttackOfOpportunity(mover,disengaging:true))
                    defender.CombatState.DisengageAttackTargets.Add(mover);
            }
        }
    }

}

[TypeId("95de981eada7486ea79e9cca5b671633")]
public sealed class DevotedOrderRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>DevotedSpiritRemaining.OrderAvailable(ability?.Caster?.Unit);
    public string GetAbilityRestrictionUIText()=>"需在回合制战斗中使用完美秩序光环，并且本轮还没取十一。";
}
[TypeId("273f9e378e694487b7a958352dbdc2ae")]
public sealed class DevotedOrderAction : ContextAction {
    public override string GetCaption()=>"Arm or disarm Aura of Perfect Order";
    public override void RunAction()=>DevotedSpiritRemaining.ArmOrder(Context?.MaybeCaster);
}
[TypeId("139a37f279914681a02c5508732d7e61")]
public sealed class DevotedImmortalCounter : UnitBuffComponentDelegate<DevotedImmortalCounter.Memory> {
    public sealed class Memory { [JsonProperty] internal int Count; }
    internal static bool TryUse(Buff stance,out int attempts){
        attempts=0;
        if(stance is not {IsDisposed:false}||
            stance.GetComponentWithRuntime<DevotedImmortalCounter>().Runtime is not ComponentRuntime runtime||
            runtime.Data.Count>=3)return false;
        attempts=++runtime.Data.Count;
        return true;
    }
}
