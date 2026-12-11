namespace Qqyx3RExpansion.Psionics;

internal static class PsionSkinCharges {
    internal static int Remaining(int encoded, int limit) {
        if (limit is < 1 or > 3) return 0;
        // First update of an old save: legacy Charges = 4 * dawn index + uses spent.
        // Preserve those spent uses until the next real rest, ignoring the legacy date.
        int spent = encoded > 3 ? encoded % 4 : Math.Max(0, encoded);
        return Math.Max(0, limit - spent);
    }

    internal static int Spend(int encoded, int limit) {
        int available = Remaining(encoded, limit);
        return available == 0 ? encoded : limit - available + 1;
    }
}
