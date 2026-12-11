#if QQYX_3R_112
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using System.Reflection;
using System.Reflection.Emit;

namespace Qqyx3RExpansion.Polymorph3R;

[HarmonyPatch]
internal static class ThreeRShapeCasting {
    private static IEnumerable<MethodBase> TargetMethods() {
        // On the installed version the public getter is just a wrapper. Target
        // the private native check, with the public getter only as an older-build fallback.
        yield return AccessTools.PropertyGetter(typeof(AbilityData), "CanBeCastByCaster")
            ?? AccessTools.PropertyGetter(typeof(AbilityData), nameof(AbilityData.IsAvailableForCast));
        yield return AccessTools.Method(typeof(AbilityData), nameof(AbilityData.GetUnavailableReason));
    }

    [HarmonyPriority(Priority.First)]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original) {
        var code=instructions.ToList();
        var getter=AccessTools.PropertyGetter(typeof(UnitBody), nameof(UnitBody.IsPolymorphed));
        int index=code.FindIndex(i=>i.Calls(getter));
        if(index<0 || code.Count(i=>i.Calls(getter))!=1) {
            Main.Log?.Error("[3R Polymorph] Spellcasting anatomy seam not found: "+original.Name);
            return code;
        }

        // The body is already on the stack. Add this AbilityData as the second
        // parameter, modifying only the native polymorph clause.
        var replace=code[index];
        var load=new CodeInstruction(OpCodes.Ldarg_0);
        load.labels.AddRange(replace.labels);
        load.blocks.AddRange(replace.blocks);
        code[index]=load;
        code.Insert(index+1, CodeInstruction.Call(typeof(ThreeRShapeCasting), nameof(KeepNativeBlock)));
        return code;
    }

    internal static bool KeepNativeBlock(UnitBody body, AbilityData ability) {
        if (body?.IsPolymorphed != true) return false;
        // Our forms preserve the caster's own spells regardless of anatomy. Only
        // bypass the native polymorph clause: slots, silence, materials, antimagic,
        // and restrictions on activating items still use the usual checks.
        return ability?.Blueprint == null || ability.SourceItem != null || ability.SourceItemForTouch != null ||
            ability.Blueprint.Type is not (AbilityType.Spell or AbilityType.SpellLike) ||
            ThreeRShapeRuntime.GetActiveForm(body.Owner?.Unit) == null;
    }
}
#endif
