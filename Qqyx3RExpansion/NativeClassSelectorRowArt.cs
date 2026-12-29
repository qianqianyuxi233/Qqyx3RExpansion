using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker.Blueprints.Classes;
using Kingmaker.UI.MVVM._VM.CharGen.Phases.Class;
using Qqyx3RExpansion.NineSwords;
using Qqyx3RExpansion.Spellthief;
using UnityEngine;

namespace Qqyx3RExpansion;

// Native PC and console views hide the entire image slot when the row sprite is null.
// Change only the transient selector row. The blueprint and every other consumer keep the art.
[HarmonyPatch]
internal static class NativeClassSelectorRowArt {
    private static MethodBase TargetMethod() =>
        typeof(CharGenClassSelectorItemVM).GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .Single(c => c.GetParameters() is var p && p.Length == 9 &&
                         p[0].ParameterType == typeof(BlueprintCharacterClass) &&
                         p[1].ParameterType == typeof(BlueprintArchetype));

    private static void Postfix(BlueprintCharacterClass __0, BlueprintArchetype __1, ref Sprite ___Icon) {
        if (ReferenceEquals(__0, null) || ReferenceEquals(___Icon, null)) return;
        // Preserve icons supplied by the archetype itself; only suppress fallback class badges.
        if (__1 != null && __1.Icon != null) return;
        if (ReferenceEquals(__0, Warblade.Class) || ReferenceEquals(__0, MartialClasses.Crusader) ||
            ReferenceEquals(__0, MartialClasses.Swordsage) || ReferenceEquals(__0, Cerebremancer.Class) ||
            ReferenceEquals(__0, SpellthiefClass.Class)) ___Icon = null;
    }
}
