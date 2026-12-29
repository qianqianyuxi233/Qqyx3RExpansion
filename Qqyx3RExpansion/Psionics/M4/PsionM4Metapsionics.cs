using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints.Root.Strings.GameLog;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Metapsionics {
    internal const string LimitEn = "You can apply only one metapsionic feat to a power at a time.";
    internal const string LimitZh = "你同一时间只能对一个异能使用一个超能专长";
    internal const string MaximizeId = "bb134aca80ba4f6dac5e4e5d3ed23d01", QuickenId = "bb134aca80ba4f6dac5e4e5d3ed23d02",
        TwinId = "bb134aca80ba4f6dac5e4e5d3ed23d03", MasteryId = "bb134aca80ba4f6dac5e4e5d3ed23d04",
        MythicMasteryId = "bb134aca80ba4f6dac5e4e5d3ed23d05";
    internal static BlueprintFeature Maximize { get; private set; }
    internal static BlueprintFeature Quicken { get; private set; }
    internal static BlueprintFeature Twin { get; private set; }
    internal static BlueprintFeature Mastery { get; private set; }
    internal static BlueprintFeature MythicMastery { get; private set; }
    internal static BlueprintFeature[] Regular { get; private set; } = Array.Empty<BlueprintFeature>();

    internal static bool Has(UnitEntityData unit, BlueprintFeature feat) => feat != null && unit?.HasFact(feat) == true;
    internal static int Capacity(UnitEntityData unit) => Has(unit, Mastery) ? Has(unit, MythicMastery) ? 3 : 2 : 1;
    internal static bool MaximizeSupports(string id) => PsionM4Empower.Supports(id);
    // These releases have no shared choice state that would be consumed by the first
    // copy. Multi-pick attacks use the very same frozen picks in both executions.
    internal static bool TwinSupports(string id) => PsionM4Empower.Supports(id) || id is
        PsionL1Charm.Id or "deceleration" or "demoralize" or "mind-thrust" or "ego-whip" or "inflict-pain" or "psionic-blast" or "psionic-banishment"
        or "energy-flash" or "ectoplasmic-cocoon" or "crystallize" or "dispel-psionics" or "baleful-teleport"
        or "energy-wall" or "energy-trap" or "vigor" or "force-screen" or "inertial-armor" or "biofeedback"
        or "ultrablast";
    internal static bool QuickenSupports(string id) => id != null
        && id is not ("cranial-deluge" or "temporal-acceleration" or "fission" or "fusion"
#if QQYX_3R_112
            or PsionL10LegendaryDispel.Id
#endif
        );

    internal static bool Allows(AbilityData ability, string id, PsionicCastOptions choice) {
        var unit = ability.Caster?.Unit;
        return choice.MetaCount <= Capacity(unit)
            && (!choice.Bolstered || Has(unit, PsionM4Bolster.Feature) && PsionM4Bolster.Supports(id))
            && (!choice.Maximized || Has(unit, Maximize) && MaximizeSupports(id))
            && (!choice.Quickened || Has(unit, Quicken) && QuickenSupports(id)
                && ability.Blueprint.ActionType == UnitCommand.CommandType.Standard && !ability.Blueprint.StickyTouch
                && !ability.Blueprint.HasVariants && (id != "astral-construct" || !PsionAstralMenu.Swift(choice.MenuOption)))
            && (!choice.Twinned || Has(unit, Twin) && TwinSupports(id) && !ability.Blueprint.StickyTouch);
    }

    internal static void Configure() {
        if (Regular.Length != 0) return;
        Maximize = Feat("maximize-power", MaximizeId, "Maximize Power", "极效异能",
            "Spend 4 extra PP to use the highest result of a supported power's variable numeric rolls. Saving throws, attack rolls, and effects without a numeric roll do not change.",
            "额外支付 4 PP，使适用异能的随机数值取最大值。不改变豁免、攻击检定或不掷骰的固定效果。", "icon_empower_power.png").Configure();
        Quicken = Feat("quicken-power", QuickenId, "Quicken Power", "瞬发异能",
            "Spend 6 extra PP to manifest an eligible power as a swift action without provoking an attack of opportunity.",
            "额外支付 6 PP，将符合条件的异能改为迅捷动作显能，不引发借机攻击。", "icon_overchannel.png").Configure();
        Twin = Feat("twin-power", TwinId, "Twin Power", "双发异能",
            "Spend 6 extra PP to resolve an eligible power twice. Both manifestations use the same target, location, duration, and other chosen parameters. Targets face each effect and roll separately, including saves. You spend the action and the listed PP only once.",
            "额外支付 6 PP，使符合条件的异能结算两次。两次使用相同的目标、落点、持续时间和其他选定参数。目标分别承受两次效果，各自检定及豁免。动作和所列 PP 只支付一次。", "icon_empower_power.png").Configure();
        PsionM4Bolster.Configure();
        var mastery = FeatureConfigurator.New("QqyxPsionM4.MetapsionicMastery", MasteryId).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4.MetaMastery.Name", "Metapsionic Mastery", "超能擅长"))
            .SetDescription(PsionClass.L("M4.MetaMastery.Description", "You can apply two metapsionic feats to a single power.",
                "你可以对一个异能同时施加两个超能专长。"))
            .SetIcon(Icon("metapsionic_mastery", "icon_empower_power.png")).SetGroups(FeatureGroup.Feat);
        foreach (string prerequisite in new[] { PsionM4Empower.Blueprint, PsionM4Delay.Guid, MaximizeId, QuickenId, TwinId, PsionM4Bolster.Id })
            mastery.AddComponent(new PrerequisiteFeature { Group = Prerequisite.GroupType.Any,
                m_Feature = BlueprintTool.GetRef<BlueprintFeatureReference>(prerequisite) });
        Mastery = mastery.Configure();
        Regular = new[] { Maximize, Quicken, Twin, PsionM4Bolster.Feature, Mastery };
    }

    internal static BlueprintFeature ConfigureMythic() {
        if (MythicMastery != null) return MythicMastery;
        MythicMastery = FeatureConfigurator.New("QqyxPsionM5.MetapsionicMastery", MythicMasteryId).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M5.MetaMastery.Name", "Metapsionic Mastery (Mythic)", "超能擅长（神话）"))
            .SetDescription(PsionClass.L("M5.MetaMastery.Description", "You can apply up to three metapsionic feats to a single power.",
                "你最多可以对一个异能施加三个超能专长。"))
            .SetIcon(Icon("metapsionic_mastery_mythic", "icon_empower_power.png")).SetGroups(FeatureGroup.MythicFeat)
            .AddComponent(new PrerequisiteFeature { m_Feature = BlueprintTool.GetRef<BlueprintFeatureReference>(MasteryId) })
            .Configure();
        return MythicMastery;
    }

    private static UnityEngine.Sprite Icon(string key, string fallback) =>
        IconLoader.Load(Path.Combine("Psionics", "icon_" + key + ".png")) ?? PsionPowers.RequireIcon(fallback);
    private static FeatureConfigurator Feat(string key, string id, string en, string zh, string enDesc, string zhDesc, string fallback) =>
        FeatureConfigurator.New("QqyxPsionM4." + key, id).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("M4." + key + ".Description", enDesc + " " + LimitEn, zhDesc + " " + LimitZh + "。"))
            .SetIcon(Icon(key.Replace('-', '_'), fallback)).SetGroups(FeatureGroup.Feat);

    private static bool Quick(AbilityData ability) => PsionicAbilityAdapter.Mark(ability) is { } mark
        && ability.Blueprint.ActionType == UnitCommand.CommandType.Standard
        && QuickenSupports(mark.PowerId) && PsionicAbilityAdapter.TryPlan(ability, out var plan) && plan.Quickened;
    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.ActionType), MethodType.Getter)]
    private static class SwiftAction {
        private static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result) {
            if (Quick(__instance)) __result = UnitCommand.CommandType.Swift;
        }
    }
    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.RuntimeActionType), MethodType.Getter)]
    private static class RuntimeSwift {
        private static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result) {
            if (__result != UnitCommand.CommandType.Swift && Quick(__instance)) __result = UnitCommand.CommandType.Swift;
        }
    }

    internal static ManifestPlan NumericPlan(MechanicsContext context, AbilityData reason, UnitEntityData caster) {
        if (caster == null || context?.SourceAbilityContext is not { } cast || cast.MaybeCaster != caster
            || (reason != null && reason.Blueprint != cast.Ability.Blueprint)
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan) || !plan.Maximized) return null;
        return plan;
    }

    [HarmonyPatch(typeof(RuleCalculateDamage), nameof(RuleCalculateDamage.OnTrigger))]
    private static class MaxDamage {
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(RuleCalculateDamage __instance) {
            var rule = __instance.ParentRule;
            if (rule.IsFake || NumericPlan(rule.Reason?.Context, rule.Reason?.Ability, rule.Initiator) == null
                || rule.DamageBundle.First is not { Precision: false, PreRolledValue: null } damage
                || !PsionM4Empower.HasVariableRoll(damage.Dice.ModifiedValue)) return;
            damage.CalculationType.Set(DamageCalculationType.Maximized, Metamagic.Maximize);
        }
    }
    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class MaxHealing {
        private static void Prefix(RuleHealDamage __instance) {
            if (!__instance.IsFake && NumericPlan(__instance.Reason?.Context, __instance.Reason?.Ability, __instance.Initiator) != null
                && PsionM4Empower.HasVariableRoll(__instance.HealFormula.ModifiedValue))
                __instance.CalculationType.Set(DamageCalculationType.Maximized, Metamagic.Maximize);
        }
    }
    [HarmonyPatch(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.OnTrigger))]
    private static class MaxAbilityDamage {
        private static void Prefix(RuleDealStatDamage __instance, out RuleDealStatDamage __state) {
            __state = combinedStat;
            combinedStat = NumericPlan(__instance.Reason?.Context, __instance.Reason?.Ability,
                __instance.Initiator)?.Empowered == true ? __instance : null;
            if (NumericPlan(__instance.Reason?.Context, __instance.Reason?.Ability, __instance.Initiator) != null
                && PsionM4Empower.HasVariableRoll(__instance.Dices)) __instance.Maximize = true;
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) =>
            ReplaceRoll(code, StatNative, nameof(RollStat));

        private static Exception Finalizer(RuleDealStatDamage __state, Exception __exception) {
            combinedStat = __state;
            return __exception;
        }
    }

    private static int HalfNormal(DiceFormula formula, int units, int flat) =>
        (int)Math.Floor((RulebookEvent.Dice.D(new DiceFormula(formula.Rolls * units, formula.Dice)) + flat) / 2d);

    [ThreadStatic] private static (RuleCalculateDamage Rule, BaseDamage Damage) combinedDamage;
    [ThreadStatic] private static RuleDealStatDamage combinedStat;

    [HarmonyPatch(typeof(RuleCalculateDamage), "CalculateDamageValue")]
    private static class CombinedDamage {
        private static void Prefix(RuleCalculateDamage __instance, BaseDamage damage,
            out (RuleCalculateDamage, BaseDamage) __state) {
            __state = combinedDamage;
            var rule = __instance.ParentRule;
            combinedDamage = ReferenceEquals(damage, rule.DamageBundle.First) && !rule.IsFake
                && damage is { Precision: false, PreRolledValue: null }
                && NumericPlan(rule.Reason?.Context, rule.Reason?.Ability, rule.Initiator)?.Empowered == true
                ? (__instance, damage) : default;
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) =>
            ReplaceRoll(code, DamageNative, nameof(RollDamage));

        private static Exception Finalizer((RuleCalculateDamage, BaseDamage) __state, Exception __exception) {
            combinedDamage = __state;
            return __exception;
        }
    }

    // Replace the numeric call at the native consumer. Patching small Roll helpers
    // alone does not reach calls Mono has inlined into their callers.
    private static readonly MethodInfo DamageNative = AccessTools.Method(typeof(RuleCalculateDamage), "Roll",
        new [] { typeof(DiceFormula), typeof(int), typeof(DamageCalculationType) });
    private static readonly MethodInfo HealNative = AccessTools.Method(typeof(RuleHealDamage), "Roll", new [] { typeof(int) });
    private static readonly MethodInfo StatNative = AccessTools.Method(typeof(RuleDealStatDamage), "RollDamage",
        new [] { typeof(DiceFormula), typeof(int), typeof(bool) });
    // Bind exact delegate signatures directly. Bundled Harmony on Unity Mono
    // treats a static method as an instance nonvirtual call when virtualCall:false.
    private static readonly Func<RuleCalculateDamage, DiceFormula, int, DamageCalculationType, int> NativeDamage =
        (Func<RuleCalculateDamage, DiceFormula, int, DamageCalculationType, int>)Delegate.CreateDelegate(typeof(Func<RuleCalculateDamage, DiceFormula, int, DamageCalculationType, int>), DamageNative);
    private static readonly Func<RuleHealDamage, int, int> NativeHeal =
        (Func<RuleHealDamage, int, int>)Delegate.CreateDelegate(typeof(Func<RuleHealDamage, int, int>), HealNative);
    private static readonly Func<DiceFormula, int, bool, int> NativeStat =
        (Func<DiceFormula, int, bool, int>)Delegate.CreateDelegate(typeof(Func<DiceFormula, int, bool, int>), StatNative);

    private static IEnumerable<CodeInstruction> ReplaceRoll(IEnumerable<CodeInstruction> code, MethodInfo original, string bridge) {
        var replacement = AccessTools.Method(typeof(PsionM4Metapsionics), bridge);
        bool replaced = false;
        foreach (var instruction in code) {
            if (instruction.Calls(original)) {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                replaced = true;
            }
            yield return instruction;
        }
        if (!replaced) throw new InvalidOperationException("No native magnitude call matched for " + bridge);
    }

    private static int RollDamage(RuleCalculateDamage rule, DiceFormula formula, int units, DamageCalculationType type) {
        int roll = NativeDamage(rule, formula, units, type);
        if (!ReferenceEquals(combinedDamage.Rule, rule) || combinedDamage.Damage is not { } damage
            || type != DamageCalculationType.Maximized || !PsionM4Empower.HasVariableRoll(formula)) return roll;
        int crit = (damage.CriticalApplied & DamageCritApplyType.ToBonus) != 0 ? damage.CriticalModifier ?? 1 : 1;
        int added = HalfNormal(formula, units, damage.Bonus * units * crit);
        RememberRoll(rule.ParentRule, roll, added);
        return roll + added;
    }

    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class CombinedHealing {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) =>
            ReplaceRoll(code, HealNative, nameof(RollHeal));
    }

    private static int RollHeal(RuleHealDamage rule, int units) {
        int roll = NativeHeal(rule, units);
        var formula = rule.HealFormula.ModifiedValue;
        if (rule.IsFake || (DamageCalculationType)rule.CalculationType != DamageCalculationType.Maximized ||
            !PsionM4Empower.HasVariableRoll(formula) ||
            NumericPlan(rule.Reason?.Context, rule.Reason?.Ability, rule.Initiator)?.Empowered != true) return roll;
        int added = HalfNormal(formula, units, (rule.Bonus + rule.AdditionalBonus) * units);
        RememberRoll(rule, roll, added);
        return roll + added;
    }

    private static int RollStat(DiceFormula formula, int critical, bool maximized) {
        int roll = NativeStat(formula, critical, maximized);
        if (combinedStat == null || !maximized || !PsionM4Empower.HasVariableRoll(formula)) return roll;
        int added = HalfNormal(formula, critical, combinedStat.Bonus);
        RememberRoll(combinedStat, roll, added);
        return roll + added;
    }

    // Log metadata only: keyed by the actual event (not by spell, target, or last cast).
    // Reroll-and-keep-best may invoke the bridge twice. The log matches the roll the
    // engine kept, and never makes extra random rolls or mutates a rule result.
    private sealed class RollTrace {
        internal int BestMax, BestExtra;
        internal bool HasValue;
        internal void Add(int max, int extra) {
            if (HasValue && max + extra <= BestMax + BestExtra) return;
            BestMax = max;
            BestExtra = extra;
            HasValue = true;
        }
    }
    private static readonly ConditionalWeakTable<object, RollTrace> RollTraces = new();
    private static void RememberRoll(object rule, int max, int extra) =>
        RollTraces.GetValue(rule, _ => new RollTrace()).Add(max, extra);

    private static string SplitRollText(bool chinese, int max, int extra) {
        string sign = extra >= 0 ? "+" : "";
        return chinese
            ? $"极效（取最大值）：{max}\n强效（另投一次取一半）：{sign}{extra}"
            : $"Maximized (maximum roll): {max}\nEmpowered (half a separate roll): {sign}{extra}";
    }

    private static void ShowSplit(StringBuilder sb, int start, RollTrace trace, int merged, bool replaceRollLine) {
        string split = SplitRollText(PsionClass.Text("en","zh") == "zh", trace.BestMax, trace.BestExtra);
        if (replaceRollLine) {
            string oldLine = $"{Game.Instance.BlueprintRoot.LocalizedTexts.UserInterfacesText.SkillcheckTooltips.RollResult}: {merged}";
            int index = sb.ToString(start, sb.Length - start).IndexOf(oldLine, StringComparison.Ordinal);
            if (index >= 0) {
                sb.Remove(start + index, oldLine.Length);
                sb.Insert(start + index, split.Replace("\n", "\n    "));
                return;
            }
        }
        sb.AppendLine().AppendLine(split);
    }

    [HarmonyPatch(typeof(DamageLogMessage), "AppendSources")]
    private static class DamageRollDetails {
        private static void Prefix(StringBuilder sb, out int __state) => __state = sb.Length;
        private static void Postfix(StringBuilder sb, RuleDealDamage rule, DamageValue damage, int __state) {
            if (ReferenceEquals(damage.Source, rule.DamageBundle.First) &&
                RollTraces.TryGetValue(rule, out var trace) && trace.BestMax + trace.BestExtra == damage.RollResult)
                ShowSplit(sb, __state, trace, damage.RollResult, true);
        }
    }

    [HarmonyPatch(typeof(HealLogMessage), "AppendSources")]
    private static class HealRollDetails {
        private static void Prefix(StringBuilder sb, out int __state) => __state = sb.Length;
        private static void Postfix(StringBuilder sb, RuleHealDamage rule, int __state) {
            if (RollTraces.TryGetValue(rule, out var trace) && trace.BestMax + trace.BestExtra == rule.RollResult)
                ShowSplit(sb, __state, trace, rule.RollResult, true);
        }
    }

    [HarmonyPatch(typeof(StatDamageLogMessage), "AppendDamageDetails")]
    private static class StatRollDetails {
        private static void Postfix(StringBuilder sb, RuleDealStatDamage rule) {
            if (rule.Result != 0 && RollTraces.TryGetValue(rule, out var trace))
                ShowSplit(sb, sb.Length, trace, trace.BestMax + trace.BestExtra, false);
        }
    }
}
