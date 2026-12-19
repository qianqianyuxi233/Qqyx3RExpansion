using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialMythicDualStance {
    internal static BlueprintFeature Feature { get; private set; }

    internal static void Configure() {
        if(Feature!=null)return;
        Feature=FeatureConfigurator.New("QqyxNineMythicDualStance",NineSwordsContent.Id("feat.mythic.dualStance"))
            .SetIcon(NineSwordsArt.Badge("mythic-dualstance")).SkipAddToSelections().SetRanks(1).SetGroups(FeatureGroup.MythicAbility).SetIsClassFeature()
            .SetDisplayName(WhiteRaven.L("mythicDualStance","左右互搏"))
            .SetDescription(WhiteRaven.L("mythicDualStance.desc","你可以同时使用两种步法。"))
            .Configure();
        FeatPools.AddToMythicAbilities(Feature.ToReference<BlueprintFeatureReference>());
    }
}