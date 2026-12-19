using Newtonsoft.Json;

namespace Qqyx3RExpansion.NineSwords;

internal enum MartialTrack { Warblade = 0, Swordsage = 1, Crusader = 2 }
internal readonly record struct MartialMoveSource(MartialTrack Track, string MoveId);

[JsonObject(MemberSerialization.OptIn)]
internal sealed class MartialTrackState {
    [JsonProperty] public List<string> Known = new();
    [JsonProperty] public List<string> Readied= new();
    [JsonProperty] public List<string> Spent= new();
    [JsonProperty] public List<int> ReplacementLevels= new();
    [JsonProperty] public HashSet<string> EnabledReactions= new(StringComparer.Ordinal);
    [JsonProperty] public List<string> GrantOrder= new();
    [JsonProperty] public int GrantCursor;
    [JsonProperty] public long LastTurnEnd= -1;
    [JsonProperty] public bool GrantStarted;
    [JsonProperty] public uint GrantRandomState;
    [JsonProperty] public string RecoveryChoice;
    [JsonProperty] public string SpiritHealTarget;

    internal int ReplacementSlot(int tableLevel,int neededRank=1) {
        // Ownership is per track. A saved, lower-level choice cannot be promoted
        // into another high-level choice simply by postponing the selection.
        for(int lvl=4;lvl<=Math.Min(20,tableLevel);lvl+=2)
            if(!ReplacementLevels.Contains(lvl) && Math.Min(9,1+(lvl-1)/2)>=neededRank)return lvl;
        return 0;
    }

    internal bool ExchangeKnown(string from,string to,int slot) {
        if(slot<4 || slot>20 || slot%2!=0 || ReplacementLevels.Contains(slot) ||
           string.IsNullOrEmpty(to) || !Known.Contains(from) || Known.Contains(to))return false;
        Known[Known.IndexOf(from)]=to;
        int i=Readied.IndexOf(from);
        if(i>=0)Readied[i]=to;
        Spent.Remove(from);EnabledReactions.Remove(from);
        if(RecoveryChoice==from)RecoveryChoice=null;
        ReplacementLevels.Add(slot);
        return true;
    }

    internal bool Reserve(string id) {
        if (!Known.Contains(id) || !Readied.Contains(id) || Spent.Contains(id)) return false;
        Spent.Add(id);
        return true;
    }

    internal bool TryCommit(string id, Func<bool> commitAction) {
        if (!Reserve(id)) return false;
        bool accepted = false;
        try { return accepted = commitAction(); }
        finally { if (!accepted) Spent.Remove(id); }
    }

    internal bool HasSpentReady(string id) => id!=null && Known.Contains(id) && Readied.Contains(id) && Spent.Contains(id);
    internal string PickRecovery() {
        if (HasSpentReady(RecoveryChoice)) return RecoveryChoice;
        if (Spent.Count == 0) return null;
        string sole = null;
        foreach (var id in Spent) {
            if (!HasSpentReady(id)) continue;
            if (sole != null) return null;
            sole = id;
        }
        return sole;
    }

    internal bool RecoverOne(string id,bool ensureGranted) {
        if(!Known.Contains(id)||!Readied.Contains(id)||!Spent.Remove(id))return false;
        if(!ensureGranted||IsGranted(id))return true;
        int index=GrantOrder.IndexOf(id);
        if(index>=GrantCursor)GrantOrder.RemoveAt(index);
        GrantOrder.Insert(GrantCursor,id);
        GrantCursor++;
        return true;
    }


    internal bool IsGranted(string id) => GrantOrder.Take(GrantCursor).Contains(id);

    internal void StartGrants(int openingCount, Random random) {
        LastTurnEnd = -1;
        GrantStarted = true;
        GrantRandomState = (uint)random.Next() + 1u;
        Redeal(openingCount);
    }

    private void Redeal(int openingCount) {
        Spent.Clear();
        GrantOrder = Readied.Where(Known.Contains).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        for (int i = GrantOrder.Count - 1; i > 0; i--) {
            // Nonzero persisted xorshift state: save/load does not change later deals.
            uint x = GrantRandomState == 0 ? 1u : GrantRandomState;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            GrantRandomState = x;
            int j = (int)(x % (uint)(i + 1));
            (GrantOrder[i], GrantOrder[j]) = (GrantOrder[j], GrantOrder[i]);
        }
        GrantCursor = Math.Min(Math.Max(openingCount, 0), GrantOrder.Count);
    }

    internal bool EndOwnTurn(long turnId, int openingCount) {
        if (!GrantStarted || turnId <= LastTurnEnd || GrantOrder.Count == 0) return false;
        LastTurnEnd = turnId;
        if (GrantCursor < GrantOrder.Count) GrantCursor++;
        else Redeal(openingCount);
        return true;
    }
}

[JsonObject(MemberSerialization.OptIn)]
internal sealed class MartialCareerState {
    [JsonProperty] public Dictionary<MartialTrack, MartialTrackState> Tracks = new();

    internal IEnumerable<string> UniqueKnown(IEnumerable<string> independentlyKnown, MartialMoveSource? excluding=null) =>
        Tracks.SelectMany(entry=>entry.Value.Known.Where(id=>excluding!=new MartialMoveSource(entry.Key,id)))
            .Concat(independentlyKnown).Distinct(StringComparer.Ordinal);

    internal bool CanUse(MartialMoveSource source, bool stance) =>
        Tracks.TryGetValue(source.Track, out var state) && state.Known.Contains(source.MoveId) &&
        (stance || state.Readied.Contains(source.MoveId) && !state.Spent.Contains(source.MoveId) &&
            (source.Track != MartialTrack.Crusader || state.IsGranted(source.MoveId)));

    internal bool TryCommit(MartialMoveSource source, Func<bool> commitAction) =>
        CanUse(source, false) && For(source.Track).TryCommit(source.MoveId, commitAction);
    internal MartialTrackState For(MartialTrack track) {
        if (!Tracks.TryGetValue(track, out var state)) Tracks[track] = state = new();
        return state;
    }
}
