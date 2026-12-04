using System.Collections.Generic;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.EntitySystem.Stats;

namespace Qqyx3RExpansion;

/// <summary>
/// v1.0.4.x 新增的三件奇物：
///
/// <list type="number">
/// <item><b>大贤者法衣（Vest of the Archmagi）</b>——200000 GP，躯干。
///   +8 盔甲 AC、+5 全豁免抗力加值、击破 SR 的施法者等级检定 +2 增强加值、
///   每天 3 次「迅捷动作回忆一个 1-9 级已用法术」（用原版 <see cref="AbilityRestoreSpellSlot"/>
///   的 <c>AnySpellLevel</c>，法力回忆珍珠同款组件）。</item>
/// <item><b>流浪者草鞋（Sandals of the Vagabond）</b>——4000 GP，脚。先攻 +2 幸运加值、免疫力竭。</item>
/// <item><b>流浪者长袍（Robe of the Vagabond）</b>——6000 GP，躯干。AC 与全豁免各 +1 幸运加值。</item>
/// </list>
///
/// <para>
/// <b>房规</b>：
/// <list type="bullet">
/// <item>大贤者法衣原文还有一条「消耗已准备法术 / 法术位治疗 5×等级」——
/// 按用户要求不做（需要自定义选法术位 UI，实际使用率极低）。</item>
/// <item>草鞋原文「任何使你力竭的法术只会让你变为疲乏」——
/// 按用户要求只做「免疫力竭」，不额外 hook 把力竭改判为疲乏。</item>
/// </list>
/// </para>
/// </summary>
internal static class NewItems {

    // ---------- 图标来源 ----------
    /// <summary>Equipment/Armor/Items/DLC3/VestShirtBogeymanItem —— 背心式躯干，借法衣图标</summary>
    private const string VestIconGuid = "fb2897fe1f42e414fa5230d0ae462d2d";
    /// <summary>Equipment/Armor/Items/Artisan/HalfElfMaleTailor/ArchmagesEnvyRobeItem —— 长袍图标</summary>
    private const string RobeIconGuid = "c9a0fe9921ec0034c9f8895c47f51e94";
    /// <summary>Equipment/Boots/BootsOfTheLightStepItem —— 草鞋图标</summary>
    private const string BootsIconGuid = "815cc85ce13ab64428253aea3b6708a8";

    // ---------- 本 mod 新增蓝图 GUID ----------

    // 大贤者法衣
    private const string VestFeatureGuid = "30916ff602c64196a0f865c9411d4302";
    private const string VestEnchantGuid = "c2f0d5aeb3554395860ac4b93f494a48";
    private const string VestItemGuid    = "87c33271fc7b48ee98374cf48dd1993a";
    private const string VestRestoreAbilityGuid = "92f1e5e2698840f9a93d1f579ff2b35f";
    private const string VestResourceGuid = "74282e7b46064ba38d941b2e594887de";

    // 流浪者草鞋
    private const string SandalsFeatureGuid = "0353642f9a4c4925a287690fefc62a53";
    private const string SandalsEnchantGuid = "26df0789481b40c0991165a6a00784b1";
    private const string SandalsItemGuid    = "c6c8ed124daa466d89b4b62dcde685ec";

    // 流浪者长袍
    private const string RobeFeatureGuid = "74feefb1470e4419ae0a6b9041a46fcd";
    private const string RobeEnchantGuid = "ca838b5f5b074b4f9ee09f28d151e62e";
    private const string RobeItemGuid    = "ec297df9c5e24954b21a95feb108f43c";

    // ---------- 数值 ----------

    private const int VestArmorAC = 8;
    private const int VestResistance = 5;
    private const int VestSpellPenetration = 2;
    private const int VestRestoresPerDay = 3;
    private const int VestCost = 200000;

    private const int SandalsInitiative = 2;
    private const int SandalsCost = 4000;

    private const int RobeLuckBonus = 1;
    private const int RobeCost = 6000;

    internal static void Configure() {
        ConfigureVestOfTheArchmagi();
        ConfigureSandalsOfTheVagabond();
        ConfigureRobeOfTheVagabond();

        // 大贤者法衣是传说物品，不放在第一章就能买的商人那里 ——
        // 只挂到**第四章午夜群岛**的 Shaxah（`ShaxahVendorTable` 是唯一一个
        // 被 NPC 的 AddLootToVendorTable.m_Loot 真正引用的后期共享表；
        // 第五章那批 `*_Chapter5VendorTable` / `RE_Chapter5*` 全是孤儿表）。
        AddToVendor("ShaxahChapter4", ShaxahChapter4TableGuid, VestItemGuid);

        // 草鞋、长袍是普通奇物，挂在提夫林杂货商与第一章沃尔吉夫
        foreach (var guid in new[] { SandalsItemGuid, RobeItemGuid }) {
            AddToVendor("VendorTiefling", VendorTieflingTableGuid, guid);
            AddToVendor("WoljifShop", WoljifShopTableGuid, guid);
        }

        Main.Log?.Log("[物品] 已注册「大贤者法衣（第四章 Shaxah）」「流浪者草鞋 / 长袍（提夫林 / 沃尔吉夫）」");
    }

    // ---------- 商人表 ----------

    /// <summary>
    /// 第四章午夜群岛的 Shaxah 商人。
    /// 验证方式：`Units/NPC/Unique/Act_4_MidnightIsles/Shaxah_Xorges/ShaxahVendor.jbp`
    /// 带 `AddLootToVendorTable { m_Loot = 2c4120df… }`，该 GUID 指向
    /// `Items/Vendors/Chapter4/ShaxahVendorTable`（BlueprintSharedVendorTable）。
    /// </summary>
    private const string ShaxahChapter4TableGuid = "2c4120dfb728c4841a5fe356eaaf0e25";

    /// <summary>提夫林杂货商（第三章 Drezen）</summary>
    private const string VendorTieflingTableGuid = "d0a54c0af02eed44488c15108fed0433";
    /// <summary>第一章保卫者之心的沃尔吉夫</summary>
    private const string WoljifShopTableGuid = "a8c181f20ae888b4aa7227c2903207e4";

    private static void AddToVendor(string name, string tableGuid, string itemGuid) {
        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(tableGuid))
            .AddComponent(new LootItemsPackFixed {
                name = "$Vendor$" + name + "$" + itemGuid,
                m_Item = new LootItem {
                    m_Type = LootItemType.Item,
                    m_Item = BlueprintTool.GetRef<BlueprintItemReference>(itemGuid),
                },
                m_Count = 1,
            })
            .Configure();
    }

    // ==================== 大贤者法衣 ====================

    private static void ConfigureVestOfTheArchmagi() {
        var icon = BlueprintTool.Get<BlueprintItemArmor>(VestIconGuid).Icon;

        // 1) 每日 3 次「回忆法术」的资源
        var resource = AbilityResourceConfigurator.New("VestResource", VestResourceGuid)
            .SetMaxAmount(ResourceAmountBuilder.New(VestRestoresPerDay))
            .Configure();

        // 2) 回忆能力：AnySpellLevel = 任意 1-9 级（法力回忆珍珠同款组件）
        var restoreAbility = AbilityConfigurator.New("VestRestoreSpell", VestRestoreAbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("Vest.Restore.Name", "回忆法术"))
            .SetDescription(LocalizationTool.CreateString("Vest.Restore.Description",
                "以一个迅捷动作，你可以回忆起一个今天已经使用过的法术（任意 1-9 级）。\n"
                + "每天可以使用 3 次。"))
            .SetIcon(icon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Swift)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new AbilityRestoreSpellSlot {
                name = "$Vest$RestoreSlot",
                AnySpellLevel = true,
            })
            .AddComponent(new AbilityResourceLogic {
                name = "$Vest$RestoreCost",
                m_RequiredResource = BlueprintTool.GetRef<BlueprintAbilityResourceReference>(VestResourceGuid),
                m_IsSpendResource = true,
                Amount = 1,
            })
            .Configure();

        // 3) 常驻 Feature：AC / 豁免 / 法术穿透 + 回忆能力
        var feature = FeatureConfigurator.New("VestOfTheArchmagiFeature", VestFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Vest.Feature.Name", "大贤者法衣"))
            .SetDescription(LocalizationTool.CreateString("Vest.Feature.Description",
                "AC 获得 +" + VestArmorAC + " 盔甲加值；所有豁免获得 +" + VestResistance + " 抗力加值；\n"
                + "击破法术抗力的施法者等级检定获得 +" + VestSpellPenetration + " 增强加值；\n"
                + "每天可以 3 次以迅捷动作回忆起已经使用过的法术（任意 1-9 级）。"))
            .SetIcon(icon)
            .SetIsClassFeature()
            .AddComponent(new AddStatBonus {
                name = "$Vest$ArmorAC",
                Stat = StatType.AC,
                Descriptor = ModifierDescriptor.Armor,
                Value = VestArmorAC,
            })
            .AddComponent(new AddStatBonus {
                name = "$Vest$Fort",
                Stat = StatType.SaveFortitude,
                Descriptor = ModifierDescriptor.Resistance,
                Value = VestResistance,
            })
            .AddComponent(new AddStatBonus {
                name = "$Vest$Ref",
                Stat = StatType.SaveReflex,
                Descriptor = ModifierDescriptor.Resistance,
                Value = VestResistance,
            })
            .AddComponent(new AddStatBonus {
                name = "$Vest$Will",
                Stat = StatType.SaveWill,
                Descriptor = ModifierDescriptor.Resistance,
                Value = VestResistance,
            })
            .AddComponent(new SpellPenetrationBonus {
                name = "$Vest$SpellPenetration",
                Value = new ContextValue {
                    ValueType = ContextValueType.Simple,
                    Value = VestSpellPenetration,
                },
                Descriptor = ModifierDescriptor.Enhancement,
            })
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                restoreAbility.ToReference<BlueprintUnitFactReference>(),
            })
            // ⚠ 必须显式授予资源，否则「回忆法术」的次数恒为 0
            .AddAbilityResources(resource: resource, restoreAmount: true)
            .Configure();

        // 4) 附魔：装备时给 Feature
        var enchant = EquipmentEnchantmentConfigurator.New("VestOfTheArchmagiEnchant", VestEnchantGuid)
            .AddComponent(new AddUnitFeatureEquipment {
                name = "$Vest$Feature",
                m_Feature = feature.ToReference<BlueprintFeatureReference>(),
            })
            .Configure();

        // 5) 物品本体（躯干）
        ItemEquipmentShirtConfigurator.New("VestOfTheArchmagiItem", VestItemGuid)
            .SetDisplayNameText(LocalizationTool.CreateString("Vest.Name", "大贤者法衣"))
            .SetDescriptionText(LocalizationTool.CreateString("Vest.Description",
                "这件带着金色锦缎的酒红色外衣仿佛如同诸神自己穿着的一般。\n"
                + "AC 获得 +" + VestArmorAC + " 盔甲加值；所有豁免获得 +" + VestResistance + " 抗力加值；\n"
                + "击破法术抗力的施法者等级检定获得 +" + VestSpellPenetration + " 增强加值；\n"
                + "每天可以 3 次以迅捷动作回忆起已经使用过的法术（任意 1-9 级）。"))
            .SetFlavorText(LocalizationTool.CreateString("Vest.Flavor",
                "它出现在每个学徒的梦里：在油灯熄灭、宵禁过后的漫漫长夜。"))
            .SetIcon(icon)
            .SetCost(VestCost)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>())
            // 物品能力默认被 GetDefaultActionType 强制成标准动作；
            // 这个组件专门用来给物品能力覆盖动作类型。
            .AddComponent(new CustomItemAbilityActionType {
                name = "$Vest$ActionType",
                m_ActionType = UnitCommand.CommandType.Swift,
            })
            .Configure();
    }

    // ==================== 流浪者草鞋 ====================

    private static void ConfigureSandalsOfTheVagabond() {
        var icon = BlueprintTool.Get<BlueprintItemEquipmentFeet>(BootsIconGuid).Icon;

        var feature = FeatureConfigurator.New("SandalsOfTheVagabondFeature", SandalsFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Sandals.Feature.Name", "流浪者草鞋"))
            .SetDescription(LocalizationTool.CreateString("Sandals.Feature.Description",
                "先攻获得 +" + SandalsInitiative + " 幸运加值；你免疫力竭。"))
            .SetIcon(icon)
            .SetIsClassFeature()
            .AddComponent(new AddStatBonus {
                name = "$Sandals$Initiative",
                Stat = StatType.Initiative,
                Descriptor = ModifierDescriptor.Luck,
                Value = SandalsInitiative,
            })
            .AddComponent(new AddConditionImmunity {
                name = "$Sandals$Exhausted",
                Condition = UnitCondition.Exhausted,
            })
            .Configure();

        var enchant = EquipmentEnchantmentConfigurator.New("SandalsOfTheVagabondEnchant", SandalsEnchantGuid)
            .AddComponent(new AddUnitFeatureEquipment {
                name = "$Sandals$Feature",
                m_Feature = feature.ToReference<BlueprintFeatureReference>(),
            })
            .Configure();

        ItemEquipmentFeetConfigurator.New("SandalsOfTheVagabondItem", SandalsItemGuid)
            .SetDisplayNameText(LocalizationTool.CreateString("Sandals.Name", "流浪者草鞋"))
            .SetDescriptionText(LocalizationTool.CreateString("Sandals.Description",
                "这双沾满泥土的草鞋鞋底已经几乎磨穿，褪色的皮带似乎随时都准备好寿终正寝。\n"
                + "穿戴时先攻获得 +" + SandalsInitiative + " 幸运加值，并免疫力竭。"))
            .SetFlavorText(LocalizationTool.CreateString("Sandals.Flavor",
                "它们走过太远的路，以至于不再记得起点。"))
            .SetIcon(icon)
            .SetCost(SandalsCost)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>())
            .Configure();
    }

    // ==================== 流浪者长袍 ====================

    private static void ConfigureRobeOfTheVagabond() {
        var icon = BlueprintTool.Get<BlueprintItemArmor>(RobeIconGuid).Icon;

        var feature = FeatureConfigurator.New("RobeOfTheVagabondFeature", RobeFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Robe.Feature.Name", "流浪者长袍"))
            .SetDescription(LocalizationTool.CreateString("Robe.Feature.Description",
                "AC 与所有豁免各获得 +" + RobeLuckBonus + " 幸运加值。"))
            .SetIcon(icon)
            .SetIsClassFeature()
            .AddComponent(new AddStatBonus {
                name = "$Robe$AC",
                Stat = StatType.AC,
                Descriptor = ModifierDescriptor.Luck,
                Value = RobeLuckBonus,
            })
            .AddComponent(new AddStatBonus {
                name = "$Robe$Fort",
                Stat = StatType.SaveFortitude,
                Descriptor = ModifierDescriptor.Luck,
                Value = RobeLuckBonus,
            })
            .AddComponent(new AddStatBonus {
                name = "$Robe$Ref",
                Stat = StatType.SaveReflex,
                Descriptor = ModifierDescriptor.Luck,
                Value = RobeLuckBonus,
            })
            .AddComponent(new AddStatBonus {
                name = "$Robe$Will",
                Stat = StatType.SaveWill,
                Descriptor = ModifierDescriptor.Luck,
                Value = RobeLuckBonus,
            })
            .Configure();

        var enchant = EquipmentEnchantmentConfigurator.New("RobeOfTheVagabondEnchant", RobeEnchantGuid)
            .AddComponent(new AddUnitFeatureEquipment {
                name = "$Robe$Feature",
                m_Feature = feature.ToReference<BlueprintFeatureReference>(),
            })
            .Configure();

        ItemEquipmentShirtConfigurator.New("RobeOfTheVagabondItem", RobeItemGuid)
            .SetDisplayNameText(LocalizationTool.CreateString("Robe.Name", "流浪者长袍"))
            .SetDescriptionText(LocalizationTool.CreateString("Robe.Description",
                "这件衣服看起来像是被故意剪短而不适合任何人，粗糙的布料被染成可疑的棕色带着微微的绿色。\n"
                + "穿着时 AC 和所有豁免获得 +" + RobeLuckBonus + " 幸运加值。"))
            .SetFlavorText(LocalizationTool.CreateString("Robe.Flavor",
                "没有人会偷一件连流浪者都嫌旧的袍子——这正是它安全的原因。"))
            .SetIcon(icon)
            .SetCost(RobeCost)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>())
            .Configure();
    }
}
