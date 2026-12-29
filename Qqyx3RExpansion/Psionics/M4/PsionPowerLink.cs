using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Loot;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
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
    internal const string BindingId = "c146a01c0b15444a9bc93ca43a78af0d";
    private static BlueprintFeature binding;

    internal static void SyncBindingCost(UnitEntityData unit, int implants) {
        if (binding == null || unit == null || unit.PreviewOf != null || unit.IsDisposingNow
            || unit.Stats?.HitPoints is not { } hp) return;
        int cost = PsionicManifesting.ImplantHealthCost(implants);
        var source = unit.Descriptor.GetFact(binding);
        if (source == null) {
            if (cost == 0) return;
            source = unit.Descriptor.AddFact(binding, null, null);
            if (source == null) return;
        }

        // Racial modifiers are included in the engine's PermanentValue. Use a
        // named, non-dispellable fact as the source and reconcile the one modifier
        // instead of changing base HP or adding damage across any save/load.
        var old = hp.Modifiers.Where(m => ReferenceEquals(m.Source, source)
            && m.ModDescriptor == ModifierDescriptor.Racial).ToArray();
        if (old.Length == 1 && cost != 0) {
            if (old[0].ModValue != cost) {
                old[0].ModValue = cost;
                hp.UpdateValue();
            }
            return;
        }
        foreach (var modifier in old) modifier.Remove();
        if (cost != 0) hp.AddModifier(cost, source, ModifierDescriptor.Racial);
    }

    internal static void Configure() {
        binding = FeatureConfigurator.New("QqyxQuoriPowerLinkBindingCost", BindingId)
            .SkipAddToSelections()
            .SetDisplayName(PsionClass.L("PowerLink.Binding.Name", "Power Link binding", "梦晶绑定"))
            .SetDescription(PsionClass.L("PowerLink.Binding.Desc",
                "Permanently lose 1 maximum HP for each implanted Power Link shard.",
                "每植入一颗梦晶，永久失去 1 点最大生命值。"))
            .SetHideInUI()
            .Configure();
        Item = ItemConfigurator.New("QqyxQuoriPowerLinkShard", ItemId)
            .SetDisplayNameText(PsionClass.L("PowerLink.Name","Power Link (Quori Embedded Shard)","梦族植入晶体：能量纽带"))
            .SetDescriptionText(PsionClass.L("PowerLink.Description",
                "A kalashtar can implant this shard from the Psionics panel outside combat. Each implanted shard permanently reduces maximum HP by 1 and cannot be removed. You can have at most one implant per manifester level (ML), not counting the temporary boost from Overchannel. You may activate all implanted shards with uses remaining together as a free action. Each shard can be used three times between rests and supplies up to 2 PP toward your next augmentation, even beyond the ML limit. These PP do not increase ML or your reserve and cannot pay the base cost or a metapsionic surcharge.",
                "半梦灵可在战斗外从灵能界面植入梦晶。每植入一颗，永久失去 1 点最大生命值。梦晶植入后无法移除。每 1 级显能者等级（ML）可植入一颗，超限显能临时提高的等级不计入。可以用一个自由动作同时激发任意数量的有剩余次数的梦晶。每颗在两次长休之间可用 3 次，为下一次增幅提供最多 2 PP，可超出 ML 限制，但不会增加 ML 或 PP 储备，也不能支付基础消耗或超能附加费用。"))
            .SetIcon(IconLoader.Load("Items/power_link.png") ?? IconLoader.Load(System.IO.Path.Combine("Psionics","icon_power_link.png"))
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
        ? PsionicManifesting.ImplantLimit(PsionClass.ManifestingLevel(unit)) : 0;

    internal static int RacialPP(UnitEntityData unit) => PsionKalashtarRace.IsKalashtar(unit)
        ? System.Math.Max(0, unit.Progression.CharacterLevel) : 0;

    internal static bool CanOperate(UnitEntityData unit) => unit != null && unit.IsInGame && unit.IsDirectlyControllable
        && !unit.State.IsUnconscious && PsionKalashtarRace.IsKalashtar(unit)
        && Game.Instance?.Player?.PartyAndPets.Contains(unit) == true;

    internal static int InPack(UnitEntityData unit) => Item != null && CanOperate(unit)
        ? Game.Instance.Player.Inventory?.Count(Item) ?? 0 : 0;

    internal static bool CanImplant(UnitEntityData unit) {
        if (Item == null || binding == null || !CanOperate(unit) || unit.IsInCombat || Game.Instance?.Player?.IsInCombat != false) return false;
        int count = unit.Get<UnitPartPsionicPool>()?.Implants ?? 0;
        return PsionicManifesting.CanImplantLink(count, Capacity(unit), unit.Stats.HitPoints.PermanentValue)
            && InPack(unit) > 0;
    }

    internal static bool Implant(UnitEntityData unit) {
        // Recheck at confirmation time before consuming the inventory item.
        if (!CanImplant(unit)) return false;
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
