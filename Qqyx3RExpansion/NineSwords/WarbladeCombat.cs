using System;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Enums;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;

namespace Qqyx3RExpansion.NineSwords;

public enum WarbladeCombatMode { Clarity, Cunning, Skill, Mastery }

[AllowedOn(typeof(BlueprintFeature), false)]
[TypeId("19ef173b549e46baaadd6a7e733ec49f")]
public sealed class WarbladeCombatBonuses : UnitFactComponentDelegate,
    IInitiatorRulebookHandler<RuleSavingThrow>, ITargetRulebookHandler<RuleCalculateCMD>,
    IInitiatorRulebookHandler<RuleCalculateAttackBonus>, IInitiatorRulebookHandler<RulePrepareDamage> {
    public WarbladeCombatMode Mode;
    private int Intelligence => Math.Max(0, Owner.Stats.Intelligence.Bonus);

    public void OnEventAboutToTrigger(RuleSavingThrow evt) {
        if (Mode != WarbladeCombatMode.Clarity || evt.Type != SavingThrowType.Reflex) return;
        var unit = evt.Initiator;
        if ((unit.CombatState.IsInCombat && !unit.CombatState.CanActInCombat) ||
            unit.Descriptor.State.IsHelpless || unit.Descriptor.State.HasCondition(UnitCondition.Stunned) ||
            unit.Descriptor.State.HasCondition(UnitCondition.LoseDexterityToAC)) return;
        int value = Math.Min(Intelligence, Warblade.ClassLevel(Owner.Descriptor));
        if (value > 0) evt.AddModifier(value, Fact, ModifierDescriptor.Insight);
    }
    public void OnEventAboutToTrigger(RuleCalculateCMD evt) {
        if (Mode != WarbladeCombatMode.Skill || Intelligence <= 0 ||
            evt.Type is not (CombatManeuver.BullRush or CombatManeuver.Disarm or CombatManeuver.Overrun
                or CombatManeuver.SunderArmor or CombatManeuver.Trip)) return;
        evt.AddModifier(Intelligence, Fact, ModifierDescriptor.Insight);
    }
    public void OnEventAboutToTrigger(RuleCalculateAttackBonus evt) {
        if (Mode != WarbladeCombatMode.Mastery || Intelligence <= 0) return;
        if (Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll attack &&
            attack.RuleAttackWithWeapon?.IsAttackOfOpportunity == true && attack.WeaponStats.Weapon.Blueprint.IsMelee)
            evt.AddModifier(Intelligence, Fact, ModifierDescriptor.Insight);
    }
    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        if (Mode is not (WarbladeCombatMode.Cunning or WarbladeCombatMode.Mastery) || Intelligence <= 0) return;
        var roll = evt.ParentRule.AttackRoll;
        var weaponAttack = roll?.RuleAttackWithWeapon;
        if (weaponAttack == null || roll.IsFake || !roll.IsHit || weaponAttack.SkipMainDamage ||
            !weaponAttack.Weapon.Blueprint.IsMelee || evt.DamageBundle.Weapon != weaponAttack.Weapon ||
            evt.ParentRule.Reason?.Rule != weaponAttack) return;
        if (Mode == WarbladeCombatMode.Cunning && !roll.IsTargetFlatFooted &&
            !roll.TargetIsFlanked && !evt.Target.CombatState.IsFlanked) return;
        if (Mode == WarbladeCombatMode.Mastery && !weaponAttack.IsAttackOfOpportunity) return;
        evt.DamageBundle.FirstOrDefault()?.AddModifier(new Modifier(Intelligence, Fact, ModifierDescriptor.Insight));
    }
    public void OnEventDidTrigger(RuleSavingThrow evt) {}
    public void OnEventDidTrigger(RuleCalculateCMD evt) {}
    public void OnEventDidTrigger(RuleCalculateAttackBonus evt) {}
    public void OnEventDidTrigger(RulePrepareDamage evt) {}
}

[HarmonyPatch(typeof(PrerequisiteClassLevel), "GetClassLevel")]
internal static class WarbladeAptitude {
    private static void Postfix(PrerequisiteClassLevel __instance, UnitDescriptor unit, ref int __result) {
        var aptitude = Warblade.Aptitude;
        if (aptitude == null || unit == null || !unit.HasFact(aptitude) || __instance.Not ||
            __instance.CharacterClass == null || __instance.CharacterClass.AssetGuid.ToString() != Warblade.FighterGuid ||
            __instance.OwnerBlueprint is not BlueprintFeature feature || feature is Kingmaker.Blueprints.Classes.Selection.BlueprintFeatureSelection) return;
        if (!feature.HasGroup(FeatureGroup.Feat, FeatureGroup.CombatFeat, FeatureGroup.WizardFeat,
                FeatureGroup.MythicFeat, FeatureGroup.TeamworkFeat, FeatureGroup.StyleFeat,
                FeatureGroup.MountedCombatFeat, FeatureGroup.TricksterFeat) &&
            Warblade.BonusFeats?.AllFeatures.Any(x => x?.AssetGuid == feature.AssetGuid) != true) return;
        __result += Warblade.ClassLevel(unit);
    }
}

[HarmonyPatch(typeof(RuleAttackRoll), "get_CriticalConfirmationRollBonus")]
internal static class WarbladeArdor {
    private static void Postfix(RuleAttackRoll __instance, ref int __result) {
        var fact = Warblade.Ardor;
        if (fact == null || __instance.IsFake || !__instance.Initiator.Descriptor.HasFact(fact)) return;
        int intelligence = __instance.Initiator.Stats.Intelligence.Bonus;
        if (intelligence <= 0) return;
        int existing = __instance.AttackBonusRule?.AllBonuses
            .Where(x => x.Descriptor == ModifierDescriptor.Insight)
            .Select(x => x.Value).DefaultIfEmpty(0).Max() ?? 0;
        __result += Math.Max(0, intelligence - Math.Max(0, existing));
    }
}
