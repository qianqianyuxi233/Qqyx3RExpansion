using Newtonsoft.Json;
using Kingmaker;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;

namespace Qqyx3RExpansion.NineSwords;

[TypeId("4670ea09da4c49d2b65c581a98727a31")]
public sealed class WhiteRavenPart : UnitPart, IUnitCombatHandler {
    [JsonProperty] private List<string> known = new();
    [JsonProperty] private List<string> readied = new();
    [JsonProperty] private List<string> spent = new();
    [JsonProperty] private List<int> replacementLevels = new();
    [JsonProperty] private HashSet<string> enabledReactions = new(StringComparer.Ordinal);
    internal bool Enabled(string key) => enabledReactions.Contains(key);
    internal bool ToggleReaction(string key) {
        if(enabledReactions.Remove(key))return false;
        enabledReactions.Add(key);return true;
    }

    internal int NextReplacementLevel() {
        int level=Warblade.ClassLevel(Owner.Descriptor);
        for(int i=4;i<=level && i<=20;i+=2) if(!replacementLevels.Contains(i))return i;
        return 0;
    }
    internal bool Replace(WhiteRavenMove from, WhiteRavenMove to) {
        int slot=NextReplacementLevel();
        if(Owner.IsInCombat || slot==0 || from?.Stance!=false || to?.Stance!=false || !Knows(from) || Knows(to)
            || Warblade.MaxRank(Owner.Descriptor)<to.Rank || WhiteRaven.Moves.Count(m=>NineSwordsIndex.Canonical(m.Flow)==NineSwordsIndex.Canonical(to.Flow) && m!=from && Knows(m))<to.Prerequisite)return false;
        known.Remove(from.Key);
        known.Add(to.Key);
        bool wasReady=readied.Remove(from.Key);
        if(wasReady)readied.Add(to.Key);
        spent.Remove(from.Key);
        if(from.Ability!=null)Owner.Descriptor.RemoveFact(from.Ability);
        if(to.Ability!=null && !Owner.Descriptor.HasFact(to.Ability))Owner.Descriptor.AddFact(to.Ability);
        replacementLevels.Add(slot);
        return true;
    }

    internal bool Knows(WhiteRavenMove move) => known.Contains(move.Key);
    internal bool Ready(WhiteRavenMove move) => readied.Contains(move.Key);
    internal bool Spent(WhiteRavenMove move) => spent.Contains(move.Key);
    internal bool CanUse(WhiteRavenMove move) =>
        Knows(move) && (move.Stance || Ready(move) && !Spent(move));

    internal bool Learn(WhiteRavenMove move) {
        if (Owner.IsInCombat || Knows(move) || Warblade.ClassLevel(Owner.Descriptor) < 1 ||
            (move.Stance && !WhiteRavenPanel.InStanceLearningSlot(Owner, move)) ||
            Warblade.MaxRank(Owner.Descriptor) < move.Rank ||
            WhiteRaven.Moves.Count(m=>NineSwordsIndex.Canonical(m.Flow)==NineSwordsIndex.Canonical(move.Flow) && Knows(m)) < move.Prerequisite) return false;
        var cap = WarbladeProgression.At(Warblade.ClassLevel(Owner.Descriptor));
        if (WhiteRaven.Moves.Count(m => m.Stance == move.Stance && Knows(m)) >=
            (move.Stance ? cap.Stances : cap.Known)) return false;
        known.Add(move.Key);
        if (move.Ability != null && !Owner.Descriptor.HasFact(move.Ability)) Owner.Descriptor.AddFact(move.Ability);
        return true;
    }

    internal bool ToggleReady(WhiteRavenMove move) {
        if (Owner.IsInCombat || move.Stance || !Knows(move)) return false;
        if (readied.Remove(move.Key)) return true;
        if (readied.Count >= WarbladeProgression.At(Warblade.ClassLevel(Owner.Descriptor)).Readied) return false;
        readied.Add(move.Key);
        return true;
    }

    internal bool Spend(WhiteRavenMove move) {
        if (!CanUse(move) || move.Stance) return false;
        spent.Add(move.Key);
        return true;
    }

    internal bool HasSpent => spent.Count != 0;
    internal void Recover() => spent.Clear();

    public void HandleUnitJoinCombat(UnitEntityData unit) { if (unit == Owner) Recover(); }
    public void HandleUnitLeaveCombat(UnitEntityData unit) { if (unit == Owner) Recover(); }
}
