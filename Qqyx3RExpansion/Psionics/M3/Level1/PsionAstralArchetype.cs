using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands.Base;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionAstralArchetype {
    internal const string ArchetypeId = "1b36e9abbd0041d6bc7b18aa9f18d14a", PrivateId = "53f0b5fbb82e44d0a2e3843ba174ddf9",
        BoostId = "50cbe36f21a345acb47f0fdaf3639661";
    internal static BlueprintFeature BoostFeature { get; private set; }
    private static BlueprintFeature privateConstruct;
    private static BlueprintArchetype archetype;
    internal static int BoostRank(UnitEntityData unit) => BoostFeature == null || unit == null
        ? 0 : Math.Max(0,unit.Progression.Features.GetRank(BoostFeature));
    internal static bool IsConstructPsion(UnitEntityData unit) => unit != null && archetype != null
        && unit.Progression.IsArchetype(archetype);
    internal static bool CanCastSwift(UnitEntityData unit) => unit != null && privateConstruct != null && unit.Progression.Features.GetRank(privateConstruct)>0;

    internal static void ConfigureBoost() {
        if (BoostFeature != null) return;
        BoostFeature = FeatureConfigurator.New("QqyxBoostConstruct",BoostId).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("Astral.Boost.Name","Boost Construct","增强构装"))
            .SetDescription(PsionClass.L("Astral.Boost.Desc","When creating an astral construct, select one extra ability from a menu already represented among its base abilities. You may take this feat repeatedly; each rank adds one such choice.",
                "创造星质构装体时，可额外选择一项能力，须来自该构装体已选择基础能力的选单。此专长可反复选择，每级多选一项。"))
            .SetIcon(PsionPowers.RequireIcon("icon_astral_construct.png")).SetGroups(FeatureGroup.Feat).SetRanks(40).AddComponent(new QqyxM4PrerequisitePowerReserve()).Configure();
    }

    internal static void ConfigureArchetype(BlueprintCharacterClass psion, string bonusAtFive) {
        if (archetype != null) return;
        privateConstruct = FeatureConfigurator.New("QqyxPsionPrivateConstruct",PrivateId).SetIsClassFeature().SetIcon(PsionPowers.RequireIcon("icon_astral_construct.png"))
            .SetDisplayName(PsionClass.L("Astral.Private.Name","Personal Construct","私人构装体"))
            .SetDescription(PsionClass.L("Astral.Private.Desc","At 5th level, you may manifest Astral Construct as a swift action or continue to manifest it as a full-round action. Select the action in the power panel. PP and tier are unchanged.",
                "从构装术士 5 级起，可选择用迅捷动作或原有的整轮动作显能星质构装体。在异能面板切换，PP 消耗与构装体阶级不变。"))
            .Configure();
        archetype = ArchetypeConfigurator.New("QqyxConstructPsion",ArchetypeId,psion.ToReference<BlueprintCharacterClassReference>())
            .SetLocalizedName(PsionClass.L("Astral.Archetype.Name","Construct Psion","构装术士"))
            .SetLocalizedDescription(PsionClass.L("Astral.Archetype.Desc.v2",
                "A Construct Psion specializes in shaping astral matter. At 5th level, Personal Construct replaces the bonus feat and lets you manifest Astral Construct as a swift or full-round action. All other class features remain unchanged.\n\n" + PsionClass.ManifestingGuideEn,
                "构装术士擅长以星质塑造构装体。5 级时，以「私人构装体」替换该级奖励专长；此后可选用迅捷动作或整轮动作显现星质构装体。其余职业特性不变。\n\n" + PsionClass.ManifestingGuideZh))
            .SetRemoveFeaturesEntry(5,BlueprintTool.GetRef<BlueprintFeatureBaseReference>(bonusAtFive))
            .SetAddFeatureEntry(5,privateConstruct.ToReference<BlueprintFeatureBaseReference>())
            .Configure();
    }

    private static bool WantsSwift(AbilityData ability) {
        if (PsionicAbilityAdapter.Mark(ability)?.PowerId != PsionL1Astral.Id
            || ability.Caster?.Unit is not { } caster || !CanCastSwift(caster)) return false;
        var selected = PsionicHarmonyPatches.TryGetFrozenChoice(caster,PsionL1Astral.Id,out var frozen)
            ? frozen : PsionAugmentMenu.Selection(caster,PsionL1Astral.Id);
        return PsionAstralMenu.Swift(selected.MenuOption);
    }

    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.ActionType),MethodType.Getter)]
    private static class Action {
        private static void Postfix(AbilityData __instance,ref UnitCommand.CommandType __result) {
            if (WantsSwift(__instance)) __result=UnitCommand.CommandType.Swift;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.RequireFullRoundAction),MethodType.Getter)]
    private static class FullRound {
        private static void Postfix(AbilityData __instance,ref bool __result) {
            if (WantsSwift(__instance)) __result=false;
        }
    }
}

