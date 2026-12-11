using System;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;

namespace Qqyx3RExpansion.Psionics;

// Keep all equipment and enchantment facts in place; suppress only their combat results.
internal static class PsionL6NullEquipment {
    [HarmonyPatch(typeof(RuleCalculateWeaponStats), nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class PhysicalEnhancement {
        private static void Postfix(RuleCalculateWeaponStats __instance) {
            if (!PsionL6Null.Inside(__instance.Weapon?.Wielder?.Unit)) return;
            var type = __instance.DamageDescription.FirstOrDefault()?.TypeDescription;
            if (type?.Type != DamageType.Physical) return;
            // Native DR reads a separate enchantment-cost total, not the +N attack modifier.
            // Leave innate alignment, physical material, weapon form, and base dice alone.
            type.Physical.Enhancement = 0;
            type.Physical.EnhancementTotal = 0;
        }
    }

    [HarmonyPatch(typeof(WeaponDamageAgainstAlignment), nameof(WeaponDamageAgainstAlignment.OnEventAboutToTrigger))]
    private static class AlignmentEnchantment {
        private static bool Prefix(RulePrepareDamage evt) =>
            !PsionL6Null.Inside(evt.DamageBundle.Weapon?.Wielder?.Unit);
    }

    private static readonly StatType[] TrackedStats = {
        StatType.Strength, StatType.Dexterity, StatType.Constitution,
        StatType.Intelligence, StatType.Wisdom, StatType.Charisma,
        StatType.SaveFortitude, StatType.SaveReflex, StatType.SaveWill, StatType.AC,
    };

    private static bool SuppressibleItemBonus(ModifiableValue.Modifier modifier, ModifiableValue stat) {
        if (modifier == null || modifier.ModValue <= 0 || modifier.Source is not ItemEnchantment enchantment ||
            modifier.ItemSource == null || !ReferenceEquals(modifier.ItemSource.Wielder, stat.Owner) ||
            string.IsNullOrEmpty(modifier.SourceComponent)) return false;
        // Positive, ordinary magical bonuses with an exact native component origin. Do not
        // suppress general armor, penalties, item-independent effects, or scripted relics.
        if (modifier.ModDescriptor is not (ModifierDescriptor.Enhancement or ModifierDescriptor.Resistance or
            ModifierDescriptor.Deflection or ModifierDescriptor.NaturalArmorEnhancement)) return false;
        return enchantment.SelectComponents<AddStatBonusEquipment>().Any(c =>
            c.name == modifier.SourceComponent && c.Stat == stat.Type && c.Descriptor == modifier.ModDescriptor);
    }

    [HarmonyPatch(typeof(ModifiableValue), "ApplyModifiersFiltered")]
    private static class PassiveItemBonus {
        private static void Prefix(ModifiableValue __instance, ref Func<ModifiableValue.Modifier, bool> filter) {
            if (Array.IndexOf(TrackedStats, __instance.Type) < 0 ||
                !PsionL6Null.SustainedCoverage(__instance.Owner?.Unit)) return;
            var previous = filter;
            filter = m => !SuppressibleItemBonus(m, __instance) && (previous == null || previous(m));
        }
    }

    [HarmonyPatch(typeof(QqyxL6NullPresence), "SetCovered")]
    private static class RefreshPassiveItemBonus {
        private static void Prefix(QqyxL6NullPresence __instance, bool desired, bool ___needsRefresh, out bool __state) =>
            __state = ___needsRefresh || __instance.Covered != desired;
        private static void Postfix(QqyxL6NullPresence __instance, bool __state) {
            if (!__state) return;
            foreach (var statType in TrackedStats) {
                var value = __instance.Owner?.Stats?.GetStat(statType);
                if (value != null && value.Modifiers.Any(m => SuppressibleItemBonus(m, value)))
                    value.UpdateValue();
            }
        }
    }
}

