using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

// These guards only act in the shared private window and only on enemies of
// that window's caster. Native spell logic still owns friendly eligibility.
internal static class PsionTemporalEnemyProtection {
    private static bool Blocks(UnitEntityData source, UnitEntityData recipient) =>
        PsionL6Temporal.BlocksEnemyEffect(source,recipient);
    private static bool ScopeBlocked() {
        var scope=ContextData<MechanicsContext.Data>.Current;
        return Blocks(scope?.Context?.MaybeCaster,scope?.CurrentTarget?.Unit);
    }

    [HarmonyPatch(typeof(AbilityExecutionProcess),"ApplyEffect",typeof(AbilityExecutionContext),
        typeof(TargetWrapper),typeof(AbilityApplyEffect),typeof(AbilitySelectTarget),typeof(bool))]
    private static class TemporalDeliveryOrigin {
        private static bool Prefix(AbilityExecutionContext context,TargetWrapper deliveryTarget) =>
            !Blocks(context?.MaybeCaster,deliveryTarget?.Unit);
    }

    [HarmonyPatch(typeof(AbilityExecutionProcess),"DoApplyEffect")]
    private static class TemporalRecipient {
        private static bool Prefix(AbilityExecutionContext context,TargetWrapper target) =>
            !Blocks(context?.MaybeCaster,target?.Unit);
    }

    [HarmonyPatch(typeof(ActionList),nameof(ActionList.Run))]
    private static class TemporalAreaRecipients {
        private static bool Prefix(ActionList __instance) {
            var area=ContextData<AreaEffectContextData>.Current?.Entity;
            if (area==null) return true;
            var target=ContextData<MechanicsContext.Data>.Current?.CurrentTarget?.Unit;
            if (!Blocks(area.Context?.MaybeCaster,target)) return true;
            // Skip harmful or beneficial contact with frozen enemies, but never
            // skip exits/cleanup or global/ground-only creation.
            return !area.Blueprint.GetComponents<AbilityAreaEffectRunAction>().Any(a =>
                ReferenceEquals(__instance,a.UnitEnter) || ReferenceEquals(__instance,a.UnitMove) ||
                ReferenceEquals(__instance,a.Round));
        }
    }

    [HarmonyPatch(typeof(RuleCanApplyBuff),nameof(RuleCanApplyBuff.OnTrigger))]
    private static class TemporalBuff {
        private static void Postfix(RuleCanApplyBuff __instance) {
            if (Blocks(__instance.Context?.MaybeCaster,__instance.Initiator))
                __instance.CanApply=false;
        }
    }

    [HarmonyPatch(typeof(ContextActionRemoveBuff),nameof(ContextActionRemoveBuff.RunAction))]
    private static class TemporalRemoveBuff {
        private static bool Prefix() => !ScopeBlocked();
    }

    [HarmonyPatch(typeof(ContextActionKill),nameof(ContextActionKill.RunAction))]
    private static class TemporalKill {
        private static bool Prefix() => !ScopeBlocked();
    }

    [HarmonyPatch(typeof(RuleDispelMagic),"RemoveBuff")]
    private static class TemporalDispel {
        private static bool Prefix(RuleDispelMagic __instance) =>
            !Blocks(__instance.Initiator,__instance.Buff?.Owner?.Unit);
    }

    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class TemporalDamage {
        private static bool Prefix(RuleDealDamage __instance) {
            if (!Blocks(__instance.Initiator,__instance.Target) &&
                !Blocks(__instance.Reason?.Context?.MaybeCaster,__instance.Target)) return true;
            __instance.ResultList=new();
            return false;
        }
    }

    [HarmonyPatch(typeof(RuleHealDamage),nameof(RuleHealDamage.OnTrigger))]
    private static class TemporalHeal {
        private static bool Prefix(RuleHealDamage __instance) => !Blocks(__instance.Initiator,__instance.Target);
    }

    [HarmonyPatch(typeof(RuleHealStatDamage),nameof(RuleHealStatDamage.OnTrigger))]
    private static class TemporalHealStat {
        private static bool Prefix(RuleHealStatDamage __instance) => !Blocks(__instance.Initiator,__instance.Target);
    }

    [HarmonyPatch(typeof(RuleDealStatDamage),nameof(RuleDealStatDamage.OnTrigger))]
    private static class TemporalStatDamage {
        private static bool Prefix(RuleDealStatDamage __instance) => !Blocks(__instance.Initiator,__instance.Target);
    }

    [HarmonyPatch(typeof(RuleDrainEnergy),nameof(RuleDrainEnergy.OnTrigger))]
    private static class TemporalDrain {
        private static bool Prefix(RuleDrainEnergy __instance) => !Blocks(__instance.Initiator,__instance.Target);
    }

    [HarmonyPatch(typeof(RuleCombatManeuver),nameof(RuleCombatManeuver.OnTrigger))]
    private static class TemporalManeuver {
        private static bool Prefix(RuleCombatManeuver __instance) => !Blocks(__instance.Initiator,__instance.Target);
    }
}
