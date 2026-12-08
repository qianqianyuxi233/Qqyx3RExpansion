using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.MVVM._VM.Inspect;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UI.MVVM._VM.Tooltip.Utils;
using Kingmaker.Utility;
using Kingmaker.Utility.UnitDescription;
using Kingmaker.View;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Let Astral Constructs use the existing unit inspection UI without making them enemies or party members.</summary>
internal static class PsionAstralInspection
{
    private static bool IsFriendlyConstruct(UnitEntityData unit)
        => unit != null && !unit.IsPlayersEnemy && PsionL1Astral.IsAstralConstruct(unit);

    // The stock InGameInspectVM only opens inspect for enemies; its tooltip template already supports summons.
    [HarmonyPatch(typeof(InGameInspectVM), "OnUnitHover")]
    private static class Hover
    {
        private static bool Prefix(InGameInspectVM __instance, UnitEntityView __0, bool __1,
            ref UnitReference ___m_HoveredUnitReference)
        {
            var unit = __0?.EntityData;
            if (!IsFriendlyConstruct(unit) || !Game.Instance.Player.UISettings.ShowInspect)
                return true;

            if (!__1)
            {
                // Don't clear another unit's tooltip if its hover starts before this leave event.
                if (___m_HoveredUnitReference.Value == unit)
                {
                    ___m_HoveredUnitReference = default;
                    __instance.Tooltip.Value = null;
                }
                return false;
            }

            var previous = ___m_HoveredUnitReference.Value;
            if (previous != null && previous != unit && previous.View?.MouseHighlighted == true)
                return false;

            ___m_HoveredUnitReference = __0.Data;
            __instance.Tooltip.Value = new TooltipTemplateUnitInspect(unit);
            return false;
        }
    }

    [HarmonyPatch(typeof(InGameInspectVM), "OnUnitRightClick")]
    private static class RightClick
    {
        private static bool Prefix(UnitEntityView __0, ref UnitReference ___m_HoveredUnitReference)
        {
            var unit = __0?.EntityData;
            if (!IsFriendlyConstruct(unit) || !Game.Instance.Player.UISettings.ShowInspect)
                return true;

            ___m_HoveredUnitReference = __0.Data;
            TooltipHelper.ShowInfo(new TooltipTemplateUnitInspect(unit), null);
            return false;
        }
    }

    [HarmonyPatch(typeof(InGameInspectVM), "OnUnitInspectRequest")]
    private static class InspectRequest
    {
        private static bool Prefix(UnitEntityView __0, ref UnitReference ___m_HoveredUnitReference)
        {
            var unit = __0?.EntityData;
            if (!IsFriendlyConstruct(unit))
                return true;

            ___m_HoveredUnitReference = __0.Data;
            TooltipHelper.ShowInspectTooltip(unit);
            return false;
        }
    }

    // Native description already takes stats and attacks from the live source unit. It takes features
    // and abilities from a sandbox copy of the base blueprint unless this native flag is retained.
    // Scope the flag to this synchronous description call, including exceptional exits.
    [HarmonyPatch(typeof(UnitDescriptionHelper), nameof(UnitDescriptionHelper.GetDescription),
        new[] { typeof(UnitEntityData), typeof(UnitEntityData), typeof(UnitEntityData) })]
    private static class ActualFacts
    {
        private static void Prefix(UnitEntityData __2, out CountableFlag __state)
        {
            __state = __2 != null && PsionL1Astral.IsAstralConstruct(__2)
                ? __2.State.Features.ActualFactsInspectionAllowed
                : null;
            __state?.Retain();
        }

        private static void Finalizer(CountableFlag __state) => __state?.Release();
    }
}
