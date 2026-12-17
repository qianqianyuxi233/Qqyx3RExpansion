using System;
using Kingmaker.Blueprints.Classes;
using Kingmaker.UnitLogic;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>Per-source IL; caller supplies the base-class track and the prestige-class progression policy.</summary>
internal static class InitiatorLevel {
    /// <param name="progression">The live or level-up preview progression.</param>
    /// <param name="track">The base adept class that owns this maneuver/selection; null for a standalone track.</param>
    /// <param name="advancesInFull">Explicit allowlist predicate for prestige classes that advance this track at full rate.</param>
    /// <param name="pendingClass">Exactly one proposed class level, only if not already present in progression.</param>
    internal static int Calculate(UnitProgressionData progression, BlueprintCharacterClass track,
        Func<BlueprintCharacterClass, bool> advancesInFull = null, BlueprintCharacterClass pendingClass = null) {
        if (progression == null) throw new ArgumentNullException(nameof(progression));
        if (track?.IsMythic == true) throw new ArgumentException("Mythic classes are not martial-adept tracks.", nameof(track));

        int full = 0, half = 0;
        void Add(BlueprintCharacterClass characterClass, int levels) {
            if (characterClass == null || characterClass.IsMythic || levels <= 0) return;
            if ((track != null && characterClass.AssetGuid == track.AssetGuid) ||
                advancesInFull?.Invoke(characterClass) == true) {
                full += levels;
            } else {
                half += levels;
            }
        }
        foreach (var entry in progression.Classes)
            Add(entry.CharacterClass, entry.Level);
        if (pendingClass != null)
            Add(pendingClass, 1);

        return InitiatorLevelRules.Calculate(full, half);
    }
}
