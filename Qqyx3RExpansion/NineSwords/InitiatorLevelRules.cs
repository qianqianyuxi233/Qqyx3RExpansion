using System;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>ToB p.39, Table 3–1. Independent of the panel, combat hooks and blueprint registration.</summary>
internal static class InitiatorLevelRules {
    internal static int Calculate(int fullLevels, int halfLevels) {
        if (fullLevels < 0) throw new ArgumentOutOfRangeException(nameof(fullLevels));
        if (halfLevels < 0) throw new ArgumentOutOfRangeException(nameof(halfLevels));
        return checked(fullLevels + halfLevels / 2);
    }

    internal static int WithMythicBonus(int baseIl,int trackLevel,int mythicRank,bool hasFeat) =>
        checked(baseIl+(hasFeat && trackLevel>0 ? Math.Max(0,mythicRank) : 0));

    internal static int AllowanceTableLevel(int trackLevel,int finalInitiatorLevel) =>
        trackLevel<=0 ? 0 : Math.Min(20,finalInitiatorLevel);

    internal static int HighestManeuverRank(int initiatorLevel) {
        if (initiatorLevel < 0) throw new ArgumentOutOfRangeException(nameof(initiatorLevel));
        // IL 0 has no entry in the original level table; no class-unlock floor is assumed.
        return initiatorLevel == 0 ? 0 : Math.Min(9, 1 + (initiatorLevel - 1) / 2);
    }
}
