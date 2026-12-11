#if QQYX_3R_112
using BlueprintCore.Blueprints.References;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;

namespace Qqyx3RExpansion.Polymorph3R;

internal static class ThreeRAlterForms {
    internal static readonly ThreeRFormSpec[] All = {
        // Model blueprints are 3D/animation proxies only; eligibility and mechanics never derive from them.
        new("troglodyte", "Troglodyte", "战蜥人", 1, ThreeRCreatureKind.Humanoid, Size.Medium, 6, 30,
            "82e18082c3477d747b45265b9aa99249", true, BiteCount: 1, BiteDice: 1, BiteDie: 4, SecondaryBite: true),
        new("azer", "Azer", "火矮人", 2, ThreeRCreatureKind.Outsider, Size.Medium, 6, 30,
            "9998c620c698fff4d8d35cccda26db6d", true),
        new("small-xorn", "Small Xorn", "小索尔石怪", 3, ThreeRCreatureKind.Outsider, Size.Small, 12, 20,
            "a940662426e68524680bc06e1794fa8d", false, BiteCount: 1, BiteDice: 2, BiteDie: 8, ClawCount: 3, ClawDie: 3),
        new("abyssal-eviscerator", "Abyssal Eviscerator", "深渊开膛魔", 4, ThreeRCreatureKind.Outsider, Size.Medium, 10, 30,
            "f8311e813bd754645b36d62e20cabe78", false, ClawCount: 2, ClawDie: 6, RakeCount: 1, RakeDie: 6),
        new("dwarf-ancestor", "Dwarf Ancestor", "矮人始祖", 5, ThreeRCreatureKind.Outsider, Size.Large, 18, 20,
            "3425924a5b6a20b4f9e95d7e9fa3ccff", true),
    };

    // D&D 3.5 treats an Elemental or Giant as its own broad kind. Read those specializations
    // before the corresponding Pathfinder subtype's broader type. Never inspect unit.HasFact().
    private static readonly (string Id, ThreeRCreatureKind Kind)[] KindMarkers = {
        (FeatureRefs.UndeadType.ToString(), ThreeRCreatureKind.Undead),
        (FeatureRefs.ConstructType.ToString(), ThreeRCreatureKind.Construct),
        (FeatureRefs.SubtypeElemental.ToString(), ThreeRCreatureKind.Elemental),
        (FeatureRefs.GiantSubtype.ToString(), ThreeRCreatureKind.Giant),
        ("b0efed5c0c814e3486fb8c8932af3bcc", ThreeRCreatureKind.Ooze),
        (FeatureRefs.AberrationType.ToString(), ThreeRCreatureKind.Aberration),
        (FeatureRefs.DragonType.ToString(), ThreeRCreatureKind.Dragon),
        (FeatureRefs.FeyType.ToString(), ThreeRCreatureKind.Fey),
        (FeatureRefs.MonstrousHumanoidType.ToString(), ThreeRCreatureKind.MonstrousHumanoid),
        (FeatureRefs.OutsiderType.ToString(), ThreeRCreatureKind.Outsider),
        (FeatureRefs.MagicalBeastType.ToString(), ThreeRCreatureKind.MagicalBeast),
        (FeatureRefs.AnimalType.ToString(), ThreeRCreatureKind.Animal),
        (FeatureRefs.PlantType.ToString(), ThreeRCreatureKind.Plant),
        (FeatureRefs.VerminType.ToString(), ThreeRCreatureKind.Vermin),
    };

    internal static ThreeRCreatureKind OriginalType(UnitEntityData unit) {
        if (unit?.OriginalBlueprint is not { } original) return ThreeRCreatureKind.Unknown;
        // Actual selected character race is persisted separately from the generic
        // player unit template. A transformation changes the view/facts, not this race.
        var race = unit.Progression.Race ?? original.Race;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fact in original.AddFacts) {
            if (fact != null) ids.Add(fact.AssetGuid.ToString());
        }
        if (race != null) {
            foreach (var fact in race.Features) {
                if (fact != null) ids.Add(fact.AssetGuid.ToString());
            }
        }
        foreach (var marker in KindMarkers)
            if (ids.Contains(marker.Id)) return marker.Kind;
        if (original.Faction?.AssetGuid.ToString() is "24a215bb66e34153b4d648829c088ae6" or "85e3fd9173cb404997c6f9bc1742e117"
            || original.Type?.name.StartsWith("Ooze", StringComparison.OrdinalIgnoreCase) == true) return ThreeRCreatureKind.Ooze;
        return RaceFallback(race?.name);
    }

    private static ThreeRCreatureKind RaceFallback(string name) => name switch {
        "AasimarRace" or "TieflingRace" or "OreadRace" or "FetchlingRace" or "BralaniRace" or
        "CambionRace" or "ColoxusRace" or "ErinyesRace" or "SuccubusRace" or "SuccubusIncubusRace" or
        "AscendingSuccubus" => ThreeRCreatureKind.Outsider,
        "GhoulRace" or "GhoulRaceSmall" or "SkeletonRace" or "ZombiesRace" => ThreeRCreatureKind.Undead,
        "HumanRace" or "HumanThinRace" or "DwarfRace" or "ElfRace" or "HalfElfRace" or "HalfOrcRace" or
        "HalflingRace" or "GnomeRace" or "GoblinRace" or "KitsuneRace" or "MongrelmanRace" or "DhampirRace" or
        "SarcorianRace" or "SarcorianChildRace" or "QqyxKalashtarRace" => ThreeRCreatureKind.Humanoid,
        _ => ThreeRCreatureKind.Unknown,
    };
}
#endif
