namespace Qqyx3RExpansion.Psionics;

internal static class PsionLevelOneChoices {
    // Kept independent of game objects so choices can be validated in offline rules tests.
    internal const string Construct = "astral-construct", Charm = "psionic-charm";
    internal const int SwiftSurcharge = 6;
    internal const int ConstructMaximumExtra = PsionAstralMenu.MaximumExtra;
    internal static bool UsesMenu(string id) => id is Construct or Charm;
    internal static bool UsesTiming(string id) => id is "defensive-precognition" or "thicken-skin" or PsionL4Choices.Forecast;
    internal static int CharmExtra(int menu) => menu % 3 * 2 + (menu >= 3 ? 4 : 0);
    internal static bool Accepts(string id, PsionicCastOptions choice) => id switch {
        Construct => PsionAstralMenu.Accepts(PsionAstralMenu.Tier(choice.Extra + 1), choice.MenuOption),
        Charm => choice.MenuOption is >= 0 and <= 5 && choice.Extra == CharmExtra(choice.MenuOption),
        _ => PsionL2Choices.Accepts(id, choice),
    };
}
