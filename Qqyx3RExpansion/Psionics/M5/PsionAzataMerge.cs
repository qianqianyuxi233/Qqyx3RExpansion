using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Class.LevelUp.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionAzataMerge {
    internal const string AzataClassId = "9a3b2c63afa79744cbca46bea0da9a16";
    internal const string SelectionId = "bd9d02a5c94f4d4db7388d0dde5a5001";
    internal const string MergeId = "bd9d02a5c94f4d4db7388d0dde5a5002";
    internal const string DeclineId = "bd9d02a5c94f4d4db7388d0dde5a5003";
    internal const string ProofId = "bd9d02a5c94f4d4db7388d0dde5a5004";

    private static readonly HashSet<string> LateClassIds = new(StringComparer.Ordinal) {
        "daf1235b6217787499c14e4e32142523", // Gold Dragon
        "211f49705f478b3468db6daa802452a2", // Devil
        "5295b8e13c2303f4c88bdb3d7760a757", // Swarm-That-Walks
        "3d420403f3e7340499931324640efe96", // Legend (not the transient FakeLegend)
    };

    private static BlueprintCharacterClass azata;
    private static BlueprintFeatureSelection selector;
    private static BlueprintFeature accept, decline, proof;
    private static bool ready;

    internal static void Configure() {
        if (ready) return;
        azata = BlueprintTool.Get<BlueprintCharacterClass>(AzataClassId)
            ?? throw new InvalidOperationException("The native Azata mythic class was not found.");
        accept = FeatureConfigurator.New("QqyxPsion.AzataMerge.Accept", MergeId)
            .SetDisplayName(PsionClass.L("M5.Azata.Merge.Name", "Merge Azata and Psion Progression", "合并灵使与心灵术士进度"))
            .SetDescription(Main.ExpandedPsionicsEnabled
                ? PsionClass.L("M5.Azata.Merge.Desc.v3",
                    "Add your mythic rank to your Psion progression. At power ranks 4 through 9, automatically learn one exclusive Azata power per rank, without spending known-power selections.",
                    "将神话阶层加到心灵术士的进度等级。开启四至九环异能时，每环自动习得一项灵使合书专属神话异能，不占学习名额。")
                : PsionClass.L("M5.Azata.Merge.Desc.Basic",
                    "Add your mythic rank to your Psion progression.",
                    "将神话阶层加到心灵术士的进度等级。"))
            .SetIsClassFeature().Configure();
        decline = FeatureConfigurator.New("QqyxPsion.AzataMerge.Decline", DeclineId)
            .SetDisplayName(PsionClass.L("M5.Azata.Decline.Name", "Keep the Progressions Separate", "保持进度独立"))
            .SetDescription(PsionClass.L("M5.Azata.Decline.Desc",
                "Do not add mythic rank to Psion SML. The native Azata spellbook is unchanged.",
                "不向心灵术士 SML 加入神话阶位。原版灵使法术书不受影响。"))
            .SetIsClassFeature().Configure();
        proof = FeatureConfigurator.New("QqyxPsion.AzataMerge.Origin", ProofId)
            .SetIsClassFeature().SetHideInUI().SetHideInCharacterSheetAndLevelUp().Configure();
        selector = FeatureSelectionConfigurator.New("QqyxPsion.AzataMerge.Choice", SelectionId)
            .SetDisplayName(PsionClass.L("M5.Azata.Selection.Name", "Azata Psionic Progression", "灵使灵能进度"))
            .SetDescription(PsionClass.L("M5.Azata.Selection.Desc",
                "Choose whether your mythic rank advances your Psion progression.",
                "选择神话阶位是否推进你的心灵术士灵能进度。"))
            .SetIsClassFeature()
            .SetAllFeatures((Blueprint<BlueprintFeatureReference>)MergeId, (Blueprint<BlueprintFeatureReference>)DeclineId)
            .Configure();
        PsionicLevelAdvancement.RegisterStandardProgression(PsionClass.Source, "azata-m5-merge", Bonus);
        ready = true;
    }

    internal static int Rank(UnitEntityData unit) => Math.Max(0, unit?.Progression.MythicLevel ?? 0);

    private static bool AzataPath(UnitEntityData unit) => unit?.Progression.LastMythicClass == azata &&
        azata != null && unit.Progression.GetClassLevel(azata) > 0;

    private static BlueprintCharacterClass LatePath(UnitEntityData unit) =>
        unit?.Progression.LastMythicClass is { } path && LateClassIds.Contains(path.AssetGuid.ToString()) &&
        unit.Progression.GetClassLevel(path) > 0 ? path : null;

    private static FeatureSelectionData Existing(UnitEntityData unit) =>
        selector != null && unit.Progression.Selections.TryGetValue(selector, out var data) && data.MythicSource == azata
            ? data : null;

    private static bool SelectedMerge(UnitEntityData unit) => accept != null && unit.HasFact(accept) &&
        Existing(unit)?.SelectionsByLevel.Values.Any(choices => choices.Contains(accept)) == true;

    internal static bool IsMerged(UnitEntityData unit) {
        if (!ready || unit?.IsMainCharacter != true || PsionClass.Level(unit) <= 0 || Rank(unit) <= 0) return false;
        if (AzataPath(unit)) return SelectedMerge(unit);
        return LatePath(unit) != null && unit.HasFact(proof);
    }

    internal static int Bonus(UnitEntityData unit) => IsMerged(unit) ? Rank(unit) : 0;

    private static bool MayChoose(LevelUpState state, UnitEntityData unit) => ready && state?.SelectedClass != null &&
        unit?.IsMainCharacter == true && Rank(unit) >= 3 && PsionClass.Level(unit) > 0 && AzataPath(unit) &&
        (state.SelectedClass == azata ||
            (!state.SelectedClass.IsMythic && state.Mode == LevelUpState.CharBuildMode.LevelUp)) &&
        Existing(unit)?.IsEmpty != false;

    // Appended after native progressions are applied: MR3 and catch-up both use a real selection.
    // The source level is Azata's own class level, not overall mythic rank.
    [HarmonyPatch(typeof(ApplyClassMechanics), nameof(ApplyClassMechanics.Apply))]
    private static class OfferChoice {
        private static void Postfix(LevelUpState state, UnitDescriptor unit) {
            if (!MayChoose(state, unit?.Unit) || state.Selections.Any(x => x.Selection == selector)) return;
            state.AddSelection(null, new FeatureSource(azata), selector, unit.Progression.GetClassLevel(azata));
        }
    }

    [HarmonyPatch(typeof(SelectFeature), nameof(SelectFeature.Check))]
    private static class CheckChoice {
        private static void Postfix(SelectFeature __instance, LevelUpState state, UnitDescriptor unit, ref bool __result) {
            if (ready && __instance.Selection == selector && !MayChoose(state, unit?.Unit)) __result = false;
        }
    }

    [HarmonyPatch(typeof(SelectFeature), nameof(SelectFeature.Apply))]
    private static class RecordOrigin {
        private static bool Prefix(SelectFeature __instance, LevelUpState state, UnitDescriptor unit) =>
            !ready || __instance.Selection != selector || MayChoose(state, unit?.Unit);

        private static void Postfix(SelectFeature __instance, UnitDescriptor unit, bool __runOriginal) {
            if (!__runOriginal || !ready || __instance.Selection != selector || __instance.Item?.Feature != accept ||
                unit?.Unit is not { } actor || !AzataPath(actor) || !SelectedMerge(actor)) return;
            // This is deliberately NOT sourced to Azata. Native late-path conversion removes
            // Azata facts and selection history, but must not remove this independent proof.
            if (!actor.HasFact(proof)) unit.AddFact(proof, null, null);
            actor.Get<UnitPartPsionicPool>()?.Reconcile();
            PsionLearning.RefreshFacts(actor);
        }
    }

    // A normal Azata respec replays the native choice. Retain the provenance only if the
    // same already-merged late path survived a real respec; no copy to a fresh/different path.
    [HarmonyPatch(typeof(UnitHelper), "RespecOnCommit")]
    private static class PreserveSameLateRespec {
        private static void Prefix(UnitEntityData targetUnit, out BlueprintCharacterClass __state) =>
            __state = IsMerged(targetUnit) ? LatePath(targetUnit) : null;

        private static void Postfix(UnitEntityData targetUnit, BlueprintCharacterClass __state) {
            if (!ready || targetUnit == null) return;
            bool preserve = targetUnit.IsMainCharacter && PsionClass.Level(targetUnit) > 0 &&
                ((__state != null && LatePath(targetUnit) == __state) ||
                    (AzataPath(targetUnit) && SelectedMerge(targetUnit)));
            var oldProof = targetUnit.Progression.Features.GetFact(proof);
            if (preserve && oldProof == null) targetUnit.Descriptor.AddFact(proof, null, null);
            if (!preserve && oldProof != null) targetUnit.Descriptor.RemoveFact(oldProof);
            targetUnit.Get<UnitPartPsionicPool>()?.Reconcile();
            PsionLearning.RefreshFacts(targetUnit);
        }
    }
}
