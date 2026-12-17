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

    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target) =>
        WhiteRaven.CanNativeCharge(caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target) =>
        "需要可冲锋的近战武器、距离与路线。";
    public override void Cleanup(AbilityExecutionContext context) => new AbilityCustomCharge().Cleanup(context);
    public float GetMinRangeMeters(UnitEntityData caster) => new AbilityCustomCharge().GetMinRangeMeters(caster);
    public float GetMinRangeMeters(UnitEntityData caster,UnitEntityData target) =>
        AbilityCustomCharge.GetMinRangeMeters(caster,target);

    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context,TargetWrapper target) {
        var caster=context.Caster;
        var state=Key=="allyCharge" ? WhiteRavenResponse.MemberCharge(caster,target?.Unit) : null;
        if(!WhiteRaven.CanNativeCharge(caster,target?.Unit))yield break;
        if(Key=="allyCharge" && state==null)yield break;
        if(state==null) {
            if(!WhiteRaven.Legal(caster,Key) || caster.Get<WhiteRavenPart>()?.Spend(WhiteRaven.Find(Key))!=true)yield break;
            WhiteRavenRules.MarkUse(caster);
            state=Key=="masterCharge" ? WhiteRavenResponse.LeadCharge(caster,target.Unit) :
                new WhiteRavenChargeHooks.Charge(caster,caster,target.Unit,Key=="battleCharge"?10:35,0,false);
        }
        var guarded = caster.GetSaddledUnit() ?? caster;
        WhiteRavenRules.Buff(guarded,WhiteRaven.ChargeProtection,caster,-1);
        using var native=new AbilityCustomCharge().Deliver(context,target);
        try {
            while(true) {
                bool more;
                var was=WhiteRavenChargeHooks.Delivering;
                try { WhiteRavenChargeHooks.Delivering=state; more=native.MoveNext(); }
                finally { WhiteRavenChargeHooks.Delivering=was; }
                if(!more)break;
                yield return native.Current;
            }
        } finally {
            WhiteRavenRules.Remove(guarded,WhiteRaven.ChargeProtection);
            state.DeliveryComplete=true;
        }
    }
}

internal static class WhiteRavenChargeHooks {
    internal sealed class Charge(UnitEntityData source,UnitEntityData actor,UnitEntityData target,int damage,int attack,bool ally) {
        internal readonly UnitEntityData Source=source, Actor=actor, Target=target;
        internal readonly int Damage=damage, Attack=attack;
        internal readonly bool Ally=ally;
        internal UnitAttack Command;
        internal bool Hit,DeliveryComplete;
    }
    [ThreadStatic] internal static Charge Delivering;
    [ThreadStatic] private static Charge attacking;
    private static readonly ConditionalWeakTable<UnitAttack,Charge> Commands = new();
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,Charge> Attacks = new();
    internal static int BonusDamage(RuleAttackWithWeapon e) => e!=null && Attacks.TryGetValue(e,out var c)?c.Damage:0;
    internal static int BonusAttack(RuleAttackWithWeapon e) => e!=null && Attacks.TryGetValue(e,out var c)?c.Attack:0;
    internal static UnitEntityData Source(RuleAttackWithWeapon e) => e!=null && Attacks.TryGetValue(e,out var c)?c.Source:null;
    internal static bool IsBorrowed(UnitCommand command) => command is UnitAttack a && Commands.TryGetValue(a,out var c) && c.Ally;

    [HarmonyPatch(typeof(UnitCommands),nameof(UnitCommands.AddToQueueFirst))]
    private static class TrackCommand {
        static void Prefix(UnitCommand cmd) {
            if(Delivering is not {} c || cmd is not UnitAttack a || !a.IsCharge || a.Executor!=c.Actor || a.Target!=c.Target)return;
            c.Command=a;
            if(!Commands.TryGetValue(a,out _))Commands.Add(a,c);
            if(c.Ally){a.ReactionAction=true;a.IgnoreCooldown(null);}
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
            if(attacking is not {} c || !__instance.IsCharge || c.Actor!=__instance.Initiator || c.Target!=__instance.Target ||
                Attacks.TryGetValue(__instance,out _))return;
            Attacks.Add(__instance,c);
        }
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(__instance.AttackRoll?.IsHit==true && Attacks.TryGetValue(__instance,out var c)) {
                c.Hit=true;WhiteRavenResponse.ChargeHit(c);
            }
        }
    }
}
