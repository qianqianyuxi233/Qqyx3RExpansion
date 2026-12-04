using System;
using BlueprintCore.Actions.Builder;
using BlueprintCore.Actions.Builder.MiscEx;
using BlueprintCore.Blueprints.Configurators;
using BlueprintCore.Blueprints.Configurators.DialogSystem;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Designers.EventConditionActionSystem.Evaluators;

namespace Qqyx3RExpansion;

/// <summary>
/// 「传说地点」——挂在安妮维亚（Anevia）身上的独立商店。
///
/// <para>
/// 对话文案：「希望可以离开世界之伤去一些神奇的地方。」选中后直接打开商店。
/// 写法参考 DragonChanges 的 <c>AneviaVendor</c>：
/// <list type="number">
/// <item>新建一张独立的 <c>BlueprintSharedVendorTable</c>（不挂在任何原版商人表上）；</item>
/// <item>用 <c>UnitConfigurator.AddSharedVendor</c> 把它挂到 Anevia 各章节的 unit 上；</item>
/// <item>新建一个 <c>BlueprintAnswer</c>，<c>OnSelect</c> 用
/// <c>ActionsBuilderMiscEx.StartTrade(...)</c> —— 这是 BlueprintCore 里「打开商店窗口」的 action；</item>
/// <item>把该答案塞进 Anevia 两张已有的 <c>BlueprintAnswersList</c>：
/// <c>World/Dialogs/NPC_Common/Anevia/AnswersList_0003</c>（通用对话）与
/// <c>World/Dialogs/c2_vs/GargoyleAttack/End_Anevia/AnswersList_0003</c>（第二章石像鬼战后）。</item>
/// </list>
/// </para>
///
/// <para>
/// 商店名字：`BlueprintSharedVendorTable` 本身没有显示名字段，商店窗口标题用的是 NPC 名字。
/// 所以「传说地点」这个名义通过对话文案表达，窗口标题仍会显示「安妮维亚」。
/// </para>
///
/// <para>
/// 商品内容由后续需求填充：往 <c>m_Loot</c> 里 <c>AddLootItemsPackFixed</c> 即可。
/// </para>
/// </summary>
internal static class LegendaryPlacesShop {

    // ---------- 本 mod 新增蓝图 GUID ----------
    /// <summary>「传说地点」共享商人表</summary>
    private const string TableGuid = "91bad50f1b1f496fb26c340939ef5cbd";
    /// <summary>「离开世界之伤去一些神奇的地方」这个对话选项</summary>
    private const string AnswerGuid = "af8c454636f442398a7cf73873c72fa5";

    // ---------- 原版参照 ----------

    /// <summary>World/Dialogs/NPC_Common/Anevia/AnswersList_0003 —— Anevia 通用对话的答案列表</summary>
    private const string AneviaAnswersCommonGuid = "33960c7f7af40cd43b7f801a76c87a0b";
    /// <summary>World/Dialogs/c2_vs/GargoyleAttack/End_Anevia/AnswersList_0003 —— 第二章石像鬼战后的答案列表</summary>
    private const string AneviaAnswersGargoyleGuid = "3e6231392987747479e12f77e8f44611";

    private const string AnswerText = "希望可以离开世界之伤去一些神奇的地方。";

    internal static void Configure() {
        // 1) 独立商店表（内容后续填）
        var table = SharedVendorTableConfigurator.New("LegendaryPlacesVendor", TableGuid)
            .Configure(false);

        // 2) 挂到 Anevia 各章节的 unit 上
        foreach (var unit in new[] {
            UnitRefs.AneviaTirabade,
            UnitRefs.AneviaTirabade_DH,
            UnitRefs.AneviaTirabade_DrezenCapital,
        }) {
            // 不用原版 AddSharedVendor（DisallowMultipleComponent，会和 DragonChanges 冲突）
            UnitConfigurator.For(unit.Reference.Get())
                .AddComponent(new AddLegendaryPlacesVendor {
                    name = "$LegendaryPlaces$Vendor",
                    m_Table = BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(TableGuid),
                })
                .Configure(false);
        }

        // 3) 对话选项：选中即打开商店
        var answer = AnswerConfigurator.New("LegendaryPlacesAnswer", AnswerGuid)
            .SetText(LocalizationTool.CreateString("LegendaryPlaces.Answer", AnswerText))
            .SetOnSelect(ActionsBuilderMiscEx.StartTrade(
                ActionsBuilder.New(),
                new DialogFirstSpeaker()))
            .Configure(false);

        // 4) 塞进 Anevia 的两张答案列表
        foreach (var listGuid in new[] { AneviaAnswersCommonGuid, AneviaAnswersGargoyleGuid }) {
            AnswersListConfigurator.For(listGuid)
                .AddToAnswers(answer)
                .Configure(false);
        }

        Main.Log?.Log("[传说地点] 已创建独立商店，并挂到安妮维亚的对话（离开世界之伤）");
    }

    /// <summary>往「传说地点」商店里加商品（库存固定）。</summary>
    internal static void AddItem(string itemGuid, int count) {
        SharedVendorTableConfigurator
            .For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(TableGuid))
            .AddLootItemsPackFixed(count, new LootItem {
                m_Type = LootItemType.Item,
                m_Item = BlueprintTool.GetRef<BlueprintItemReference>(itemGuid),
            })
            .Configure(false);
    }
}
