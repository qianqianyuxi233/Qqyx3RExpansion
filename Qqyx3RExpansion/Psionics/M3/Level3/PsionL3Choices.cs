namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3Choices {
    internal const string Purification="body-purification", Barrier="mental-barrier", TimeHop="time-hop",
        Transfer="empathic-transfer-hostile", Wall="energy-wall", Retort="energy-retort", Dispel="dispel-psionics";
    internal static bool EnergyMenu(string id) => id is Wall or Retort;
    internal static bool Exact(string id) => id is Purification or Barrier or TimeHop or Transfer or Wall or Retort or Dispel
        or "body-adjustment" or "energy-bolt" or "energy-burst" or "energy-cone" or "psionic-blast" or "touchsight";
    internal static int Cap(string id) => id switch { Transfer=>4, Dispel=>5, _=>int.MaxValue };
    internal static int TransferCap(int extra) => 50 + 10 * Math.Min(4, extra >= 6 ? extra - 6 : extra);
    internal static int Quota(int budget, int size, int index) => size > 0 && index >= 0 && index < size
        ? budget / size + (index < budget % size ? 1 : 0) : 0;
    internal static bool Accepts(string id, PsionicCastOptions choice) => id switch {
        Purification => choice.MenuOption is >=1 and <=6,
        Barrier => choice.MenuOption is 0 or 1 && choice.Extra >= 4 * choice.MenuOption,
        Wall => choice.MenuOption is >=1 and <=4 && choice.Extra==0,
        Retort => choice.MenuOption is >=1 and <=4,
        TimeHop => choice.Extra%2==0 && choice.MenuOption >=0 && choice.MenuOption<=choice.Extra/2
            && choice.Extra/2-choice.MenuOption<=4,
        Transfer => (choice.Extra is >=0 and <=4 || choice.Extra is >=6 and <=10) && choice.MenuOption is >=0 and <=90,
        Dispel => choice.MenuOption==0 && choice.Extra<=5,
        _ => choice.MenuOption==0,
    };
}
