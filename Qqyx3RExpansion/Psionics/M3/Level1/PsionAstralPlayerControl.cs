using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.AI;
using Kingmaker.Armies.TacticalCombat;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.GameModes;
using Kingmaker.UI.ActionBar;
using Kingmaker.UI.MVVM._VM.ActionBar;
using Kingmaker.UI.UnitSettings;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.ActivatableAbilities.Restrictions;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Parts;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

// Native personal commands/turns, without recruiting the unit or changing its cleanup.
internal static class PsionAstralPlayerControl {
    internal const string Charge = "c78506dd0e14f7c45a599990e4e65038";
    private const string Cleave = "6447d104a2222c14d9c9b8a36e4eb242";
    private const string PowerAttack = "a7b339e4f6ff93a4697df5d7a87ff619";
    internal const string Smite = "88edc8164f6243f3ad96be8fb2ffc57c";
    private const string SmiteArmed = "515a7be01c81466894e98e95959b57bf";
    private static BlueprintActivatableAbility smiteToggle;

    internal static bool HasPlayerOwner(UnitEntityData unit) {
        var player = Game.Instance?.Player;
        if (player == null || !PsionL1Astral.IsAstralConstruct(unit)) return false;
        var summoner = unit.Get<UnitPartSummonedMonster>()?.Summoner;
        return summoner != null && player.PartyAndPets.Contains(summoner);
    }

    internal static bool CanControl(UnitEntityData unit) {
        var game = Game.Instance;
        return game != null && game.CurrentlyLoadedArea != null && !game.IsLoadingSave
            && (game.CurrentMode == GameModeType.Default || game.CurrentMode == GameModeType.Pause)
            && !TacticalCombatHelper.IsActive && HasPlayerOwner(unit)
            && unit.IsPlayerFaction && !unit.IsPlayersEnemy && !unit.IsDetached && !unit.PreventDirectControl
            && !unit.State.IsUnconscious && !unit.State.IsPanicked && !unit.State.HasCondition(UnitCondition.Confusion)
            && PsionL1Astral.Owned(unit.Get<UnitPartSummonedMonster>()?.Summoner, unit);
    }

    internal static void Configure(Sprite icon) {
        var armed = BlueprintTool.Create<BlueprintBuff>("QqyxAstralSmiteArmed", SmiteArmed);
        armed.m_DisplayName = PsionClass.L("Astral.SmiteReady.Name", "Smite Armed", "重击已准备");
        armed.m_Description = PsionClass.L("Astral.SmiteReady.Desc",
            "Your next successful melee weapon attack spends this construct's daily use of Smite.",
            "下一次近战武器攻击命中时，消耗这只构装体当日的一次重击。");
        armed.m_Icon = icon;
        armed.OnEnable();
        smiteToggle = BlueprintTool.Create<BlueprintActivatableAbility>("QqyxAstralSmiteToggle", Smite);
        smiteToggle.m_DisplayName = PsionClass.L("Astral.SmiteToggle.Name", "Smite", "重击");
        smiteToggle.m_Description = PsionClass.L("Astral.SmiteToggle.Desc",
            "Free toggle. While armed, your next successful melee attack adds damage equal to this construct's HD. Once per day. A miss does not spend it.",
            "自由开关。开启后，下一次近战攻击命中将额外造成等于构装体 HD 的伤害。每天一次；未命中不消耗。");
        smiteToggle.m_Icon = icon;
        smiteToggle.m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(SmiteArmed);
        smiteToggle.ActivationType = AbilityActivationType.Immediately;
        smiteToggle.m_ActivateWithUnitCommand = UnitCommand.CommandType.Free;
        smiteToggle.DeactivateImmediately = true;
        smiteToggle.DeactivateIfOwnerUnconscious = true;
        smiteToggle.ComponentsArray = new BlueprintComponent[] { new PsionAstralSmiteAvailable() };
        smiteToggle.OnEnable();
    }

    internal static ActivatableAbility SmiteFor(UnitEntityData unit) =>
        FindToggle(unit, Smite);

    private static Ability FindAbility(UnitEntityData unit, string id) {
        foreach (Ability fact in unit.Abilities) if (fact.Blueprint.AssetGuid.ToString() == id) return fact;
        return null;
    }
    private static ActivatableAbility FindToggle(UnitEntityData unit, string id) {
        foreach (ActivatableAbility fact in unit.ActivatableAbilities)
            if (fact.Blueprint.AssetGuid.ToString() == id) return fact;
        return null;
    }

    [HarmonyPatch(typeof(UnitEntityData), nameof(UnitEntityData.IsDirectlyControllable), MethodType.Getter)]
    private static class DirectControl {
        private static void Postfix(UnitEntityData __instance, ref bool __result) {
            if (!__result && CanControl(__instance)) __result = true;
        }
    }

    [HarmonyPatch(typeof(AiBrainController), "TickBrain")]
    private static class DoNotOverridePlayerOrders {
        private static bool Prefix(UnitEntityData __0) => !CanControl(__0);
    }

    [HarmonyPatch(typeof(ActionBarManager), "CheckTurnPanelView")]
    private static class KeepTurnControls {
        private static readonly Action<ActionBarManager> Show =
            AccessTools.MethodDelegate<Action<ActionBarManager>>(AccessTools.Method(typeof(ActionBarManager), "ShowTurnPanel"));
        private static readonly Action<ActionBarManager> Refresh =
            AccessTools.MethodDelegate<Action<ActionBarManager>>(AccessTools.Method(typeof(ActionBarManager), "UpdateCanUseAbilitiesState"));
        private static void Postfix(ActionBarManager __instance, UnitEntityData __0) {
            if (!CanControl(__0)) return;
            Show(__instance);
            Refresh(__instance);
        }
    }

    [HarmonyPatch(typeof(ActionBarVM), "SetMechanicSlots")]
    private static class NativeActions {
        private static void Prefix(ActionBarVM __instance, UnitEntityData __0) {
            if (!CanControl(__0)) return;
            var unit = __0;
            int slots = __instance.Slots.Count;
            var existing = Enumerable.Range(0, slots).Select(slot => unit.UISettings.GetSlot(slot, unit)).ToArray();
            int Free() => Array.FindIndex(existing, x => x == null || x is MechanicActionBarSlotEmpty);
            foreach (string id in new[] { Charge, Cleave }) {
                var ability = FindAbility(unit, id);
                if (ability == null || existing.OfType<MechanicActionBarSlotAbility>().Any(a => a.Ability?.Blueprint == ability.Blueprint)) continue;
                int i = Free();
                if (i < 0) return;
                unit.UISettings.SetSlot(unit, ability, i);
                existing[i] = unit.UISettings.GetSlot(i, unit);
            }
            foreach (string id in new[] { PowerAttack, Smite }) {
                var ability = FindToggle(unit, id);
                if (ability == null || existing.OfType<MechanicActionBarSlotActivableAbility>().Any(a => a.ActivatableAbility == ability)) continue;
                int i = Free();
                if (i < 0) return;
                var slot = new MechanicActionBarSlotActivableAbility { ActivatableAbility = ability };
                unit.UISettings.SetSlot(slot, i);
                existing[i] = slot;
            }
        }
    }
}

public sealed class PsionAstralSmiteAvailable : ActivatableAbilityRestriction {
    public override bool IsAvailable() => Owner.Get<PsionAstralCombatState>()?.SmiteAvailable != false;
}
