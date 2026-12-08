namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Choices {
    internal const string Animal = "animal-affinity", Concussion = "concussion-blast",
        Mental = "mental-disruption", Pain = "inflict-pain", Swap = "dimension-swap",
        Brain = "brain-lock", EnergyAdaptation = "energy-adaptation-specified";

    internal static int BitCount(int mask) {
        int count = 0;
        for (int i = 0; i < 6; i++) count += (mask >> i) & 1;
        return count;
    }
    internal static int AnimalExtra(int mask) => (BitCount(mask) - 1) * 5;
    internal static bool Split(string id) => id is Concussion or Mental or PsionL3Choices.TimeHop or PsionL4Choices.Dominate or PsionL4Choices.Twist or PsionL5.Temporal or PsionL5Current.Id;
    internal static bool Exact(string id) => Split(id) || id is Animal or Pain or Swap or Brain || PsionL3Choices.Exact(id);
    internal static int Cap(string id) => id switch {
        Animal => 25, Brain => 4, Swap => 6, _ => PsionL3Choices.Cap(id),
    };
    internal static bool Accepts(string id, PsionicCastOptions choice) => id switch {
        Animal => choice.MenuOption is >= 1 and <= 63 && choice.Extra == AnimalExtra(choice.MenuOption),
        Concussion or Mental => choice.Extra % 2 == 0 && choice.MenuOption >= 0 && choice.MenuOption <= choice.Extra / 2,
        EnergyAdaptation => choice.MenuOption is >= 1 and <= 5 && choice.Extra is 0 or 4,
        Brain or Swap => choice.MenuOption == 0 && choice.Extra % 2 == 0 && choice.Extra <= Cap(id),
        _ => PsionL4Choices.HasPanel(id) ? PsionL4Choices.Accepts(id,choice) : PsionL3Choices.Accepts(id,choice),
    };
    internal static int MentalRadius(int slots) => 10 + 5 * slots;
    internal static int TargetCount(string id, int extra, int menu) => id switch {
        Concussion or PsionL3Choices.TimeHop => 1 + menu, Pain => 1 + extra / 2, Swap => 2, PsionL4Choices.Twist => 1,
        PsionL4Choices.Dominate => PsionL4Choices.DominateCount(extra,menu), PsionL5.Temporal => Math.Max(1,extra/4), PsionL5Current.Id=>2+menu, _ => 0,
    };
    internal static bool UsesPick(string id) => id is Concussion or Pain or Swap or Mental or PsionL3Choices.TimeHop or PsionL4Choices.Dominate or PsionL4Choices.Twist or PsionL5.Temporal or PsionL5Current.Id;
    internal static int ExtraDifficulty(string id, PsionicCastOptions choice) =>
        id == Mental ? choice.Extra / 2 - choice.MenuOption : PsionL4Choices.Difficulty(id,choice);
}
