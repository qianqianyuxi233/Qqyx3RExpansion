namespace Qqyx3RExpansion.Psionics;

internal enum PsionicSettlement { Pending, Released, Committed, Failed }
internal enum PsionicOutcome { Cancelled, InvalidTarget, ConcentrationFailed, Delivered, Interrupted, Exception, Countered }

internal sealed class PsionicResourceTransaction {
    private readonly UnitPartPsionicPool pool;
    public ManifestPlan Plan { get; }
    public PsionicSettlement State { get; private set; }
    public PsionicOutcome? Outcome { get; private set; }

    private PsionicResourceTransaction(UnitPartPsionicPool pool, ManifestPlan plan) {
        this.pool = pool;
        Plan = plan;
    }

    public static PsionicResourceTransaction Begin(UnitPartPsionicPool pool, ManifestPlan plan) {
        var transaction = new PsionicResourceTransaction(pool, plan);
        return pool.Reserve(transaction, plan.TotalCost) ? transaction : null;
    }

    // Only the transition that pays may authorize effect delivery.
    public bool Commit(PsionicOutcome outcome) {
        if (State != PsionicSettlement.Pending) return false;
        bool paid = pool.Settle(this, true);
        State = paid ? PsionicSettlement.Committed : PsionicSettlement.Failed;
        Outcome = outcome;
        return paid;
    }

    public void Release(PsionicOutcome outcome = PsionicOutcome.Cancelled) {
        if (State != PsionicSettlement.Pending) return;
        pool.Settle(this, false);
        State = PsionicSettlement.Released;
        Outcome = outcome;
    }
}
