namespace Qqyx3RExpansion.Psionics;

internal static class PsionSkinDay {
    private const int SlotsPerDay = 4; // 0..3 uses spent; zero is also a newly created item's Charges.
    private const long Dawn = 6 * TimeSpan.TicksPerHour;

    private static int DayKey(TimeSpan gameTime) {
        // Time-of-day is the native in-game clock. At 06:00 the item begins its next allowance.
        long positive = Math.Max(0L, gameTime.Ticks);
        long days = positive / TimeSpan.TicksPerDay;
        if (positive % TimeSpan.TicksPerDay < Dawn) days--;
        return checked((int)(2L + days));
    }

    internal static int Remaining(int encoded, int limit, TimeSpan gameTime) {
        if (limit < 1 || limit >= SlotsPerDay) return 0;
        int used = encoded > 0 && encoded / SlotsPerDay == DayKey(gameTime) ? encoded % SlotsPerDay : 0;
        return Math.Max(0, limit - used);
    }

    internal static int Spend(int encoded, int limit, TimeSpan gameTime) {
        int available = Remaining(encoded, limit, gameTime);
        return available == 0 ? encoded : checked(SlotsPerDay * DayKey(gameTime) + limit - available + 1);
    }
}
