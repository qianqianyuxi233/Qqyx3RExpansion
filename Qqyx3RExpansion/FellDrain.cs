using System;
using System.Linq;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Designers.Mechanics.Recommendations;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using TabletopTweaks.Core.MechanicsChanges;
using TabletopTweaks.Core.Utilities;

namespace Qqyx3RExpansion;

/// <summary>3.5《Libris Mortis》的「衰败汲取」超魔。由 TTT-Core 注册，伤害效果由 <see cref="FellDrainMechanics"/> 处理。</summary>
internal static class FellDrain {
    private const string FeatGuid = "c7faef596d9f4f8abf2ef0d1560d6a86";

    // 自定义超魔位会写进存档，不可更改。
    internal const Metamagic FellDrainBit = (Metamagic)(1 << 27);
    private const int SpellLevelCost = 2;
    private static bool s_Registered;

    private const string MetamagicName = "衰败汲取";
    private const string FeatName = "超魔（" + MetamagicName + "）";
    private const string FeatDescription =
        "你的法术能够汲取受害者的生命力。\n"
        + "效果：活物受到衰败汲取法术的伤害时，还会获得一个负向等级。"
        + "如果目标的负向等级总数超过其生命骰数，它会立即死亡。"
        + "否则，此法术造成的负向等级每施法者等级持续 1 小时（最多 15 小时），无需强韧豁免。\n"
        + "等级提升：+2（衰败汲取法术需要使用比该法术实际等级高 2 级的法术位。）";

    internal static void Configure() {
        // 跟原版和 TTT 一样：专长卡片与法术书的超魔标记分别使用对应的图标。
        const string persistentFeatGuid = "cd26b9fa3f734461a0fcedc81cafaaac";
        var metamagicIcon = Metamagic.Persistent.SpellIcon();
        var featIcon = BlueprintTool.Get<BlueprintFeature>(persistentFeatGuid)?.Icon ?? metamagicIcon;
        var feat = FeatureConfigurator.New("FellDrain", FeatGuid).SkipAddToSelections()
            .SetDisplayName(LocalizationTool.CreateString("FellDrain.Name", FeatName))
            .SetDescription(LocalizationTool.CreateString("FellDrain.Description", FeatDescription))
            .SetIcon(featIcon)
            .SetIsClassFeature()
            .SetGroups(FeatureGroup.WizardFeat, FeatureGroup.Feat)
            .AddFeatureTagsComponent(FeatureTag.Magic | FeatureTag.Metamagic)
            .AddComponent(new RecommendationRequiresSpellbook {
                name = "$FellDrain$RecommendSpellbook",
            })
            .AddComponent(new AddMetamagicFeat {
                name = "$FellDrain$Metamagic",
                Metamagic = FellDrainBit,
            })
            .Configure();

        MetamagicExtention.RegisterMetamagic(
            context: Main.Context,
            metamagic: FellDrainBit,
            name: MetamagicName,
            icon: metamagicIcon,
            defaultCost: SpellLevelCost,
            favoriteMetamagic: null,
            metamagicMechanics: new FellDrainMechanics(),
            metamagicFeat: feat);
        s_Registered = true;

        FeatPools.AddToBasicFeats(feat);
        FeatPools.AddToWizardFeats(feat);
        Main.Log?.Log($"[{MetamagicName}] 已通过 TTT 注册：+{SpellLevelCost} 环自定义超魔");
    }

    /// <summary>等法术入表后，对可直接造成生命值伤害的法术和变体开放超魔。</summary>
    internal static void OpenOnDamageSpells() {
        if (!s_Registered) {
            return;
        }

        int opened = 0;
        foreach (var spell in SpellTools.GetAllSpells(false)
            .SelectMany(s => BlueprintExtentions.AbilityAndVariants(s))
            .Distinct()) {
            if (spell == null || (spell.AvailableMetamagic & FellDrainBit) != 0) {
                continue;
            }

            try {
                // 黏触的伤害动作在投递蓝图上，但法术书读取的是施法蓝图的掩码。
                var touch = spell.GetComponent<AbilityEffectStickyTouch>()?.TouchDeliveryAbility;
                if (!DealsHitPointDamage(spell) && !DealsHitPointDamage(touch)) {
                    continue;
                }

                spell.AvailableMetamagic |= FellDrainBit;
                opened++;
            } catch (Exception e) {
                Main.Log?.Error($"[衰败汲取] 检查法术 {spell.name} 失败: {e.Message}");
            }
        }

        Main.Log?.Log($"[衰败汲取] 已对 {opened} 个法术开放超魔");
    }

    private static bool DealsHitPointDamage(BlueprintAbility spell) {
        return spell != null && BlueprintExtentions.FlattenAllActions(spell)
            .OfType<ContextActionDealDamage>()
            .Any(action => action.m_Type == ContextActionDealDamage.Type.Damage);
    }
}
