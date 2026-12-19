using Newtonsoft.Json;
using Kingmaker;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;

namespace Qqyx3RExpansion.NineSwords;

[TypeId("4670ea09da4c49d2b65c581a98727a31")]
public sealed class WhiteRavenPart : UnitPart, IUnitCombatHandler, IUnitRestHandler {
    [JsonProperty] private string quickKey;
    [JsonProperty] private MartialTrack quickTrack;
    [JsonProperty] private bool quickSpent, vitalRestored;
    internal bool HasRecoveryFeat(Kingmaker.Blueprints.Classes.BlueprintFeature feat)=>feat!=null && Owner.Descriptor.HasFact(feat);
    private int ManeuverTableLevel(MartialTrack track) => MartialMythicInitiator.AllowanceTableLevel(Owner.Descriptor,MartialClasses.Get(track),MartialSourceDispatch.ClassLevel(Owner,track));
    internal (int Known,int Readied,int Stances) EffectiveCaps(MartialTrack track) {
        int level=ManeuverTableLevel(track);
        if(level<1)return (0,0,0);
        if(track==MartialTrack.Warblade)return WarbladeProgression.At(level);
        var cap=AdditionalCaps(track,level);
        return track==MartialTrack.Swordsage && HasRecoveryFeat(MartialRecoveryFeats.ExtraReadied)
            ? (cap.Known,cap.Readied+1,cap.Stances) : cap;
    }
    internal bool CanQuickRecover=>WhiteRavenRules.RecoveryTurn(Owner) && Owner.State.CanAct && !quickSpent &&
        HasRecoveryFeat(MartialRecoveryFeats.Quick) && QuickRecoveryChoice()!=null;
    private MartialMoveSource? QuickRecoveryChoice() {
        if(quickKey!=null && State(quickTrack).HasSpentReady(quickKey))return new MartialMoveSource(quickTrack,quickKey);
        MartialMoveSource? sole=null;
        foreach(var track in new[]{MartialTrack.Warblade,MartialTrack.Swordsage,MartialTrack.Crusader}) {
            var t=State(track);
            foreach(var key in t.Spent) {
                if(!t.HasSpentReady(key))continue;
                if(sole!=null)return null;
                sole=new MartialMoveSource(track,key);
            }
        }
        return sole;
    }
    internal bool SelectedQuick(MartialTrack track,string key)=>quickTrack==track && quickKey==key;
    internal void PickQuick(MartialTrack track,string key) {
        if(Owner.IsInCombat && State(track).Spent.Contains(key)){quickTrack=track;quickKey=key;}
    }
    internal void QuickRecover() {
        if(!CanQuickRecover || QuickRecoveryChoice() is not {} source)return;
        if(!State(source.Track).RecoverOne(source.MoveId,source.Track==MartialTrack.Crusader))return;
        quickKey=null;quickSpent=true;OnManualRecovery();
    }
    public void HandleUnitRest(UnitEntityData unit) {if(unit==Owner){quickSpent=false;quickKey=null;}}
    private void OnManualRecovery() {
        if(vitalRestored || !Owner.IsInCombat || Owner.State.IsDead || !HasRecoveryFeat(MartialRecoveryFeats.Vital))return;
        vitalRestored=true;
        Kingmaker.RuleSystem.Rulebook.Trigger(new Kingmaker.RuleSystem.Rules.Damage.RuleHealDamage(Owner,Owner,3+Owner.Descriptor.Progression.CharacterLevel));
    }

    [JsonProperty] private List<string> known = new();
    [JsonProperty] private List<string> readied = new();
    [JsonProperty] private List<string> spent = new();
    [JsonProperty] private List<int> replacementLevels = new();
    [JsonProperty] private HashSet<string> enabledReactions = new(StringComparer.Ordinal);
    [JsonProperty] private MartialCareerState careers;
    [System.Runtime.Serialization.OnSerializing]
    private void EnsureCareerSaved(System.Runtime.Serialization.StreamingContext _) => State(MartialTrack.Warblade);
    internal MartialTrackState State(MartialTrack track) {
        if (careers == null) {
            careers = new();
            var legacy = careers.For(MartialTrack.Warblade);
            legacy.Known = known ?? new();
            legacy.Readied = readied ?? new();
            legacy.Spent = spent ?? new();
            legacy.ReplacementLevels = replacementLevels ?? new();
            legacy.EnabledReactions = enabledReactions ?? new(StringComparer.Ordinal);
            known = null; readied = null; spent = null; replacementLevels = null; enabledReactions = null;
        }
        return careers.For(track);
    }
    private MartialTrackState WarbladeState => State(MartialTrack.Warblade);
    internal bool TryCommit(WhiteRavenMove move, Func<bool> commitAction) =>
        move?.Stance == false && Commit(new MartialMoveSource(MartialTrack.Warblade, move.Key), commitAction);
    internal bool Knows(MartialMoveSource source) => State(source.Track).Known.Contains(source.MoveId);
    internal bool CanUse(MartialMoveSource source, bool stance) {
        State(source.Track);
        return careers.CanUse(source, stance);
    }
    internal bool Commit(MartialMoveSource source, Func<bool> commitAction) {
        State(source.Track);
        return careers.TryCommit(source, commitAction);
    }
    [JsonProperty] private Dictionary<string,MartialTrack> activeStanceSources = new(StringComparer.Ordinal);
    internal MartialTrack StanceSource(string key) => activeStanceSources.TryGetValue(key,out var track) ? track : MartialTrack.Warblade;
    internal void StanceSource(string key,MartialTrack track) => activeStanceSources[key]=track;
    internal void ClearStanceSource(string key) => activeStanceSources.Remove(key);
    internal bool Enabled(string key) => WarbladeState.EnabledReactions.Contains(key);
    internal bool ToggleReaction(string key) => ToggleReaction(new MartialMoveSource(MartialTrack.Warblade,key));
    private static readonly int[] SwordsageReadied = {4,4,5,5,6,6,6,7,7,8,8,8,9,9,10,10,10,11,11,12};
    internal static (int Known,int Readied,int Stances) AdditionalCaps(MartialTrack track,int level) {
        if(level<1)return (0,0,0);
        level=Math.Min(20,level);
        if(track==MartialTrack.Swordsage) return (level+5,SwordsageReadied[level-1],1+(level>=2?1:0)+(level>=5?1:0)+(level>=9?1:0)+(level>=14?1:0)+(level>=20?1:0));
        return (5+(level-1)/2,5+(level>=10?1:0)+(level>=20?1:0),1+(level>=2?1:0)+(level>=8?1:0)+(level>=14?1:0));
    }
    internal bool LearnExtra(MartialTrack track, WhiteRavenMove move) {
        if(track==MartialTrack.Warblade || Owner.IsInCombat || move?.Supports(track)!=true ||
            !NineSwordsIndex.HasFlow(track,move.Flow) || !NineSwordsContent.LearningAllowed(Owner,move.Key)) return false;
        var state=State(track);
        var source=new MartialMoveSource(track,move.Key);
        var cap=EffectiveCaps(track);
        int maxRank=InitiatorLevelRules.HighestManeuverRank(MartialSourceDispatch.Initiator(Owner,track));
        if(Knows(source) || move.Rank>maxRank || WhiteRaven.Moves.Count(m=>m.Stance==move.Stance && state.Known.Contains(m.Key)) >= (move.Stance?cap.Stances:cap.Known)) return false;
        if(move.Stance && move.Rank>1 && !WhiteRaven.Moves.Any(m=>m.Stance && state.Known.Contains(m.Key)))return false;
        if(!HasExtraPrerequisites(move))return false;
        state.Known.Add(move.Key);
        var ability=move.For(track);
        if(move.Stance)MartialStanceToggles.Grant(Owner,source);
        else if(ability!=null && !Owner.Descriptor.HasFact(ability))Owner.Descriptor.AddFact(ability);
        return true;
    }

    internal bool HasExtraPrerequisites(WhiteRavenMove move, MartialMoveSource? excluding=null) {
        if(move==null)return false;
        State(MartialTrack.Warblade);
        return careers.UniqueKnown(MartialTrainingFeats.FeatKnown(Owner.Descriptor),excluding).Count(key=>key!=move.Key &&
            WhiteRaven.Find(key) is {} known && NineSwordsIndex.Canonical(known.Flow)==NineSwordsIndex.Canonical(move.Flow))>=move.Prerequisite;
    }

    internal bool ToggleReadyExtra(MartialTrack track,WhiteRavenMove move) {
        if(track==MartialTrack.Warblade || Owner.IsInCombat || move?.Stance!=false || !move.Supports(track)) return false;
        var state=State(track);
        if(!state.Known.Contains(move.Key))return false;
        if(state.Readied.Remove(move.Key)) return true;
        if(state.Readied.Count>=EffectiveCaps(track).Readied)return false;
        state.Readied.Add(move.Key);
        return true;
    }

    internal bool ToggleReaction(MartialMoveSource source) {
        var own=State(source.Track);
        bool disable=own.EnabledReactions.Contains(source.MoveId);
        foreach(MartialTrack track in Enum.GetValues(typeof(MartialTrack)))State(track).EnabledReactions.Remove(source.MoveId);
        if(disable)return false;
        own.EnabledReactions.Add(source.MoveId);
        return true;
    }
    internal bool TryArmedSource(string key,out MartialMoveSource selected) {
        foreach(MartialTrack track in Enum.GetValues(typeof(MartialTrack))) {
            if(!State(track).EnabledReactions.Contains(key))continue;
            selected=new MartialMoveSource(track,key);
            return true;
        }
        selected=default;
        return false;
    }

    internal int NextReplacementLevel() => ReplacementSlot(MartialTrack.Warblade);
    internal int ReplacementSlot(MartialTrack track,int rank=1) =>
        State(track).ReplacementSlot(ManeuverTableLevel(track),track==MartialTrack.Warblade?1:rank);
    internal bool CanReplaceFor(MartialTrack track,WhiteRavenMove from,WhiteRavenMove to) =>
        !Owner.IsInCombat && from?.Stance==false && to?.Stance==false && ReplacementSlot(track,to.Rank)>0 &&
        Knows(new MartialMoveSource(track,from.Key)) && !Knows(new MartialMoveSource(track,to.Key)) &&
        to.Rank<=InitiatorLevelRules.HighestManeuverRank(MartialSourceDispatch.Initiator(Owner,track)) &&
        to.Supports(track) && NineSwordsIndex.HasFlow(track,to.Flow) && NineSwordsContent.LearningAllowed(Owner,to.Key) &&
        HasExtraPrerequisites(to,new MartialMoveSource(track,from.Key));

    internal bool Replace(WhiteRavenMove from,WhiteRavenMove to) => ReplaceFor(MartialTrack.Warblade,from,to);
    internal bool ReplaceFor(MartialTrack track,WhiteRavenMove from,WhiteRavenMove to) {
        if(!CanReplaceFor(track,from,to))return false;
        var state=State(track);
        bool wasArmed=state.EnabledReactions.Contains(from.Key);
        if(!state.ExchangeKnown(from.Key,to.Key,ReplacementSlot(track,to.Rank)))return false;
        if(quickTrack==track && quickKey==from.Key)quickKey=null;
        if(wasArmed && from.Toggle && !TryArmedSource(from.Key,out _))WhiteRavenRules.Remove(Owner,from.Buff);
        if(from.For(track) is {} old)Owner.Descriptor.RemoveFact(old);
        if(to.For(track) is {} next && !Owner.Descriptor.HasFact(next))Owner.Descriptor.AddFact(next);
        return true;
    }

    internal bool Knows(WhiteRavenMove move) => WarbladeState.Known.Contains(move.Key);
    internal bool Ready(WhiteRavenMove move) => WarbladeState.Readied.Contains(move.Key);
    internal bool Spent(WhiteRavenMove move) => WarbladeState.Spent.Contains(move.Key);
    internal bool CanUse(WhiteRavenMove move) =>
        Knows(move) && (move.Stance || Ready(move) && !Spent(move));

    internal bool Learn(WhiteRavenMove move) {
        if (move.Flow is "devoted" or "desert" or "shadow" or "sun" || Owner.IsInCombat || Knows(move) || Warblade.ClassLevel(Owner.Descriptor) < 1 ||
            !move.Supports(MartialTrack.Warblade) || !NineSwordsIndex.HasFlow(MartialTrack.Warblade,move.Flow) || !NineSwordsContent.LearningAllowed(Owner,move.Key) ||
            (move.Stance && !WhiteRavenPanel.InStanceLearningSlot(Owner, move)) ||
            Warblade.MaxRank(Owner.Descriptor) < move.Rank ||
            !HasExtraPrerequisites(move)) return false;
        var cap = EffectiveCaps(MartialTrack.Warblade);
        if (WhiteRaven.Moves.Count(m => m.Stance == move.Stance && Knows(m)) >=
            (move.Stance ? cap.Stances : cap.Known)) return false;
        WarbladeState.Known.Add(move.Key);
        if(move.Stance)MartialStanceToggles.Grant(Owner,new MartialMoveSource(MartialTrack.Warblade,move.Key));
        else if (move.Ability != null && !Owner.Descriptor.HasFact(move.Ability)) Owner.Descriptor.AddFact(move.Ability);
        return true;
    }

    internal bool ToggleReady(WhiteRavenMove move) {
        if (Owner.IsInCombat || move.Stance || !Knows(move)) return false;
        if (WarbladeState.Readied.Remove(move.Key)) return true;
        if (WarbladeState.Readied.Count >= EffectiveCaps(MartialTrack.Warblade).Readied) return false;
        WarbladeState.Readied.Add(move.Key);
        return true;
    }

    internal bool Spend(WhiteRavenMove move) =>
        move?.Stance == false && WarbladeState.Reserve(move.Key);

    internal bool HasSpent => WarbladeState.Spent.Count != 0;
    internal void Recover() {if(!HasSpent)return;WarbladeState.Spent.Clear();OnManualRecovery();}

    private int OpeningGrants {
        get {
            int level=ManeuverTableLevel(MartialTrack.Crusader);
            return (level>=20?4:level>=10?3:2)+(HasRecoveryFeat(MartialRecoveryFeats.ExtraGrant)?1:0);
        }
    }
    internal void BeginCrusaderIfNeeded() {
        if(!Owner.IsInCombat || !WhiteRaven.IsTb || !MartialCareerRecovery.IsOwnedBy(Owner,MartialTrack.Crusader))return;
        var track=State(MartialTrack.Crusader);
        if(!track.GrantStarted)track.StartGrants(OpeningGrants,new Random(Guid.NewGuid().GetHashCode()));
    }
    internal void EndCrusaderTurn(long roundNumber) {
        var track=State(MartialTrack.Crusader);
        if(track.GrantStarted){int spent=track.Spent.Count;if(track.EndOwnTurn(roundNumber,OpeningGrants) && spent>0 && track.Spent.Count==0)OnManualRecovery();}
    }
    internal bool CanRecoverSwordsage => State(MartialTrack.Swordsage).PickRecovery()!=null;
    internal void RecoverSwordsage() {
        var t=State(MartialTrack.Swordsage);
        if(t.PickRecovery() is not {} choice || !t.RecoverOne(choice,false))return;
        t.RecoveryChoice=null;
        OnManualRecovery();
    }

    public void HandleUnitJoinCombat(UnitEntityData unit) {
        if(unit!=Owner)return;
        WarbladeState.Spent.Clear();vitalRestored=false;quickKey=null;
        State(MartialTrack.Swordsage).Spent.Clear();
        BeginCrusaderIfNeeded();
    }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {
        if(unit!=Owner)return;
        WarbladeState.Spent.Clear();vitalRestored=false;quickKey=null;
        var ss=State(MartialTrack.Swordsage);ss.Spent.Clear();ss.RecoveryChoice=null;
        var c=State(MartialTrack.Crusader);c.GrantStarted=false;c.GrantCursor=0;c.GrantOrder.Clear();c.Spent.Clear();
    }
}
