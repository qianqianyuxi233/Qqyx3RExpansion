using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Armies.TacticalCombat;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Combat;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.TurnBasedMode;
using Kingmaker.TurnBasedMode.Controllers;
using Kingmaker.UI;
using Kingmaker.UI.UnitSettings;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.View;
using Newtonsoft.Json;
using Qqyx3RExpansion.Reactions;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

// Extra STANDARD actions only. Never clear ordinary action cooldowns, make a new turn,
// or advertise ordinary movement/full-round availability to the game.
internal static class PsionAzataTimeActions {
    private const int BaseCost=17;
    private static readonly int[] Extras=CreateExtras();
    private static int[] CreateExtras() {
        var tiers=new List<int>{0};
        for(long extra=12,step=24;extra<=int.MaxValue-BaseCost;extra+=step,step*=2) tiers.Add((int)extra);
        return tiers.ToArray();
    }
    internal static int ExtraActions(int extra) => Array.IndexOf(Extras,extra)+1; // 0 for an illegal tier
    internal static int FloorExtra(int limit) => Extras.LastOrDefault(x=>x<=limit);
    internal static int AdjustExtra(int extra,int direction) {
        int i=Array.IndexOf(Extras,FloorExtra(extra));
        return Extras[Math.Max(0,Math.Min(Extras.Length-1,i+Math.Sign(direction)))];
    }

    private static readonly Func<TurnController,bool> IsPrivateTurn=
        AccessTools.MethodDelegate<Func<TurnController,bool>>(AccessTools.Method(typeof(PsionL6Temporal),"IsPrivate"));
    internal static bool IsNormalTurn(TurnController turn) => turn!=null &&
        !ReactionRuntime.IsControlTurn(turn) && !IsPrivateTurn(turn);
    // The normal query intentionally does not include our extra standard credit.
    internal static bool NativeBlocked(UnitEntityData u) => CombatController.IsInTurnBasedCombat()
        ? !u.HasStandardAction() : u.CombatState.Cooldown.StandardAction>0f;
    internal static int Capacity(UnitEntityData unit) {
        if(unit==null)return 0;
        string id=PsionAzataMythicBook.BuffGuid(9);
        var buff=unit.Buffs.Enumerable.FirstOrDefault(b=>b.Active && !b.IsSuppressed && b.Blueprint.AssetGuid.ToString()==id);
        return Math.Max(0,buff?.Context?[AbilitySharedValue.StatBonus]??0);
    }
    internal static QqyxAzataTimeCredit Bonus(UnitEntityData u) {
        if(u?.IsInCombat!=true || !u.IsDirectlyControllable || !u.State.CanAct || u.State.IsDead ||
            u.IsStandardActionRestricted() || u.GetRider()!=null || u.GetSaddledUnit()!=null ||
            TacticalCombatHelper.IsActive || u.CombatState.IsWaitingInitiative) return null;
        if(CombatController.IsInTurnBasedCombat()) {
            var turn=Game.Instance?.TurnBasedCombatController?.CurrentTurn;
            if(!IsNormalTurn(turn) || turn.Rider!=u || turn.Mount!=null || !turn.IsActing || u.IsSurprising())return null;
        }
        var allowance=u.Get<QqyxAzataTimeCredit>();
        return allowance?.Remaining(Capacity(u))>0 ? allowance : null;
    }
    private static bool StandardCommand(UnitCommand cmd) => cmd?.Executor!=null && cmd.Type==UnitCommand.CommandType.Standard &&
        !cmd.IsIgnoreCooldown && !cmd.IsFullRoundAbility() && !cmd.IsFreeTouch() &&
        (cmd is UnitUseAbility || cmd is UnitAttack attack && !attack.ForceFullAttack && !attack.IsCharge);
    private static bool CanBorrow(UnitCommand cmd) => StandardCommand(cmd) &&
        cmd.Executor is {} u && NativeBlocked(u) && Bonus(u)!=null &&
        u.Commands.GetCommand(UnitCommand.CommandType.Move)?.IsRunning!=true;

    private sealed class Reservation {
        internal QqyxAzataTimeCredit Credit;
        internal int Serial;
        internal int Capacity;
    }
    private static readonly ConditionalWeakTable<UnitCommand,Reservation> Holds=new();
    private static readonly ConditionalWeakTable<QqyxAzataTimeCredit,List<WeakReference<UnitCommand>>> CreditHolds=new();
    private static int Reserved(QqyxAzataTimeCredit credit,UnitCommand except) {
        var list=CreditHolds.GetOrCreateValue(credit);
        for(int i=list.Count-1;i>=0;i--) {
            if(!list[i].TryGetTarget(out var cmd)||cmd.IsFinished ||
               !Holds.TryGetValue(cmd,out var hold)||hold.Credit!=credit||hold.Serial!=credit.Serial) {
                list.RemoveAt(i);
                continue;
            }
        }
        return list.Count(x=>x.TryGetTarget(out var cmd)&&cmd!=except);
    }
    internal static bool HasReservationRoom(int remaining,int reserved) => remaining>Math.Max(0,reserved);
    internal static bool Reserve(UnitCommand cmd) {
        if(!CanBorrow(cmd))return false;
        var credit=Bonus(cmd.Executor);
        if(Holds.TryGetValue(cmd,out var held)) {
            if(held.Credit==credit && held.Serial==credit.Serial)return true;
            Holds.Remove(cmd);
        }
        int capacity=Capacity(cmd.Executor);
        if(!HasReservationRoom(credit.Remaining(capacity),Reserved(credit,cmd)))return false;
        Holds.Add(cmd,new Reservation {Credit=credit,Serial=credit.Serial,Capacity=capacity});
        CreditHolds.GetOrCreateValue(credit).Add(new WeakReference<UnitCommand>(cmd));
        return true;
    }
    // Only the exact command admitted with additional credit settles against that credit.
    // A re-cast can replace the buff in the gap between start and settlement; that does
    // not erase the earlier reserved expenditure (even if the new capacity is lower).
    internal static bool TryPay(UnitCommand cmd,bool fullRound) {
        if(cmd?.IsActed!=true || fullRound || !StandardCommand(cmd) || cmd.IsFullAttack() ||
           !Holds.TryGetValue(cmd,out var hold))return false;
        Holds.Remove(cmd);
        return hold.Credit.SpendReserved(hold.Serial,hold.Capacity);
    }

    [HarmonyPatch(typeof(UnitCombatState),nameof(UnitCombatState.HasCooldownForCommand),typeof(UnitCommand))]
    private static class Admit {
        private static void Postfix(UnitCommand command,ref bool __result) {
            if(__result && CanBorrow(command))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommandController),"ShouldStartCommand")]
    private static class ReserveActual {
        private static void Postfix(UnitCommand command,ref bool __result) {
            if(__result && CanBorrow(command) && !Reserve(command))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitAttack),"InitAttacks")]
    private static class OnlyOneAttack {
        private static void Prefix(UnitAttack __instance,out bool __state) {
            __state=__instance.IsSingleAttack;
            if(CanBorrow(__instance) || Holds.TryGetValue(__instance,out _)) __instance.IsSingleAttack=true;
        }
        private static Exception Finalizer(UnitAttack __instance,bool __state,Exception __exception) {
            __instance.IsSingleAttack=__state;return __exception;
        }
    }
    [ThreadStatic] private static UnitCommand ticking;
    [HarmonyPatch(typeof(UnitCommandController),"TickCommand")]
    private static class ExactCommandScope {
        private static void Prefix(UnitCommand command,out UnitCommand __state) {
            __state=ticking;ticking=command;
        }
        private static Exception Finalizer(UnitCommand __state,Exception __exception) {
            ticking=__state;return __exception;
        }
    }
    [HarmonyPatch(typeof(UnitEntityData),nameof(UnitEntityData.SpendAction))]
    private static class NativeDebit {
        private static bool Prefix(UnitEntityData __instance,UnitCommand.CommandType type,bool isFullRound) =>
            !(type==UnitCommand.CommandType.Standard && ticking?.Executor==__instance && TryPay(ticking,isFullRound));
    }
    // Allow the existing action bar to expose a paid-for standard spell without pretending
    // the standard icon is an unspent ordinary action (which also powers movement and charge).
    [HarmonyPatch(typeof(MechanicActionBarSlot),"CanUseByActionType")]
    private static class AbilityUi {
        private static void Postfix(MechanicActionBarSlot __instance,bool requiredFullRound,UnitCommand.CommandType actionType,ref bool __result) {
            if(!__result && !requiredFullRound && actionType==UnitCommand.CommandType.Standard &&
               __instance is MechanicActionBarSlotAbility or MechanicActionBarSlotSpell or MechanicActionBarSlotSpontaneusConvertedSpell &&
               Bonus(__instance.Unit)!=null) __result=true;
        }
    }
    // Cursor prediction only, never change native movement availability, full-round or GetRemainingTime.
    [HarmonyPatch(typeof(ActionsState),nameof(ActionsState.Use))]
    private static class PredictBonusCommand {
        private static bool Prefix(ActionsState __instance,UnitCommand.CommandType type,CombatAction.UsageType usageType,
            CombatAction.ActivityType activityType,IUIDataProvider ability,float? predictionDistance) {
            if(type!=UnitCommand.CommandType.Standard || __instance.Standard.CanUse ||
               usageType is not (CombatAction.UsageType.SingleAttack or CombatAction.UsageType.UseAbility or CombatAction.UsageType.UseItem))return true;
            var turn=Game.Instance?.TurnBasedCombatController?.CurrentTurn;
            var unit=turn?.SelectedUnit;
            if(Bonus(unit)==null || !ReferenceEquals(turn.GetActionsStates(unit),__instance))return true;
            __instance.Standard.SetPrediction(usageType,activityType,CombatAction.ActivityState.WillBeUsed,ability,predictionDistance);
            return false;
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.HasExtraAction))]
    private static class KeepOwnTurnOpen {
        private static void Postfix(TurnController __instance,UnitEntityData unit,ref bool __result) {
            if(!__result && __instance.Rider==unit && Bonus(unit)!=null) __result=true;
        }
    }
}

[TypeId("eca812e7f80641dda11a90e64c8f48a1")]
public sealed class QqyxAzataTimeBuff : UnitFactComponentDelegate {
    public override void OnTurnOn() {
        Owner.Ensure<QqyxAzataTimeCredit>().Arm();
    }
    public override void OnPostLoad() {
        if(Fact is Buff { Active:true,IsSuppressed:false }) Owner.Ensure<QqyxAzataTimeCredit>().Arm();
    }
    // No OnTurnOff reset: recast, suppress, dispel, and reapply must not refill the same round.
}

// UnitPart survives removal/replacement and is serialized with the unit, independently of
// the buff's capacity. Native combat rounds (not UI polling or ability use) refresh the ledger.
[TypeId("64cd983547344b2c998fcdf130a7f50e")]
public sealed class QqyxAzataTimeCredit : UnitPart,IUnitNewCombatRoundHandler,IUnitCombatHandler,ITurnBasedModeEnabledHandler {
    [JsonProperty] private bool initialized;
    [JsonProperty] private bool turnBased;
    [JsonProperty] private int spent;
    [JsonProperty] public int Serial {get;private set;}
    [JsonProperty] private long stamp;
    [JsonProperty] private int round;
    [JsonProperty] private long roundStart;
    [JsonProperty] private long lockedUntil;
    private static long Now=>Game.Instance.TimeController.GameTime.Ticks;
    private static long Six=>TimeSpan.FromSeconds(6).Ticks;
    internal void Arm() {
        bool tb=CombatController.IsInTurnBasedCombat();
        if(!initialized) {
            initialized=true;turnBased=tb;
            Snapshot(tb);
        } else if(tb!=turnBased) ModeChanged(tb);
    }
    private void Snapshot(bool tb) {
        stamp=Now;
        var controller=Game.Instance.TurnBasedCombatController;
        round=tb?controller.RoundNumber:-1;
        roundStart=tb?controller.RoundStartTime.Ticks:0;
    }
    private void ModeChanged(bool enabled) {
        if(!initialized){Arm();return;}
        if(enabled==turnBased)return;
        turnBased=enabled;
        lockedUntil=Math.Max(lockedUntil,Now+Six);
        Serial++; // invalidate commands reserved in the other mode
        Snapshot(enabled);
    }
    internal int Remaining(int capacity) {
        Arm();
        return Now<lockedUntil?0:Math.Max(0,capacity-spent);
    }
    internal bool SpendReserved(int serial,int reservedCapacity) {
        Arm();
        if(serial!=Serial || Now<lockedUntil || spent>=reservedCapacity)return false;
        spent++;
        return true;
    }
    public void HandleNewCombatRound(UnitEntityData unit) {
        if(unit!=Owner || !unit.IsInCombat)return;
        Arm();
        if(Now<lockedUntil)return;
        if(turnBased) {
            var controller=Game.Instance.TurnBasedCombatController;
            if(!PsionAzataTimeActions.IsNormalTurn(controller.CurrentTurn) ||
               controller.CurrentTurn.Rider!=Owner ||
               round==controller.RoundNumber && roundStart==controller.RoundStartTime.Ticks)return;
        } else if(Now==stamp)return;
        spent=0; Serial++;Snapshot(turnBased);
    }
    public void HandleUnitJoinCombat(UnitEntityData unit) {
        if(unit!=Owner)return;
        Arm();
        // An immediate disengage/re-engage must not refill the same interval.
        if(Now-stamp>=Six && Now>=lockedUntil) {spent=0;Serial++;Snapshot(turnBased);}
        else if(spent>0)lockedUntil=Math.Max(lockedUntil,stamp+Six);
    }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {}
    public void HandleTurnBasedModeStateChanged(bool enabled) => ModeChanged(enabled);
    public void UpdateMandatoryTurnBasedModeState(){}
}
