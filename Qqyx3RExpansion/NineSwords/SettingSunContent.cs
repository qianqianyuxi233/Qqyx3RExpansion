using Kingmaker.UnitLogic.Commands;
using Kingmaker.View;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Pathfinding;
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
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal static class SettingSunContent {
    private const string Flow="sun";
    private static BlueprintBuff exposed,cometProne,hydraWaiting,hydraActive;
    private sealed class ThrowBonus { internal int Value; }
    private static readonly ConditionalWeakTable<RuleCombatManeuver,ThrowBonus> Throws=new();
    internal static void Configure() {
        exposed=WhiteRaven.NamedStatus(NineSwordsContent.Id("sun-broken.buff"),"QqyxSunBrokenShield","破盾","你视为措手不及。",UnitCondition.LoseDexterityToAC);
        cometProne=WhiteRaven.NamedStatus(NineSwordsContent.Id("sun-comet.prone"),"QqyxSunCometProne","陨星投","倒地。",UnitCondition.Prone);
        hydraWaiting=WhiteRaven.NamedStatus(NineSwordsContent.Id("sun-hydra.wait"),"QqyxSunHydraWait","破龙击","下回合不能全力攻击。");
        hydraActive=WhiteRaven.NamedStatus(NineSwordsContent.Id("sun-hydra.active"),"QqyxSunHydraActive","破龙击","本回合只能进行单次武器攻击，不能全攻。");
        NineSwordsContent.Add(Flow,"sun-hydra","破龙击",7,3,false,"标准动作。近战命中照常造成武器伤害，目标下回合不能全力攻击；它仍能普通攻击、移动或施法。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,0,a=>{
                if(!a.Target.State.IsDead)WhiteRavenRules.Buff(a.Target,hydraWaiting,u,WhiteRaven.IsTb?2:0);
                if(!WhiteRaven.IsTb && !a.Target.State.IsDead)WhiteRavenRules.Buff(a.Target,hydraActive,u,1);
            }));
        Throw("sun-mighty","暮日投",1,0,10,0);
        Throw("sun-soaring","旭日投",5,2,20,8);
        Throw("sun-ballista","穿云投",6,2,60,6,true);
        NineSwordsContent.Add(Flow,"sun-step","风行势",1,0,true,"忽略困难地形的移动惩罚。对受困难地形拖慢的敌人，命中 +2，相应摔绊和冲撞战技攻防 +4。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,configureStance:b=>BuffConfigurator.For(b).AddComponent(new AddConditionImmunity {Condition=UnitCondition.DifficultTerrain}).Configure());
        NineSwordsContent.Add(Flow,"sun-small","以小博大势",3,1,true,"在自己的回合内，对至少比你大一个体型等级的生物，攻击检定 +2、武器伤害 +4。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
        NineSwordsContent.Add(Flow,"sun-devastating","必杀投",3,1,false,
            "标准动作。本回合自愿移动至少 15 尺后可用；近战接触命中后尝试摔绊。成功时造成 2d6 钝击伤害并投出至多 10 尺。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>Toss(u,t?.Unit,c,10,2,false),Moved15);
        NineSwordsContent.Add(Flow,"sun-comet","陨星投",4,1,false,
            "标准动作。近战接触命中并成功摔绊后，把敌人沿投掷方向抛出至多 10 尺，造成 4d6 钝击。若撞到路径上第一名敌人，第二目标承受 4d6（反射成功减半且不倒地）。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>Toss(u,t?.Unit,c,10,4,false,true));
        NineSwordsContent.Add(Flow,"sun-clever","换位攻击",2,0,false,
            "标准动作。近战命中照常造成伤害；反射豁免失败时双方交换位置。任一落点不合法则不交换。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,0,a=>{
                if(a.Target.State.IsDead)return;
                var save=c.TriggerRule(new RuleSavingThrow(a.Target,SavingThrowType.Reflex,12+u.Stats.Dexterity.Bonus + MartialStyleFeats.ManeuverSaveBonus(u)));
                if(!save.IsPassed)Swap(u,a.Target);
            }));
        NineSwordsContent.Add(Flow,"sun-broken","破盾击",4,2,false,"一次近战攻击，命中附加 4d6 伤害。目标反射豁免失败时视为措手不及，直到下个回合开始。",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>StoneDragonContent.SingleMelee(u,t,c,4,a=>{
                if(a.Target.State.IsDead)return;
                var save=new RuleSavingThrow(a.Target,SavingThrowType.Reflex,14+u.Stats.Strength.Bonus + MartialStyleFeats.ManeuverSaveBonus(u));
                c.TriggerRule(save);
                if(!save.IsPassed)WhiteRavenRules.Buff(a.Target,exposed,u,1);
            }));
    }

    private static bool On(UnitEntityData u,string key)=>WhiteRavenRules.Has(u,WhiteRaven.Find(key)?.Buff);
    private static bool Greater(UnitEntityData u,UnitEntityData t)=>u!=null && t!=null && (int)t.State.Size>(int)u.State.Size;
    private static bool Difficult(UnitEntityData u)=>u?.State.HasCondition(UnitCondition.DifficultTerrain)==true;
    private static void Throw(string key,string name,int rank,int prerequisite,int distance,int dice,bool line=false) =>
        NineSwordsContent.Add(Flow,key,name,rank,prerequisite,false,
            $"标准动作。近战接触命中后尝试摔绊，使用力量或敏捷调整值中较高者，再加 4。成功将目标向外投掷至多 {distance} 尺，令其倒地。"
            +(dice>0?$"造成 {dice}d6 钝击伤害"+(line?"（路径上敌友均受到伤害）。":"。"):""),
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,(u,t,c)=>Toss(u,t?.Unit,c,distance,dice,line));
    private static void Toss(UnitEntityData u,UnitEntityData target,MechanicsContext context,int feet,int dice,bool line,bool comet=false) {
        var weapon=u.Body.PrimaryHand.Weapon??u.Body.EmptyHandWeapon;
        if(target?.View==null || target.State.IsDead || !u.IsEnemy(target) || weapon?.Blueprint.IsMelee!=true)return;
        var touch=new RuleAttackWithWeapon(u,target,weapon,0){ReplaceAttackType=true,AttackTypeReplacement=AttackType.Touch,SkipMainDamage=true};
        context.TriggerRule(touch);
        if(touch.AttackRoll?.IsHit!=true)return;
        var attempt=new RuleCombatManeuver(u,target,CombatManeuver.Trip,null){Reason=context,IgnoreConcealment=true};
        Throws.Add(attempt,new ThrowBonus {Value=4+Math.Max(0,u.Stats.Dexterity.Bonus-u.Stats.Strength.Bonus)});
        context.TriggerRule(attempt);
        if(!attempt.Success)return;
        Vector3 start=target.Position, vector=(start-u.Position);vector.y=0;
        if(vector.sqrMagnitude<.001f)return;
        Vector3 direction=vector.normalized;
        Vector3 safe=start;
        for(int i=5;i<=feet;i+=5) {
            Vector3 p=start+direction*WhiteRavenRules.Ft(i);
            if(!ObstacleAnalyzer.IsPointInsideNavMesh(p) || !target.HasLOS(p+Vector3.up*.1f))break;
            if(AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(p)))break;
            if(Game.Instance.State.Units.Any(v=>v!=target && v?.View!=null && v.IsInGame && !v.State.IsDead &&
                (v.Position-p).sqrMagnitude<Math.Pow(v.Corpulence+target.Corpulence,2)))continue;
            safe=p;
        }
        if(comet) {
            var collided=Game.Instance.State.Units.Where(v=>v!=target && v?.View!=null && v.IsInGame && !v.State.IsDead &&
                u.IsEnemy(v) && Along(v,start,safe)).OrderBy(v=>(v.Position-start).sqrMagnitude).FirstOrDefault();
            if(collided!=null) {
                var save=context.TriggerRule(new RuleSavingThrow(collided,SavingThrowType.Reflex,14+u.Stats.Strength.Bonus + MartialStyleFeats.ManeuverSaveBonus(u)));
                if(DesertWindContent.TrySaveHalf(save,collided,context,out var half)) {
                    var hit=new RuleDealDamage(u,collided,new PhysicalDamage(new ModifiableDiceFormula(new DiceFormula(4,DiceType.D6)),0,PhysicalDamageForm.Bludgeoning)){HalfBecauseSavingThrow=half};
                    context.TriggerRule(hit);
                }
                if(!save.IsPassed && !collided.State.IsDead)WhiteRavenRules.Buff(collided,cometProne,u,1);
            }
        }
        if(dice>0) {
            var others=line?Game.Instance.State.Units.Where(v=>v!=u && v!=target && v?.View!=null && v.IsInGame && !v.State.IsDead &&
                Along(v,start,safe)).GroupBy(v=>v.UniqueId).Select(g=>g.First()).ToArray():Array.Empty<UnitEntityData>();
            foreach(var v in others.Append(target))
                context.TriggerRule(new RuleDealDamage(u,v,new PhysicalDamage(new ModifiableDiceFormula(new DiceFormula(dice,DiceType.D6)),0,PhysicalDamageForm.Bludgeoning)));
        }
        if(target.State.IsDead || safe==start)return;
        target.View.StopMoving();
        target.CombatState.PreventAttacksOfOpporunityNextFrame=true;
        target.Position=safe;
    }
    private static bool SwapPoint(UnitEntityData incoming,UnitEntityData outgoing,Vector3 p) =>
        incoming.HasLOS(p+Vector3.up*.1f) && ObstacleAnalyzer.IsPointInsideNavMesh(p) &&
        !AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(p)) &&
        !Game.Instance.State.Units.Any(v=>v!=incoming && v!=outgoing && v?.View!=null && v.IsInGame && !v.State.IsDead &&
            (v.Position-p).sqrMagnitude<Math.Pow(v.Corpulence+incoming.Corpulence,2));
    private static void Swap(UnitEntityData u,UnitEntityData t) {
        if(u.View==null || t.View==null || u.GetSaddledUnit()!=null || t.GetSaddledUnit()!=null)return;
        Vector3 a=u.Position,b=t.Position;
        if(!SwapPoint(u,t,b) || !SwapPoint(t,u,a))return;
        u.View.StopMoving();t.View.StopMoving();
        u.CombatState.PreventAttacksOfOpporunityNextFrame=true;t.CombatState.PreventAttacksOfOpporunityNextFrame=true;
        u.Position=b;t.Position=a;
    }
    private sealed class MoveTrace {internal float Meters; internal Vector3 Previous; internal bool Moving;}
    private static readonly ConditionalWeakTable<TurnController,MoveTrace> Movement=new();
    private static bool Moved15(UnitEntityData u) =>
        WhiteRaven.IsTb && WhiteRaven.OwnTurn(u) && Game.Instance.TurnBasedCombatController.CurrentTurn is {} turn &&
        Movement.TryGetValue(turn,out var m) && m.Meters>=WhiteRavenRules.Ft(15)-.04f;
    [HarmonyPatch(typeof(TurnController),"TickMovement")]
    private static class TraceMovement {
        static void Prefix(TurnController __instance) {
            var u=__instance.Rider;
            if(u?.View==null || !WhiteRaven.IsTb || Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(__instance))return;
            var trace=Movement.GetOrCreateValue(__instance);
            var point=u.Position;
            bool moving=u.Commands.Raw.Any(cmd=>cmd is UnitMoveTo && !cmd.IsFinished) && u.View.IsMoving();
            float d=Vector3.Distance(point,trace.Previous);
            if(trace.Moving && moving && d>.0001f && d<Math.Max(.4f,Time.deltaTime*20f)) trace.Meters+=d;
            trace.Moving=moving;trace.Previous=point;
        }
    }
    private static bool Along(UnitEntityData v,Vector3 start,Vector3 end) {
        Vector3 d=end-start;
        if(d.sqrMagnitude<=0.01f)return false;
        float t=Vector3.Dot(v.Position-start,d)/d.sqrMagnitude;
        return t>=0 && t<=1 && (v.Position-(start+d*t)).sqrMagnitude<=Math.Pow(v.Corpulence+WhiteRavenRules.Ft(2.5f),2);
    }
    [HarmonyPatch(typeof(RuleCalculateCMB),nameof(RuleCalculateCMB.OnTrigger))]
    private static class Cmb {
        static void Prefix(RuleCalculateCMB __instance) {
            var u=__instance.Initiator;var t=__instance.Target;
            if(Rulebook.CurrentContext?.PreviousEvent is RuleCombatManeuver cm && Throws.TryGetValue(cm,out var tag))
                __instance.AddModifier(tag.Value,null,ModifierDescriptor.UntypedStackable);
            if(__instance.Type is CombatManeuver.Trip or CombatManeuver.BullRush && Difficult(t) &&
                u?.Buffs.GetBuff(WhiteRaven.Find("sun-step")?.Buff) is {} buff)
                __instance.AddModifier(4,buff,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateCMD),nameof(RuleCalculateCMD.OnTrigger))]
    private static class Cmd {
        static void Prefix(RuleCalculateCMD __instance) {
            if(__instance.Type is CombatManeuver.Trip or CombatManeuver.BullRush && Difficult(__instance.Initiator) &&
                __instance.Target?.Buffs.GetBuff(WhiteRaven.Find("sun-step")?.Buff) is {} buff)
                __instance.AddModifier(4,buff,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Attack {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            var u=__instance.Initiator;var t=__instance.Target;
            if(Difficult(t) && u?.Buffs.GetBuff(WhiteRaven.Find("sun-step")?.Buff) is {} step)
                __instance.AddModifier(2,step,ModifierDescriptor.UntypedStackable);
            if(Greater(u,t) && WhiteRaven.OwnTurn(u) && u.Buffs.GetBuff(WhiteRaven.Find("sun-small")?.Buff) is {} small)
                __instance.AddModifier(2,small,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Damage {
        static void Postfix(RulePrepareDamage __instance) {
            var u=__instance.Initiator;
            if(__instance.ParentRule?.AttackRoll is not {IsHit:true,IsFake:false} roll ||
                roll.Weapon!=__instance.DamageBundle.Weapon || __instance.DamageBundle.WeaponDamage is not {} dmg ||
                !Greater(u,__instance.Target) || !WhiteRaven.OwnTurn(u) || !On(u,"sun-small"))return;
            dmg.AddModifier(new Modifier(4,u.Buffs.GetBuff(WhiteRaven.Find("sun-small")?.Buff),ModifierDescriptor.UntypedStackable));
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class Prepare {
        static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal)return;
            if(!Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))return;
            var u=__instance.Rider;
            WhiteRavenRules.Remove(u,exposed);
            WhiteRavenRules.Remove(u,hydraActive);
            if(u?.Buffs.GetBuff(hydraWaiting) is {} pending) {
                var caster=pending.Context?.MaybeCaster??u;
                pending.Remove();
                WhiteRavenRules.Buff(u,hydraActive,caster,1);
            }
        }
    }
    [ThreadStatic] private static UnitAttack hydraScope;
    [HarmonyPatch(typeof(UnitAttack),"InitAttacks")]
    private static class HydraScope {
        static void Prefix(UnitAttack __instance,out UnitAttack __state) {
            __state=hydraScope;
            hydraScope=hydraActive!=null && __instance.Executor?.Buffs.GetBuff(hydraActive) is {Active:true,IsSuppressed:false}
                ?__instance:null;
        }
        static Exception Finalizer(Exception __exception,UnitAttack __state) {hydraScope=__state;return __exception;}
    }
    [HarmonyPatch(typeof(UnitAttack),nameof(UnitAttack.CreateFullAttack))]
    private static class NoFullAttack {
        [HarmonyPriority(Priority.First)]
        static bool Prefix(UnitAttack __instance,ref List<AttackHandInfo> __result) {
            if(!ReferenceEquals(__instance,hydraScope))return true;
            // Native pounce can choose full attacks even if IsSingleAttack was set
            // before InitAttacks. Replace only that native list, not the charge.
            __instance.IsAttackFull=false;
            __result=__instance.CreateSingleAttack();
            return false;
        }
    }
}
