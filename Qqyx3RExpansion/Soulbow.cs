using System;
using System.Collections.Generic;
using System.IO;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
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
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using TabletopTweaks.Core.NewComponents;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 3.5 心灵术士手册（Complete Psionic）进阶职业「魂之弓（Soulbow）」。
///
/// <para>
/// 职业表（用户提供，10 级进阶职业）：
///   生命骰 d10 ／ BAB 中 ／ 强韧低、反射高、意志高 ／ 技能点 4+智力
///   1 级 灵箭 + 奖励专长 ／ 2 级 灵箭增强（总额 +1）
///   3 级 灵箭 +1 + 奖励专长 ／ 4 级 近战射击 ／ 5 级 奖励专长
///   6 级 灵箭增强（总额 +2）／ 7 级 灵箭 +2 + 奖励专长
///   8 级 相位箭 ／ 9 级 奖励专长 ／ 10 级 灵箭增强（总额 +3）
/// </para>
///
/// <para>
/// <b>「灵箭」的形态</b>：游戏里的弓不需要弹药（没有 Ammunition 类别），
/// 所以灵箭不是一个箭物品，而是一个<b>开关式能力</b>——激活后，用弓攻击时自动附带效果：
/// 额外伤害等于感知调整值、3 级起 +1 增强、7 级起 +2 增强、以及「灵箭增强」选中的附魔。
/// </para>
///
/// <para>
/// <b>「灵箭增强」的子页面</b>：用本 mod 的前置 TabletopTweaks-Core 提供的
/// <c>NestedPseudoActivatableAbilities</c>（父能力挂变体列表）+ <c>PseudoActivatable</c>
/// （把普通能力伪装成可激活开关）+ <c>AbilityEffectToggleBuff</c>。
/// 这套机制和 TTT「勇士之魂（Warrior Spirit）」完全同构：
/// 能力栏里只有一个「灵箭增强」按钮，点开后是附魔子页面，每个附魔是独立开关，
/// 可以同时开多个（与勇士之魂不同，勇士之魂的 <c>UnitPartWarriorSpirit</c> 会
/// <c>ClearSelectedEnchants</c> 实现单选；这里不挂那个组件，所以是多选）。
/// </para>
///
/// <para>
/// <b>额度</b>：每个附魔 buff 带 <see cref="SoulbowEnchantCost"/>（等价加值），
/// 选项 ability 带 <see cref="SoulbowEnhancementRestriction"/>：
/// 已激活的等价加值总和 + 本选项 &lt;= 1 +（6 级 +1）+（10 级 +1）。
/// 额度满时子页面里的选项灰掉，但已激活的一律放行（否则关不掉）。
/// </para>
///
/// <para>
/// <b>图标</b>：16 个附魔的图标取自 TTT「勇士之魂」那套为每项单独绘制的图标，
/// 但**已经复制进本 mod 的 <c>Assets/Icons/MindArrow_*.png</c>**，
/// 随 Mod 目录一起部署和打包，运行时不依赖 TTT-Base。
/// 灵箭用原版「念力射手·箭袋」的图标。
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

    /// <summary>「灵箭增强」父能力（子页面的入口）</summary>
    private const string EnhancementParentGuid = "51b9b065ddb3461db7b17fa063220c30";
    /// <summary>2 级「灵箭增强」特性（给父能力）</summary>
    private const string EnhancementFeatureGuid = "282dcf1cf0fe4b7b8bfdbb0ca48df54b";

    /// <summary>3 级 +1 增强 buff</summary>
    private const string MindArrowPlus1BuffGuid = "4b5f57b444a14d4c8d3fce71248adf9f";
    /// <summary>7 级 +2 增强 buff</summary>
    private const string MindArrowPlus2BuffGuid = "cf0085a26ebf4a14bc0d013e0597b167";
    /// <summary>3 级「灵箭 +1」特性</summary>
    private const string MindArrowPlus1Guid = "fd872f767a244d62a7005ac62e32c725";
    /// <summary>7 级「灵箭 +2」特性</summary>
    private const string MindArrowPlus2Guid = "11c580b4540d4535999deb31d8f726d6";

    private const string CloseCombatShotGuid = "d197eddcef0e4725841c6cf6a5b86fa1";
    private const string PhaseArrowGuid = "6c359a16e0114215abcce857f04de932";

    // ---------- 原版参照 ----------

    private const string PointBlankShotGuid = "0da0c194d6e1d43419eb8d990b28e0ab";
    private const string FighterFeatSelectionGuid = "41c8486641f7d6d4283ca9dae4147a9f";
    /// <summary>PointBlankMasterLongbow —— 近战射击的图标来源</summary>
    private const string PointBlankMasterLongbowGuid = "22baf0213c7382f4cbe5641d03a8e476";
    /// <summary>KineticSharpshooterObtainQuiverBuff —— 念力射手「箭袋」，灵箭图标</summary>
    private const string QuiverBuffGuid = "dcc5e9da41444def92d90cfcc5f8a133";

    private const string BabMediumGuid = "4c936de4249b61e419a3fb775b9f2581";
    private const string SaveLowGuid = "dc5257e1100ad0d48b8f3b9798421c72";
    private const string SaveHighGuid = "1f309006cd2855e4e91a6c3707f3f700";

    private const string Enhancement1Guid = "d42fc23b92c640846ac137dc26e000d4";
    private const string Enhancement2Guid = "eb2faccc4c9487d43b3575d7e77ff3f5";

    private const string ClassName = "魂之弓";

    private const string ClassDescription =
        "魂之弓把心灵的力量铸成箭矢。她们不依赖箭袋：手腕一翻，一支半固态的灵箭便已在弦上。"
        + "她们用自己装备的弓射出这些灵箭，命中时以意志撕开敌人的身体。"
        + "精准、迅捷、距离与致命——这是一名魂之弓毕生追求的全部技艺。";

    /// <summary>灵箭增强的一个选项。</summary>
    private sealed class EnchantDef {
        public string Key;
        public string Name;
        public string EnchantGuid;
        public string AbilityGuid;
        public string BuffGuid;
        public string IconName;
        public int Cost;
    }

    /// <summary>
    /// 灵箭增强的附魔池。全部来自原版 <c>Weapons/Enchantments</c>，
    /// 已排除「锋锐 / 斩首 / 灭灵 / 光辉能量」这几个规则上只限近战或钝击的附魔。
    /// 图标全部对应 TTT 勇士之魂画好的那一套。
    /// </summary>
    private static readonly EnchantDef[] Enchants = {
        new EnchantDef { Key = "Flaming",        Name = "炽焰",     Cost = 1, IconName = "Flaming",
            EnchantGuid = "30f90becaaac51f41bf56641966c4121",
            AbilityGuid = "6a967dda9eeb48c3af17700d21ed41d6", BuffGuid = "fa2aa672ca65482ea4048c77d67555ad" },
        new EnchantDef { Key = "Frost",          Name = "冰霜",     Cost = 1, IconName = "Frost",
            EnchantGuid = "421e54078b7719d40915ce0672511d0b",
            AbilityGuid = "17fd48e1f4a74ef7a34d2afea0cbd64f", BuffGuid = "57772ffc9b9e40c09738f1a87107f513" },
        new EnchantDef { Key = "Shock",          Name = "电击",     Cost = 1, IconName = "Shock",
            EnchantGuid = "7bda5277d36ad114f9f9fd21d0dab658",
            AbilityGuid = "70afa0e5d86a43079fbcaa1896c09c79", BuffGuid = "c0d1479ec78446848ccf166ba9d5cb54" },
        new EnchantDef { Key = "Corrosive",      Name = "酸蚀",     Cost = 1, IconName = "Corrosive",
            EnchantGuid = "633b38ff1d11de64a91d490c683ab1c8",
            AbilityGuid = "d0267d97448c4ae2b29a970bcbee4c50", BuffGuid = "59b988905731468caa9892c768f37cae" },
        new EnchantDef { Key = "Thundering",     Name = "雷鸣",     Cost = 1, IconName = "Thundering",
            EnchantGuid = "690e762f7704e1f4aa1ac69ef0ce6a96",
            AbilityGuid = "538226ec832741f8a0635b64ee178760", BuffGuid = "c5cef522a2cc45309a72ba2a36d8af1b" },
        new EnchantDef { Key = "GhostTouch",     Name = "幽冥",     Cost = 1, IconName = "GhostTouch",
            EnchantGuid = "47857e1a5a3ec1a46adf6491b1423b4f",
            AbilityGuid = "920679cd5a8949f8a873717e761354e1", BuffGuid = "a24e8b5cbfb44e2fa4b0bb341816bd8f" },
        new EnchantDef { Key = "Cruel",          Name = "残忍",     Cost = 1, IconName = "Cruel",
            EnchantGuid = "629c383ffb407224398bb71d1bd95d14",
            AbilityGuid = "a3ab7638b54a45d5b107793d6bf8d7d5", BuffGuid = "e9971b2dbb3b4fce94179ab27f811d3c" },
        new EnchantDef { Key = "BaneEverything", Name = "万物克敌", Cost = 1, IconName = "Bane",
            EnchantGuid = "1a93ab9c46e48f3488178733be29342a",
            AbilityGuid = "8fe0925111f9404e8d06df14d9357aa7", BuffGuid = "d10c45b4dfce457e86f903cd5073bc55" },
        new EnchantDef { Key = "FlamingBurst",   Name = "炽焰爆",   Cost = 2, IconName = "FlamingBurst",
            EnchantGuid = "3f032a3cd54e57649a0cdad0434bf221",
            AbilityGuid = "33f9b89c902e4909949d6150df783a59", BuffGuid = "7a380c67679845a68861b38bdcebde51" },
        new EnchantDef { Key = "IcyBurst",       Name = "冰爆",     Cost = 2, IconName = "IcyBurst",
            EnchantGuid = "564a6924b246d254c920a7c44bf2a58b",
            AbilityGuid = "f2c97ed939cc4d4888839dcce50e5f49", BuffGuid = "4f03f1902d7e4d64a40857889e837e8b" },
        new EnchantDef { Key = "ShockingBurst",  Name = "闪电爆",   Cost = 2, IconName = "ShockingBurst",
            EnchantGuid = "914d7ee77fb09d846924ca08bccee0ff",
            AbilityGuid = "fc4bf2e487b747d7b726b36ec3996758", BuffGuid = "e7f0f42b463b4f299365556e343e144b" },
        new EnchantDef { Key = "Holy",           Name = "神圣",     Cost = 2, IconName = "Holy",
            EnchantGuid = "28a9964d81fedae44bae3ca45710c140",
            AbilityGuid = "6662ab7a7404489cb5b7be94cfb243e2", BuffGuid = "f531ccdbbc294f7c84f7ff14f2d279a9" },
        new EnchantDef { Key = "Unholy",         Name = "邪恶",     Cost = 2, IconName = "Unholy",
            EnchantGuid = "d05753b8df780fc4bb55b318f06af453",
            AbilityGuid = "3df1589164ff4d3b955d701d166e0330", BuffGuid = "d70a2b1c13be44f793641c5c7d70cd8e" },
        new EnchantDef { Key = "Axiomatic",      Name = "守序",     Cost = 2, IconName = "Axiomatic",
            EnchantGuid = "0ca43051edefcad4b9b2240aa36dc8d4",
            AbilityGuid = "6d33b8c8902943a9adc78c832882dba9", BuffGuid = "bec14ed412ec426ba1a75c15af722d0c" },
        new EnchantDef { Key = "Anarchic",       Name = "混乱",     Cost = 2, IconName = "Anarchic",
            EnchantGuid = "57315bc1e1f62a741be0efde688087e9",
            AbilityGuid = "4321b0b005ad419f897ca6ade3b15879", BuffGuid = "d8a2b66294ec444bb499fe615dcedd5b" },
        new EnchantDef { Key = "Speed",          Name = "迅捷",     Cost = 3, IconName = "Speed",
            EnchantGuid = "f1c0c50108025d546b2554674ea1c006",
            AbilityGuid = "aff55cdbf9404e1db3f460779754c0a5", BuffGuid = "9d2d62d186f140aab5c9311280a34cd8" },
    };

    // ---------- 图标 ----------

    /// <summary>
    /// 读本 mod 自带的图标（<c>&lt;Mod目录&gt;/Assets/Icons/*.png</c>）。
    ///
    /// 这些 PNG 是照 TTT「勇士之魂」那套附魔图标描摹/取用的，但**已经复制进本 mod**
    /// 并随 Mod 目录一起部署，运行时不依赖 TTT-Base 的路径。
    /// </summary>
    private static Sprite ModIcon(string fileName) {
        if (string.IsNullOrEmpty(fileName)) return null;
        try {
            var path = Path.Combine(Main.ModPath, "Assets", "Icons", fileName);
            if (!File.Exists(path)) {
                Main.Log?.Log($"[魂之弓] 找不到图标：{fileName}");
                return null;
            }
            var bytes = File.ReadAllBytes(path);
            // 先建 2×2 的临时纹理，LoadImage 会按 PNG 实际尺寸重建，
            // 这样 64×64 / 512×512 / 1024×1024 都能直接用。
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(texture, bytes);
            return Sprite.Create(texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0f, 0f));
        } catch (Exception e) {
            Main.Log?.Log($"[魂之弓] 读取图标 {fileName} 失败：{e.Message}");
            return null;
        }
    }

    private static Sprite MindArrowIcon(string suffix) {
        if (string.IsNullOrEmpty(suffix)) return null;
        return ModIcon($"MindArrow_{suffix}.png");
    }

    /// <summary>灵箭图标：原版念力射手的箭袋。</summary>
    private static Sprite QuiverIcon() {
        try {
            var buff = BlueprintTool.Get<BlueprintBuff>(QuiverBuffGuid);
            return buff == null ? null : buff.Icon;
        } catch {
            return null;
        }
    }

    private static Sprite GenericIcon() {
        try {
            var feature = BlueprintTool.Get<BlueprintFeature>(PointBlankShotGuid);
            return feature == null ? null : feature.Icon;
        } catch {
            return null;
        }
    }

    // ---------- 入口 ----------

    internal static void Configure() {
        ConfigureThrowMindBlade();

        var mindArrow = ConfigureMindArrow();
        var enhancementFeature = ConfigureEnhancement();
        var plus1Buff = ConfigureEnhancementBuff("SoulbowMindArrowPlus1Buff", MindArrowPlus1BuffGuid,
            "灵箭 +1", "灵箭获得 +1 增强加值。", Enhancement1Guid, "Speed");
        var plus2Buff = ConfigureEnhancementBuff("SoulbowMindArrowPlus2Buff", MindArrowPlus2BuffGuid,
            "灵箭 +2", "灵箭的增强加值提高到 +2。", Enhancement2Guid, "Activation");
        var plus1 = ConfigurePlusFeature("SoulbowMindArrowPlus1", MindArrowPlus1Guid,
            "灵箭 +1", "从 3 级起，灵箭在攻击和伤害检定上获得 +1 增强加值。", plus1Buff, null, "Speed");
        var plus2 = ConfigurePlusFeature("SoulbowMindArrowPlus2", MindArrowPlus2Guid,
            "灵箭 +2", "从 7 级起，灵箭的增强加值提高到 +2（替换 +1，不叠加）。", plus2Buff, plus1Buff, "Activation");
        var closeCombat = ConfigureCloseCombatShot();
        var phaseArrow = ConfigurePhaseArrow();

        var progression = ConfigureProgression(
            mindArrow, enhancementFeature, plus1, closeCombat, plus2, phaseArrow);
        var charClass = ConfigureClass(progression);
        RegisterInCharacterCreation(charClass);
    }

    // ---------- 投掷灵刃 ----------

    private static void ConfigureThrowMindBlade() {
        var feat = FeatureConfigurator.New("ThrowMindBlade", ThrowMindBladeGuid).SkipAddToSelections()
            .SetDisplayName(LocalizationTool.CreateString("ThrowMindBlade.Name", "投掷灵刃"))
            .SetDescription(LocalizationTool.CreateString("ThrowMindBlade.Description",
                "无实际效果，仅作为魂之弓的进阶前置。"))
            .SetIcon(MindArrowIcon("Activation") ?? GenericIcon())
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
            .SetDescription(LocalizationTool.CreateString("Soulbow.MindArrow.BuffDescription",
                "你的弓射出的箭由心灵凝聚而成：用弓攻击时额外造成等于感知调整值的伤害。\n"
                + "3 级起获得 +1 增强加值，7 级起提高到 +2。"))
            .SetIcon(QuiverIcon() ?? GenericIcon())
            .OnConfigure(bp => {
                bp.Components = new List<BlueprintComponent> {
                    new MindArrowDamage { name = "$Soulbow$MindArrowDamage" },
                }.ToArray();
            })
            .Configure();

        AbilityConfigurator.New("SoulbowMindArrow", MindArrowAbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.MindArrow.AbilityName", "灵箭"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.MindArrow.AbilityDescription",
                "以一个自由动作凝聚灵箭。激活后用弓攻击会附带灵箭的效果。"))
            .SetIcon(QuiverIcon() ?? GenericIcon())
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Free)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new PseudoActivatable {
                m_Type = PseudoActivatable.PseudoActivatableType.BuffToggle,
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(MindArrowBuffGuid),
                m_GroupName = "SoulbowMindArrow",
            })
            .AddComponent(new AbilityEffectToggleBuff {
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(MindArrowBuffGuid),
            })
            .Configure();

        return FeatureConfigurator.New("SoulbowMindArrowFeature", MindArrowFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.MindArrow.Name", "灵箭"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.MindArrow.FeatureDescription",
                "以一个自由动作凝聚灵箭。激活后，你用弓进行的攻击会附带灵箭的效果。"))
            .SetIcon(QuiverIcon() ?? GenericIcon())
            .SetIsClassFeature()
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(MindArrowAbilityGuid),
            })
            .Configure();
    }

    // ---------- 灵箭增强 ----------

    /// <summary>
    /// 2 级：给玩家「灵箭增强」父能力。父能力用 TTT 的
    /// <c>NestedPseudoActivatableAbilities</c> 把 16 个附魔选项挂成子页面。
    /// </summary>
    private static BlueprintFeature ConfigureEnhancement() {
        var variants = new List<BlueprintAbilityReference>();
        var baseIcon = MindArrowIcon("Activation") ?? GenericIcon();

        foreach (var def in Enchants) {
            var icon = MindArrowIcon(def.IconName) ?? baseIcon ?? GenericIcon();

            // 每个附魔的 buff：真的把附魔加到主手武器上
            BuffConfigurator.New($"SoulbowEnchant{def.Key}Buff", def.BuffGuid)
                .SetDisplayName(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Name", def.Name))
                .SetDescription(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Description",
                    "灵箭获得「" + def.Name + "」附魔（等价加值 +" + def.Cost + "）。"))
                .SetIcon(icon)
                .AddBuffEnchantAnyWeapon(
                    BlueprintTool.GetRef<BlueprintItemEnchantmentReference>(def.EnchantGuid),
                    EquipSlotBase.SlotType.PrimaryHand)
                .AddComponent(new SoulbowEnchantCost { Cost = def.Cost })
                .Configure();

            // 每个附魔的选项 ability：伪装成可激活开关
            AbilityConfigurator.New($"SoulbowEnchant{def.Key}", def.AbilityGuid)
                .SetDisplayName(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Name", def.Name))
                .SetDescription(LocalizationTool.CreateString($"Soulbow.Enchant{def.Key}.Description",
                    "灵箭获得「" + def.Name + "」附魔（等价加值 +" + def.Cost + "）。"))
                .SetIcon(icon)
                .SetType(AbilityType.Supernatural)
                .SetRange(AbilityRange.Personal)
                .SetActionType(UnitCommand.CommandType.Swift)
                .SetCanTargetSelf(true)
                .SetCanTargetFriends(false)
                .SetCanTargetEnemies(false)
                .OnConfigure(bp => {
                    bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(EnhancementParentGuid);
                })
                .AddComponent(new PseudoActivatable {
                    m_Type = PseudoActivatable.PseudoActivatableType.BuffToggle,
                    m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(def.BuffGuid),
                    m_GroupName = "SoulbowEnhancement",
                })
                .AddComponent(new AbilityEffectToggleBuff {
                    m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(def.BuffGuid),
                })
                .AddComponent(new SoulbowEnhancementRestriction {
                    Cost = def.Cost,
                    m_Class = BlueprintTool.GetRef<BlueprintCharacterClassReference>(ClassGuid),
                })
                .Configure();

            variants.Add(BlueprintTool.GetRef<BlueprintAbilityReference>(def.AbilityGuid));
        }

        // 父能力：子页面入口
        AbilityConfigurator.New("SoulbowEnhancement", EnhancementParentGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.Enhancement.Name", "灵箭增强"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.Enhancement.Description",
                "为灵箭附上远程特殊能力。可用总等价加值：2 级 +1，6 级 +2，10 级 +3。\n"
                + "每个附魔都是独立的开关，你可以同时开启多项，只要等价加值总和不超过上限。"))
            .SetIcon(baseIcon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Swift)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new NestedPseudoActivatableAbilities {
                m_Variants = variants.ToArray(),
            })
            .AddComponent(new PseudoActivatable {
                m_Type = PseudoActivatable.PseudoActivatableType.VariantsBase,
                m_ActiveWhenVariantActive = false,
            })
            .Configure();

        return FeatureConfigurator.New("SoulbowMindArrowEnhancement", EnhancementFeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.Enhancement.Name", "灵箭增强"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.Enhancement.FeatureDescription",
                "为灵箭附上远程特殊能力。可用总等价加值：2 级 +1，6 级 +2，10 级 +3。"))
            .SetIcon(baseIcon)
            .SetIsClassFeature()
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(EnhancementParentGuid),
            })
            .Configure();
    }

    /// <summary>基础增强的 buff：给主手武器挂 +1 或 +2（官方 BuffEnchantAnyWeapon）。</summary>
    private static BlueprintBuff ConfigureEnhancementBuff(
            string blueprintName, string guid, string displayName, string description,
            string enchantGuid, string iconSuffix) {
        return BuffConfigurator.New(blueprintName, guid)
            .SetDisplayName(LocalizationTool.CreateString(blueprintName + ".Name", displayName))
            .SetDescription(LocalizationTool.CreateString(blueprintName + ".Description", description))
            .SetIcon(MindArrowIcon(iconSuffix) ?? GenericIcon())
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
            BlueprintBuff buff, BlueprintBuff suppressBuff, string iconSuffix) {
        var builder = FeatureConfigurator.New(blueprintName, guid)
            .SetDisplayName(LocalizationTool.CreateString(blueprintName + ".Name", displayName))
            .SetDescription(LocalizationTool.CreateString(blueprintName + ".Description", description))
            .SetIcon(MindArrowIcon(iconSuffix) ?? GenericIcon())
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
        Sprite icon = null;
        try {
            var feature = BlueprintTool.Get<BlueprintFeature>(PointBlankMasterLongbowGuid);
            icon = feature == null ? null : feature.Icon;
        } catch {
            icon = null;
        }

        return FeatureConfigurator.New("SoulbowCloseCombatShot", CloseCombatShotGuid)
            .SetDisplayName(LocalizationTool.CreateString("Soulbow.CloseCombatShot.Name", "近战射击"))
            .SetDescription(LocalizationTool.CreateString("Soulbow.CloseCombatShot.Description",
                "从 4 级起，在敌人的威胁范围内用灵箭攻击不会引发借机攻击。"))
            .SetIcon(icon ?? GenericIcon())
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
            .SetIcon(MindArrowIcon("GhostTouch") ?? GenericIcon())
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
            BlueprintFeature plus2,
            BlueprintFeature phaseArrow) {
        var fighterFeats = BlueprintTool.Get<BlueprintFeatureSelection>(FighterFeatSelectionGuid);

        return ProgressionConfigurator.New("SoulbowProgression", ProgressionGuid)
            .SetClasses(ClassGuid)
            // 1 级：灵箭 + 奖励专长
            .AddToLevelEntry(1, mindArrow, fighterFeats)
            // 2 级：灵箭增强（子页面）
            .AddToLevelEntry(2, enhancement)
            // 3 级：灵箭 +1 + 奖励专长
            .AddToLevelEntry(3, plus1, fighterFeats)
            // 4 级：近战射击
            .AddToLevelEntry(4, closeCombat)
            // 5 级：奖励专长
            .AddToLevelEntry(5, fighterFeats)
            // 6 级：额度 +2
            .AddToLevelEntry(6, ConfigureMilestone("SoulbowMindArrowRank2", EnhancementRank2Guid,
                "灵箭增强（+2）", "灵箭增强的等价加值总额提高到 +2。"))
            // 7 级：灵箭 +2 + 奖励专长
            .AddToLevelEntry(7, plus2, fighterFeats)
            // 8 级：相位箭
            .AddToLevelEntry(8, phaseArrow)
            // 9 级：奖励专长
            .AddToLevelEntry(9, fighterFeats)
            // 10 级：额度 +3
            .AddToLevelEntry(10, ConfigureMilestone("SoulbowMindArrowRank3", EnhancementRank3Guid,
                "灵箭增强（+3）", "灵箭增强的等价加值总额提高到 +3。"))
            .SetIsClassFeature(true)
            .SetRanks(1)
            .SetDisplayName("")
            .SetDescription(LocalizationTool.CreateString("Soulbow.Description", ClassDescription))
            .Configure();
    }

    private const string EnhancementRank2Guid = "9c087aad2a854cd1b011a906ad78ca98";
    private const string EnhancementRank3Guid = "40584e060b494946ab5c3f68a9240f5d";

    /// <summary>6 / 10 级的里程碑特性：只用于面板展示，真正的额度判定在 SoulbowEnhancementRestriction。</summary>
    private static BlueprintFeature ConfigureMilestone(string blueprintName, string guid,
            string displayName, string description) {
        return FeatureConfigurator.New(blueprintName, guid)
            .SetDisplayName(LocalizationTool.CreateString(blueprintName + ".Name", displayName))
            .SetDescription(LocalizationTool.CreateString(blueprintName + ".Description", description))
            .SetIcon(MindArrowIcon("Activation") ?? GenericIcon())
            .SetIsClassFeature()
            .Configure();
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
                // 原文本职技能 → 游戏里真实存在的技能，一项一项对应：
                //   攀爬 / 跳跃        → 运动
                //   翻滚 / 平衡        → 机动
                //   躲藏 / 潜行        → 潜行
                //   聆听 / 侦查        → 察觉
                //   知识（灵能）        → 知识（神秘）
                // 原文的「自我催眠 / 集中 / 手艺 / 专业」游戏里没有对应技能，直接略去。
                StatType.SkillAthletics,
                StatType.SkillMobility,
                StatType.SkillStealth,
                StatType.SkillPerception,
                StatType.SkillKnowledgeArcana,
            })
            .SetRecommendedAttributes(StatType.Dexterity, StatType.Wisdom, StatType.Strength)
            .SetNotRecommendedAttributes(StatType.Charisma)
            .SetDifficulty(1)
            .SetStartingGold(0)
            // ---- 进阶前提：近程射击 + 投掷灵刃 + BAB +5 ----
            .AddComponent(new PrerequisiteFeature {
                name = "$Soulbow$PointBlankShot",
                m_Feature = pointBlankShot.ToReference<BlueprintFeatureReference>(),
            })
            .AddComponent(new PrerequisiteFeature {
                name = "$Soulbow$ThrowMindBlade",
                m_Feature = throwMindBlade.ToReference<BlueprintFeatureReference>(),
            })
            .AddComponent(new PrerequisiteStatValue {
                name = "$Soulbow$Bab",
                Stat = StatType.BaseAttackBonus,
                Value = 5,
            })
            .OnConfigure(bp => {
                bp.IsDivineCaster = false;
                bp.IsArcaneCaster = false;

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
