using Kingmaker.Controllers.Rest;
using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

public sealed class UnitPartPsionicPool : UnitPart, IUnitRestHandler, IUnitPartSurviveRespec {
    // Null distinguishes a unit that has never received a pool from a depleted pool.
    [JsonProperty] private int? current;
    [JsonProperty] private int? creditedKalashtarCapacity;
    [JsonProperty] private List<int> powerLinkCharges = new();
    [JsonProperty] private int armedLinks;
    private PsionicResourceTransaction linkReservation;
    [JsonProperty] private Dictionary<int, string> learnedPsionPowers = new();

    internal Dictionary<int, string> LearnedPsionPowers => learnedPsionPowers ??= new();
    internal IReadOnlyDictionary<string, int> KnownFor(UnitEntityData unit) => PsionLearning.GetKnown(unit, LearnedPsionPowers);
    private readonly Dictionary<PsionicResourceTransaction, int> reservations = new();

    public int Maximum => Owner == null ? 0 : PsionicAbilityAdapter.Maximum(Owner);
    public int Current => Math.Min(Maximum, Math.Max(0, current ?? 0));
    public int Available {
        get {
            int total = Current;
            foreach (var cost in reservations.Values) total -= cost;
            return Math.Max(0, total);
        }
    }

    internal void Initialize() {
        if (current == null) {
            current = Maximum;
            if (PsionKalashtarRace.IsKalashtar(Owner))
                creditedKalashtarCapacity = PsionProgressionCapacityForKalashtar(Maximum,Owner);
        }
        Reconcile();
    }

    private static int PsionProgressionCapacityForKalashtar(int maximum,UnitEntityData unit) =>
        maximum-PsionM4Basic.TalentBonus(unit)-PsionMythicAbilities.AbundantBonus(unit);

    internal void SyncKalashtarCapacity(bool credit) {
        Initialize();
        int capacity=PsionProgressionCapacityForKalashtar(Maximum,Owner);
        int best=creditedKalashtarCapacity??capacity;
        creditedKalashtarCapacity=Math.Max(best,capacity);
        if(credit&&capacity>best)Recover(capacity-best);
    }

    private List<int> LinkCharges=>powerLinkCharges??=new();
    internal int Implants => LinkCharges.Count;
    internal int LinkCapacity => PsionPowerLink.Capacity(Owner);
    internal int ChargedLinks => PsionicManifesting.ChargedLinks(LinkCharges);
    internal int LinkUses {
        get {
            int total=0;
            foreach(int count in LinkCharges) total+=count;
            return total;
        }
    }
    internal int ArmedLinks => PsionKalashtarRace.IsKalashtar(Owner) ? Math.Min(Math.Max(0,armedLinks),ChargedLinks) : 0;
    internal int AvailableLinks => linkReservation==null && Owner?.State.IsUnconscious==false ? ArmedLinks : 0;
    internal bool LinkPending => linkReservation!=null;
    // The charge ledger is also the count of permanently attached shards.
    // No additional saved counter or migration flag is needed for the HP cost.
    internal void AddLinkShard() {
        LinkCharges.Add(PsionPowerLink.DailyUses);
        RefreshLinkBinding();
    }
    private void RefreshLinkBinding() => PsionPowerLink.SyncBindingCost(Owner, Implants);

    public bool ShouldSurviveRespec => Implants > 0;
    public void CopyAfterRespec(UnitEntityData toUnit) {
        if (toUnit == null || !ShouldSurviveRespec) return;
        var next = toUnit.Parts.Ensure<UnitPartPsionicPool>();
        if (!ReferenceEquals(this, next)) next.powerLinkCharges = new List<int>(LinkCharges);
        // Preserve implants and remaining uses, not the transient cast selection.
        next.armedLinks = 0;
    }
    internal bool SetArmedLinks(int count) {
        if (linkReservation!=null || !PsionPowerLink.CanOperate(Owner) || count<0 || count>ChargedLinks) return false;
        armedLinks=count;
        return true;
    }

    internal bool CanReserveLinks(ManifestPlan plan) => plan.LinkUsed==0 ||
        (plan.LinkShards==AvailableLinks && plan.LinkUsed<=AvailableLinks);

    internal void Reconcile() {
        if (current.HasValue) current = Current;
    }

    // A cast that already reserved the crystals must validate its own ticket, not
    // compete with itself for the unreserved charge count (which is zero).
    internal bool HasReservedLinks(PsionicResourceTransaction transaction,ManifestPlan plan) =>
        transaction!=null && transaction.State==PsionicSettlement.Pending
        && ReferenceEquals(linkReservation,transaction)
        && reservations.TryGetValue(transaction,out int held) && held==plan.TotalCost
        && plan.LinkUsed==transaction.Plan.LinkUsed && plan.LinkShards==transaction.Plan.LinkShards
        && Owner?.State.IsUnconscious==false && PsionKalashtarRace.IsKalashtar(Owner)
        && ChargedLinks>=plan.LinkUsed;

    internal bool Reserve(PsionicResourceTransaction transaction, int cost) {
        Reconcile();
        if (cost <= 0 || cost > Available || reservations.ContainsKey(transaction)
            || !CanReserveLinks(transaction.Plan)) return false;
        if(transaction.Plan.LinkUsed>0) linkReservation=transaction;
        reservations.Add(transaction, cost);
        return true;
    }

    internal bool Settle(PsionicResourceTransaction transaction, bool pay) {
        if (!reservations.TryGetValue(transaction, out var cost)) return false;
        reservations.Remove(transaction);
        int links=transaction.Plan.LinkUsed;
        bool hasLinks=links==0 || (ReferenceEquals(linkReservation,transaction)
            && PsionKalashtarRace.IsKalashtar(Owner) && ChargedLinks>=links);
        if(ReferenceEquals(linkReservation,transaction))linkReservation=null;
        if (!pay) return true;
        Reconcile();
        if (cost > Current || !hasLinks) return false;
        if(links>0 && !PsionicManifesting.SpendLinkCharges(LinkCharges,links,PsionPowerLink.DailyUses))return false;
        current = Current - cost;
        if(links>0)armedLinks=0;
        return true;
    }

    internal int Drain(int amount) {
        Reconcile();
        int taken=Math.Min(Current,Math.Max(0,amount));
        if(taken==0) return 0;
        current=Current-taken;
        return taken;
    }

    internal void Recover(int amount) {
        if (amount > 0) current = (int)Math.Min(Maximum, (long)Current + amount);
    }

    public void HandleUnitRest(UnitEntityData unit) {
        if (!ReferenceEquals(Owner, unit)) return;
        foreach (var transaction in new List<PsionicResourceTransaction>(reservations.Keys)) transaction.Release();
        if (!unit.Descriptor.CanRestoreResourcesOnRest()) return;
        int before = Current;
        int maximum = Maximum;
        current = maximum;
        armedLinks=0;
        for(int i=0;i<LinkCharges.Count;i++) LinkCharges[i]=PsionPowerLink.DailyUses;
        if(PsionKalashtarRace.IsKalashtar(unit))
            creditedKalashtarCapacity=PsionProgressionCapacityForKalashtar(maximum,unit);
        Main.Log?.Log($"[Psionics] Rest restored PP {before} -> {maximum}/{maximum}");
    }

    public override void OnApplyPostLoadFixes() => RefreshLinkBinding();

    public override void OnPostLoad() {
        // Enforce a legal selection without discarding any old implants or charges.
        armedLinks=ArmedLinks;
        RefreshLinkBinding();
        PsionLearning.RefreshFacts(Owner);
        if (PsionicsEngine.DiagnosticsEnabled)
            Main.Log?.Log($"[Psionics] PostLoad PP={current?.ToString() ?? "missing"}, reservations={reservations.Count}");
    }
}

