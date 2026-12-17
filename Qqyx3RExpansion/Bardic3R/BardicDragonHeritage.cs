#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.UnitLogic;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Bardic3R;

internal static class BardicDragonHeritage {
    internal const string SelectionId = "919db2605fb440cc884e080775bd50a0";

    // Fire is zero so saved performances from before this change still decode as fire.
    internal enum Element { Fire, Acid, Cold, Electricity, Sonic }
    private sealed record Lineage(string Key, string Zh, Element Energy, string Native);
    private static readonly Lineage[] Lineages = {
        new("Black","黑龙",Element.Acid,"d89fb8ce9152ffa4dacd69390f3d7721"),
        new("Blue","蓝龙",Element.Electricity,"64e1f27147b642448842ab8dcbaca03f"),
        new("Brass","黄铜龙",Element.Fire,"12bb1056a5f3f9f4b9facdb78b8d8914"),
        new("Bronze","青铜龙",Element.Electricity,"1d34d95ad4961e343b02db14690eb6d8"),
        new("Copper","赤铜龙",Element.Acid,"eef664d1e4318f64cb2304d1628d29ae"),
        new("Gold","金龙",Element.Fire,"bef8d08ee3c20b246b404ce3ef948291"),
        new("Green","绿龙",Element.Acid,"49115e2147cd32841baa34c305171daa"),
        new("Red","红龙",Element.Fire,"9c5ed34089fedf54ba8d0f43565bcc91"),
        new("Silver","银龙",Element.Cold,"01e7aab638d6a0b43bc4e9d5b49e68d9"),
        new("White","白龙",Element.Cold,"3867419bf47841b428333808dfdf4ae0"),
        new("Battle","战龙",Element.Sonic,null),
    };
    private const string OptionPrefix = "919db2605fb440cc884e080775bd50b";
    private static BlueprintFeatureSelection selection;
    private static readonly BlueprintFeature[] Chosen = new BlueprintFeature[Lineages.Length];
    private static readonly BlueprintFeature[] Native = new BlueprintFeature[Lineages.Length];

    internal static string ChoiceId(int i) => OptionPrefix + (i+1).ToString("x");
    internal static Element EnergyForChoice(int i) => Lineages[i].Energy;
    internal static Element? QualifiedElement(UnitDescriptor unit) {
        if (unit == null) return null;
        // An explicit feat choice wins even for a multiclass character with a different native bloodline.
        for (int i=0;i<Lineages.Length;i++)
            if (Chosen[i] != null && unit.HasFact(Chosen[i])) return Lineages[i].Energy;
        for (int i=0;i<Lineages.Length;i++)
            if (Native[i] != null && unit.HasFact(Native[i])) return Lineages[i].Energy;
        return null;
    }

    internal static DamageEnergyType DamageType(Element element) => element switch {
        Element.Acid => DamageEnergyType.Acid,
        Element.Cold => DamageEnergyType.Cold,
        Element.Electricity => DamageEnergyType.Electricity,
        Element.Sonic => DamageEnergyType.Sonic,
        _ => DamageEnergyType.Fire,
    };

    private static (string En,string Zh) Label(Element element) => element switch {
        Element.Acid => ("acid","强酸"),
        Element.Cold => ("cold","寒冷"),
        Element.Electricity => ("electricity","电击"),
        Element.Sonic => ("sonic","音波"),
        _ => ("fire","火焰"),
    };

    internal static void Configure() {
        var icon = IconLoader.Load("bard_dragon_heritage.png");
        var options = new Blueprint<BlueprintFeatureReference>[Lineages.Length];
        for (int i=0;i<Lineages.Length;i++) {
            var dragon=Lineages[i];
            var (en,zh)=Label(dragon.Energy);
            string key="Bardic3R.Heritage."+dragon.Key;
            Native[i]=dragon.Native == null ? null : BlueprintTool.Get<BlueprintFeature>(dragon.Native);
            Chosen[i]=FeatureConfigurator.New("Qqyx3R.DragonHeritage."+dragon.Key,ChoiceId(i))
                .SetDisplayName(PsionClass.L(key+".Name",dragon.Key+" Dragon Heritage",dragon.Zh+"血脉"))
                .SetDescription(PsionClass.L(key+".Desc",
                    $"You have {dragon.Key.ToLowerInvariant()} dragon ancestry. Your Dragonfire Inspiration deals {en} damage.",
                    $"你的血脉源自{dragon.Zh}。你的龙火鼓舞造成{zh}伤害。"))
                .SetIcon(icon).Configure();
            options[i]=BlueprintTool.GetRef<BlueprintFeatureReference>(ChoiceId(i));
        }
        selection=FeatureSelectionConfigurator.New("Qqyx3R.DragonHeritage",SelectionId).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("Bardic3R.Heritage.Name","Draconic Heritage","龙之血脉"))
            .SetDescription(PsionClass.L("Bardic3R.Heritage.Desc",
                "Draconic blood flows through your veins. Choose one kind of dragon and gain its heritage. This qualifies you as dragonblooded and determines the energy type of your Dragonfire Inspiration. You can take this feat only once.",
                "你的血脉中流淌着龙类的血脉。选择一种龙并获得其血脉；你视为拥有龙血，你的龙火鼓舞使用对应的伤害类型。此专长只能选择一次。"))
            .SetIcon(icon).SetGroups(FeatureGroup.Feat).SetRanks(1)
            .AddPrerequisiteStatValue(StatType.Charisma,13)
            .AddComponent(new QqyxNoPreviousDragonHeritage())
            .SetAllFeatures(options).Configure();
    }
    internal static bool HasPreviousChoice(UnitDescriptor unit) =>
        unit!=null && ((selection!=null && unit.HasFact(selection)) ||
        Chosen.Any(child=>child!=null && unit.HasFact(child)));

    // Nested selections bypass the rank cap. The native base-feat chooser may also
    // ignore requirements, but a previously chosen lineage must never reopen its menu.
    [HarmonyPatch(typeof(BlueprintFeatureSelection),nameof(BlueprintFeatureSelection.CanSelect))]
    private static class UniqueDragonHeritage {
        private static void Postfix(UnitDescriptor unit,IFeatureSelectionItem item,ref bool __result) {
            if(__result && selection!=null && item?.Feature==selection && HasPreviousChoice(unit)) __result=false;
        }
    }
}

[TypeId("91b54ca8efb24190878ef5b2a235ae91")]
public sealed class QqyxNoPreviousDragonHeritage : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state)=>
        !BardicDragonHeritage.HasPreviousChoice(unit);
    public override string GetUITextInternal(UnitDescriptor unit)=>
        PsionClass.Text("Have not already selected Draconic Heritage","尚未选择龙之血脉");
}
#endif
