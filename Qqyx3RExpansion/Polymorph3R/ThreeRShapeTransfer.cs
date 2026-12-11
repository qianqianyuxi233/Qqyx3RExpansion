#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Polymorph3R;

// A shape owns one serialized budget. Granting or suppressing individual abilities cannot refresh it.
internal static class ThreeRShapeTransfer {
    internal const int UsesPerTransformation = 3;
    internal static BlueprintFeature Feature { get; private set; }
    internal static void Configure() {
        if (Feature != null) return;
        var cfg = FeatureConfigurator.New("Qqyx3R.MetamorphicTransfer", "d57f9264a92343eda0fcd8db4091ba41").SkipAddToSelections()
            .SetDisplayName(PsionClass.L("Morph.Transfer.Name", "Metamorphic Transfer", "超态变形"))
            .SetDescription(PsionClass.L("Morph.Transfer.Desc",
                "Gain all supported supernatural abilities of the assumed form. They share three uses per transformation. An ongoing ability spends one use when activated. Extraordinary abilities do not spend uses.",
                "你获得所选形态的全部已适配超自然能力。它们共用本次变形的 3 次使用机会。持续能力仅在开启时消耗 1 次；特异能力不消耗次数。"))
            .SetIcon(PsionPowers.RequireIcon("icon_metamorphosis.png"))
            .SetRanks(1)
            .AddComponent(new PrerequisiteStatValue { Stat = StatType.Wisdom, Value = 13 })
            .AddComponent(new QqyxMorphTransferPrerequisite());
        if (!PsionL4Utility.MetamorphosisEnabled) cfg.SetHideInUI().SetHideInCharacterSheetAndLevelUp();
        Feature=cfg.Configure();
    }
    internal static bool CanGrantSupernatural(UnitEntityData unit, bool sourceGrantsSupernatural) =>
        PsionL4Utility.MetamorphosisEnabled && (sourceGrantsSupernatural || Feature != null && unit?.HasFact(Feature) == true);
    internal static bool CanSpend(int used) => used >= 0 && used < UsesPerTransformation;
    internal static int SaveDC(int charismaModifier, int hd) => 10 + charismaModifier + Math.Max(0, hd) / 2;
}
[TypeId("124dda51888348ac91817baa61388661")]
public sealed class QqyxMorphTransferPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        PsionL4Utility.MetamorphosisEnabled && unit?.Unit != null && PsionClass.ManifestingLevel(unit.Unit) >= 5;
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("Manifester level 5", "显能者等级 5");
}
#endif
