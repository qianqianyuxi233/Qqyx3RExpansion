#if QQYX_3R_112
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.Utility;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Reactions;

// Only offer an immunity if we know both the threatened creature and damage type
// before the original cast executes. A descriptor alone can belong to a status/buff.
public sealed class MindOverEnergyReactionFilter : BlueprintComponent, IReactionTriggerFilter {
    public DamageEnergyType Energy;

    public bool MatchesReactionTrigger(UnitCommand command, UnitEntityData reactor, ReactionTrigger observed) {
        if (observed != ReactionTrigger.EnemySpell || reactor == null
            || command is not UnitUseAbility cast || cast.Target is not { } anchor
            || cast.Executor?.IsEnemy(reactor) != true
            || cast.Ability is not { } ability || ability.Blueprint is not { } blueprint
            || !ReactionTriggerRules.IsEnemyMagic(blueprint.Type, ability.SourceItem != null || ability.SourceItemForTouch != null)
            || ability.MagicHackData != null || ability.ForceTargetOwner
            || blueprint.HasVariants) return false;

        var selectors = blueprint.GetComponents<AbilitySelectTarget>().ToArray();
        bool circle = selectors.Length == 1
            && selectors[0] is AbilityTargetsAround area && area.GetType() == typeof(AbilityTargetsAround);
        if (circle) {
            var areaTargets = (AbilityTargetsAround)selectors[0];
            if (!CircleIncludes(cast, anchor, areaTargets, reactor, blueprint.CanTargetPoint, blueprint.CanTargetFriends))
                return false;
        } else if (selectors.Length != 0 || ability.IsAOE || !blueprint.CanTargetEnemies || anchor.Unit != reactor)
            return false;

        // Delivery variants and selectors can replace the clicked unit or add splash.
        // Native Simple projectiles preserve the selected target (and may still miss).
        foreach (var delivery in blueprint.GetComponents<AbilityDeliverEffect>())
            if (delivery.GetType() != typeof(AbilityDeliverProjectile)
                || ((AbilityDeliverProjectile)delivery).Type != AbilityProjectileType.Simple)
                return false;

        DamageEnergyType? knownEnergy = null;
        foreach (var effect in blueprint.GetComponents<AbilityEffectRunAction>()) {
            if (effect.GetType() != typeof(AbilityEffectRunAction)) continue;
            if (!ReadDamage(effect.Actions, circle, ref knownEnergy, 0)) return false;
        }
        return knownEnergy == Energy;
    }

    private static bool CircleIncludes(UnitUseAbility cast, TargetWrapper anchor, AbilityTargetsAround area,
        UnitEntityData reactor, bool canTargetPoint, bool canTargetFriends) {
        if (!anchor.IsUnit && !canTargetPoint || anchor.IsUnit && anchor.Unit == null
            || area.Targets is not (TargetType.Any or TargetType.Enemy)
            || area.m_Condition?.HasConditions == true || !canTargetFriends && !reactor.IsPlayerFaction && !cast.Executor.CanAttack(reactor))
            return false;
        var center = anchor.IsUnit ? anchor.Unit.EyePosition : anchor.Point;
        float radius = area.AoERadius.Meters;
        if (!(radius > 0) || float.IsInfinity(radius)
            || float.IsNaN(center.sqrMagnitude) || float.IsInfinity(center.sqrMagnitude)) return false;
        return GameHelper.GetTargetsAround(center, area.AoERadius, true, false).Contains(reactor);
    }

    private static bool ReadDamage(ActionList actions, bool circle, ref DamageEnergyType? knownEnergy, int depth) {
        if (depth > 8) return false;
        if (actions?.Actions == null) return true;
        foreach (var action in actions.Actions) {
            switch (action) {
                case ContextActionDealDamage damage when damage.GetType() == typeof(ContextActionDealDamage) && damage.IsSimpleDamage:
                    if ((!circle && damage.IsAoE) || damage.DamageType?.Type != DamageType.Energy) return false;
                    var type = damage.DamageType.Energy;
                    if (knownEnergy.HasValue && knownEnergy.Value != type) return false;
                    knownEnergy = type;
                    break;
                case ContextActionSavingThrow save when save.GetType() == typeof(ContextActionSavingThrow):
                    if (!ReadDamage(save.Actions, circle, ref knownEnergy, depth + 1)) return false;
                    break;
                case ContextActionConditionalSaved save when save.GetType() == typeof(ContextActionConditionalSaved):
                    if (!ReadDamage(save.Failed, circle, ref knownEnergy, depth + 1)
                        || !ReadDamage(save.Succeed, circle, ref knownEnergy, depth + 1)) return false;
                    break;
            }
        }
        return true;
    }
}
#endif
