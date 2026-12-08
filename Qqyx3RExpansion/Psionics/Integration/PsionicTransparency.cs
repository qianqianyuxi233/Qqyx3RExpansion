using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionicTransparency {
    // Both kinds of powers enter the same native resistance registry and use its highest applicable value.
    public static AddSpellResistance UniversalPowerResistance(ContextValue value) => new() { Value = value };

    // Native dispel candidate selection checks IsFromSpell before the dispel Rulebook event.
    public static ContextActionApplyBuff MarkForDispel(ContextActionApplyBuff action, PsionicPowerDefinition power) {
        action.IsFromSpell = power.Dispellable;
        action.IsNotDispelable = !power.Dispellable;
        return action;
    }
}
