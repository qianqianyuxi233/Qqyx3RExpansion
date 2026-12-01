using System;
using System.Collections.Generic;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.Configurators.UnitLogic.ActivatableAbilities;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UI.GenericSlot;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;

namespace Qqyx3RExpansion;

/// <summary>
/// 3.5 心灵术士手册（Complete Psionic）进阶职业「魂之弓（Soulbow）」。
///
/// <para>
/// 职业表（用户提供，10 级进阶职业）：
///   生命骰 d10 ／ BAB 中 ／ 强韧低、反射高、意志高 ／ 技能点 4+智力
///   1 级 灵箭 + 奖励专长 ／ 2 级 灵箭增强（+1）
///   3 级 灵箭 +1 + 奖励专长 ／ 4 级 近战射击 ／ 5 级 奖励专长
///   6 级 灵箭增强（+2）／ 7 级 灵箭 +2 + 奖励专长
///   8 级 相位箭 ／ 9 级 奖励专长 ／ 10 级 灵箭增强（+3）
/// </para>
///
/// <para>
/// <b>「灵箭」的形态</b>：游戏里的弓不需要弹药（没有 Ammunition 类别），
/// 所以灵箭不是一个箭物品，而是一个<b>开关式能力</b>——激活后，用弓攻击时自动附带效果：
/// 额外伤害等于感知调整值、3 级起 +1 增强、7 级起 +2 增强、以及「灵箭增强」选中的附魔。
/// </para>
///
/// <para>
/// <b>「灵箭增强」按等价加值总额限制</b>，不是个数：
/// 游戏里 <c>ActivatableAbility</c> 激活时会统计同组能力的
/// <c>Blueprint.WeightInGroup</c> 之和，超过 <c>GetGroupSize(group)</c> 就拒绝激活。
/// 所以只要把每个附魔选项的 <c>WeightInGroup</c> 设成它的等价加值、
/// 用 <c>IncreaseActivatableAbilityGroupSize</c> 在 6 / 10 级各 +1 额度，
/// 「10 级选一个 +3 就只剩它一个」天然成立。
/// 组名用游戏预留但从未使用过的 <c>ActivatableAbilityGroup.MagicArrows</c>。
/// </para>
///
/// <para>
/// <b>房规</b>：原前置里的「投掷灵刃」属于魂刃者职业，本 mod 不做魂刃，
/// 所以按用户要求做成一个无实际效果的专长，仅作为进阶前置。
/// 1 级的「视作魔法武器（破 DR）」按用户要求删除，3 级才有 +1 增强。
/// </para>
/// </summary>
internal static class Soulbow {

    // ---------- 本 mod 新增蓝图 GUID（发布后不可更改）----------

    internal const string ClassGuid = "4f446a98f5b344389856d0cc418a6675";
    private const string ProgressionGuid = "efabaae1c31b456d92f5ab35d0a26ca0";

    /// <summary>「投掷灵刃」——无实际效果，仅作为魂之弓的前置</summary>
    internal const string ThrowMindBladeGuid = "e9236343c41d41f0b37ac18804c2fc0a";

    private const string MindArrowAbilityGuid = "220fd978c6fb4fa0b41df279fa6364ae";
    private const string MindArrowBuffGuid = "aff90fd6e81a4bc789b7a9fac4b9a336";
    private const string MindArrowFeatureGuid = "39c233f52e854273a9ce61b1823a74bb";

    /// <summary>2 级「灵箭增强」：解锁全部附魔选项</summary>
    private const string EnhancementFeatureGuid = "282dcf1cf0fe4b7b8bfdbb0ca48df54b";
    /// <summary>6 级：额度 +1</summary>
    private const string EnhancementRank2Guid = "9c087aad2a854cd1b011a906ad78ca98";
    /// <summary>10 级：额度 +1</summary>
    private const string EnhancementRank3Guid = "40584e060b494946ab5c3f68a9240f5d";

    /// <summary>3 级「灵箭 +1」（只用于面板显示，实际加值由 MindArrowEnchantSync 按等级结算）</summary>
    private const string MindArrowPlus1Guid = "fd872f767a244d62a7005ac62e32c725";
    /// <summary>7 级「灵箭 +2」（同上）</summary>
    private const string MindArrowPlus2Guid = "11c580b4540d4535999deb31d8f726d6";
    /// <summary>3 级 +1 增强 buff</summary>
    private const string MindArrowPlus1BuffGuid = "4b5f57b444a14d4c8d3fce71248adf9f";
    /// <summary>7 级 +2 增强 buff</summary>
    private const string MindArrowPlus2BuffGuid = "cf0085a26ebf4a14bc0d013e0597b167";

    private const string CloseCombatShotGuid = "d197eddcef0e4725841c6cf6a5b86fa1";
    private const string PhaseArrowGuid = "6c359a16e0114215abcce857f04de932";

    // ---------- 原版参照 ----------

    private const string PointBlankShotGuid = "0da0c194d6e1d43419eb8d990b28e0ab";
    private const string FighterFeatSelectionGuid = "41c8486641f7d6d4283ca9dae4147a9f";

    /// <summary>BAB「中」（3/4）</summary>
    private const string BabMediumGuid = "4c936de4249b61e419a3fb775b9f2581";
    /// <summary>进阶职业低豁免</summary>
    private const string SaveLowGuid = "dc5257e1100ad0d48b8f3b9798421c72";
    /// <summary>进阶职业高豁免</summary>
    private const string SaveHighGuid = "1f309006cd2855e4e91a6c3707f3f700";

    /// <summary>Weapons/Enchantments/Enhancement1 —— +1 增强</summary>
    private const string Enhancement1Guid = "d42fc23b92c640846ac137dc26e000d4";
    /// <summary>Weapons/Enchantments/Enhancement2 —— +2 增强</summary>
    private const string Enhancement2Guid = "eb2faccc4c9487d43b3575d7e77ff3f5";

    private const string ClassName = "魂之弓";

    private const string ClassDescription =
        "魂之弓把心灵的力量铸成箭矢。她们不依赖箭袋：手腕一翻，一支半固态的灵箭便已在弦上。"
        + "她们用自己装备的弓射出这些灵箭，命中时以意志撕开敌人的身体。"
        + "精准、迅捷、distance 与致命——这是一名魂之弓毕生追求的全部技艺。";

    /// <summary>灵箭增强的一个选项。</summary>
    private sealed class EnchantDef {
        public string Key;
        public string Name;
        public string EnchantGuid;
        public string AbilityGuid;
        public string BuffGuid;
        public int Cost;
    }

    /// <summary>
    /// 灵箭增强的附魔池。全部来自原版 <c>Weapons/Enchantments</c>，
    /// 已排除「锋锐 / 斩首 / 灭灵 / 光辉能量」这四个规则上只限近战或钝击的附魔。
    /// </summary>
    private static readonly EnchantDef[] Enchants = {
        new EnchantDef { Key = "Flaming",        Name = "炽焰",     Cost = 1,
            EnchantGuid = "30f90becaaac51f41bf56641966c4121",
            AbilityGuid = "6a967dda9eeb48c3af17700d21ed41d6", BuffGuid = "fa2aa672ca65482ea4048c77d67555ad" },
        new EnchantDef { Key = "Frost",          Name = "冰霜",     Cost = 1,
            EnchantGuid = "421e54078b7719d40915ce0672511d0b",
            AbilityGuid = "17fd48e1f4a74ef7a34d2afea0cbd64f", BuffGuid = "57772ffc9b9e40c09738f1a87107f513" },
        new EnchantDef { Key = "Shock",          Name = "电击",     Cost = 1,
            EnchantGuid = "7bda5277d36ad114f9f9fd21d0dab658",
            AbilityGuid = "70afa0e5d86a43079fbcaa1896c09c79", BuffGuid = "c0d1479ec78446848ccf166ba9d5cb54" },
        new EnchantDef { Key = "Corrosive",      Name = "酸蚀",     Cost = 1,
            EnchantGuid = "633b38ff1d11de64a91d490c683ab1c8",
            AbilityGuid = "d0267d97448c4ae2b29a970bcbee4c50", BuffGuid = "59b988905731468caa9892c768f37cae" },
        new EnchantDef { Key = "Thundering",     Name = "雷鸣",     Cost = 1,
            EnchantGuid = "690e762f7704e1f4aa1ac69ef0ce6a96",
            AbilityGuid = "538226ec832741f8a0635b64ee178760", BuffGuid = "c5cef522a2cc45309a72ba2a36d8af1b" },
        new EnchantDef { Key = "GhostTouch",     Name = "幽冥",     Cost = 1,
            EnchantGuid = "47857e1a5a3ec1a46adf6491b1423b4f",
            AbilityGuid = "920679cd5a8949f8a873717e761354e1", BuffGuid = "a24e8b5cbfb44e2fa4b0bb341816bd8f" },
        new EnchantDef { Key = "Heartseeker",    Name = "寻心",     Cost = 1,
            EnchantGuid = "e252b26686ab66241afdf33f2adaead6",
            AbilityGuid = "a3ab7638b54a45d5b107793d6bf8d7d5", BuffGuid = "e9971b2dbb3b4fce94179ab27f811d3c" },
        new EnchantDef { Key = "BaneEverything", Name = "万物克敌", Cost = 1,
            EnchantGuid = "1a93ab9c46e48f3488178733be29342a",
            AbilityGuid = "8fe0925111f9404e8d06df14d9357aa7", BuffGuid = "d10c45b4dfce457e86f903cd5073bc55" },
        new EnchantDef { Key = "FlamingBurst",   Name = "炽焰爆",   Cost = 2,
            EnchantGuid = "3f032a3cd54e57649a0cdad0434bf221",
            AbilityGuid = "33f9b89c902e4909949d6150df783a59", BuffGuid = "7a380c67679845a68861b38bdcebde51" },
        new EnchantDef { Key = "IcyBurst",       Name = "冰爆",     Cost = 2,
            EnchantGuid = "564a6924b246d254c920a7c44bf2a58b",
            AbilityGuid = "f2c97ed939cc4d4888839dcce50e5f49", BuffGuid = "4f03f1902d7e4d64a40857889e837e8b" },
        new EnchantDef { Key = "ShockingBurst",  Name = "闪电爆",   Cost = 2,
            EnchantGuid = "914d7ee77fb09d846924ca08bccee0ff",
            AbilityGuid = "fc4bf2e487b747d7b726b36ec3996758", BuffGuid = "e7f0f42b463b4f299365556e343e144b" },
        new EnchantDef { Key = "Holy",           Name = "神圣",     Cost = 2,
            EnchantGuid = "28a9964d81fedae44bae3ca45710c140",
            AbilityGuid = "6662ab7a7404489cb5b7be94cfb243e2", BuffGuid = "f531ccdbbc294f7c84f7ff14f2d279a9" },
        new EnchantDef { Key = "Unholy",         Name = "邪恶",     Cost = 2,
            EnchantGuid = "d05753b8df780fc4bb55b318f06af453",
            AbilityGuid = "3df1589164ff4d3b955d701d166e0330", BuffGuid = "d70a2b1c13be44f793641c5c7d70cd8e" },
        new EnchantDef { Key = "Axiomatic",      Name = "守序",     Cost = 2,
            EnchantGuid = "0ca43051edefcad4b9b2240aa36dc8d4",
            AbilityGuid = "6d33b8c8902943a9adc78c832882dba9", BuffGuid = "bec14ed412ec426ba1a75c15af722d0c" },
        new EnchantDef { Key = "Anarchic",       Name = "混乱",     Cost = 2,
            EnchantGuid = "57315bc1e1f62a741be0efde688087e9",
            AbilityGuid = "0d141f4e39e24d68911823d71d94cadd", BuffGuid = "d8a2b66294ec444bb499fe615dcedd5b" },
        new EnchantDef { Key = "Speed",          Name = "迅捷",     Cost = 3,
            EnchantGuid = "f1c0c50108025d546b2554674ea1c006",
            AbilityGuid = "aff55cdbf9404e1db3f460779754c0a5", BuffGuid = "9d2d62d186f140aab5c9311280a34cd8" },
    };

    private static UnityEngine.Sprite Icon() {
        try {
            var feature = BlueprintTool.Get<BlueprintFeature>(PointBlankShotGuid);
            return feature == null ? null : feature.Icon;
        } catch {
            return null;
        }
    }

    internal static void Configure() {
        ConfigureThrowMindBlade();

        var mindArrow = ConfigureMindArrow();
        var enhancementFeature = ConfigureEnhancementFeature();
        var rank2 = ConfigureGroupSizeIncrease("SoulbowMindArrowRank2", EnhancementRank2Guid,
            "灵箭增强（+2）", "灵箭增强的等价加值总额提高到 +2。");
        var rank3 = ConfigureGroupSizeIncrease("SoulbowMindArrowRank3", EnhancementRank3Guid,
            "灵箭增强（+3）", "灵箭增强的等价加值总额提高到 +3。");
        var plus1Buff = ConfigureEnhancementBuff("SoulbowMindArrowPlus1Buff", MindArrowPlus1BuffGuid,
            "灵箭 +1", "灵箭获得 +1 增强加值。", Enhancement1Guid);
        var plus2Buff = ConfigureEnhancementBuff("SoulbowMindArrowPlus2Buff", MindArrowPlus2BuffGuid,
            "灵箭 +2", "灵箭的增强加值提高到 +2。", Enhancement2Guid);

        var plus1 = ConfigurePlusFeature("SoulbowMindArrowPlus1", MindArrowPlus1Guid,
            "灵箭 +1", "从 3 级起，灵箭在攻击和伤害检定上获得 +1 增强加值。", plus1Buff, null);
        var plus2 = ConfigurePlusFeature("SoulbowMindArrowPlus2", MindArrowPlus2Guid,
            "灵箭 +2", "从 7 级起，灵箭的增强加值提高到 +2（替换 +1，不叠加）。", plus2Buff, plus1Buff);
        var closeCombat = ConfigureCloseCombatShot();
        var phaseArrow = ConfigurePhaseArrow();

        var progression = ConfigureProgression(
            mindArrow, enhancementFeature, plus1, closeCombat,
            rank2, plus2, phaseArrow, rank3);
        var charClass = ConfigureClass(progression);
        RegisterInCharacterCreation(charClass);
    }

    // ---------- 投掷灵刃 ----------

    private static void ConfigureThrowMindBlade() {
        var feat = FeatureConfigurator.New("ThrowMindBlade", ThrowMindBladeGuid).SkipAddToSelections()
            .SetDisplayName(LocalizationTool.CreateString("ThrowMindBlade.Name", "投掷灵刃"))
            .SetDescription(LocalizationTool.CreateString("ThrowMindBlade.Description",
                "无实际效果，仅作为魂之弓的进阶前置。"))
            .SetIcon(Icon())
            .AddFeatureTagsComponent(FeatureTag.ClassSpecific)
            .SetGroups(FeatureGroup.Feat)
            .Configure();

        FeatPools.AddToBasicFeats(feat);
        Main.Log?.Log("[魂之弓] 「投掷灵刃」已注册（无实际效果，仅前置）");
    }

    // ---------- 灵箭 ----------

    private static BlueprintFeature ConfigureMindArrow() {
        var buff = BuffConfigurator.New("SoulbowMindArrowBuff", MindArrowBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.MindArrow.Name", "灵箭"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.MindArrow.Description",
                "你的弓射出的箭由心灵凝聚而成：用弓攻击时额外造成等于感知调整值的伤害。\n"
                + "3 级起获得 +1 增强加值，7 级起提高到 +2。"))
            .SetIcon(Icon())
            .OnConfigure(bp => {
                bp.Components = new List<BlueprintComponent> {
                    new MindArrowDamage { name = "$Soulbow$MindArrowDamage" },
                }.ToArray();
            })
            .Configure();

        ActivatableAbilityConfigurator.New("SoulbowMindArrow", MindArrowAbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.MindArrow.AbilityName", "灵箭"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.MindArrow.AbilityDescription",
                "以一个自由动作凝聚灵箭。激活后用弓攻击会附带灵箭的效果。"))
            .SetIcon(Icon())
            .SetBuff(buff)
            .SetGroup(ActivatableAbilityGroup.None)
            .SetActivationType(AbilityActivationType.Immediately)
            .SetDeactivateImmediately(true)
            .SetOnlyInCombat(false)
            .Configure();

        return FeatureConfigurator.New("SoulbowMindArrowFeature", MindArrowFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.MindArrow.Name", "灵箭"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.MindArrow.FeatureDescription",
                "以一个自由动作凝聚灵箭。激活后，你用弓进行的攻击会附带灵箭的效果。"))
            .SetIcon(Icon())
            .SetIsClassFeature()
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(MindArrowAbilityGuid),
            })
            .Configure();
    }

    // ---------- 灵箭增强 ----------

    /// <summary>2 级：给玩家 16 个附魔开关（组 = MagicArrows，权重 = 等价加值）。</summary>
    private static BlueprintFeature ConfigureEnhancementFeature() {
        var facts = new List<Blueprint<BlueprintUnitFactReference>>();
        foreach (var def in Enchants) {
            ConfigureEnchantChoice(def);
            facts.Add(BlueprintTool.GetRef<BlueprintUnitFactReference>(def.AbilityGuid));
        }

        return FeatureConfigurator.New("SoulbowMindArrowEnhancement", EnhancementFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.Enhancement.Name", "灵箭增强"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.Enhancement.Description",
                "你可以用远程特殊能力增强灵箭。同一时间可用的总等价加值受等级限制：\n"
                + "2 级 +1，6 级 +2，10 级 +3。\n"
                + "你可以随时以一个整轮动作重新指定。"))
            .SetIcon(Icon())
            .SetIsClassFeature()
            .AddFacts(facts)
            .Configure();
    }

    private static void ConfigureEnchantChoice(EnchantDef def) {
        // 用游戏官方的 BuffEnchantAnyWeapon：buff 激活时把附魔加进主手武器，
        // 换武器 / 换装备集时它自己会重新挂一次，关闭 buff 时自动移除。
        var buff = BuffConfigurator.New($"SoulbowEnchant{def.Key}Buff", def.BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Name", def.Name))
            .SetDescription(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Description",
                "灵箭获得「" + def.Name + "」附魔。"))
            .SetIcon(Icon())
            .AddBuffEnchantAnyWeapon(
                BlueprintTool.GetRef<BlueprintItemEnchantmentReference>(def.EnchantGuid),
                EquipSlotBase.SlotType.PrimaryHand)
            .Configure();

        ActivatableAbilityConfigurator.New($"SoulbowEnchant{def.Key}", def.AbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Name", def.Name))
            .SetDescription(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Description",
                "灵箭获得「" + def.Name + "」附魔。"))
            .SetIcon(Icon())
            .SetBuff(buff)
            // MagicArrows 是游戏预留但从未使用的组
            .SetGroup(ActivatableAbilityGroup.MagicArrows)
            // 权重 = 等价加值：游戏靠它实现「总额 +1/+2/+3」
            .SetWeightInGroup(def.Cost)
            .SetActivationType(AbilityActivationType.Immediately)
            .SetDeactivateImmediately(true)
            .SetOnlyInCombat(false)
            .Configure();

        Main.Log?.Log($"[魂之弓] 灵箭增强选项「{def.Name}」+{def.Cost} 已注册");
    }

    /// <summary>提高 MagicArrows 组的额度（游戏默认 1）。</summary>
    private static BlueprintFeature ConfigureGroupSizeIncrease(
            string blueprintName, string guid, string displayName, string description) {
        return FeatureConfigurator.New(blueprintName, guid)
            .SetDisplayName(LocalizationTool.CreateString(blueprintName + ".Name", displayName))
            .SetDescription(LocalizationTool.CreateString(blueprintName + ".Description", description))
            .SetIcon(Icon())
            .SetIsClassFeature()
            .AddComponent(new IncreaseActivatableAbilityGroupSize {
                name = "$Soulbow$GroupSize",
                Group = ActivatableAbilityGroup.MagicArrows,
            })
            .Configure();
    }

    /// <summary>基础增强的 buff：给主手武器挂 +1 或 +2（官方 BuffEnchantAnyWeapon）。</summary>
    private static BlueprintBuff ConfigureEnhancementBuff(
            string blueprintName, string guid, string displayName, string description, string enchantGuid) {
        return BuffConfigurator.New(blueprintName, guid)
            .SetDisplayName(LocalizationTool.CreateString(blueprintName + ".Name", displayName))
            .SetDescription(LocalizationTool.CreateString(blueprintName + ".Description", description))
            .SetIcon(Icon())
            .AddBuffEnchantAnyWeapon(
                BlueprintTool.GetRef<BlueprintItemEnchantmentReference>(enchantGuid),
                EquipSlotBase.SlotType.PrimaryHand)
            .Configure();
    }

    /// <summary>
    /// 基础增强的 feature。7 级的 +2 用官方 <c>SuppressBuffs</c> 把 3 级的 +1 压掉，
    /// 保证最终是 +2 而不是 +1+2。
    /// </summary>
    private static BlueprintFeature ConfigurePlusFeature(
            string blueprintName, string guid, string displayName, string description,
            BlueprintBuff buff, BlueprintBuff suppressBuff) {
        var builder = FeatureConfigurator.New(blueprintName, guid)
            .SetDisplayName(LocalizationTool.CreateString(blueprintName + ".Name", displayName))
            .SetDescription(LocalizationTool.CreateString(blueprintName + ".Description", description))
            .SetIcon(Icon())
            .SetIsClassFeature()
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                buff.ToReference<BlueprintUnitFactReference>(),
            });

        if (suppressBuff != null) {
            builder = builder.AddComponent(new SuppressBuffs {
                name = "$Soulbow$SuppressBonus",
                m_Buffs = new[] { suppressBuff.ToReference<BlueprintBuffReference>() },
            });
        }

        return builder.Configure();
    }

    // ---------- 近战射击 ----------

    private static BlueprintFeature ConfigureCloseCombatShot() {
        return FeatureConfigurator.New("SoulbowCloseCombatShot", CloseCombatShotGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.CloseCombatShot.Name", "近战射击"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.CloseCombatShot.Description",
                "从 4 级起，在敌人的威胁范围内用灵箭攻击不会引发借机攻击。"))
            .SetIcon(Icon())
            .SetIsClassFeature()
            .AddPointBlankMaster(WeaponCategory.Longbow)
            .AddPointBlankMaster(WeaponCategory.Shortbow)
            .Configure();
    }

    // ---------- 相位箭 ----------

    private static BlueprintFeature ConfigurePhaseArrow() {
        return FeatureConfigurator.New("SoulbowPhaseArrow", PhaseArrowGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.PhaseArrow.Name", "相位箭"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.PhaseArrow.Description",
                "从 8 级起，你进行全力攻击时的第一箭无视敌人的护甲加值，如同接触攻击。"))
            .SetIcon(Icon())
            .SetIsClassFeature()
            .AddComponent(new SoulbowPhaseArrow {
                name = "$Soulbow$PhaseArrow",
                m_Class = BlueprintTool.GetRef<BlueprintCharacterClassReference>(ClassGuid),
            })
            .Configure();
    }

    // ---------- 等级进度 ----------

    private static BlueprintProgression ConfigureProgression(
            BlueprintFeature mindArrow,
            BlueprintFeature enhancement,
            BlueprintFeature plus1,
            BlueprintFeature closeCombat,
            BlueprintFeature rank2,
            BlueprintFeature plus2,
            BlueprintFeature phaseArrow,
            BlueprintFeature rank3) {
        var fighterFeats = BlueprintTool.Get<BlueprintFeatureSelection>(FighterFeatSelectionGuid);

        var progression = ProgressionConfigurator.New("SoulbowProgression", ProgressionGuid)
            .SetClasses(ClassGuid)
            // 1 级：灵箭 + 奖励专长
            .AddToLevelEntry(1, mindArrow, fighterFeats)
            // 2 级：灵箭增强（额度 +1）
            .AddToLevelEntry(2, enhancement)
            // 3 级：灵箭 +1 + 奖励专长
            .AddToLevelEntry(3, plus1, fighterFeats)
            // 4 级：近战射击
            .AddToLevelEntry(4, closeCombat)
            // 5 级：奖励专长
            .AddToLevelEntry(5, fighterFeats)
            // 6 级：灵箭增强（额度 +2）
            .AddToLevelEntry(6, rank2)
            // 7 级：灵箭 +2 + 奖励专长
            .AddToLevelEntry(7, plus2, fighterFeats)
            // 8 级：相位箭
            .AddToLevelEntry(8, phaseArrow)
            // 9 级：奖励专长
            .AddToLevelEntry(9, fighterFeats)
            // 10 级：灵箭增强（额度 +3）
            .AddToLevelEntry(10, rank3)
            .SetIsClassFeature(true)
            .SetRanks(1)
            .SetDisplayName("")
            .SetDescription(LocalizationTool.CreateString("Soulbow.Description", ClassDescription))
            .Configure();

        return progression;
    }

    // ---------- 职业本体 ----------

    private static BlueprintCharacterClass ConfigureClass(BlueprintProgression progression) {
        var pointBlankShot = BlueprintTool.Get<BlueprintFeature>(PointBlankShotGuid);
        var throwMindBlade = BlueprintTool.Get<BlueprintFeature>(ThrowMindBladeGuid);

        return CharacterClassConfigurator.New("Soulbow", ClassGuid)
            .SetLocalizedName(LocalizationTool.CreateString("Soulbow.Name", ClassName))
            .SetLocalizedDescription(LocalizationTool.CreateString("Soulbow.Description", ClassDescription))
            .SetLocalizedDescriptionShort(LocalizationTool.CreateString("Soulbow.DescriptionShort", ClassDescription))
            .SetSkillPoints(4)
            .SetHitDie(DiceType.D10)
            .SetPrestigeClass(true)
            // 职业表：BAB 中；强韧低、反射高、意志高
            .SetBaseAttackBonus(BabMediumGuid)
            .SetFortitudeSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(SaveLowGuid))
            .SetReflexSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(SaveHighGuid))
            .SetWillSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(SaveHighGuid))
            .SetProgression(progression)
            .SetClassSkills(new StatType[] {
                StatType.SkillAthletics,        // 攀爬 / 跳跃
                StatType.SkillMobility,         // 平衡 / 翻滚
                StatType.SkillStealth,          // 躲藏 / 潜行
                StatType.SkillPerception,       // 聆听 / 侦查
                StatType.SkillKnowledgeArcana,  // 知识（灵能）
                StatType.SkillLoreNature,       // 专业 / 手艺
                StatType.SkillPersuasion,       // 交涉
            })
            .SetRecommendedAttributes(StatType.Dexterity, StatType.Wisdom, StatType.Strength)
            .SetNotRecommendedAttributes(StatType.Charisma)
            .SetDifficulty(1)
            .SetStartingGold(0)
            // ---- 进阶前提：近程射击 + 投掷灵刃 ----
            .AddComponent(new PrerequisiteFeature {
                name = "$Soulbow$PointBlankShot",
                m_Feature = pointBlankShot.ToReference<BlueprintFeatureReference>(),
            })
            .AddComponent(new PrerequisiteFeature {
                name = "$Soulbow$ThrowMindBlade",
                m_Feature = throwMindBlade.ToReference<BlueprintFeatureReference>(),
            })
            .OnConfigure(bp => {
                bp.IsDivineCaster = false;
                bp.IsArcaneCaster = false;

                // 外观借用战士（只读引用），进阶职业没有起始装备
                var fighter = BlueprintTool.Get<BlueprintCharacterClass>(
                    "48ac8db94d5de7645906c7d0ad3bcfbd");
                if (fighter != null) {
                    bp.MaleEquipmentEntities = fighter.MaleEquipmentEntities;
                    bp.FemaleEquipmentEntities = fighter.FemaleEquipmentEntities;
                    bp.PrimaryColor = fighter.PrimaryColor;
                    bp.SecondaryColor = fighter.SecondaryColor;
                    bp.m_DefaultBuild = fighter.m_DefaultBuild;
                }
            })
            .Configure();
    }

    // ---------- 注册 ----------

    private static void RegisterInCharacterCreation(BlueprintCharacterClass charClass) {
        var classRef = charClass.ToReference<BlueprintCharacterClassReference>();

        Action<ProgressionRoot> register = root => {
            var classes = new BlueprintCharacterClassReference[root.m_CharacterClasses.Length + 1];
            for (int i = 0; i < root.m_CharacterClasses.Length; i++) {
                classes[i] = root.m_CharacterClasses[i];
            }
            classes[root.m_CharacterClasses.Length] = classRef;
            root.m_CharacterClasses = classes;
        };

        RootConfigurator.For(RootRefs.BlueprintRoot)
            .ModifyProgression(register)
            .Configure();

        Main.Log?.Log("[魂之弓] 已注册进职业列表（ProgressionRoot.m_CharacterClasses）");
    }
}
