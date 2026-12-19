using System;

namespace Qqyx3RExpansion.NineSwords;

internal static class WarbladeProgression {
    // Uses the career allowance table level, not initiator level. Level 20 keeps the supplied six slots.
    private static readonly int[] Known = { 0, 3,4,5,5,6,6,7,7,8,8,9,9,10,10,11,11,12,12,13,13 };
    private static readonly int[] Ready = { 0, 3,3,3,4,4,4,4,4,4,5,5,5,5,5,6,6,6,6,6,6 };
    private static readonly int[] Stances = { 0, 1,1,1,2,2,2,2,2,2,3,3,3,3,3,3,4,4,4,4,4 };
    internal static (int Known, int Readied, int Stances) At(int classLevel) {
        int i = Math.Max(0, Math.Min(20, classLevel));
        return (Known[i], Ready[i], Stances[i]);
    }
    internal static bool MayReplaceManeuverAt(int classLevel) =>
        classLevel >= 4 && classLevel <= 20 && classLevel % 2 == 0;
}
