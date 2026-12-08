using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Root.Strings.GameLog;
using Kingmaker.Controllers;
using Kingmaker.Controllers.Optimization;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionAzataPowers {
    internal const string FavorableId = "db01dbc199544632a6ff58bb42d87194";
    internal const string ZippyId = "db01dbc199544632a6ff58bb42d87195";
    private const string Selection = "8a30e92cd04ff5b459ba7cb03584fda0";
    private const string NativeFavorable = "afcee6925a6eadf43820d12e0d966ebe";
    private const string NativeZippy = "30b4200f897ba25419ba3a292aed4053";
    internal static BlueprintFeature Favorable { get; private set; }
    internal static BlueprintFeature Zippy { get; private set; }
    private static bool Has(UnitEntityData owner, BlueprintFeature feat) => owner != null && feat != null && owner.HasFact(feat);
    internal static bool HasFavorable(UnitEntityData owner) => Has(owner, Favorable);
    internal static bool HasZippy(UnitEntityData owner) => Has(owner, Zippy);

    internal static void Configure() {
        if (Favorable != null) return;
        var selection = BlueprintTool.Get<BlueprintFeatureSelection>(Selection);
        if (selection == null || selection.Group != FeatureGroup.AzataSuperpowerAbilities)
            throw new InvalidOperationException("Native Azata superpower selection is unavailable.");
        Favorable = Feature("FavorablePsionics", FavorableId, NativeFavorable,
            "Favorable Psionics", "卓越灵能",
            "For your psionic powers, roll concentration and spell-resistance checks twice and use the better result. Targets roll saving throws twice and use the worse result. If a successful save would halve a power's damage, it deals 75% damage instead.",
            "施展灵能异能时，专注及穿透法抗检定各掷两次并取较高结果。受术者豁免掷两次并取较低结果。原本豁免成功伤害减半的异能改为在豁免成功时造成 75% 伤害。")
            .AddComponent(new QqyxFavorablePsionics()).Configure();
        Zippy = Feature("ZippyPsionics", ZippyId, NativeZippy,
            "Zippy Psionics", "灵动灵能",
            "A psionic power that directly targets one creature can also affect one eligible creature of the same faction within 30 feet of the first. It costs no extra PP. Each enemy so targeted takes an additional 2d6 + your mythic rank force damage. Personal and area powers are unaffected.",
            "以单一生物为直接目标的灵能异能，还可影响第一目标 30 英尺内一个同一方的合格生物，不额外消耗 PP。每名因此成为目标的敌人额外受到 2d6＋你的神话阶层点力场伤害。不影响个人和范围异能。").Configure();
        foreach (var item in new[] { Favorable, Zippy })
            if (!selection.AllFeatures.Contains(item))
                selection.m_AllFeatures = selection.m_AllFeatures.Append(item.ToReference<BlueprintFeatureReference>()).ToArray();
    }

    private static FeatureConfigurator Feature(string key, string guid, string iconRef, string en, string zh,
        string enDescription, string zhDescription) =>
        FeatureConfigurator.New("QqyxPsionM5." + key, guid)
            .SetDisplayName(PsionClass.L("M5." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("M5." + key + ".Desc", enDescription, zhDescription))
            .SetIcon(BlueprintTool.Get<BlueprintFeature>(iconRef).Icon)
            .SetRanks(1).SetGroups(FeatureGroup.AzataSuperpowerAbilities).SetIsClassFeature()
            .AddComponent(new PsionAbundantPrerequisite());

    internal static bool IsPower(AbilityData ability) => PsionicAbilityAdapter.Mark(ability) != null;
    internal static bool IsPower(BlueprintAbility source) => source?.GetComponent<PsionicAbilityComponent>() != null;
    internal static bool PowerDamage(RuleDealDamage rule) =>
        IsPower(rule?.Reason?.Ability) || IsPower(rule?.Reason?.Context?.SourceAbility) || IsPower(rule?.SourceAbility);
}

public sealed class QqyxFavorablePsionics : UnitFactComponentDelegate, IWasRoll, IGlobalSubscriber, ISubscriber {
    public void WasRoll(RulebookEvent rule, RuleRollD20 roll) {
        // Native Favorable Magic already handles these same rolls; do not add a third die.
        if (Owner.State.Features.AzataFavorableMagic) return;
        switch (rule) {
            case RuleCheckConcentration focus when focus.Initiator == Owner && PsionAzataPowers.IsPower(focus.Spell):
            case RuleCheckCastingDefensively defense when defense.Initiator == Owner && PsionAzataPowers.IsPower(defense.Spell):
            case RuleSpellResistanceCheck resistance when resistance.Initiator == Owner &&
                (PsionAzataPowers.IsPower(resistance.Ability) || PsionAzataPowers.IsPower(resistance.Context?.SourceAbility)):
                roll.Reroll(Fact, true);
                break;
            case RuleSavingThrow save:
                var reason = roll.Reason;
                var owner = reason?.Caster ?? reason?.Context?.MaybeCaster ?? save.Reason?.Caster ?? save.Reason?.Context?.MaybeCaster;
                if (owner == Owner && (PsionAzataPowers.IsPower(reason?.Ability) ||
                    PsionAzataPowers.IsPower(reason?.Context?.SourceAbility) ||
                    PsionAzataPowers.IsPower(save.Reason?.Ability) || PsionAzataPowers.IsPower(save.Reason?.Context?.SourceAbility)))
                    roll.Reroll(Fact, false);
                break;
        }
    }
}

[HarmonyPatch]
internal static class QqyxFavorablePsionicDamage {
    private static readonly System.Reflection.FieldInfo Flag = AccessTools.Field(typeof(UnitMechanicFeatures), nameof(UnitMechanicFeatures.AzataFavorableMagic));
    [HarmonyPatch(typeof(RuleCalculateDamage), "CalculateDamageValue"), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> ForCalculation(IEnumerable<CodeInstruction> input) =>
        AddPowerCheck(input, OpCodes.Ldarg_0, nameof(CheckCalculation), "damage calculation");
    [HarmonyPatch(typeof(DamageLogMessage), "AppendMultipliers"), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> ForLog(IEnumerable<CodeInstruction> input) =>
        AddPowerCheck(input, OpCodes.Ldarg_2, nameof(CheckRule), "damage log");

    private static IEnumerable<CodeInstruction> AddPowerCheck(IEnumerable<CodeInstruction> input, OpCode load, string helper, string name) {
        var code = input.ToList();
        int found = code.FindIndex(x => x.LoadsField(Flag));
        if (found < 0 || found+1 >= code.Count || code[found+1].operand is not System.Reflection.MethodInfo method ||
            method.ReturnType != typeof(bool) || code.Count(x => x.LoadsField(Flag)) != 1) {
            Main.Log?.Error("[Psionics] Favorable Psionics: native "+name+" multiplier not found.");
            return code;
        }
        code.InsertRange(found+2, new[] { new CodeInstruction(load), CodeInstruction.Call(typeof(QqyxFavorablePsionicDamage),helper) });
        return code;
    }
    private static bool CheckCalculation(bool native, RuleCalculateDamage rule) => CheckRule(native, rule.ParentRule);
    private static bool CheckRule(bool native, RuleDealDamage rule) =>
        native || PsionAzataPowers.HasFavorable(rule?.Initiator) && PsionAzataPowers.PowerDamage(rule);
}

[HarmonyPatch(typeof(AbilityExecutionController), nameof(AbilityExecutionController.Execute), typeof(AbilityExecutionContext))]
internal static class QqyxZippyPsionicDelivery {
    private sealed class Copy { }
    private static readonly ConditionalWeakTable<AbilityExecutionContext, Copy> ZippyCopies = new();
    private static readonly ConditionalWeakTable<AbilityExecutionContext, Copy> Scanned = new();

    private static void Postfix(AbilityExecutionContext context, AbilityExecutionProcess __result) {
        if (__result == null || context?.MaybeCaster is not { } caster ||
            context.MainTarget?.Unit is not { } first || first == caster || !PsionAzataPowers.HasZippy(caster) ||
            !PsionicHarmonyPatches.TryGetPlan(context, out var plan) || !IsEligible(context, plan) ||
            Scanned.TryGetValue(context, out _)) return;
        Scanned.Add(context, new Copy());
        // Twin and other secondary deliveries never start another chain. Only a copy
        // explicitly created by Zippy receives its extra damage at the second target.
        if (context.IsDuplicateSpellApplied && !ZippyCopies.TryGetValue(context, out _)) return;
        if (caster.IsEnemy(first)) {
            // The native rider is placed before the power resolves. Name the feature
            // as its own source (not this manifestation), so no meta can scale it.
            var source = caster.Descriptor.GetFact(PsionAzataPowers.Zippy);
            var damage = new ForceDamage(new ModifiableDiceFormula(new DiceFormula(2, DiceType.D6)), caster.Progression.MythicLevel)
                { SourceFact = source };
            Rulebook.Trigger(new RuleDealDamage(caster, first, damage) {
                Reason = source != null ? new RuleReason(source) : new RuleReason(caster),
                DisableSneakDamage = true,
                DisablePrecisionDamage = true,
            });
        }
        if (context.IsDuplicateSpellApplied) return;
        var candidates = EntityBoundsHelper.FindUnitsInRange(first.Position, 30.Feet().Meters)
            .Where(other => other != first && other != caster && other.IsInGame && !other.Destroyed &&
                !other.State.IsDead && other.Faction == first.Faction && caster.HasLOS(other) &&
                context.Ability.CanTarget(new TargetWrapper(other))).ToArray();
        if (candidates.Length == 0) return;
        var second = candidates[UnityEngine.Random.Range(0,candidates.Length)];
        var copy = new AbilityExecutionContext(context.Ability, context.Params, new TargetWrapper(second), context.RulebookContext, caster) {
            IsDuplicateSpellApplied = true,
            CommandType = context.CommandType,
        };
        ZippyCopies.Add(copy, new Copy());
        // This uses the same committed manifestation rather than entering the cast
        // command again; no second PP, item charge, Overchannel damage, or Twin.
        PsionicHarmonyPatches.ResumeDelayed(copy, plan);
    }

    private static bool IsEligible(AbilityExecutionContext ctx, ManifestPlan plan) {
        var ability = ctx.Ability;
        if (ability == null || !PsionAzataPowers.IsPower(ability) || ability.Range == AbilityRange.Personal || ability.IsAOE ||
            ability.Range == AbilityRange.Touch && ability.Blueprint.GetComponent<AbilityEffectStickyTouch>() != null ||
            PsionL2Targeting.Targets(ctx).Count > 0 || PsionL2Targeting.Points(ctx).Count > 0) return false;
        return plan.Power.Id != PsionPowers.Missile;
    }
}

