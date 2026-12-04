using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Loot;

namespace Qqyx3RExpansion;

/// <summary>
/// 「传说地点」的商品统一放进**沃尔吉夫（Woljif）的商店**。
///
/// <para>
/// 原本想做一个挂在 NPC 对话上的独立商店，但 Anevia 的 vendor 组件被 DragonChanges 占用，
/// 改挂希拉后测试仍然打不开（对话选项能出来，点了没反应）。
/// 用户决定放弃独立商店，直接把商品丢进沃尔吉夫已有的商店。
/// </para>
///
/// <para>
/// 沃尔吉夫的商店表：<c>Items/Vendors/WoljifShopTable</c>（<c>a8c181f2…</c>），
/// 原本就由 <see cref="NewItems"/> 用来挂新物品，所以这里直接复用同一个表。
/// </para>
/// </summary>
internal static class LegendaryPlacesShop {

    /// <summary>Items/Vendors/WoljifShopTable</summary>
    private const string WoljifShopTableGuid = "a8c181f20ae888b4aa7227c2903207e4";

    internal static void Configure() {
        Main.Log?.Log("[传说地点] 独立商店方案放弃，商品统一放进沃尔吉夫的商店");
    }

    /// <summary>往沃尔吉夫商店里加商品（库存固定）。</summary>
    internal static void AddItem(string itemGuid, int count) {
        SharedVendorTableConfigurator
            .For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(WoljifShopTableGuid))
            .AddLootItemsPackFixed(count, new LootItem {
                m_Type = LootItemType.Item,
                m_Item = BlueprintTool.GetRef<BlueprintItemReference>(itemGuid),
            })
            .Configure(false);
    }
}
