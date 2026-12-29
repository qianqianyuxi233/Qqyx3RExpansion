using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.Utility;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionicHarmonyPatches {
    private static readonly ConditionalWeakTable<UnitUseAbility, PsionicResourceTransaction> Active = new();
    private static readonly ConditionalWeakTable<AbilityExecutionContext, ManifestPlan> Delivered = new();
    private static readonly ConditionalWeakTable<UnitUseAbility, Draft> Drafts = new();
    private sealed record Draft(PsionicCastOptions Choice);
    private sealed record Preview(AbilityData Ability, ManifestPlan Plan);
    [ThreadStatic] private static UnitUseAbility acting;
    [ThreadStatic] private static Preview validating;
#if QQYX_3R_112
    private sealed record InstantCast(AbilityData Ability, TargetWrapper Target, PsionicResourceTransaction Transaction);
    [ThreadStatic] private static InstantCast instantCast;

    // Called only by the narrowly scoped, out-of-combat Bubble Buffs fast engine adapter.
    // The psionic system owns planning, reservations and charging; Bubble sees no PP.
    internal static RuleCastSpell CastQueuedBeneficialPower(AbilityData ability, TargetWrapper target) {
        var caster = ability?.Caster?.Unit;
        var unit = target?.Unit;
        if (instantCast != null || caster is not { IsInGame: true, IsPlayerFaction: true, IsInCombat: false }
            || unit is not { IsInGame: true, IsInCombat: false } || caster.State.IsDead || unit.State.IsDead
            || (caster != unit && !caster.IsAlly(unit)) || ability.SourceItem != null
            || ability.RequireMaterialComponent || !ability.IsAvailable
            || !PsionicAbilityAdapter.TryPlan(ability, out var plan)
            || !ValidTarget(plan, target, caster) || !NativeCanTarget(ability, target, plan)
            || caster.Get<UnitPartPsionicPool>() is not { } pool) return null;
        var tx = PsionicResourceTransaction.Begin(pool, plan);
        if (tx == null) return null;
        var prior = validating;
        try {
            validating = new Preview(ability, plan);
            instantCast = new InstantCast(ability, target, tx);
            return Rulebook.Trigger(new RuleCastSpell(ability, target));
        } finally {
            instantCast = null;
            validating = prior;
            tx.Release(PsionicOutcome.Interrupted);
        }
    }

    private static bool DeliverInstant(InstantCast fast, AbilityExecutionContext context) {
        var plan = fast.Transaction.Plan;
        var caster = fast.Ability.Caster.Unit;
        if (fast.Transaction.State != PsionicSettlement.Pending
            || context?.ClickedTarget?.Unit != fast.Target.Unit || caster.IsInCombat
            || !PsionicAbilityAdapter.TryPlan(fast.Ability, out var current, plan.Options, fast.Transaction)
            || current.TotalCost != plan.TotalCost || current.Source.ManifesterLevel != plan.Source.ManifesterLevel
            || current.DifficultyClass != plan.DifficultyClass
            || !ValidTarget(plan, fast.Target, caster) || !NativeCanTarget(fast.Ability, fast.Target, plan)
            || !fast.Transaction.Commit(PsionicOutcome.Delivered)) return false;
        Delivered.Add(context, plan);
        Trace($"Committed {plan.TotalCost} before instant buff delivery");
        PsionM4Overchannel.Pay(context, plan);
        return true;
    }
#endif

    internal static bool TryGetCommandPlan(AbilityData ability, out ManifestPlan plan) {
        if (validating != null && ReferenceEquals(validating.Ability, ability)) {
            plan = validating.Plan;
            return true;
        }
        if (acting != null && ReferenceEquals(acting.Ability, ability) && Active.TryGetValue(acting, out var transaction)) {
            plan = transaction.Plan;
            return true;
        }
        plan = null;
        return false;
    }

    internal static bool TryGetFrozenChoice(UnitEntityData caster, string powerId, out PsionicCastOptions choice) {
        var ability = validating?.Ability ?? acting?.Ability;
        if (caster != null && ReferenceEquals(ability?.Caster?.Unit, caster)
            && TryGetCommandPlan(ability, out var plan) && plan.Power.Id == powerId) {
            choice = plan.Options;
            return true;
        }
        choice = default;
        return false;
    }

    private static bool NativeCanTarget(AbilityData ability, TargetWrapper target, ManifestPlan plan) {
        var prior = validating;
        validating = new Preview(ability, plan);
        try { return ability.CanTarget(target); }
        finally { validating = prior; }
    }

    private static bool ValidTarget(ManifestPlan plan, TargetWrapper target, UnitEntityData caster) {
        if (target == null || caster == null) return false;
        if(PsionAzataMythicBook.IsExclusive(plan.Power.Id)) return target.Unit == caster && PsionAzataMerge.IsMerged(caster);
        if(plan.PowerLevel>=6) return PsionLHigh.ValidTarget(plan,caster,target);
        return plan.Power.Id switch {
            PsionM3General.Deceleration => PsionM3General.ValidTarget(plan, target.Unit),
            PsionL1Astral.Id => PsionL1Astral.ValidTarget(plan, target, caster),
            PsionLevelOneChoices.Charm => PsionL1Charm.ValidTarget(plan, target, caster),
            PsionL1Control.PowerId => PsionL1Control.ValidTarget(caster, target.Unit, plan.Source.ManifesterLevel),
            PsionL2Attack.RecallAgony or PsionL2Attack.EgoWhip or PsionL2Attack.SwarmOfCrystals or PsionL2Attack.EnergyStun
                => PsionL2Attack.ValidTarget(plan, target, caster),
            PsionL3Attack.Bolt or PsionL3Attack.Burst or PsionL3Attack.Cone or PsionL3Attack.Blast
                => PsionL3Attack.ValidTarget(plan, target, caster),
            PsionL3Choices.Transfer => PsionL3Transfer.IsValid(plan, caster, target.Unit),
            PsionL3Choices.Wall => PsionL3EnergyFields.ValidWallTarget(caster, target, plan.Source.ManifesterLevel),
            PsionL2Choices.Brain => PsionL2BrainLock.ValidTarget(plan, target.Unit, caster),
            "psionic-repair-damage" => PsionL2Utility.ValidateRepair(caster, target.Unit),
            PsionL4Choices.Door or PsionL4Choices.Morph or "dimensional-anchor-psionic" or "dismissal-psionic"
                => PsionL4Utility.ValidatePlan(plan,caster,target),
            PsionL4Choices.Planar => PsionL4Buffs.ValidPlanar(caster,plan.MenuOption),
            "energy-ball" or "energy-flash" or "gemstone-breath" or "crystalstorm" or "energy-push"
                => PsionL4Attack.ValidTarget(plan,target,caster),
            PsionL4Choices.Twist => PsionL4Backfill.Twistable(caster,target.Unit,plan.MenuOption),
            "grease-psionic" or "amethyst-burst" => PsionL4Backfill.Finite(target.Point),
            PsionL5Shambler.Id => PsionL5Shambler.Valid(caster,target,plan.Source.ManifesterLevel),
            PsionL5Buffer.Id => target.Unit==caster && PsionL5Buffer.Format(plan.Cost-plan.Power.BaseCost,plan.MenuOption),
            PsionL5Current.Id => PsionL5Current.Valid(caster,target.Unit,plan.Source.ManifesterLevel),
            PsionL5Feedback.Id => target.Unit==caster && PsionL5Feedback.Valid(caster,plan.Source.ManifesterLevel,plan.MenuOption),
            PsionL5Delayed.Id => PsionL5Delayed.Valid(caster,target.Unit,plan.Source.ManifesterLevel),
            PsionL5Break.Id => PsionL4Backfill.Finite(target.Point),
            PsionL5Body.Body => target.Unit==caster,
            PsionL5Body.Revive => PsionL5Body.Recent(caster,target.Unit),
            PsionL5.Resistance or PsionL5.Seeing or PsionL5.Tower or PsionL5.Hail or PsionL5.Baleful or PsionL5.Temporal or PsionL5.Conduit or PsionL5.Crush => PsionL5.TargetValid(plan,caster,target),
            _ => PsionPowers.ValidTarget(plan, target.Unit, caster),
        };
    }

    [ThreadStatic] private static UnitUseAbility starting;
    private sealed record StartScope(Preview Preview, UnitUseAbility Starting);
    internal static bool HasReservation(AbilityData ability) =>
        ReservedFor(acting, ability) || ReservedFor(starting, ability)
#if QQYX_3R_112
        || (instantCast is { } fast && ReferenceEquals(fast.Ability, ability)
            && fast.Transaction.State == PsionicSettlement.Pending)
#endif
        ;

    private static bool ReservedFor(UnitUseAbility command, AbilityData ability) => command != null
        && ReferenceEquals(command.Ability, ability)
        && Active.TryGetValue(command, out var tx) && tx.State == PsionicSettlement.Pending;

    internal static bool IsTransactionForCommand(UnitUseAbility command, PsionicResourceTransaction transaction) =>
        command!=null && Active.TryGetValue(command,out var active) && ReferenceEquals(active,transaction);

    internal static bool TryGetPlan(AbilityExecutionContext context, out ManifestPlan plan)
        => Delivered.TryGetValue(context, out plan);

#if QQYX_3R_112
    internal static void SettleCountered(UnitUseAbility command,AbilityExecutionContext context) {
        if(Active.TryGetValue(command,out var transaction) && transaction.Commit(PsionicOutcome.Countered)) {
            Trace($"Committed {transaction.Plan.TotalCost} after counterspell");
            PsionM4Overchannel.Pay(context,transaction.Plan);
        }
    }
#endif

    private static bool IsPower(AbilityData ability) => PsionicAbilityAdapter.Mark(ability) != null;

    private static void Trace(string message) {
        if (PsionicsEngine.DiagnosticsEnabled) Main.Log?.Log("[Psionics] " + message);
    }

    [HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.Init))]
    private static class Capture {
        private static void Postfix(UnitUseAbility __instance) {
            if (PsionicAbilityAdapter.Mark(__instance.Ability) != null)
                Drafts.GetValue(__instance, command => new Draft(PsionL2Targeting.Choose(command)));
        }
    }

    [HarmonyPatch(typeof(UnitUseAbility), "OnStart")]
    private static class Start {
        private static bool Prefix(UnitUseAbility __instance, out StartScope __state) {
            __state = new StartScope(validating, starting);
            if (!IsPower(__instance.Ability)) return true;
            var pool = __instance.Executor?.Get<UnitPartPsionicPool>();
            var choice = Drafts.TryGetValue(__instance, out var draft)
                ? draft.Choice : PsionicAbilityAdapter.SelectedChoice(__instance.Ability);
            if (pool == null || (__instance.Ability.RequireMaterialComponent && !__instance.Ability.HasEnoughMaterialComponent)
                || !PsionicAbilityAdapter.TryPlan(__instance.Ability, out var plan, choice)
                || (plan.Quickened && __instance.Type != UnitCommand.CommandType.Swift)
                || !ValidTarget(plan, __instance.Target, __instance.Executor)
                || !PsionL2Targeting.ValidateCommand(__instance, plan)
                || !NativeCanTarget(__instance.Ability, __instance.Target, plan)) {
                __instance.Interrupt();
                return false;
            }
            if (Active.TryGetValue(__instance, out _)) return false;
#if QQYX_3R_112
            if (!Qqyx3RExpansion.Reactions.LegendaryCounterCredit.ValidateNativeCounter(__instance)) { __instance.Interrupt(); return false; }
#endif
            var transaction = PsionicResourceTransaction.Begin(pool, plan);
            if (transaction == null) {
#if QQYX_3R_112
                Qqyx3RExpansion.Reactions.LegendaryCounterCredit.Unregister(__instance);
#endif
                __instance.Interrupt();
                return false;
            }
            Active.Add(__instance, transaction);
#if QQYX_3R_112
            if (!Qqyx3RExpansion.Reactions.LegendaryCounterCredit.BindTransaction(__instance,transaction)) {
                Active.Remove(__instance); transaction.Release(PsionicOutcome.Cancelled);
                Qqyx3RExpansion.Reactions.LegendaryCounterCredit.Unregister(__instance); __instance.Interrupt(); return false;
            }
#endif
            validating = new Preview(__instance.Ability, plan);
            starting = __instance;
            Trace($"Reserved {plan.TotalCost}, current={pool.Current}, available={pool.Available}");
            return true;
        }

        private static void Postfix(UnitUseAbility __instance) {
            if (!__instance.Cutscene && __instance.Type != UnitCommand.CommandType.Swift
#if QQYX_3R_112
                // A Legendary Dispel free counter is still an immediate reaction,
                // so it retains the original ability's no-AoO casting behavior.
                && !Qqyx3RExpansion.Reactions.LegendaryCounterCredit.IsFreeCommand(__instance)
#endif
                && IsPower(__instance.Ability) && Active.TryGetValue(__instance, out _)
                && __instance.Executor is { IsInCombat: true } unit && unit.CombatState.IsEngaged)
                Game.Instance.CombatEngagementController.ProvokeAttackOfOpportunity(unit);
        }

        private static Exception Finalizer(UnitUseAbility __instance, StartScope __state, Exception __exception) {
            validating = __state?.Preview;
            starting = __state?.Starting;
            if (__exception != null) {
                if (Active.TryGetValue(__instance,out var transaction)) transaction.Release(PsionicOutcome.Exception);
#if QQYX_3R_112
                Qqyx3RExpansion.Reactions.LegendaryCounterCredit.Unregister(__instance);
#endif
            }
            return __exception;
        }
    }

    [HarmonyPatch(typeof(UnitUseAbility), "OnAction")]
    private static class Act {
        private static bool Prefix(UnitUseAbility __instance, ref UnitUseAbility __state, ref UnitCommand.ResultType __result) {
            __state = acting;
            acting = null;
            if (!IsPower(__instance.Ability)) return true;
            if (!Active.TryGetValue(__instance, out var transaction) || transaction.State != PsionicSettlement.Pending || (__instance.Ability.RequireMaterialComponent && !__instance.Ability.HasEnoughMaterialComponent)) {
                __result = UnitCommand.ResultType.Fail;
                return false;
            }
            if (transaction.Plan.Power.Id==PsionL5Body.Revive && !PsionL5Body.Recent(__instance.Executor,__instance.Target?.Unit)) { __result=UnitCommand.ResultType.Fail; return false; } acting = __instance;
            return true;
        }

        private static Exception Finalizer(UnitUseAbility __instance, UnitUseAbility __state, Exception __exception) {
            acting = __state;
            if (Active.TryGetValue(__instance, out var transaction))
                transaction.Release(__exception == null ? PsionicOutcome.InvalidTarget : PsionicOutcome.Exception);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CalculateParams))]
    private static class Parameters {
        private static void Postfix(AbilityData __instance, ref AbilityParams __result) {
            if (acting != null && ReferenceEquals(acting.Ability, __instance) && Active.TryGetValue(acting, out var transaction))
                __result = PsionicAbilityAdapter.Parameters(transaction.Plan, __instance.Caster.Unit);
            else if (PsionicAbilityAdapter.TryPlan(__instance, out var plan))
                __result = PsionicAbilityAdapter.Parameters(plan, __instance.Caster.Unit);
        }
    }

    // RuleCastSpell checks failure and legality before it calls Cast. Commit here, before effect delivery.
    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Cast), typeof(AbilityExecutionContext))]
    private static class Deliver {
        private static bool Prefix(AbilityData __instance, AbilityExecutionContext context,ref AbilityExecutionProcess __result) {
            if (!IsPower(__instance)) return true;
#if QQYX_3R_112
            if (instantCast is { } fast && ReferenceEquals(fast.Ability, __instance))
                return DeliverInstant(fast, context);
#endif
            if (acting == null || !ReferenceEquals(acting.Ability, __instance)
                || !Active.TryGetValue(acting, out var transaction)
                || !PsionicAbilityAdapter.TryPlan(__instance, out var current,
                    transaction.Plan.Options,transaction)
                || current.Source.ManifesterLevel != transaction.Plan.Source.ManifesterLevel
                || current.DifficultyClass != transaction.Plan.DifficultyClass
                || current.TotalCost != transaction.Plan.TotalCost
                || !(transaction.Plan.Power.Id == PsionL1Astral.Id
                    ? PsionL1Astral.CapturePlacement(context, transaction.Plan, acting.Target, acting.Executor)
                    : ValidTarget(transaction.Plan, acting.Target, acting.Executor))
                || !PsionL2Targeting.ValidateCommand(acting, transaction.Plan, context)
                || !transaction.Commit(PsionicOutcome.Delivered)) return false;
            Delivered.Add(context, transaction.Plan);
            Trace($"Committed {transaction.Plan.TotalCost} before delivery");
            PsionM4Overchannel.Pay(context,transaction.Plan);
            return true;
        }

        private static void Postfix(AbilityExecutionContext context, AbilityExecutionProcess __result) {
            if (__result != null && TryGetPlan(context, out var plan) && plan.Twinned)
                ExecuteTwin(context, plan);
        }
    }
    internal static void ResumeDelayed(AbilityExecutionContext context,ManifestPlan plan,bool twice=false) {
        if(context==null||plan==null||!ValidTarget(plan,context.MainTarget,context.MaybeCaster))return;
        if(!Delivered.TryGetValue(context,out _))Delivered.Add(context,plan);
        Game.Instance.AbilityExecutor.Execute(context);
        if(twice && plan.Twinned) ExecuteTwin(context,plan);
    }
    private static void ExecuteTwin(AbilityExecutionContext original,ManifestPlan plan) {
        // Duplicate only the delivery context, never the command or PP transaction.
        var copy = new AbilityExecutionContext(original.Ability, original.Params.Clone(),
            original.ClickedTarget, null, original.MaybeCaster) {
                CommandType = original.CommandType, DisableLog = original.DisableLog,
                Direction = original.Direction, IsDuplicateSpellApplied = true,
            };
        PsionL2Targeting.CopyDelivery(original,copy);
        Delivered.Add(copy,plan);
        Game.Instance.AbilityExecutor.Execute(copy);
    }

    [HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange))]
    private static class PowerRange {
        private static void Postfix(AbilityData abilityData, ref Feet __result) {
            var marker = PsionicAbilityAdapter.Mark(abilityData);
            if (marker == null || marker.SourceId != PsionClass.Source) return;
            var source = PsionClass.GetSource(abilityData.Caster?.Unit);
            if (source == null) return;
            var ml = TryGetCommandPlan(abilityData, out var plan) ? plan.Source.ManifesterLevel : source.ManifesterLevel+PsionM4CastSettings.BonusMl(abilityData.Caster.Unit,marker.PowerId)
                +(abilityData.SourceItem==null ? Psiotheurgist.BonusForPower(abilityData.Caster.Unit,marker.PowerId) : 0);
            if (marker.PowerId == PsionPowers.Ectoplasm || PsionM3.IsClose(marker.PowerId)
                || marker.PowerId is PsionL5Current.Id or PsionL5Delayed.Id or PsionL5.Baleful or PsionL5.Crush or PsionM3General.Deceleration or PsionL1Astral.Id or PsionLevelOneChoices.Charm
                    or PsionL2Attack.EnergyStun or PsionL2Choices.Pain or PsionL2Choices.Swap or PsionL3Choices.TimeHop
                    or "keen-edge-psionic" or "grease-psionic" or "amethyst-burst" or "crystalstorm"
                    or "matter-agitation" or "mindwipe" or "dismissal-psionic" or PsionL4Choices.Twist)
                __result = (25 + 5 * (ml / 2)).Feet();
            if(PsionLHigh.Range(marker.PowerId,ml) is { } feet) __result=feet.Feet();
            if (marker.PowerId == PsionL5Shambler.Id) __result=(400+40*ml).Feet();
            if (marker.PowerId == PsionL5.Temporal) __result=30.Feet();
            if (marker.PowerId is PsionL5Break.Id or PsionL5.Hail or PsionPowers.Missile or PsionL1Control.PowerId or PsionL2Attack.RecallAgony
                or PsionL2Attack.EgoWhip or PsionL2Choices.Concussion or PsionL2Choices.Brain
                or PsionL3Choices.Wall or PsionL3Choices.Dispel or "ectoplasmic-cocoon" or "energy-ball" or "energy-push"
                or "death-urge" or "burrowing-bonds" or "dimensional-anchor-psionic" or PsionL4Choices.Dominate)
                __result = (100 + 10 * ml).Feet();
            if (marker.PowerId == PsionL2Choices.Mental) {
                var menu = TryGetCommandPlan(abilityData, out var frozen) ? frozen.MenuOption
                    : PsionAugmentMenu.Selection(abilityData.Caster.Unit, marker.PowerId).MenuOption;
                __result = PsionL2Choices.MentalRadius(menu).Feet();
            }
        }
    }
    [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.OnTrigger))]
    private static class PowerResistanceModifiers {
        private static void Prefix(RuleSpellResistanceCheck __instance) {
            if (__instance.Context?.SourceAbilityContext is not { } source) return;
            var ability = source.Ability;
            if (PsionicAbilityAdapter.Mark(ability) is { Energy:PsionEnergy.Electricity, PowerId:not "energy-barrage" })
                __instance.AddSpellPenetration(2);
            bool hasPlan = TryGetPlan(source, out var plan);
            int trueName = hasPlan ? plan.TrueNameBonus : PsionicAbilityAdapter.TrueNamePenetration(ability, __instance.Initiator);
            if (trueName > 0) __instance.AddSpellPenetration(trueName);
            if (hasPlan && plan.Power.Id == PsionL5.Baleful) __instance.AddSpellPenetration((plan.Cost - 9) / 2);
        }
    }
    [HarmonyPatch(typeof(RuleCastSpell), nameof(RuleCastSpell.OnTrigger))]
    private static class RejectedCast {
        private static void Postfix(RuleCastSpell __instance) {
            if (IsPower(__instance.Spell) && __instance.Result == null) __instance.SetSuccess(false);
        }
    }

    [HarmonyPatch(typeof(RuleCalculateAbilityParams), nameof(RuleCalculateAbilityParams.OnTrigger))]
    private static class ConcentrationParameters {
        private static void Postfix(RuleCalculateAbilityParams __instance) {
            if (__instance.Result != null && PsionicAbilityAdapter.TryPlan(__instance.AbilityData, out var plan))
                __instance.Result.Concentration = PsionicAbilityAdapter.Parameters(plan, __instance.Initiator).Concentration;
        }
    }
    [HarmonyPatch(typeof(UnitUseAbility), "FailIfConcentrationCheckFailed")]
    private static class Concentration {
        private static void Prefix(UnitUseAbility __instance) {
            if (__instance.ConcentrationCheckFailed && Active.TryGetValue(__instance, out var transaction)
                && transaction.Commit(PsionicOutcome.ConcentrationFailed))
            {
                Trace($"Committed {transaction.Plan.TotalCost} on failed concentration");
                if(transaction.Plan.Overchannel>0 && __instance.Ability is { } ability && __instance.Target!=null)
                    PsionM4Overchannel.Pay(new AbilityExecutionContext(ability,
                        PsionicAbilityAdapter.Parameters(transaction.Plan,__instance.Executor),__instance.Target),transaction.Plan);
            }
        }
    }

    // OnEnded also runs when the caller suppresses the public end notification.
    [HarmonyPatch(typeof(UnitUseAbility), "OnEnded")]
    private static class End {
        private static void Prefix(UnitUseAbility __instance) {
            if (Active.TryGetValue(__instance, out var transaction)) {
                transaction.Release(PsionicOutcome.Interrupted);
                Trace($"Ended {transaction.State}: {transaction.Outcome}");
                Active.Remove(__instance);
            }
#if QQYX_3R_112
            Qqyx3RExpansion.Reactions.LegendaryCounterCredit.Unregister(__instance);
#endif
        }
    }

    [HarmonyPatch(typeof(RuleCheckConcentration), nameof(RuleCheckConcentration.OnTrigger))]
    private static class InjuryDifficulty {
        private static void Prefix(RuleCheckConcentration __instance) {
            if (__instance.Damage == null || __instance.CustomDC != null) return;
            if (PsionicAbilityAdapter.TryPlan(__instance.Spell, out var plan))
                __instance.CustomDC = 10 + plan.PowerLevel + __instance.Damage.Result;
        }
    }
    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CanBeInterruptedWithDamage), MethodType.Getter)]
    private static class Interruptible {
        private static void Postfix(AbilityData __instance, ref bool __result) {
            if (IsPower(__instance))
                __result = true;
        }
    }
}







