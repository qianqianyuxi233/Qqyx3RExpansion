using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using HarmonyLib;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Mechanics;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Empower {
    internal const string Blueprint = "4e41a069a4bb48cbb59c8cb5a803948f";
    internal const int ExtraCost = 2;
    internal static BlueprintFeature Feature { get; private set; }

    // The switch intentionally matches complete, reviewed magnitude paths, not
    // powers that merely have a dice field in their planning metadata. Delayed,
    // locally pre-rolled, or incompletely representable effects fail closed.
    internal static bool Supports(string powerId) => powerId is
        "crystal-shard" or "energy-ray" or "energy-missile" or "control-object"
        or "recall-agony" or "swarm-of-crystals" or "energy-stun" or "concussion-blast"
        or "psionic-repair-damage" or "energy-bolt" or "energy-burst" or "energy-cone"
        or "body-adjustment" or "energy-ball" or "amethyst-burst" or "crystalstorm"
        or "energy-push" or "dimension-twist" or "hail-of-crystals" or "celestial-conduit"
        or "psychic-crush" or "disintegrate-psionic" or "energy-barrage" or "assimilate" or PsionL10.Destruction or PsionL10.Slash;

    internal static void Configure() {
        if (Feature != null) return;
        Feature = FeatureConfigurator.New("QqyxPsionM4EmpowerPower", Blueprint).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4.Empower.Name", "Empower Power", "强效异能"))
            .SetDescription(PsionClass.L("M4.Empower.Desc",
                "Spend 2 additional PP to increase the rolled numeric effects of a supported power by one-half (round down). A variable roll's own modifiers remain part of that roll. Fixed effects, save DCs, ranges, and unrolled durations do not change. The total cost cannot exceed your ML. " + PsionM4Metapsionics.LimitEn,
                "额外投入 2 PP，把受支持异能的随机数值效果提高一半（向下取整）。掷骰附带的加值一并计入；固定效果、豁免 DC、射程和不掷骰的持续时间不变。总消耗仍不能超过 ML。 " + PsionM4Metapsionics.LimitZh + "。"))
            .SetIcon(PsionPowers.RequireIcon("icon_empower_power.png")).SetGroups(FeatureGroup.Feat)
            .Configure();
    }

    internal static bool HasVariableRoll(DiceFormula formula) => formula.Rolls > 0 && formula.Dice > DiceType.One;

    private static bool Enabled(MechanicsContext context, AbilityData reasonAbility, UnitEntityData initiator) {
        if (initiator == null || context?.SourceAbilityContext is not { } cast || cast.MaybeCaster != initiator)
            return false;
        // An item proc or a different spell inside the rulebook can inherit ambient
        // context. Never modify it if the native event has a different named ability.
        if (reasonAbility != null && reasonAbility.Blueprint != cast.Ability.Blueprint) return false;
        var mark = PsionicAbilityAdapter.Mark(cast.Ability);
        return mark != null && mark.SourceId == PsionClass.Source && Supports(mark.PowerId)
            && PsionicHarmonyPatches.TryGetPlan(cast, out var frozen) && frozen.Empowered && !frozen.Maximized
            && frozen.Power.Id == mark.PowerId && frozen.Source.Id == mark.SourceId;
    }

    [HarmonyPatch(typeof(RuleCalculateDamage), nameof(RuleCalculateDamage.OnTrigger))]
    private static class HitPointDamage {
        private static void Prefix(RuleCalculateDamage __instance) {
            var damage = __instance.ParentRule;
            if (damage.IsFake || damage.Reason is not { } reason
                || !Enabled(reason.Context, reason.Ability, damage.Initiator)) return;

            // The supported native actions insert their own damage first. Later
            // precision, equipment, feat and elemental riders are not the power.
            if (damage.DamageBundle.First is not { Precision: false } primary
                || !HasVariableRoll(primary.Dice.ModifiedValue)) return;
            // Use native Empower at the magnitude stage. Setting it preserves existing
            // save, evasion, immunity and DR ordering; it is not a second multiplier.
            primary.EmpowerBonus.Set(1.5f, Metamagic.Empower);
        }
    }

    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class Healing {
        private static void Prefix(RuleHealDamage __instance) {
            if (__instance.IsFake || __instance.Reason is not { } reason
                || !Enabled(reason.Context, reason.Ability, __instance.Initiator)
                || !HasVariableRoll(__instance.HealFormula.ModifiedValue)) return;
            __instance.Empower.Set(true, Metamagic.Empower);
        }
    }

    [HarmonyPatch(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.OnTrigger))]
    private static class AbilityDamage {
        private static void Prefix(RuleDealStatDamage __instance) {
            if (__instance.Reason is not { } reason
                || !Enabled(reason.Context, reason.Ability, __instance.Initiator)
                || !HasVariableRoll(__instance.Dices)) return;
            __instance.Empower = true;
        }
    }
}
