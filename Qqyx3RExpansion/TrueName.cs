using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.FactLogic;

namespace Qqyx3RExpansion;

/// <summary>
/// 「真名（True Name）」——3.5《Tome of Magic》，专长。
///
/// <para>
/// 先决条件：法术辨识 12 级（游戏里是「知识（奥秘）」）。
/// </para>
///
/// <para>
/// 好处：拥有真名的施法者获得两个加成：
/// <list type="bullet">
/// <item>法术 DC 增加一倍施法关键属性的属性调整值（即额外再加一次调整值）；</item>
/// <item>施法者等级增加施法关键属性的属性调整值（用于克服法术抗性与解除检定）。</item>
/// </list>
/// </para>
///
/// <para>
/// 原文还有「消耗 5000gp 材料进行仪式」的部分——游戏没有材料消耗机制，
/// 这里简化为「获得专长即视为已建立真名」。
/// </para>
/// </summary>
internal static class TrueName {

    private const string FeatGuid = "40c436362e944508946cf4fe2281c03c";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintFeature>(FeatureRefs.SkillFocusKnowledgeArcana.ToString());

        FeatureConfigurator.New("TrueName", FeatGuid)
            .SetDisplayName(LocalizationTool.CreateString("TrueName.Name", "真名"))
            .SetDescription(LocalizationTool.CreateString("TrueName.Description",
                "你获得了一个真名——一个秘密的魔法名字，它为你提供力量。\n"
                + "施法时，你的法术 DC 额外增加你的施法关键属性调整值"
                + "（即该调整值计算两次）；你的施法者等级也增加该调整值"
                + "（用于克服法术抗力与解除检定）。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetIsClassFeature()
            // 先决条件：法术辨识 12 级（游戏的「知识（奥秘）」）
            .AddPrerequisiteStatValue(StatType.SkillKnowledgeArcana, 12)
            .AddComponent(new TrueNameBonus { name = "$TrueName$Bonus" })
            .Configure();

        // 加入基础专长池
        var feat = BlueprintTool.Get<BlueprintFeature>(FeatGuid);
        if (feat != null) {
            try {
                FeatPools.AddToBasicFeats(feat);
            } catch (System.Exception e) {
                Main.Log?.Error("[真名] 加入专长池失败: " + e.Message);
            }
        }

        Main.Log?.Log("[真名] 已注册：法术辨识 12 级先决");
    }
}
