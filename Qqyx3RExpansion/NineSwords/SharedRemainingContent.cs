using System.Runtime.CompilerServices;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Commands.Base;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal static partial class TigerClawContent {
    private sealed class FollowUpState {
        internal TurnController Turn;
        internal readonly HashSet<UnitEntityData> Fallen = new();
        internal readonly Dictionary<UnitEntityData,int> Hits = new();
        internal bool Ripping;
    }
    private static readonly ConditionalWeakTable<UnitEntityData,FollowUpState> FollowUps = new();
    private static BlueprintBuff frightenedShaken;
    private static bool KnowsEither(UnitEntityData unit,string key) =>
        unit?.Get<WhiteRavenPart>() is {} p &&
        (p.Knows(new MartialMoveSource(MartialTrack.Warblade,key)) ||
         p.Knows(new MartialMoveSource(MartialTrack.Swordsage,key)));
    private static TurnController NativeCurrent(UnitEntityData u) {
        var turn=Game.Instance?.TurnBasedCombatController?.CurrentTurn;
        return WhiteRaven.IsTb && turn!=null && ReferenceEquals(turn.Rider,u) &&
            !Qqyx3RExpansion.Reactions.ReactionRuntime.IsControlTurn(turn) ? turn : null;
    }
    private static FollowUpState Current(UnitEntityData u) {
        if(u?.IsInCombat!=true || NativeCurrent(u) is not {} t)return null;
        var state=FollowUps.GetOrCreateValue(u);
        if(!ReferenceEquals(state.Turn,t)) {
            state.Turn=t;state.Fallen.Clear();state.Hits.Clear();state.Ripping=false;
        }
        return state;
    }
    private static bool TwoMeleeWeapons(UnitEntityData u) =>
        u?.Body.PrimaryHand.Weapon?.Blueprint.IsMelee==true &&
        u.Body.SecondaryHand.MaybeWeapon is {} off && off.Blueprint.IsMelee &&
        off!=u.Body.PrimaryHand.Weapon && !u.Body.SecondaryHand.HasShield;
    internal static void ConfigureRemaining() {
        frightenedShaken=BlueprintTool.Get<BlueprintBuff>("25ec6cb6ab1845c48a95f9c20b034220");
        NineSwordsContent.Add(Flow,"tigerRagingMongoose","狂暴之怒",8,3,false,
            "迅捷动作。指定触及内敌人，以每把持用的近战武器各额外攻击两次，最多四次，各按最高基本攻击加值结算。指定目标倒下后，剩余攻击顺延至最近的可攻击敌人。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Enemy,
            (u,t,_)=>RagingMongoose(u,t.Unit), u=>u?.Body.PrimaryHand.Weapon?.Blueprint.IsMelee==true,
            canTarget:(u,t)=>InReach(u,t?.Unit));
        NineSwordsContent.Add(Flow,"tigerFountainOfBlood","血花四溅",4,2,false,
            "回合制中，本回合亲自击倒触及内的敌人后可用迅捷动作发动。使刚被击倒的敌人额外受到 1d6 伤害；30 尺内其他敌人意志豁免失败则战栗 1 分钟。DC 14＋力量调整值＋本回合击倒数。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self, (u,_,c)=> {
                var state=Current(u);
                if(state?.Fallen.Count is not >0)return;
                var dc=14+Strength(u)+state.Fallen.Count;
                var downed=state.Fallen.ToArray();
                foreach(var v in downed)
                    if(v.IsInGame && !v.State.IsDead) ExtraCuts(u,v,1);
                foreach(var v in NearbyEnemies(u,30).Where(v=>v.State.IsConscious && !downed.Contains(v)).ToArray())
                    if(!c.TriggerRule(new RuleSavingThrow(v,SavingThrowType.Will,dc + MartialStyleFeats.ManeuverSaveBonus(u)){Reason=c}).IsPassed)
                        WhiteRavenRules.Buff(v,frightenedShaken,u,10);
            },u=>Current(u)?.Fallen.Count>0);
        NineSwordsContent.Add(Flow,"tigerGirallonRend","旋风撕裂",8,3,false,
            "回合制中，双持近战武器时，在本回合首次近战攻击前以迅捷动作开启。回合结束时分别结算每个目标：对同一敌人命中 2 次额外造成 8d6 伤害，每多命中一次增加 2d6，最多 20d6。",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self,
            (u,_,__)=>{ if(Current(u) is {} state && state.Hits.Count==0)state.Ripping=true; },
            u=>TwoMeleeWeapons(u) && Current(u) is {} state && state.Hits.Count==0);
    }
    internal static bool FountainPreview(UnitEntityData u,UnitEntityData v) =>
        v!=null && (Current(u) is {} state) &&
        (state.Fallen.Contains(v)
            ? v.IsInGame && !v.State.IsDead
            : state.Fallen.Count>0 && v!=u && v.IsInGame && !v.State.IsDead && v.State.IsConscious &&
                u.IsEnemy(v) && WhiteRavenRules.Near(u,v,30));
    private static IEnumerable<UnitEntityData> NearbyEnemies(UnitEntityData u,int radius) =>
        (Game.Instance?.State?.Units?.AsEnumerable() ?? Enumerable.Empty<UnitEntityData>())
        .Where(v=>v!=u && v.IsInGame && !v.State.IsDead && u.IsEnemy(v) && WhiteRavenRules.Near(u,v,radius));
    private static void RagingMongoose(UnitEntityData u,UnitEntityData preferred) {
        Run(u.Body.PrimaryHand.Weapon);
        if(TwoMeleeWeapons(u))Run(u.Body.SecondaryHand.MaybeWeapon);
        void Run(Kingmaker.Items.ItemEntityWeapon weapon) {
            if(weapon?.Blueprint.IsMelee!=true)return;
            bool Eligible(UnitEntityData v)=>v!=null && v.State.IsConscious && v.HPLeft>0 &&
                InReach(u,v) && u.DistanceTo(v)<=weapon.AttackRange.Meters+v.Corpulence+u.Corpulence+.1f;
            for(int i=0;i<2;i++) {
                var v=Eligible(preferred)?preferred:NearbyEnemies(u,100).Where(Eligible).OrderBy(u.DistanceTo).FirstOrDefault();
                if(v==null)break;
                Hit(u,v,weapon);
            }
        }
    }
    private static void ExtraCuts(UnitEntityData u,UnitEntityData v,int dice) =>
        Rulebook.Trigger(new RuleDealDamage(u,v,new PhysicalDamage(new ModifiableDiceFormula(new DiceFormula(dice,DiceType.D6)),0,PhysicalDamageForm.Slashing)));

    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class TigerFallen {
        static void Prefix(RuleDealDamage __instance,out bool __state) =>
            __state=WhiteRaven.Available && !__instance.IsFake && __instance.Initiator?.IsPlayerFaction==true &&
                __instance.Target?.State.IsConscious==true && InReach(__instance.Initiator,__instance.Target) &&
                KnowsEither(__instance.Initiator,"tigerFountainOfBlood");
        static void Postfix(RuleDealDamage __instance,bool __state) {
            if(__state && (__instance.Target.State.IsDead || !__instance.Target.State.IsConscious || __instance.Target.HPLeft<0))
                Current(__instance.Initiator)?.Fallen.Add(__instance.Target);
        }
    }

    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class RecordRend {
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(!WhiteRaven.Available || __instance.AttackRoll is not { IsFake:false } || __instance.Initiator?.IsPlayerFaction!=true ||
                __instance.Weapon?.Blueprint.IsMelee!=true || !__instance.Initiator.IsEnemy(__instance.Target) ||
                !KnowsEither(__instance.Initiator,"tigerGirallonRend") ||
                Current(__instance.Initiator) is not {} state)return;
            state.Hits.TryGetValue(__instance.Target,out int prior);
            state.Hits[__instance.Target]=prior+(__instance.AttackRoll?.IsHit==true?1:0);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.DelayInitiaive))]
    private static class AbandonRendOnDelay {
        static void Prefix(TurnController __instance) {
            var u=__instance?.Rider;
            if(u!=null && FollowUps.TryGetValue(u,out var state) && ReferenceEquals(state.Turn,__instance))
                FollowUps.Remove(u);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.End))]
    private static class FinishRend {
        static void Prefix(TurnController __instance) {
            var u=__instance?.Rider;
            if(!WhiteRaven.Available || u?.IsPlayerFaction!=true || Current(u) is not { Ripping:true } state ||
                !ReferenceEquals(state.Turn,__instance))return;
            state.Ripping=false;
            foreach(var item in state.Hits.ToArray())
                if(item.Value>=2 && item.Key.IsInGame && !item.Key.State.IsDead && u.IsEnemy(item.Key))
                    ExtraCuts(u,item.Key,Math.Min(20,4+item.Value*2));
        }
    }
}
