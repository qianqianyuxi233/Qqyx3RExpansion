using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4Mindwipe {
    internal const string Id = "mindwipe", Blueprint = "0ce515b187304819a58df7b1318921c8";
    private static BlueprintAbility ability;

    internal static void Configure() {
        if (ability != null) return;
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 7, true, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, Id);
                // A choice is validated separately when the budget can go into both tracks.
                return extra >= 0 && (extra == 0 || extra >= 2);
            }));
        ability = AbilityConfigurator.New("QqyxPsionL4.Mindwipe", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Mindwipe", "一扫心灵"))
            .SetDescription(PsionLearning.Description(Id,
                "The target gains two negative levels for one hour; a Fortitude save negates. Each negative level locks one of its highest-ring known powers and reduces maximum PP by that power's base cost. Spend 2 extra PP to raise DC by 1 or 3 extra PP to add one negative level; the tracks can be combined.",
                "目标获得两个负向等级，持续 1 小时；强韧通过则无效。每个负向等级封锁一个最高环的已知异能，并按该异能基础消耗降低最大 PP。每额外投入 2 PP，DC +1；或投入 3 PP，多施加一个负向等级。两项可组合。"))
            .SetIcon(PsionPowers.RequireIcon("icon_mindwipe.png"))
            .SetType(AbilityType.SpellLike).SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetLocalizedSavingThrow(PsionClass.L(Id + ".Save", "Fortitude negates", "强韧通过则无效"))
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.m_AutoUseIsForbidden = true;
                bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                bp.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            })
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction { SavingThrowType = SavingThrowType.Fortitude,
                Actions = new ActionList { Actions = new GameAction[] { new PsionMindwipeEffect() } } })
            .Configure();
    }

    internal static PsionicSource Suppress(UnitEntityData unit, PsionicSource source) {
        if (source == null || source.KnownPowers.Count == 0 || ability == null) return source;
        var drain = unit?.Get<UnitPartNegativeLevels>();
        if (drain == null) return source;
        // Count only this power's active native entries. Restoration and removal already
        // use these same entries, so an expired effect does not leave a permanent lock.
        int count = drain.m_LevelsData.Where(e => e.ParentContext?.SourceAbility == ability
            && e.RelatedBuff is { Active: true, IsSuppressed: false }).Sum(e => e.Count);
        if (count <= 0) return source;
        var lost = source.KnownPowers.Where(kv => kv.Value > 0 && kv.Value <= source.MaximumPowerLevel)
            .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(count).ToArray();
        var keep = source.KnownPowers.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        foreach (var kv in lost) keep.Remove(kv.Key);
        return source with { BasePoints = source.BasePoints - lost.Sum(kv => 2 * kv.Value - 1), KnownPowers = keep };
    }

    private static void Reconcile(UnitEntityData unit) => unit?.Get<UnitPartPsionicPool>()?.Reconcile();

    [HarmonyPatch(typeof(UnitPartNegativeLevels), nameof(UnitPartNegativeLevels.Add))]
    private static class Added {
        private static void Prefix(MechanicsContext parentContext, ref TimeSpan? duration) {
            // Stock difficulty mode sometimes shortens energy drain, but this
            // specific fixed-duration application lasts one hour if not resisted.
            if (ability != null && parentContext?.SourceAbility == ability) duration = TimeSpan.FromHours(1);
        }
        private static void Postfix(UnitPartNegativeLevels __instance) => Reconcile(__instance.Owner?.Unit);
    }

    [HarmonyPatch(typeof(UnitPartNegativeLevels), nameof(UnitPartNegativeLevels.OnBuffExpired))]
    private static class Expired {
        private static void Prefix(UnitPartNegativeLevels __instance, out UnitEntityData __state) {
            __state = __instance.Owner?.Unit;
            Reconcile(__state);
        }
        private static void Postfix(UnitEntityData __state) => Reconcile(__state);
    }

    [HarmonyPatch(typeof(UnitPartNegativeLevels), nameof(UnitPartNegativeLevels.RemoveTemporary))]
    private static class TemporaryRemoved {
        private static void Prefix(UnitPartNegativeLevels __instance, out UnitEntityData __state) {
            __state = __instance.Owner?.Unit;
            Reconcile(__state);
        }
        private static void Postfix(UnitEntityData __state) => Reconcile(__state);
    }

    [HarmonyPatch(typeof(UnitPartNegativeLevels), nameof(UnitPartNegativeLevels.RemoveAll))]
    private static class RemovedAll {
        private static void Prefix(UnitPartNegativeLevels __instance, out UnitEntityData __state) {
            __state = __instance.Owner?.Unit;
            Reconcile(__state);
        }
        private static void Postfix(UnitEntityData __state) => Reconcile(__state);
    }
}

public sealed class PsionMindwipeEffect : ContextAction {
    public override string GetCaption() => "Apply Mindwipe's fixed temporary negative levels";
    public override void RunAction() {
        if (Context?.MaybeCaster is not { } caster || Target?.Unit is not { } target
            || Context.SavingThrow?.IsPassed != false || Context.SourceAbilityContext is not { } cast
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan) || plan.Power.Id != PsionL4Mindwipe.Id) return;
        int extra = plan.Cost - plan.Power.BaseCost, boughtLevels = plan.MenuOption;
        if (boughtLevels < 0 || extra < 3 * boughtLevels || (extra - 3 * boughtLevels) % 2 != 0) return;
        Context.TriggerRule(new RuleDrainEnergy(caster, target, EnergyDrainType.Temporary, TimeSpan.FromHours(1),
            new DiceFormula(0, DiceType.Zero), 2 + boughtLevels) { ParentContext = Context });
    }
}

