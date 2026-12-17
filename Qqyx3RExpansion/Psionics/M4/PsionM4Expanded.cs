using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

/// <summary>One independently persisted extra known-power choice for each rank of the repeatable feat.</summary>
internal static class PsionM4Expanded {
    internal const string Blueprint = "71d168fcbb87447daf7ec847cafee0a3";
    internal const int MaxFeatRanks = 20;
    internal static BlueprintFeature Feature { get; private set; }
    private static readonly IReadOnlyDictionary<int,string> NoChoices =
        new System.Collections.ObjectModel.ReadOnlyDictionary<int,string>(new Dictionary<int,string>());
    [ThreadStatic] private static UnitEntityData ignoringDeactivatingFeat;

    internal static void Configure() {
        if (Feature != null) return;
        Feature = FeatureConfigurator.New("QqyxPsionM4.ExpandedKnowledge", Blueprint).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4.ExpandedKnowledge.Name", "Expanded Knowledge", "扩展知识"))
            .SetDescription(PsionClass.L("M4.ExpandedKnowledge.Desc",
                "Requires ML 3. Each time you take this feat, learn one additional psionic power at least one power rank below the highest rank you can manifest. Powers from other disciplines are eligible. Pick an unknown power from the Expanded Knowledge section of the psionics panel.",
                "要求 ML 3。每次选取本专长，可额外学习一项尚未学会的异能，环级至少比你能显现的最高环级低一环，允许跨能系选择。请在灵能面板的扩展知识区域选择。"))
            .SetIcon(PsionPowers.RequireIcon("icon_expanded_knowledge.png"))
            .SetRanks(MaxFeatRanks).SetGroups(FeatureGroup.Feat)
            .AddComponent(new PsionExpandedKnowledgePrerequisite())
            .AddComponent(new PsionExpandedKnowledgeRefresh())
            .Configure();
    }

    internal static int Slots(UnitEntityData unit) => unit == null || Feature == null || ReferenceEquals(unit,ignoringDeactivatingFeat)
        ? 0 : Math.Max(0, unit.Progression.Features.GetRank(Feature));

    internal static int HighestManifestableRank(UnitEntityData unit) {
        if (unit == null || PsionClass.Level(unit) <= 0) return 0;
        int sml = PsionClass.EffectiveManifestingLevel(unit);
        int ml = PsionClass.ManifestingLevel(unit, sml);
        int intelligence = unit.Stats.Intelligence.CalculatePermanentValueWithoutEnhancement();
        return Math.Max(0, Math.Min(PsionClass.MaximumLevel(sml), Math.Min(intelligence - 10, (ml + 1) / 2)));
    }
    internal static int RankLimit(UnitEntityData unit) =>
        unit != null && PsionClass.ManifestingLevel(unit) >= 3 ? Math.Max(0, HighestManifestableRank(unit) - 1) : 0;

    internal static IReadOnlyDictionary<int,string> Choices(UnitEntityData unit) =>
        unit?.Get<PsionExpandedKnowledgeSlots>()?.Entries ?? NoChoices;

    internal static bool HasChoice(UnitEntityData unit, string id) {
        if (string.IsNullOrEmpty(id)) return false;
        int rank = Slots(unit);
        return Choices(unit).Any(entry => entry.Key >= 1 && entry.Key <= rank
            && string.Equals(entry.Value,id,StringComparison.Ordinal));
    }

    private static bool ReservedNormally(UnitEntityData unit, string id) =>
        unit?.Get<UnitPartPsionicPool>()?.LearnedPsionPowers.Values
            .Any(v => string.Equals(v, id, StringComparison.Ordinal)) == true;

    internal static IEnumerable<PsionLearning.Power> Candidates(UnitEntityData unit, int slot) {
        if (slot < 1 || slot > Slots(unit) || Choices(unit).ContainsKey(slot)) return Enumerable.Empty<PsionLearning.Power>();
        int limit = RankLimit(unit);
        return PsionLearning.Catalog.Where(p => Eligible(p, limit)
            && !HasChoice(unit, p.Id) && !ReservedNormally(unit, p.Id)
            && p.TryAbility(out var bp) && !unit.HasFact(bp)).ToArray();
    }

    private static bool Eligible(PsionLearning.Power power, int limit) =>
        power.Rank is > 0 and < 10 && power.Rank <= limit;

    internal static IEnumerable<PsionLearning.Power> ValidLearned(UnitEntityData unit) {
        int owned = Slots(unit);
        if (owned < 1) yield break;
        int limit = RankLimit(unit);
        if (limit < 1) yield break;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in Choices(unit).OrderBy(x => x.Key)) {
            if (pair.Key < 1 || pair.Key > owned || string.IsNullOrEmpty(pair.Value) || !seen.Add(pair.Value)
                || ReservedNormally(unit,pair.Value)) continue;
            var p = PsionLearning.Catalog.FirstOrDefault(v => string.Equals(v.Id,pair.Value,StringComparison.Ordinal));
            if (p != null && Eligible(p,limit) && p.TryAbility(out _)) yield return p;
        }
    }

    internal static bool TryLearn(UnitEntityData unit, int slot, string powerId) {
        var power = Candidates(unit, slot).FirstOrDefault(p => string.Equals(p.Id,powerId,StringComparison.Ordinal));
        if (power == null || !power.TryAbility(out var ability) ||
            !PsionLearning.TryGrant(unit, ability, out var native, out _)) return false;

        var part = unit.Parts.Ensure<PsionExpandedKnowledgeSlots>();
        if (part.Entries.ContainsKey(slot)) return false;
        part.Mutable.Add(slot, power.Id);
        // Ability-added listeners may have reconciled the native menu during the initial grant,
        // before this known-power source was committed. Recheck with the slot now visible.
        if (!PsionLearning.TryGrant(unit, ability, out native, out _)) {
            part.Mutable.Remove(slot);
            PsionLearning.RefreshFacts(unit);
            return false;
        }
        PsionLearning.NotifyNativeMenu(native);
        PsionLearning.RefreshFacts(unit);
        return true;
    }

    internal static void Sync(UnitEntityData unit, bool deactivating = false) {
        if (unit?.IsInGame != true || unit.Get<PsionExpandedKnowledgeSlots>() == null) return;
        var before = ignoringDeactivatingFeat;
        try {
            if (deactivating) ignoringDeactivatingFeat = unit;
            PsionLearning.RefreshFacts(unit);
        }
        finally { ignoringDeactivatingFeat = before; }
    }
}

public sealed class PsionExpandedKnowledgeSlots : UnitPart {
    [JsonProperty] private Dictionary<int,string> entries = new();
    internal Dictionary<int,string> Mutable => entries ??= new();
    internal IReadOnlyDictionary<int,string> Entries => Mutable;
    public override void OnPostLoad() => PsionM4Expanded.Sync(Owner);
}
public sealed class PsionExpandedKnowledgePrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        unit?.Unit != null && PsionClass.ManifestingLevel(unit.Unit) >= 3;
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("Manifester level 3", "显能者等级 3");
}
public sealed class PsionExpandedKnowledgeRefresh : UnitFactComponentDelegate, IFeatureRankHandler {
    public override void OnActivate() { if (!Fact.IsReapplying) PsionM4Expanded.Sync(Owner); }
    public override void OnDeactivate() { if (!Fact.IsReapplying) PsionM4Expanded.Sync(Owner, true); }
    public void HandleUnitGainFeatureRank(Feature feature) {
        if (feature.Blueprint == PsionM4Expanded.Feature) PsionM4Expanded.Sync(Owner);
    }
    public void HandleUnitLostFeatureRank(Feature feature) {
        if (feature.Blueprint == PsionM4Expanded.Feature) PsionM4Expanded.Sync(Owner);
    }
}

