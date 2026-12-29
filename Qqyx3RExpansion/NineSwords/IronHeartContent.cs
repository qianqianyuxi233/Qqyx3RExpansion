using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using QqyxCore.Reactions;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.View;
using TurnBased.Controllers;
using UnityEngine;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.NineSwords;

internal static class IronHeartContent {
    internal const string Flow = "iron";
    internal const string Tornado = "ironTornado", Vortex = "ironVortex";
    private const string Wind = "ironWind", Steely = "ironSteely", Punishing = "ironPunishing",
        Disarm = "ironDisarm", Surge = "ironSurge", Dazing = "ironDazing",
        Endurance = "ironEndurance", Finishing = "ironFinishing", Perfect = "ironPerfect", Mobile = "ironMobile", Dance = "ironDance", Parry = "ironParry", Exorcism = "ironExorcism", Scything = "ironScything";
    private static BlueprintBuff _exposed, _dazed, _surge, _mobileDodge, _exorcismFull, _exorcismHalf, _scythe;
    private static ReactionTriggerSource<UnitEntityData> _surgeSelection;
    private static readonly ConditionalWeakTable<RuleCombatManeuver, object> DoNotApplySunder = new();
    private static readonly ConditionalWeakTable<UnitEntityData, AttackWindow> FirstAttacks = new();
    private sealed class AttackWindow {
        public TurnController Turn;
        public bool Attacked;
    }
    private static readonly ConditionalWeakTable<UnitEntityData, Walk> Walks = new();
    private sealed class Walk {
        public TurnController Turn;
        public float Distance;
        public bool Earned;
    }
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon, Strike> Strikes = new();
    // Only strikes explicitly created by StrikeTarget (including a sweep's other victims).
    internal static bool OwnStrike(RuleAttackWithWeapon attack) => attack!=null && Strikes.TryGetValue(attack,out _);
    private sealed record Strike(string Key, int Attack, int Dice, int Damage, Kingmaker.EntitySystem.EntityFact Source);
    private static UnitCommand.CommandType Standard => UnitCommand.CommandType.Standard;
    private static UnitCommand.CommandType Swift => UnitCommand.CommandType.Swift;

    internal static void Configure() {
        _exposed = Status("Exposed", "钢铁打击：露出破绽", "除钢铁打击主要目标以外，其他敌人攻击你时获得 +4 加值。", 1);
        _dazed = Status("Dazed", "晕眩打击", "晕眩，无法执行动作。", 2, UnitCondition.Dazed);
        _surge = Status("Surge", "铁心之力", "攻击检定获得 +2 士气加值。", 3);
        Add(Wind,"钢铁之风",1,0,false,"标准动作。对指定敌人发动一次近战攻击，再对近战触及内最近的另一名合法敌人发动一次近战攻击。第二击不会重复攻击第一名敌人。",Standard,NineSwordsTarget.Enemy,WindAttack,HasMelee);
        Add(Steely,"钢铁打击",1,0,false,"标准动作。发动一次近战攻击，攻击检定获得 +4 加值。无论命中与否，在接下来一轮内，除该目标以外的敌人攻击你时获得 +4 加值。",Standard,NineSwordsTarget.Enemy,SteelyAttack,HasMelee);
        Add(Punishing,"惩戒之姿",1,0,true,"迅捷动作。你的近战武器命中额外造成 1d6 点伤害，但你的防御等级受到 −2 减值。",Swift,NineSwordsTarget.Self,setup:b=>AttachStat(b,StatType.AC,-2,ModifierDescriptor.UntypedStackable));
        Add(Disarm,"缴械攻击",2,0,false,"标准动作。发动一次近战攻击。若命中且造成伤害，对目标进行一次缴械战技检定；该缴械不引发借机攻击。",Standard,NineSwordsTarget.Enemy,DisarmingAttack,HasMelee);
        _mobileDodge = Status("MobileDodge","移动堡垒：闪避","获得 +2 闪避 AC。",4);
        AttachStat(_mobileDodge,StatType.AC,2,ModifierDescriptor.Dodge);
        Add(Mobile,"移动堡垒",3,1,true,"迅捷动作。移动速度获得 +10 尺增强加值。回合制中，在自己的回合内实际移动至少 10 尺后，AC 获得 +2 闪避加值，直到自己下一回合开始。传送不计入。",Swift,NineSwordsTarget.Self,setup:b=>AttachStat(b,StatType.Speed,10,ModifierDescriptor.Enhancement));
        _surgeSelection = ReactionApi.RegisterTrigger<UnitEntityData>("Qqyx3R.IronHeart.SurgeSelection","铁心之力");
        _exorcismFull = Status("ExorcismFull","金刚伏魔","近战武器伤害 −4。",5,harmful:true);
        _exorcismHalf = Status("ExorcismHalf","金刚伏魔","近战武器伤害 −2。",6,harmful:true);
        _scythe = Status("Scythe","收割之刃","本回合的第一次近战攻击命中时，追击另一敌人。",7);
        Add(Exorcism,"金刚伏魔",3,1,false,"标准动作。对手持制式近战武器的敌人进行一次破武战技检定，但并不损坏其装备。成功时，目标的近战武器伤害 −4，持续 10 轮；意志豁免成功（DC 13 + 你的力量调整值）则改为 −2。",Standard,NineSwordsTarget.Enemy,Exorcise,HasMelee,checkTarget:(u,t)=>HasManufacturedMelee(t?.Unit));
        Add(Surge,"铁心之力",3,1,false,"标准动作。结束自身一项可解除且至少还会持续一轮的有害状态。有多项时，回合制可选择；若不能显示选择框，则解除剩余时间最长的一项。取消选择不会返还动作或招式。不能解除光环、区域效果或不可解除的状态。随后你的攻击检定获得 +2 士气加值，直到下一轮结束。",Standard,NineSwordsTarget.Self,UseSurge,u=>SurgeEffects(u).Length>0);
        Add(Tornado,"金属风暴",4,2,false,"标准动作。对每个相邻且在近战触及内的敌人各发动一次近战攻击，每次均使用最高基础攻击加值，并获得 +2 命中加值。",Standard,NineSwordsTarget.Self,(u,_,c)=>Sweep(u,c,Tornado,1,2),u=>Candidates(u,true).Any());
        Add(Dance,"剑舞之姿",5,2,true,"迅捷动作。在你主动进行近战武器攻击时，触及距离增加 5 尺。回合制中仅在自己的回合生效，不扩张借机攻击范围。",Swift,NineSwordsTarget.Self);
        Add(Dazing,"晕眩打击",5,2,false,"标准动作。发动一次近战攻击。命中后，目标必须通过强韧豁免（DC 15 + 你的力量调整值），否则晕眩 1 轮。",Standard,NineSwordsTarget.Enemy,DazingAttack,HasMelee);
        Add(Endurance,"铁心持久",6,2,false,"迅捷动作。当你的生命值不超过一半时，为自己恢复角色等级两倍的生命值。",Swift,NineSwordsTarget.Self,(u,_,c)=>c.TriggerRule(new RuleHealDamage(u,u,2*u.Descriptor.Progression.CharacterLevel)),BelowHalf);
        Add(Scything,"收割之刃",7,3,false,"迅捷动作。在回合制中，于本回合第一次主动近战攻击前使用。若该攻击命中，使用最高基础攻击加值攻击近战触及内最近的另一名敌人。",Swift,NineSwordsTarget.Self,(u,_,c)=>WhiteRavenRules.Buff(u,_scythe,u,1),
            u=>WhiteRaven.OwnTurn(u) && HasMelee(u) && !AlreadyAttacked(u));
        Add(Finishing,"终结之舞",7,3,false,"标准动作。发动一次近战攻击。按攻击前目标的生命值，满血时附加 4d6，受伤时附加 6d6，生命值不超过一半时附加 14d6 点伤害。",Standard,NineSwordsTarget.Enemy,(u,t,c)=> {
            if(t?.Unit is {} v) StrikeTarget(u,v,Finishing,0,v.HPLeft>=v.MaxHP?4:BelowHalf(v)?14:6,0,c);
        },HasMelee);
        Add(Vortex,"钢铁旋风",8,3,false,"标准动作。对每个相邻且在近战触及内的敌人各发动两次近战攻击，每次均使用最高基础攻击加值，并获得 +4 命中加值。",Standard,NineSwordsTarget.Self,(u,_,c)=>Sweep(u,c,Vortex,2,4),u=>Candidates(u,true).Any());
        Add(Parry,"卓越招架",8,3,true,"迅捷动作。当你持有熟练的近战武器且并未措手不及时，获得伤害减免 5/—。徒手时，你必须具有精通徒手打击。",Swift,NineSwordsTarget.Self,setup:b=>Attach(b,new AddDamageResistancePhysical {Value=5,UsePool=false}));
        Add(Perfect,"完美打击",9,4,false,"标准动作。发动一次近战攻击，命中额外造成 100 点伤害；这部分伤害不受重击倍率影响。",Standard,NineSwordsTarget.Enemy,(u,t,c)=>StrikeTarget(u,t?.Unit,Perfect,0,0,100,c),HasMelee);
    }

    private static void Add(string key,string name,int rank,int prerequisite,bool stance,string desc,
        UnitCommand.CommandType action,NineSwordsTarget target,Action<UnitEntityData,TargetWrapper,MechanicsContext> effect=null,
        Func<UnitEntityData,bool> canUse=null,Action<BlueprintBuff> setup=null,Func<UnitEntityData,TargetWrapper,bool> checkTarget=null) =>
        NineSwordsContent.Add(Flow,key,name,rank,prerequisite,stance,desc,action,target,effect,canUse,
            canTarget:target==NineSwordsTarget.Enemy?(u,t)=>t?.Unit is {} v && u.CanAttack(v) && (checkTarget?.Invoke(u,t)??true):null,configureStance:setup);

    private static void Attach(BlueprintBuff buff,BlueprintComponent component) {
        component.name="$IronHeart"+component.GetType().Name;
        component.OwnerBlueprint=buff;
        buff.ComponentsArray=(buff.ComponentsArray ?? Array.Empty<BlueprintComponent>()).Append(component).ToArray();
    }
    private static void AttachStat(BlueprintBuff buff,StatType stat,int value,ModifierDescriptor descriptor) =>
        Attach(buff,new AddStatBonus { Stat=stat, Value=value, Descriptor=descriptor });

    private static BlueprintBuff Status(string key,string display,string description,int id,UnitCondition? condition=null,bool harmful=false) {
        var builder = BuffConfigurator.New("QqyxIronHeart"+key,"262fc334c70a40069cc61f0d"+id.ToString("x8"))
            .SetDisplayName(WhiteRaven.L("IronHeart."+key,display))
            .SetDescription(WhiteRaven.L("IronHeart."+key+".Desc",description));
        if (condition.HasValue) builder.AddComponent(new Kingmaker.UnitLogic.FactLogic.AddCondition {Condition=condition.Value});
        if (condition.HasValue || harmful) builder.OnConfigure(bp=>bp.m_Flags|=BlueprintBuff.Flags.Harmful);
        return builder.Configure();
    }

    private static ItemEntityWeapon Melee(UnitEntityData u) {
        var w=u?.Body.PrimaryHand.Weapon ?? u?.Body.EmptyHandWeapon;
        return w?.Blueprint.IsMelee==true?w:null;
    }
    private static bool HasMelee(UnitEntityData u) => Melee(u)!=null;
    private static bool BelowHalf(UnitEntityData u) => u!=null && u.MaxHP>0 && (long)u.HPLeft*2<=u.MaxHP;
    private static bool Valid(UnitEntityData u,UnitEntityData v,ItemEntityWeapon w,bool adjacent=false) =>
        u?.View!=null && v?.View!=null && w!=null && v.IsInGame && !v.State.IsDead &&
        u.IsEnemy(v) && u.CanAttack(v) &&
        u.DistanceTo(v)<=u.Corpulence+v.Corpulence+(adjacent?Math.Min(w.AttackRange.Meters,WhiteRavenRules.Ft(5)):w.AttackRange.Meters+ReachBonus(u,w))+.05f;
    internal static bool AdjacentSweepVictim(UnitEntityData u,UnitEntityData v) =>
        Valid(u,v,Melee(u),adjacent:true);
    private static IEnumerable<UnitEntityData> Candidates(UnitEntityData u,bool adjacent=false) {
        var w=Melee(u);
        return (Game.Instance?.State?.Units?.AsEnumerable() ?? Enumerable.Empty<UnitEntityData>())
            .Where(v=>Valid(u,v,w,adjacent)).OrderBy(v=>u.DistanceTo(v)).ThenBy(v=>v.UniqueId,StringComparer.Ordinal);
    }
    private static RuleAttackWithWeapon StrikeTarget(UnitEntityData u,UnitEntityData v,string key,int bonus,int dice,int damage,MechanicsContext c) {
        var w=Melee(u);
        if(!Valid(u,v,w))return null;
        var a=new RuleAttackWithWeapon(u,v,w,0);
        Strikes.Add(a,new Strike(key,bonus,dice,damage,c.SourceAbilityContext?.Ability?.Fact ?? c.SourceAbilityContext?.Ability?.SourceItem?.Ability ?? WhiteRavenRules.Fact(u)));
        return c.TriggerRule(a);
    }
    private static void WindAttack(UnitEntityData u,TargetWrapper t,MechanicsContext c) {
        var first=t?.Unit;
        if(!Valid(u,first,Melee(u)))return;
        var second=Candidates(u).FirstOrDefault(v=>v!=first);
        StrikeTarget(u,first,Wind,0,0,0,c);
        if(second!=null) StrikeTarget(u,second,Wind,0,0,0,c);
    }
    private static void SteelyAttack(UnitEntityData u,TargetWrapper t,MechanicsContext c) {
        if(StrikeTarget(u,t?.Unit,Steely,4,0,0,c)==null)return;
        // The exposed buff's caster identifies the one excluded enemy, including after saving/loading.
        WhiteRavenRules.Buff(u,_exposed,t.Unit,1);
    }
    private static void DisarmingAttack(UnitEntityData u,TargetWrapper t,MechanicsContext c) {
        var v=t?.Unit;
        var a=StrikeTarget(u,v,Disarm,0,0,0,c);
        if (a?.AttackRoll?.IsHit==true && a.MeleeDamage?.Result>0 && !v.State.IsDead)
            c.TriggerRule(new RuleCombatManeuver(u,v,CombatManeuver.Disarm,null){Reason=c,IgnoreConcealment=true});
    }
    private static void DazingAttack(UnitEntityData u,TargetWrapper t,MechanicsContext c) {
        var v=t?.Unit;
        if(StrikeTarget(u,v,Dazing,0,0,0,c)?.AttackRoll?.IsHit==true && !v.State.IsDead &&
            !c.TriggerRule(new RuleSavingThrow(v,SavingThrowType.Fortitude,15+u.Stats.Strength.Bonus + MartialStyleFeats.ManeuverSaveBonus(u)){Reason=c}).IsPassed)
            WhiteRavenRules.Buff(v,_dazed,u,1);
    }
    private static void Sweep(UnitEntityData u,MechanicsContext c,string key,int attacks,int bonus) {
        foreach(var v in Candidates(u,true).ToArray())
            for(int i=0;i<attacks && !v.State.IsDead;i++) StrikeTarget(u,v,key,bonus,0,0,c);
    }

    private static bool HasManufacturedMelee(UnitEntityData unit) =>
        unit?.Body.PrimaryHand.Weapon?.Blueprint is { IsMelee:true,IsNatural:false,IsUnarmed:false }
        || unit?.Body.SecondaryHand.Weapon?.Blueprint is { IsMelee:true,IsNatural:false,IsUnarmed:false };
    private static void Exorcise(UnitEntityData u,TargetWrapper t,MechanicsContext c) {
        var v=t?.Unit;
        if(!HasManufacturedMelee(v) || !Valid(u,v,Melee(u))) return;
        var attempt=new RuleCombatManeuver(u,v,CombatManeuver.SunderArmor,null){Reason=c};
        DoNotApplySunder.Add(attempt,new object());
        if(!c.TriggerRule(attempt).Success) return;
        var saved=c.TriggerRule(new RuleSavingThrow(v,SavingThrowType.Will,13+u.Stats.Strength.Bonus + MartialStyleFeats.ManeuverSaveBonus(u)){Reason=c}).IsPassed;
        WhiteRavenRules.Remove(v,saved?_exorcismFull:_exorcismHalf);
        WhiteRavenRules.Buff(v,saved?_exorcismHalf:_exorcismFull,u,10);
    }
    [HarmonyPatch(typeof(RuleCombatManeuver),"ApplyManeuver")]
    private static class SuppressExorcismArmorDamage {
        static bool Prefix(RuleCombatManeuver __instance) => !DoNotApplySunder.TryGetValue(__instance,out _);
    }
    private static bool AlreadyAttacked(UnitEntityData u) => FirstAttacks.TryGetValue(u,out var a)
        && a.Turn==Game.Instance?.TurnBasedCombatController?.CurrentTurn && a.Attacked;

    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class ScytheFollowUp {
        static void Postfix(RuleAttackWithWeapon __instance) {
            var u=__instance.Initiator;
            if(_scythe==null || u==null || !WhiteRaven.OwnTurn(u) || __instance.IsAttackOfOpportunity || __instance.ExtraAttack ||
                __instance.Weapon?.Blueprint.IsMelee!=true || __instance.AttackRoll is not {IsFake:false} ||
                Warblade.ClassLevel(u.Descriptor)<1)return;
            var turn=Game.Instance.TurnBasedCombatController.CurrentTurn;
            if(Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(turn))return;
            var window=FirstAttacks.GetOrCreateValue(u);
            if(window.Turn!=turn){window.Turn=turn;window.Attacked=false;}
            if(window.Attacked)return;
            window.Attacked=true;
            if(!WhiteRavenRules.Has(u,_scythe))return;
            WhiteRavenRules.Remove(u,_scythe);
            if(!__instance.AttackRoll.IsHit || !u.State.CanAct)return;
            var second=Candidates(u).FirstOrDefault(x=>x!=__instance.Target);
            if(second!=null && Melee(u) is {} w)
                Rulebook.Trigger(new RuleAttackWithWeapon(u,second,w,0){ExtraAttack=true});
        }
    }

    private static Buff[] SurgeEffects(UnitEntityData u) {
        var eligible=u?.Buffs.Enumerable.Where(b=>b.Active && !b.IsSuppressed && !b.Hidden && !b.HiddenInInspector
            && b.Blueprint.Harmful && !b.IsNotDispelable && string.IsNullOrEmpty(b.SourceAreaEffectId)
            && b.SourceFact is not Buff && b.SourceCutscene==null && b.SourceItem==null
            && b.PlannedDuration.HasValue && b.TimeLeft>=TimeSpan.FromSeconds(6))
            .OrderBy(b=>b.Name,StringComparer.Ordinal).ThenBy(b=>b.TimeLeft).ToArray();
        return eligible??Array.Empty<Buff>();
    }
    private static void UseSurge(UnitEntityData u,TargetWrapper _,MechanicsContext c) {
        var effects=SurgeEffects(u);
        bool Finish(Buff effect) {
            if (!u.State.CanAct || !SurgeEffects(u).Contains(effect)) return false;
            effect.Remove();
            WhiteRavenRules.Buff(u,_surge,u,2);
            return true;
        }
        if(effects.Length==0)return;
        if(effects.Length==1 || _surgeSelection==null || !WhiteRaven.IsTb) {Finish(effects.OrderByDescending(e=>e.TimeLeft).First());return;}
        var valid=(Func<bool>)(()=>u.IsInCombat && u.State.CanAct && SurgeEffects(u).Length>0);
        var choices=effects.Select((effect,i)=>new ReactionPromptChoice("surge"+i,effect.Name,()=>Finish(effect),
            "剩余约 "+Math.Ceiling(effect.TimeLeft.TotalSeconds/6)+" 轮",
            ()=>valid() && SurgeEffects(u).Contains(effect))).ToArray();
        if(_surgeSelection.TryPrompt(u,u.CharacterName,valid,_=>{},choices)==null)
            Finish(effects.OrderByDescending(e=>e.TimeLeft).First());
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class AttackBonus {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(_surge==null)return;
            var u=__instance.Initiator;
            var v=__instance.Target;
            if(u.Buffs.GetBuff(_surge) is { Active:true, IsSuppressed:false } inspiration)
                __instance.AddModifier(2,inspiration,ModifierDescriptor.Morale);
            if(v?.Buffs.GetBuff(_exposed) is {Active:true, IsSuppressed:false} exposure &&
                u.IsEnemy(v) && exposure.Context?.MaybeCaster != u)
                __instance.AddModifier(4,exposure,ModifierDescriptor.UntypedStackable);
            if(Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll roll &&
                roll.RuleAttackWithWeapon is {} attack && Strikes.TryGetValue(attack,out var strike) && strike.Attack!=0 &&
                strike.Source is {} fact)
                __instance.AddModifier(strike.Attack,fact,ModifierDescriptor.UntypedStackable);
        }
    }

    private static bool Active(UnitEntityData u,string key) => WhiteRaven.Available && WhiteRavenRules.Has(u,WhiteRaven.Find(key)?.Buff);
    private static float ReachBonus(UnitEntityData u,ItemEntityWeapon w) =>
        u?.IsInCombat==true && w?.Blueprint.IsMelee==true && (!WhiteRaven.IsTb || WhiteRaven.OwnTurn(u)) && Active(u,Dance)
            ? WhiteRavenRules.Ft(5):0;

    [HarmonyPatch(typeof(UnitAttack),nameof(UnitAttack.GetApproachRadius),new [] {typeof(ItemEntityWeapon),typeof(UnitEntityData),typeof(UnitEntityData)})]
    private static class ActiveAttackApproach {
        static void Postfix(ItemEntityWeapon weapon,UnitEntityData executor,ref float __result) => __result+=ReachBonus(executor,weapon);
    }

    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetApproachDistance))]
    private static class WeaponAbilityApproach {
        static void Postfix(AbilityData __instance,ref float __result) {
            if(__instance.Range==AbilityRange.Weapon) {
                var caster=__instance.Caster?.Unit;
                __result+=ReachBonus(caster,Melee(caster));
            }
        }
    }

    [HarmonyPatch(typeof(UnitMovementAgent),nameof(UnitMovementAgent.TickMovement))]
    private static class MoveTick {
        static void Prefix(UnitMovementAgent __instance,out Vector3 __state) => __state=__instance.transform.position;
        static void Postfix(UnitMovementAgent __instance,Vector3 __state,Vector3 __result) {
            var u=__instance.Unit?.EntityData;
            if(!WhiteRaven.IsTb || !Active(u,Mobile) || !WhiteRaven.OwnTurn(u) ||
                Game.Instance.TurnBasedCombatController.CurrentTurn is not {} turn ||
                Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(turn))return;
            var walk=Walks.GetOrCreateValue(u);
            if(walk.Turn!=turn){walk.Turn=turn;walk.Distance=0;walk.Earned=false;}
            if(walk.Earned)return;
            var delta=__result-__state;delta.y=0;
            walk.Distance+=delta.magnitude;
            if(walk.Distance + .01f < WhiteRavenRules.Ft(10))return;
            walk.Earned=true;
            WhiteRavenRules.Buff(u,_mobileDodge,u,1);
        }
    }

    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class MoveRound {
        static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal)return;
            if(_mobileDodge!=null && Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))
                WhiteRavenRules.Remove(__instance.Rider,_mobileDodge);
        }
    }


    private static BlueprintFeature _improvedUnarmed;
    [HarmonyPatch(typeof(AddDamageResistancePhysical),"Bypassed")]
    private static class ParryCondition {
        static void Postfix(AddDamageResistancePhysical __instance,AddDamageResistanceBase.ComponentRuntime runtime,
            ItemEntityWeapon weapon,ref bool __result) {
            if(__result || runtime?.Owner is not {} unit || WhiteRaven.Find(Parry)?.Buff is not {} stance ||
                __instance.OwnerBlueprint!=stance)return;
            var held=unit.Body.PrimaryHand.Weapon??unit.Body.EmptyHandWeapon;
            if (held?.Blueprint.IsMelee!=true) {__result=true;return;}
            if (held.Blueprint.IsUnarmed) {
                _improvedUnarmed??=BlueprintTool.Get<BlueprintFeature>(FeatureRefs.ImprovedUnarmedStrike.ToString());
                if(_improvedUnarmed==null || !unit.Descriptor.Progression.Features.HasFact(_improvedUnarmed)){__result=true;return;}
            } else if(!unit.Descriptor.Proficiencies.Contains(held.Blueprint.Category)){__result=true;return;}
            if(unit.State.HasCondition(UnitCondition.LoseDexterityToAC)) {__result=true;return;}
            var attacker=weapon?.Wielder?.Unit;
            __result=attacker!=null && attacker!=unit &&
                Rulebook.Trigger(new RuleCheckTargetFlatFooted(attacker,unit)).IsFlatFooted;
        }
    }

    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class AddDamage {
        static void Prefix(RulePrepareDamage __instance) {
            var roll=__instance.ParentRule.AttackRoll;
            var attack=roll?.RuleAttackWithWeapon;
            if(attack?.Weapon?.Blueprint.IsMelee!=true || attack.SkipMainDamage || roll.IsFake || !roll.IsHit ||
                __instance.ParentRule.Reason?.Rule!=attack || __instance.DamageBundle.Weapon!=attack.Weapon)return;
            var main=__instance.DamageBundle.FirstOrDefault();
            if(main==null)return;
            var debuff=_exorcismFull==null?null:__instance.Initiator.Buffs.GetBuff(_exorcismFull)??__instance.Initiator.Buffs.GetBuff(_exorcismHalf);
            if(debuff is {Active:true,IsSuppressed:false})
                main.AddModifier(new Modifier(debuff.Blueprint==_exorcismFull?-4:-2,debuff,ModifierDescriptor.UntypedStackable));
            int dice=0, flat=0;
            if(Strikes.TryGetValue(attack,out var strike)){dice=strike.Dice;flat=strike.Damage;}
            if(Active(__instance.Initiator,Punishing)) dice++;
            if(dice>0 || flat>0) {
                var extra=main.CreateTypeDescription().CreateDamage(new DiceFormula(dice,DiceType.D6),flat);
                extra.CriticalModifier=null;
                extra.CriticalApplied=DamageCritApplyType.None;
                __instance.Add(extra);
            }
        }
    }
}
