using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialMythicInitiator {
    internal static BlueprintFeature Feature;
    internal static void Configure() {
        if(Feature!=null)return;
        Feature=FeatureConfigurator.New("QqyxNineMythicInitiator",NineSwordsContent.Id("feat.mythic.initiator"))
            .SetIcon(NineSwordsArt.Badge("mythic-initiator")).SkipAddToSelections().SetRanks(1).SetGroups(FeatureGroup.MythicAbility).SetIsClassFeature()
            .SetDisplayName(WhiteRaven.L("mythicInitiator","以武入道"))
            .SetDescription(WhiteRaven.L("mythicInitiator.desc","每个你拥有的武道家职业均将你的神话阶层计入该职业的武道家等级。用同一个武道家等级决定最高可学环阶（最高九环），并查表决定已知招式、准备招式和已知步法的数量（最多查到第 20 级）。天诛之剑的初始授予数量也按表计算。不增加实际职业等级或同时维持步法的数量。"))
            .AddComponent(new MartialMythicInitiatorPrerequisite()).Configure();
        FeatPools.AddToMythicAbilities(Feature.ToReference<BlueprintFeatureReference>());
    }
    internal static int AllowanceTableLevel(UnitDescriptor unit,BlueprintCharacterClass track,int trackLevel) =>
        InitiatorLevelRules.AllowanceTableLevel(trackLevel,Calculate(unit,track));

    internal static int Calculate(UnitDescriptor unit,BlueprintCharacterClass track) {
        if(unit==null||track==null)return 0;
        var prog=unit.Progression;
        return InitiatorLevelRules.WithMythicBonus(InitiatorLevel.Calculate(prog,track),prog.GetClassLevel(track),
            prog.MythicLevel,Feature!=null && unit.HasFact(Feature));
    }
}

[TypeId("8223c3d89aea466cab409f332bb1168d")]
public sealed class MartialMythicInitiatorPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state) =>
        unit?.Progression!=null && Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>()
            .Any(track=>MartialClasses.Get(track) is {} career && unit.Progression.GetClassLevel(career)>0);
    public override string GetUITextInternal(UnitDescriptor unit)=>"军道之剑、贤者之剑或天诛之剑至少 1 级";
}
