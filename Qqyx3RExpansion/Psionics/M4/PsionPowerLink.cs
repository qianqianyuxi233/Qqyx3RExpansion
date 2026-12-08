using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Loot;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using System.Linq;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionPowerLink {
    internal const string ItemId = "2554f412aaa44e0ba9dda7a9eb655af9";
    private const string WoljifShop = "a8c181f20ae888b4aa7227c2903207e4";
    internal const int DailyUses = 3;
    internal static BlueprintItem Item { get; private set; }

    internal static void Configure() {
        Item = ItemConfigurator.New("QqyxQuoriPowerLinkShard", ItemId)
            .SetDisplayNameText(PsionClass.L("PowerLink.Name","Power Link (Quori Embedded Shard)","梦族植入晶体：能量纽带"))
            .SetDescriptionText(PsionClass.L("PowerLink.Description",
                "A kalashtar can implant this shard from the Psionics panel outside combat. Once implanted, the shard is permanently bound to that character. You can activate several shards together as a free action. Each activated shard supplies up to 2 PP toward your next augmentation, even beyond the ML limit. These PP do not increase ML or your reserve and cannot pay the base cost or a metapsionic surcharge. Each shard can be used three times between rests. You can activate at most 1 at 1 HD, 2 at 7 HD, 3 at 13 HD, and 4 at 20 HD. At most 8 PP can be supplied to a single augmentation.",
                "半梦灵可在战斗外通过灵能面板植入梦晶。植入后，它会永久绑定该角色。你可以用一个自由动作同时激活多枚。每枚为下一次增幅提供至多 2 PP，可超出 ML 限制；这些点数不会提高 ML 或增加 PP 储备，也不能支付基础消耗或超能附加费用。每枚梦晶在两次休息之间可用 3 次。总 HD 达到 1、7、13 和 20 时，最多可同时激活 1、2、3 和 4 枚；单次增幅最多获得 8 PP。"))
            .SetIcon(IconLoader.Load(System.IO.Path.Combine("Psionics","icon_power_link.png"))
                ?? BlueprintTool.Get<BlueprintItem>("a51ba2a93e7d49247a2e03d069d8d9cf").Icon)
            .SetCost(3000).SetWeight(1f).SetForceStackable().Configure();
        SharedVendorTableConfigurator.For(WoljifShop)
            .AddComponent(new LootItemsPackFixed {
                name = "$Vendor$Woljif$QqyxQuoriPowerLinkShard",
                m_Item = new LootItem { m_Type = LootItemType.Item,
                    m_Item = Item.ToReference<BlueprintItemReference>() },
                m_Count = 99,
            }).Configure();
    }

    internal static int Capacity(UnitEntityData unit) => PsionKalashtarRace.IsKalashtar(unit)
        ? PsionicManifesting.PowerLinkCapacityForHitDice(unit.Progression.CharacterLevel) : 0;

    internal static int RacialPP(UnitEntityData unit) => PsionKalashtarRace.IsKalashtar(unit)
        ? System.Math.Max(0, unit.Progression.CharacterLevel) : 0;

    internal static bool CanOperate(UnitEntityData unit) => unit != null && unit.IsInGame && unit.IsDirectlyControllable
        && !unit.State.IsUnconscious && PsionKalashtarRace.IsKalashtar(unit)
        && Game.Instance?.Player?.PartyAndPets.Contains(unit) == true;

    internal static int InPack(UnitEntityData unit) => Item != null && CanOperate(unit)
        ? Game.Instance.Player.Inventory?.Count(Item) ?? 0 : 0;

    internal static bool Implant(UnitEntityData unit) {
        if (Item == null || !CanOperate(unit) || unit.IsInCombat) return false;
        var pool = unit.Parts.Ensure<UnitPartPsionicPool>();
        var inventory = Game.Instance.Player.Inventory;
        if (inventory == null || inventory.Remove(Item,1,allowRemoveEquipped:false)!=1) return false;
        pool.AddLinkShard();
        return true;
    }
}

[TypeId("a55649ac43ca491aac279b6ca22f564e")]
public sealed class PsionKalashtarPoolGrant : UnitFactComponentDelegate, IOwnerGainLevelHandler, IUnitLevelUpHandler {
    public override void OnActivate() => Sync(true);
    public override void OnPostLoad() => Sync(false);
    public void HandleUnitGainLevel() => Sync(true);
    public void HandleUnitBeforeLevelUp(UnitEntityData unit) { }
    public void HandleUnitAfterLevelUp(UnitEntityData unit, LevelUpController controller) {
        if (ReferenceEquals(Owner,unit))
            Sync(controller.State.Mode!=LevelUpState.CharBuildMode.Respec);
    }

    private void Sync(bool credit) {
        var unit = Owner;
        if (unit == null || unit.PreviewOf != null || unit.IsDisposingNow
            || !PsionKalashtarRace.IsKalashtar(unit) || unit.Progression.CharacterLevel <= 0) return;
        var level = Game.Instance?.LevelUpController;
        if (level?.Unit == unit && level.State.Mode == LevelUpState.CharBuildMode.Respec) credit=false;
        unit.Parts.Ensure<UnitPartPsionicPool>().SyncKalashtarCapacity(credit);
    }
}
