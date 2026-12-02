using System.Collections.Generic;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「蛙神寺（The Frog God's Fane）」——3.5《Manual of the Planes》里的地点奖励，
/// 在「传说地点」商店出售。2000 GP，库存 99。
///
/// <para>
/// 原文：她获得她选择的知识（历史、自然或宗教）的技能专攻作为奖励专长。
/// 做成三种独立消耗品：
/// <list type="bullet">
/// <item>蛙神寺（历史）→ 技能专攻（知识世界）—— 游戏里没有「历史」技能，
/// 用「知识（世界）」近似；</item>
/// <item>蛙神寺（自然）→ 技能专攻（自然）；</item>
/// <item>蛙神寺（宗教）→ 技能专攻（宗教）。</item>
/// </list>
/// </para>
///
/// <para>
/// 实现：消耗品是 <c>BlueprintItemEquipmentUsable</c>（Type = Potion，用后消耗），
/// 用它自己的 ability 执行 <c>ContextActionAddFeature</c> 直接给对应的
/// <c>SkillFocus…</c> 专长 —— 游戏里这些就是现成的专长蓝图
/// （<c>SkillFocusKnowledgeWorld</c> / <c>SkillFocusLoreNature</c> / <c>SkillFocusLoreReligion</c>），
/// 不需要参数化专长。
/// </para>
/// </summary>
internal static class FrogGodFane {

    // ---------- 本 mod 新增蓝图 GUID ----------

    // 历史 → 知识（世界）
    private const string HistoryItemGuid    = "973ff9316c1f4b47b03c1e025886c8fd";
    private const string HistoryAbilityGuid = "c012d10bbbf942f4999cf49fecbe04ca";

    // 自然
    private const string NatureItemGuid     = "c7c5e671f024435aa185386db9517bf1";
    private const string NatureAbilityGuid  = "aae792e00d884d9d9c43a86019ff777c";

    // 宗教
    private const string ReligionItemGuid   = "0818d781a6b1447e90f0baca76d4bc2b";
    private const string ReligionAbilityGuid = "e4ae4789ae77438cbbaa16413a9d1b58";

    private const int Cost = 2000;
    private const int Stock = 99;

    internal static void Configure() {
        ConfigureOne("History", "蛙神寺（历史）",
            "你曾在蛙神寺的祭司指引下研读古代文明与失落城邦的记载。\n"
            + "你获得「技能专攻（知识世界）」作为奖励专长。",
            FeatureRefs.SkillFocusKnowledgeWorld.ToString(),
            HistoryItemGuid, HistoryAbilityGuid);

        ConfigureOne("Nature", "蛙神寺（自然）",
            "你曾在蛙神寺的祭司指引下研习荒野、草药与自然的律法。\n"
            + "你获得「技能专攻（自然）」作为奖励专长。",
            FeatureRefs.SkillFocusLoreNature.ToString(),
            NatureItemGuid, NatureAbilityGuid);

        ConfigureOne("Religion", "蛙神寺（宗教）",
            "你曾在蛙神寺的祭司指引下研读诸神的教诲与仪式。\n"
            + "你获得「技能专攻（宗教）」作为奖励专长。",
            FeatureRefs.SkillFocusLoreReligion.ToString(),
            ReligionItemGuid, ReligionAbilityGuid);

        Main.Log?.Log("[蛙神寺] 已注册三种消耗品，并加入「传说地点」商店（各 99 件）");
    }

    /// <summary>一个蛙神寺消耗品 = 物品 + 使用后给专长的 ability。</summary>
    private static void ConfigureOne(string key, string name, string description,
            string skillFocusGuid, string itemGuid, string abilityGuid) {
        var skillFocus = BlueprintTool.Get<BlueprintFeature>(skillFocusGuid);
        var icon = skillFocus == null ? null : skillFocus.Icon;

        var ability = AbilityConfigurator.New("FrogGodFane" + key + "Ability", abilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("FrogGodFane." + key + ".Name", name))
            .SetDescription(LocalizationTool.CreateString("FrogGodFane." + key + ".Description", description))
            .SetIcon(icon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .AddComponent(new AbilityEffectRunAction {
                name = "$FrogGodFane$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionAddFeature {
                            name = "$FrogGodFane$AddFeature",
                            m_PermanentFeature =
                                BlueprintTool.GetRef<BlueprintFeatureReference>(skillFocusGuid),
                        },
                    },
                },
            })
            .Configure();

        ItemEquipmentUsableConfigurator.New("FrogGodFane" + key + "Item", itemGuid)
            .SetDisplayNameText(LocalizationTool.CreateString("FrogGodFane." + key + ".Name", name))
            .SetDescriptionText(LocalizationTool.CreateString("FrogGodFane." + key + ".Description", description))
            .SetFlavorText(LocalizationTool.CreateString("FrogGodFane." + key + ".Flavor",
                "蛙神的祭司在香雾中说：知识本身就是最好的祭品。"))
            .SetIcon(icon)
            .SetCost(Cost)
            .OnConfigure(bp => {
                // 消耗品形态：使用后消失
                bp.Type = UsableItemType.Potion;
            })
            .SetAbility(BlueprintTool.GetRef<BlueprintAbilityReference>(abilityGuid))
            .Configure();

        // 放进「传说地点」商店，库存 99
        LegendaryPlacesShop.AddItem(itemGuid, Stock);
    }
}
