using System;
using System.Collections.Generic;
using System.Linq;

namespace Qqyx3RExpansion.NineSwords;

internal static class WhiteRavenPolicy {
    internal static T[] ChargeBonusCandidates<T>(IEnumerable<T> allies,Func<T,bool> canCharge) =>
        allies.Distinct().Where(canCharge).ToArray();
    internal static void AbortSequence(Action cancelCurrentStrike,Action cancelLeadStrike,Action interruptDelivery) {
        cancelCurrentStrike?.Invoke();
        cancelLeadStrike?.Invoke();
        interruptDelivery?.Invoke();
    }
    internal static int ChargeAttackBonus(int eligibleAllies) => checked(2*(1+Math.Max(0,eligibleAllies)));
    internal static bool AttackSequenceFinished(bool deliveryFinished,bool hasAttack,bool attackFinished,bool projectilesPending) =>
        deliveryFinished && (!hasAttack || attackFinished && !projectilesPending);
    internal static bool ShouldStun(bool leaderHit,bool allyHit,bool alreadyApplied) => leaderHit && allyHit && !alreadyApplied;
}
