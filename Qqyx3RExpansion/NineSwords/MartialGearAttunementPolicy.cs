using System;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialGearAttunementPolicy {
    internal static int MaximumRank(int initiatorLevel) => Math.Max(0,Math.Min(3,(initiatorLevel+1)/2));
    internal static bool StartTimer(string previous,string next) => !string.IsNullOrEmpty(next) && previous!=next;
    internal static TimeSpan Deadline(TimeSpan now) => now+TimeSpan.FromHours(24);
    internal static bool Ready(string selected,string requested,TimeSpan readyAt,TimeSpan now) =>
        !string.IsNullOrEmpty(selected) && selected==requested && readyAt<=now;
}
