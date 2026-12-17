#if QQYX_3R_112
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Bardic3R;

internal static class BardVest {
    internal const string ItemGuid = "919db2605fb440cc884e080775bd5071";
    internal const string EquippedFeatureGuid = "919db2605fb440cc884e080775bd5073";
    private const string EnchantGuid = "919db2605fb440cc884e080775bd5072";
    private const string WoljifTableGuid = "a8c181f20ae888b4aa7227c2903207e4";
    internal const int PerformanceLevelBonus = 5;
    internal static BlueprintFeature EquippedFeature { get; private set; }
    private static bool ready;

    internal static void Configure() {
        if (ready) return;
        var donor = BlueprintTool.Get<BlueprintItemEquipmentShirt>(ItemEquipmentShirtRefs.GorgeousGlowingGarnetGarmentItem.ToString());
        var title = PsionClass.L("Bard3R.Vest.Name", "Vest of Legends", "史诗背心");
        var description = PsionClass.L("Bard3R.Vest.Description",
            "The wearer gains a +5 competence bonus on Persuasion checks. A bard wearing the vest counts as five bard levels higher when determining the effects of Inspire Courage, Fascinate, Inspire Greatness, and Inspire Heroics. This does not grant new performances or other class features. Caster level: 13.",
            "穿戴者的说服检定获得 +5 表现加值。吟游诗人穿戴后，在计算激发勇气、迷魂、激发卓越和激发英勇的效果时，视为吟游诗人等级高 5 级。这不会解锁新曲目，也不会获得其他职业能力。施法者等级：13。");
        var flavor = PsionClass.L("Bard3R.Vest.Flavor",
            "Adorned with buckles and gemstones, this silk vest is more elegant than showy. Its wearer's stories seem to carry a little more weight.",
            "这件丝质马甲饰有扣环和宝石，优雅而不浮夸。穿戴者讲起故事时，总能让听众再多留一会儿。");
        EquippedFeature = FeatureConfigurator.New("QqyxBardVestEquipped", EquippedFeatureGuid)
            .SetDisplayName(title).SetDescription(description).SetHideInUI(true)
            .SetHideInCharacterSheetAndLevelUp(true).Configure();
        var enchant = EquipmentEnchantmentConfigurator.New("QqyxBardVestEnchantment", EnchantGuid)
            .AddComponent(new AddStatBonusEquipment {
                name = "$Bard3R$Vest$Persuasion", Stat = StatType.SkillPersuasion,
                Descriptor = ModifierDescriptor.Competence, Value = 5,
            })
            .AddComponent(new AddUnitFactEquipment {
                name = "$Bard3R$Vest$Equipped",
                m_Blueprint = EquippedFeature.ToReference<BlueprintUnitFactReference>(),
            }).Configure();
        var item = ItemEquipmentShirtConfigurator.New("QqyxBardVestOfLegends", ItemGuid)
            .SetDisplayNameText(title).SetDescriptionText(description).SetFlavorText(flavor)
            .SetIcon(IconLoader.Load("Items/vest_of_legends.png") ?? IconLoader.Load("bard_vest_of_legends.png")).SetCost(16000).SetWeight(1f).SetCasterLevel(13)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>());
        if (donor?.EquipmentEntity != null)
            item.SetEquipmentEntity(donor.EquipmentEntity.ToReference<KingmakerEquipmentEntityReference>());
        item.Configure();
        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(WoljifTableGuid))
            .AddComponent(new LootItemsPackFixed {
                name = "$Vendor$Woljif$VestOfLegends",
                m_Item = new LootItem { m_Type = LootItemType.Item, m_Item = BlueprintTool.GetRef<BlueprintItemReference>(ItemGuid) },
                m_Count = 1,
            }).Configure();
        ready = true;
    }
}
#endif