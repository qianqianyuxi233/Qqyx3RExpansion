using Kingmaker.Enums;
using Qqyx3RExpansion.NineSwords;

int checks = 0;
void Check(bool ok, string what) {
    ++checks;
    if (!ok) throw new InvalidOperationException(what);
}

var data = new (string Key, string[] Aliases, string List)[] {
    ("Desert Wind", ["desert", "DesertWind", "漠风", "漠风流"], "Scimitar LightMace LightPick Spear Falchion"),
    ("Devoted Spirit", ["devoted", "DevotedSpirit", "虔心", "虔心流"], "Falchion Greatclub Longsword"),
    ("Diamond Mind", ["diamond", "DiamondMind", "钢魂", "钢魂流"], "Rapier Shortspear BastardSword Trident"),
    ("Iron Heart", ["iron", "IronHeart", "铁心", "铁心流"], "BastardSword DwarvenWaraxe Longsword DoubleSword"),
    ("Setting Sun", ["sun", "SettingSun", "暮日", "暮日流"], "Shortsword Nunchaku UnarmedStrike Quarterstaff"),
    ("Shadow Hand", ["shadow", "ShadowHand", "影手", "影手流"], "Dagger Sai Shortsword UnarmedStrike"),
    ("Stone Dragon", ["stone", "StoneDragon", "石龙", "石龙流"], "Greatsword Greataxe HeavyMace UnarmedStrike"),
    ("Tiger Claw", ["tiger", "TigerClaw", "虎爪", "虎爪流"], "Kukri Kama Handaxe Claw Greataxe UnarmedStrike"),
    ("White Raven", ["white", "WhiteRaven", "白鸦", "白鸦流"], "Longsword Battleaxe Warhammer Greatsword"),
};
foreach (var (key, aliases, list) in data) {
    var expected = list.Split().Select(Enum.Parse<WeaponCategory>).ToArray();
    var actual = DisciplineWeapons.Categories(key);
    Check(actual.SequenceEqual(expected), key + " inventory");
    foreach (var alias in aliases)
        Check(DisciplineWeapons.Categories($" {alias} ").SequenceEqual(expected), $"{key} alias {alias}");
    foreach (var category in Enum.GetValues<WeaponCategory>())
        Check(DisciplineWeapons.IsPreferred(key, category) == expected.Contains(category), $"{key}/{category}");
}
Check(!DisciplineWeapons.Categories(null).Any(), "null discipline");
Check(!DisciplineWeapons.Categories("nonexistent").Any(), "unknown discipline");
Check(!DisciplineWeapons.IsPreferred("Shadow Hand", WeaponCategory.Siangham), "disabled Siangham");
Check(!DisciplineWeapons.IsPreferred("Devoted Spirit", WeaponCategory.EarthBreaker), "not a maul replacement");
Check(!DisciplineWeapons.IsPreferred("White Raven", WeaponCategory.Bardiche), "not a halberd replacement");
try {
    ((IList<WeaponCategory>)DisciplineWeapons.Categories("White Raven"))[0] = WeaponCategory.Longbow;
    throw new InvalidOperationException("preferred weapon list must be immutable");
} catch (NotSupportedException) {
    ++checks;
}
Console.WriteLine($"Discipline preferred weapons: {checks} checks passed.");
