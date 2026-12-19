using Kingmaker.Enums;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>Book of Nine Swords, pp. 41–42. Tabletop-only weapons are not approximated by other categories.</summary>
internal static class DisciplineWeapons {
    private static readonly IReadOnlyList<WeaponCategory> Empty = Array.Empty<WeaponCategory>();
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<WeaponCategory>> All =
        new Dictionary<string, IReadOnlyList<WeaponCategory>>(StringComparer.Ordinal) {
            ["desertwind"] = List(WeaponCategory.Scimitar, WeaponCategory.LightMace, WeaponCategory.LightPick,
                WeaponCategory.Spear, WeaponCategory.Falchion),
            ["devotedspirit"] = List(WeaponCategory.Falchion, WeaponCategory.Greatclub, WeaponCategory.Longsword),
            ["diamondmind"] = List(WeaponCategory.Rapier, WeaponCategory.Shortspear, WeaponCategory.BastardSword,
                WeaponCategory.Trident),
            ["ironheart"] = List(WeaponCategory.BastardSword, WeaponCategory.DwarvenWaraxe, WeaponCategory.Longsword,
                WeaponCategory.DoubleSword),
            ["settingsun"] = List(WeaponCategory.Shortsword, WeaponCategory.Nunchaku, WeaponCategory.UnarmedStrike,
                WeaponCategory.Quarterstaff),
            ["shadowhand"] = List(WeaponCategory.Dagger, WeaponCategory.Sai, WeaponCategory.Shortsword,
                WeaponCategory.UnarmedStrike),
            ["stonedragon"] = List(WeaponCategory.Greatsword, WeaponCategory.Greataxe, WeaponCategory.HeavyMace,
                WeaponCategory.UnarmedStrike),
            ["tigerclaw"] = List(WeaponCategory.Kukri, WeaponCategory.Kama, WeaponCategory.Handaxe, WeaponCategory.Claw,
                WeaponCategory.Greataxe, WeaponCategory.UnarmedStrike),
            ["whiteraven"] = List(WeaponCategory.Longsword, WeaponCategory.Battleaxe, WeaponCategory.Warhammer,
                WeaponCategory.Greatsword),
        };

    private static IReadOnlyList<WeaponCategory> List(params WeaponCategory[] categories) =>
        Array.AsReadOnly(categories);

    private static string Key(string discipline) => discipline?.Trim().ToLowerInvariant() switch {
        "desert" or "desert wind" or "漠风" or "漠风流" or "沙漠之风" => "desertwind",
        "devoted" or "devoted spirit" or "虔心" or "虔心流" => "devotedspirit",
        "diamond" or "diamond mind" or "钢魂" or "钢魂流" => "diamondmind",
        "iron" or "iron heart" or "铁心" or "铁心流" => "ironheart",
        "sun" or "setting sun" or "暮日" or "暮日流" => "settingsun",
        "shadow" or "shadow hand" or "影手" or "影手流" => "shadowhand",
        "stone" or "stone dragon" or "石龙" or "石龙流" => "stonedragon",
        "tiger" or "tiger claw" or "虎爪" or "虎爪流" => "tigerclaw",
        "white" or "white raven" or "白鸦" or "白鸦流" => "whiteraven",
        null => "",
        string key => key,
    };

    /// <summary>Preferred is a property used by specific features, not an equipment restriction on maneuvers.</summary>
    internal static IReadOnlyList<WeaponCategory> Categories(string discipline) =>
        All.TryGetValue(Key(discipline), out var categories) ? categories : Empty;

    internal static bool IsPreferred(string discipline, WeaponCategory category) =>
        Categories(discipline).Contains(category);
}
