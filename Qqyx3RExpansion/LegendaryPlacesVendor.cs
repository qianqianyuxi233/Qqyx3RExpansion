using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Loot;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Parts;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 给 NPC 挂「传说地点」商店。
///
/// <para>
/// 为什么不用原版 <c>AddSharedVendor</c>：它带 <c>[DisallowMultipleComponent]</c>，
/// 只能有一个。如果玩家还装着 DragonChanges，它已经给 Anevia 挂了一个，
/// 我们再 Add 就会在配置阶段抛
/// <c>Failed merging components of type AddSharedVendor</c>，连带整个注册流程中断。
/// </para>
///
/// <para>
/// 这里用自定义组件做同样的事，但**兼容已有 vendor**：
/// <list type="bullet">
/// <item>NPC 还没有共享表 → 直接 <c>SetSharedInventory(我们的表)</c>；</item>
/// <item>NPC 已有共享表（DragonChanges 的）→ <c>AddLoot(我们的表)</c> 把商品追加进去，
/// 至少保证我们的商品能买到，不覆盖对方。</item>
/// </list>
/// </para>
/// </summary>
[TypeId("0f1e2d3c4b5a46978899aabbccddeeff")]
public class AddLegendaryPlacesVendor : UnitFactComponentDelegate, IUnitSpawnHandler {

    [SerializeField]
    public BlueprintSharedVendorTableReference m_Table;

    public BlueprintSharedVendorTable Table {
        get { return m_Table == null ? null : m_Table.Get(); }
    }

    public void HandleUnitSpawned(UnitEntityData unit) {
        if (unit != base.Owner) {
            return;
        }

        var table = Table;
        if (table == null) {
            Main.Log?.Error("[传说地点] 商人表为空");
            return;
        }

        var vendor = unit.Ensure<UnitPartVendor>();
        if (vendor.SharedInventory != null) {
            // 已有别的 mod 的商店：追加商品，不覆盖
            vendor.AddLoot(table);
            Main.Log?.Log("[传说地点] " + unit.CharacterName + " 已有商店，已追加「传说地点」商品");
        } else {
            vendor.SetSharedInventory(table);
            Main.Log?.Log("[传说地点] 已把「传说地点」设为 " + unit.CharacterName + " 的商店");
        }
    }
}
