#if QQYX_3R_112
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Reactions;

public sealed class IntellectFortressReactionFilter : BlueprintComponent, IReactionTriggerFilter {
    public bool MatchesReactionTrigger(UnitCommand command, UnitEntityData protector, ReactionTrigger observed) {
        if (observed != ReactionTrigger.EnemySpell || protector == null
            || command is not UnitUseAbility cast || cast.Target is not { } anchor
            || cast.Executor?.IsEnemy(protector) != true
            || cast.Ability is not { } ability || ability.Blueprint is not { } spell
            || !QqyxL4SupportDamage.AllowsResistance(spell)
            || ability.MagicHackData != null || ability.ForceTargetOwner || spell.HasVariants)
            return false;

        var selectors = spell.GetComponents<AbilitySelectTarget>().ToArray();
        var circle = selectors.Length == 1 && selectors[0].GetType() == typeof(AbilityTargetsAround)
            ? (AbilityTargetsAround)selectors[0] : null;
        if (circle == null && (selectors.Length != 0 || ability.IsAOE || !spell.CanTargetEnemies))
            return false;

        // A native simple projectile arrives at the same anchor. Lines, chains, cones, scripted
        // retargets and layered custom delivery have no reliable forecast at command start.
        foreach (var delivery in spell.GetComponents<AbilityDeliverEffect>())
            if (delivery.GetType() != typeof(AbilityDeliverProjectile)
                || ((AbilityDeliverProjectile)delivery).Type != AbilityProjectileType.Simple)
                return false;

        if (!spell.GetComponents<AbilityEffectRunAction>().Any(effect =>
                effect.GetType() == typeof(AbilityEffectRunAction) && HasDamage(effect.Actions, circle != null, 0)))
            return false;

        bool NewlyProtected(UnitEntityData victim) => victim != null && cast.Executor.IsEnemy(victim)
            && QqyxL4SupportDamage.WouldProtect(protector, victim) && !QqyxL4SupportDamage.Covered(victim);

        if (circle == null) return NewlyProtected(anchor.Unit);
        if (!anchor.IsUnit && !spell.CanTargetPoint || anchor.IsUnit && anchor.Unit == null
            || circle.Targets is not (TargetType.Any or TargetType.Enemy)
            || circle.m_Condition?.HasConditions == true)
            return false;
        var center = anchor.IsUnit ? anchor.Unit.EyePosition : anchor.Point;
        float radius = circle.AoERadius.Meters;
        if (!(radius > 0) || float.IsInfinity(radius)
            || float.IsNaN(center.sqrMagnitude) || float.IsInfinity(center.sqrMagnitude))
            return false;
        return GameHelper.GetTargetsAround(center, circle.AoERadius, true, false).Any(victim =>
            (spell.CanTargetFriends || victim.IsPlayerFaction || cast.Executor.CanAttack(victim)) && NewlyProtected(victim));
    }

    private static bool HasDamage(ActionList actions, bool circle, int depth) {
        if (actions?.Actions == null || depth > 8) return false;
        foreach (var action in actions.Actions) {
            switch (action) {
                case ContextActionDealDamage damage when damage.GetType() == typeof(ContextActionDealDamage):
                    if ((circle || !damage.IsAoE) && (damage.IsSimpleDamage || damage.IsAbilityDamage && !damage.Drain))
                        return true;
                    break;
                case ContextActionSavingThrow save when save.GetType() == typeof(ContextActionSavingThrow):
                    if (HasDamage(save.Actions, circle, depth + 1)) return true;
                    break;
                case ContextActionConditionalSaved save when save.GetType() == typeof(ContextActionConditionalSaved):
                    if (HasDamage(save.Failed, circle, depth + 1) || HasDamage(save.Succeed, circle, depth + 1)) return true;
                    break;
            }
        }
        return false;
    }
}
#endif
