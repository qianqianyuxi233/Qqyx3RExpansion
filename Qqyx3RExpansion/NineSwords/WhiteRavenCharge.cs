using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.NineSwords;

[TypeId("4670ea09da4c49d2b65c581a98727a34")]
public sealed class WhiteRavenChargeDelivery : AbilityCustomLogic, IAbilityTargetRestriction, IAbilityMinRangeProvider {
    public string Key;
    public int SourceTrack;
    public string GearItemId;

    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target) =>
        CanCharge(caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target) =>
        "需要可冲锋的近战武器、距离与路线。";
    public override void Cleanup(AbilityExecutionContext context) => new AbilityCustomCharge().Cleanup(context);
    public float GetMinRangeMeters(UnitEntityData caster) => new AbilityCustomCharge().GetMinRangeMeters(caster);
    public float GetMinRangeMeters(UnitEntityData caster,UnitEntityData target) =>
        AbilityCustomCharge.GetMinRangeMeters(caster,target);

    private bool CanCharge(UnitEntityData caster,UnitEntityData target) {
        if(Key==StoneDragonCharge.Key && !StoneDragonCharge.CanUse(caster))return false;
        if(Key!="dmBounding" || caster?.View==null)return WhiteRaven.CanNativeCharge(caster,target);
        var ground=caster.GetSaddledUnit() ?? caster;
        ground.State.AddConditionImmunity(UnitCondition.DifficultTerrain);
        try { return WhiteRaven.CanNativeCharge(caster,target); }
        finally { ground.State.RemoveConditionImmunity(UnitCondition.DifficultTerrain); }
    }

    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context,TargetWrapper target) {
        var caster=context.Caster;
        var state=Key=="allyCharge" ? WhiteRavenResponse.MemberCharge(caster,target?.Unit) : null;
        if(!CanCharge(caster,target?.Unit))yield break;
        if(Key=="allyCharge" && (state==null || state.Cancelled))yield break;
        if(state==null) {
            var source = new MartialMoveSource((MartialTrack)SourceTrack, Key);
            if(GearItemId!=null){if(!MartialGear.Pay(context,GearItemId,Key))yield break;}
            else if(!WhiteRaven.Legal(caster,source) || caster.Get<WhiteRavenPart>()?.Commit(source, () => true)!=true)yield break;
            if(GearItemId==null)WhiteRavenRules.MarkUse(caster,source.Track);
            state=Key=="masterCharge" ? WhiteRavenResponse.LeadCharge(caster,target.Unit) :
                new WhiteRavenChargeHooks.Charge(caster,caster,target.Unit,Key=="battleCharge"?10:Key=="warCharge"?35:0,0,false,
                    forcePounce:Key==TigerClawContent.PounceKey);
            state.MartialSchool=WhiteRaven.Find(Key)?.Flow;
            if(DevotedSpiritRemaining.IsCharge(Key) && DevotedSpiritRemaining.ChargeMatches(Key,target.Unit))state.DevotedKey=Key;
            if(Key==StoneDragonCharge.Key)state.StoneRush=true;
            if(GearItemId==null && source.Track==MartialTrack.Swordsage)state.SwordsageSource=source;
        }
        var guarded = caster.GetSaddledUnit() ?? caster;
        bool protect=!DevotedSpiritRemaining.IsCharge(Key) && Key is not ("dmBounding" or TigerClawContent.PounceKey or StoneDragonCharge.Key);
        bool terrain=Key=="dmBounding";
        if(protect)WhiteRavenRules.Buff(guarded,WhiteRaven.ChargeProtection,caster,-1);
        if(terrain)guarded.State.AddConditionImmunity(UnitCondition.DifficultTerrain);
        using var native=new AbilityCustomCharge().Deliver(context,target);
        try {
            while(!state.Cancelled) {
                bool more;
                var was=WhiteRavenChargeHooks.Delivering;
                try { WhiteRavenChargeHooks.Delivering=state; more=native.MoveNext(); }
                finally { WhiteRavenChargeHooks.Delivering=was; }
                if(!more)break;
                yield return native.Current;
            }
        } finally {
            if(protect)WhiteRavenRules.Remove(guarded,WhiteRaven.ChargeProtection);
            if(terrain)guarded.State.RemoveConditionImmunity(UnitCondition.DifficultTerrain);
            state.DeliveryComplete=true;
        }
    }
}

internal static class WhiteRavenChargeHooks {
    internal sealed class Charge(UnitEntityData source,UnitEntityData actor,UnitEntityData target,int damage,int attack,bool ally,bool forcePounce=false) {
        internal readonly UnitEntityData Source=source, Actor=actor, Target=target;
        internal readonly int Damage=damage, Attack=attack;
        internal readonly bool Ally=ally, ForcePounce=forcePounce;
        internal UnitAttack Command;
        internal bool Hit,DeliveryComplete,Cancelled;
        internal void Cancel() {
            Cancelled=true;
            if(Command?.IsFinished==false)Command.Interrupt(true);
        }
        internal string MartialSchool,DevotedKey;
        internal bool StoneRush;
        internal MartialMoveSource? SwordsageSource;
    }
    [ThreadStatic] internal static Charge Delivering;
    [ThreadStatic] private static Charge attacking;
    private static readonly ConditionalWeakTable<UnitAttack,Charge> Commands = new();
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,Charge> Attacks = new();
    internal static MartialMoveSource? SwordsageSource(RuleAttackWithWeapon e) =>
        e!=null && Attacks.TryGetValue(e,out var c) && !c.Cancelled ? c.SwordsageSource : null;
    internal static string StrikeSchool(RuleAttackWithWeapon e) =>
        e!=null && Attacks.TryGetValue(e,out var c) && !c.Ally && !c.Cancelled && !e.IsAttackOfOpportunity &&
        ReferenceEquals(c.Actor,c.Source) && ReferenceEquals(e.Initiator,c.Actor) && ReferenceEquals(e.Target,c.Target)
            ? c.MartialSchool : null;
    internal static int BonusDamage(RuleAttackWithWeapon e) => e!=null && Attacks.TryGetValue(e,out var c)?c.Damage:0;
    internal static int DevotedDice(RuleAttackWithWeapon e)=>e!=null&&Attacks.TryGetValue(e,out var c)&&c.DevotedKey!=null?(c.DevotedKey is "devotedLaw" or "devotedChaos"?4:6):0;
    internal static int BonusAttack(RuleAttackWithWeapon e) => e!=null && Attacks.TryGetValue(e,out var c)?c.Attack+(c.DevotedKey is "devotedLaw" or "devotedChaos"?8:0):0;
    internal static UnitEntityData Source(RuleAttackWithWeapon e) => e!=null && Attacks.TryGetValue(e,out var c)?c.Source:null;
    internal static bool IsBorrowed(UnitCommand command,Charge expected) =>
        expected!=null && command is UnitAttack a && Commands.TryGetValue(a,out var c) &&
        ReferenceEquals(c,expected) && c.Ally && !c.Cancelled;

    [HarmonyPatch(typeof(Kingmaker.Controllers.Units.UnitCommandController),"ShouldStartCommand")]
    private static class RefuseCancelledCharge {
        static void Postfix(UnitCommand command,ref bool __result) {
            if(command is UnitAttack a && Commands.TryGetValue(a,out var c) && c.Cancelled)__result=false;
        }
    }

    [HarmonyPatch(typeof(UnitCommands),nameof(UnitCommands.AddToQueueFirst))]
    private static class TrackCommand {
        static bool Prefix(UnitCommand cmd) {
            if(Delivering is not {} c || cmd is not UnitAttack a || a.Executor!=c.Actor || a.Target!=c.Target)return true;
            if(c.Cancelled)return false;
            if(!a.IsCharge)return false; // A failed maneuver charge must not leave behind a free regular approach attack.
            c.Command=a;if(c.ForcePounce)a.ForceFullAttack=true;
            if(!Commands.TryGetValue(a,out _))Commands.Add(a,c);
            if(c.Ally){a.ReactionAction=true;a.IgnoreCooldown(null);}
            if(c.StoneRush) {
                a.IsSingleAttack=true;
                a.ForceFullAttack=false;
                a.OverrideAction=()=>{
                    if(c.Hit || c.Cancelled)return;
                    c.Hit=true;
                    StoneDragonCharge.Resolve(c.Actor,c.Target);
                };
            }
            return true;
        }
    }
    [HarmonyPatch(typeof(UnitAttack),nameof(UnitAttack.CreateFullAttack))]
    private static class KeepStoneRushSingle {
        static bool Prefix(UnitAttack __instance,ref List<AttackHandInfo> __result) {
            if(!Commands.TryGetValue(__instance,out var charge) || !charge.StoneRush)return true;
            __instance.IsAttackFull=false;
            __result=__instance.CreateSingleAttack();
            return false;
        }
    }
    [HarmonyPatch(typeof(UnitAttack),"TriggerAttackRule")]
    private static class ScopeAttack {
        static void Prefix(UnitAttack __instance,out Charge __state) {
            __state=attacking;attacking=Commands.TryGetValue(__instance,out var c)?c:null;
        }
        static Exception Finalizer(Exception __exception, Charge __state) { attacking=__state;return __exception; }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class AttackContext {
        [HarmonyPriority(Priority.First)]
        static void Prefix(RuleAttackWithWeapon __instance) {
            if(attacking is not {Cancelled:false} c || !__instance.IsCharge || c.Actor!=__instance.Initiator || c.Target!=__instance.Target ||
                Attacks.TryGetValue(__instance,out _))return;
            Attacks.Add(__instance,c);
        }
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(__instance.AttackRoll?.IsHit==true && Attacks.TryGetValue(__instance,out var c) && !c.Cancelled) {
                if(!c.Hit && c.DevotedKey!=null)DevotedSpiritRemaining.ChargeHit(c);
                c.Hit=true;WhiteRavenResponse.ChargeHit(c);
            }
        }
    }
}
