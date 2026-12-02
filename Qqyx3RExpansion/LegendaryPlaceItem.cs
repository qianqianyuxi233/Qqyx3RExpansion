using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「传说地点」商品的公共工厂。
///
/// <para>
/// 所有传说地点都是同一种形态：**消耗品，使用后获得一个固定的奖励专长**。
/// 游戏里每个专长（技能专攻、超魔专长……）都有独立蓝图，所以不需要参数化专长，
/// 也不需要「弹出选择」——直接 <c>ContextActionAddFeature</c> 给对应蓝图即可。
/// </para>
///
/// <para>
/// 图标统一用**书本**（借原版「完美之书」TomeOfPerfection 的图标），
/// 后续所有传说地点都沿用 <see cref="BookIcon"/>。
/// </para>
/// </summary>
internal static class LegendaryPlaceItem {

    /// <summary>Equipment/DLC6BonusItems/DLC6NewItems/TomeOfPerfection —— 书本图标来源</summary>
    private const string BookIconSourceGuid = "0574c938014f45cb82ebd43b90439e380f";

    /// <summary>传说地点商店的库存（每个商品都是 99）。</summary>
    internal const int Stock = 99;

    private static UnityEngine.Sprite s_BookIcon;

    /// <summary>统一的「书本」图标。</summary>
    internal static UnityEngine.Sprite BookIcon() {
        if (s_BookIcon != null) return s_BookIcon;
        try {
            var item = BlueprintTool.Get<BlueprintItemEquipmentUsable>(BookIconSourceGuid);
            s_BookIcon = item == null ? null : item.Icon;
        } catch {
            s_BookIcon = null;
        }
        return s_BookIcon;
    }

    /// <summary>
    /// 造一个「传说地点」消耗品：使用后把 <paramref name="featGuid"/> 这个专长永久给使用者，
    /// 并把商品放进「传说地点」商店（库存 99）。
    /// </summary>
    /// <param name="key">蓝图名 / 本地化 key 前缀（英文）</param>
    /// <param name="name">显示名，如「蛙神寺（知识世界）」</param>
    /// <param name="description">描述</param>
    /// <param name="featGuid">使用后获得的专长蓝图 GUID</param>
    /// <param name="itemGuid">本商品物品蓝图 GUID</param>
    /// <param name="abilityGuid">使用能力的蓝图 GUID</param>
    /// <param name="cost">售价（GP）</param>
    internal static void Create(string key, string name, string description, string featGuid,
            string itemGuid, string abilityGuid, int cost) {
        var icon = BookIcon();
        var feat = BlueprintTool.Get<BlueprintFeature>(featGuid);
        var featName = feat == null ? "" : feat.Name;

        var ability = AbilityConfigurator.New("LegendPlace" + key + "Ability", abilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("LegendPlace." + key + ".Name", name))
            .SetDescription(LocalizationTool.CreateString("LegendPlace." + key + ".Description", description))
            .SetIcon(icon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .AddComponent(new AbilityEffectRunAction {
                name = "$LegendPlace$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionAddFeature {
                            name = "$LegendPlace$AddFeature",
                            m_PermanentFeature = BlueprintTool.GetRef<BlueprintFeatureReference>(featGuid),
                        },
                    },
                },
            })
            .Configure();

        ItemEquipmentUsableConfigurator.New("LegendPlace" + key + "Item", itemGuid)
            .SetDisplayNameText(LocalizationTool.CreateString("LegendPlace." + key + ".Name", name))
            .SetDescriptionText(LocalizationTool.CreateString("LegendPlace." + key + ".Description", description))
            .SetFlavorText(LocalizationTool.CreateString("LegendPlace." + key + ".Flavor",
                "一本记载着" + name + "的薄册。读完之后，某个地方的知识便留在了你心里。"))
            .SetIcon(icon)
            .SetCost(cost)
            .OnConfigure(bp => {
                // 消耗品形态：使用后消失
                bp.Type = UsableItemType.Potion;
            })
            .SetAbility(BlueprintTool.GetRef<BlueprintAbilityReference>(abilityGuid))
            .Configure();

        LegendaryPlacesShop.AddItem(itemGuid, Stock);
        Main.Log?.Log("[传说地点] 已上架「" + name + "」（" + cost + " GP，存库 " + Stock + "，奖励：" + featName + "）");
    }
}
