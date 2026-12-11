#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Qqyx3RExpansion.Reactions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionSkinDampingReaction {
    internal static void ConfigureActivation(AbilityConfigurator ability) {
        ability.OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(new ReactionAbilityProfile {
                Budget = ReactionActionBudget.Invoke,
                FixedTriggers = true,
                SupportedTriggers = ReactionTrigger.EnemySpell,
                UsesSwiftDebt = true,
                AllowOnOwnTurn = true,
                // Implantation provides an Ability fact, not a native equipment slot.
                RequiresEquippedItem = false,
                FixedTriggerText = PsionClass.L("Skin.Damping.Reaction.Trigger",
                    "Before detected hostile magic affects you",
                    "\u5373\u5c06\u53d7\u5230\u53ef\u8bc6\u522b\u7684\u654c\u65b9\u6cd5\u672f\u3001\u7c7b\u6cd5\u672f\u6216\u5f02\u80fd\u5f71\u54cd\u65f6"),
            })
            .AddComponent(new QqyxPowerDampingReactionTrigger());
    }
}

public sealed class QqyxPowerDampingReactionTrigger : BlueprintComponent, IReactionTriggerFilter {
    public bool MatchesReactionTrigger(UnitCommand command, UnitEntityData wearer, ReactionTrigger observed) {
        if (observed != ReactionTrigger.EnemySpell || wearer == null || command is not UnitUseAbility cast
            || cast.Executor?.IsEnemy(wearer) != true || cast.Target is not { } anchor
            || cast.Ability is not { Blueprint: { } spell } ability
            || !PsionSkinDamping.Eligible(spell) || ability.MagicHackData != null || ability.ForceTargetOwner
            || spell.HasVariants) return false;

        // Delivery with implicit retargeting cannot reliably be forecast. Native simple projectiles
        // keep the selected recipient, even if the attack subsequently misses.
        foreach (var delivery in spell.GetComponents<AbilityDeliverEffect>())
            if (delivery.GetType() != typeof(AbilityDeliverProjectile)
                || ((AbilityDeliverProjectile)delivery).Type != AbilityProjectileType.Simple) return false;

        var selectors = spell.GetComponents<AbilitySelectTarget>().ToArray();
        if (selectors.Length == 0)
            return !ability.IsAOE && spell.CanTargetEnemies && anchor.Unit == wearer;
        if (selectors.Length != 1 || selectors[0].GetType() != typeof(AbilityTargetsAround))
            return false;

        // Recognize the native circular selector, not cones, chains, custom shapes or delayed areas.
        var area = (AbilityTargetsAround)selectors[0];
        if ((!anchor.IsUnit && !spell.CanTargetPoint) || (anchor.IsUnit && anchor.Unit == null)
            || area.Targets is not (TargetType.Any or TargetType.Enemy) || area.m_Condition?.HasConditions == true
            || (!spell.CanTargetFriends && !wearer.IsPlayerFaction && !cast.Executor.CanAttack(wearer))) return false;
        var center = anchor.IsUnit ? anchor.Unit.EyePosition : anchor.Point;
        float radius = area.AoERadius.Meters;
        return radius > 0 && !float.IsInfinity(radius) && !float.IsNaN(center.sqrMagnitude)
            && !float.IsInfinity(center.sqrMagnitude)
            && GameHelper.GetTargetsAround(center, area.AoERadius, true, false).Contains(wearer);
    }
}
#endif
