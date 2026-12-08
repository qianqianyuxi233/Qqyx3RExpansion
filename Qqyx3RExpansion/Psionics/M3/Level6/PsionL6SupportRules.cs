using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.Utility;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL6Support {
    internal static bool IsDispellingBuffer(Buff buff) => BufferBuff != null && buff?.Blueprint == BufferBuff;
    private static bool IsCrystal(Buff buff) => CrystalBuff != null && buff?.Blueprint == CrystalBuff;
    internal static bool IsCrystallized(UnitEntityData unit) => CrystalBuff != null && unit != null
        && unit.Buffs.GetBuff(CrystalBuff) is { IsSuppressed: false }
        && unit.State.HasCondition(UnitCondition.Petrified);

    [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.OnTrigger))]
    private static class Penetration {
        private static void Prefix(RuleSpellResistanceCheck __instance) {
            var cast = __instance.Context?.SourceAbilityContext;
            if (PsionicAbilityAdapter.Mark(cast?.Ability)?.PowerId == Banish && PsionicHarmonyPatches.TryGetPlan(cast, out var plan))
                __instance.AddSpellPenetration((plan.Cost - 11) / 2);
        }
    }

    [HarmonyPatch(typeof(UnitLifeController), nameof(UnitLifeController.ForceTickOnUnit))]
    private static class CrystalDoesNotKill {
        private static readonly MethodInfo Check = AccessTools.Method(typeof(UnitState), nameof(UnitState.HasCondition), new[] { typeof(UnitCondition) });
        private static readonly MethodInfo Substitute = AccessTools.Method(typeof(CrystalDoesNotKill), nameof(HasLethalCondition));
        private static bool HasLethalCondition(UnitState state, UnitCondition condition) {
            if (condition != UnitCondition.Petrified || !IsCrystallized(state.Owner.Unit)) return state.HasCondition(condition);
            // A simultaneous vanilla Petrified buff remains lethal; this is not death ward.
            return state.Owner.Unit.Buffs.Enumerable.Any(b => b.Active && !b.IsSuppressed
                && !IsCrystal(b) && (b.Blueprint.AssetGuid.ToString() == NativePetrification
                    || b.Blueprint.GetComponents<AddCondition>().Any(c => c.Condition == UnitCondition.Petrified)
                    || b.Blueprint.GetComponents<BuffStatusCondition>().Any(c => c.Condition == UnitCondition.Petrified)));
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            foreach (var op in instructions) {
                if (op.Calls(Check)) { op.opcode = OpCodes.Call; op.operand = Substitute; }
                yield return op;
            }
        }
    }

    private const string StoneToFlesh = "e243740dfdb17a246b116b334ed0b165";

    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CanTarget))]
    private static class NativeStoneToFleshTarget {
        private static void Postfix(AbilityData __instance, TargetWrapper target, ref bool __result) {
            if (__result && __instance.Blueprint.AssetGuid.ToString() == StoneToFlesh && IsCrystallized(target?.Unit))
                __result = false;
        }
    }
    [HarmonyPatch(typeof(ContextActionResurrect), nameof(ContextActionResurrect.RunAction))]
    private static class NativeStoneToFleshEffect {
        private static bool Prefix(ContextActionResurrect __instance) =>
            __instance.Context?.SourceAbilityContext?.AbilityBlueprint?.AssetGuid.ToString() != StoneToFlesh
            || !IsCrystallized(__instance.Target?.Unit);
    }

    // All native and mod-authored dispels calculate DC here. Ignore no-check removal,
    // and don't treat an independent ground field as a spell on its originating caster.
    [HarmonyPatch(typeof(RuleDispelMagic), nameof(RuleDispelMagic.OnTrigger))]
    private static class AddBufferDifficulty {
        private static readonly MethodInfo SetDC = AccessTools.PropertySetter(typeof(RuleDispelMagic), nameof(RuleDispelMagic.DC));
        private static readonly MethodInfo Modify = AccessTools.Method(typeof(AddBufferDifficulty), nameof(AdjustedDC));
        private static int AdjustedDC(int dc, RuleDispelMagic rule) => rule.Buff != null && rule.Check != RuleDispelMagic.CheckType.None
            && BufferBuff != null && rule.Buff.Owner?.Unit.Buffs.GetBuff(BufferBuff) is { Active: true, IsSuppressed: false }
            ? dc + 5 : dc;
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            foreach (var op in instructions) {
                if (op.Calls(SetDC)) {
                    var load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(op.labels); op.labels.Clear();
                    load.blocks.AddRange(op.blocks); op.blocks.Clear();
                    yield return load;
                    yield return new CodeInstruction(OpCodes.Call, Modify);
                }
                yield return op;
            }
        }
    }

    private static bool CanDispelCrystal(RuleDispelMagic rule) {
        if (!IsCrystal(rule.Buff)) return true;
        if (rule.Check == RuleDispelMagic.CheckType.None || rule.Context?.Params == null) return false;
        int level = rule.Reason.Context?.Params.CasterLevel ?? rule.Initiator.Descriptor.Progression.CharacterLevel;
        return level > rule.Context.Params.CasterLevel;
    }

    [HarmonyPatch(typeof(RuleDispelMagic), nameof(RuleDispelMagic.IsSuccessRoll))]
    private static class CrystalCheck {
        private static bool Prefix(RuleDispelMagic __instance, ref bool __result) {
            if (CanDispelCrystal(__instance)) return true;
            __result = false;
            return false;
        }
    }
    [HarmonyPatch(typeof(RuleDispelMagic), "RemoveBuff")]
    private static class CrystalRemoval {
        private static bool Prefix(RuleDispelMagic __instance) => CanDispelCrystal(__instance);
    }

    [HarmonyPatch(typeof(ContextActionDispelMagic), nameof(ContextActionDispelMagic.RunAction))]
    private static class NativeTargetedOrder {
        private static readonly MethodInfo Sort = AccessTools.Method(typeof(List<Buff>), nameof(List<Buff>.Sort), new[] { typeof(Comparison<Buff>) });
        private static readonly MethodInfo Replace = AccessTools.Method(typeof(NativeTargetedOrder), nameof(SortWithBuffer));
        private static void SortWithBuffer(List<Buff> list, Comparison<Buff> native, ContextActionDispelMagic action) {
            // A fixed unit click is targeted. Ground-targeted AoE keeps the base engine order,
            // including when a hovered UnitRef is retained in the ground target wrapper.
            var data = action.Context?.SourceAbilityContext?.Ability;
            if (data?.TargetAnchor == AbilityTargetAnchor.Unit && data.GetDeliverBlueprint(false).GetComponent<Kingmaker.UnitLogic.Abilities.Components.AbilityTargetsAround>() == null)
                list.Sort((a, b) => {
                    int order = IsDispellingBuffer(a).CompareTo(IsDispellingBuffer(b));
                    return order == 0 ? native(a, b) : order;
                });
            else list.Sort(native);
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            foreach (var op in instructions) {
                if (!op.Calls(Sort)) { yield return op; continue; }
                var load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(op.labels); op.labels.Clear();
                load.blocks.AddRange(op.blocks); op.blocks.Clear();
                yield return load;
                op.opcode = OpCodes.Call; op.operand = Replace;
                yield return op;
            }
        }
    }
}
