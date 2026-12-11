#if QQYX_3R_112
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion;

internal static class BeltOfBattle {
    internal const string ItemGuid="b5fd715674044d1087465cabf49572fb";
    internal const string AbilityGuid="2c06050371e94a33848d2cb55cef5223";
    private const string EnchantmentGuid="459697b250954020aa69690568bbccd1";
    private const string WoljifTableGuid="a8c181f20ae888b4aa7227c2903207e4";
    internal const int Price=12000, DailyUses=1, InitiativeBonus=2;
    private static bool Ready;

    internal static void Configure() {
        if(Ready)return;
        var stock=BlueprintTool.Get<BlueprintItemEquipmentBelt>(ItemEquipmentBeltRefs.BeltOfAlacrityItem.ToString());
        var title=PsionClass.L("BeltOfBattle.Name","Belt of Battle","战斗腰带");
        var detail=PsionClass.L("BeltOfBattle.Description",
            "While equipped, this belt grants a +2 competence bonus on initiative checks. Once per rest, activate it mentally as a swift action during your own turn in turn-based combat to gain an extra full-round action. It does not grant another swift action.",
            "装备时，你的先攻检定获得 +2 表现加值。每次休息后可使用一次：在回合制战斗中，于自己的回合以迅捷动作在心中激活腰带，获得一个额外整轮动作。此效果不提供额外迅捷动作。");

        AbilityConfigurator.New("QqyxBeltOfBattleAbility",AbilityGuid)
            .SetDisplayName(title).SetDescription(detail).SetIcon(stock.Icon)
            .SetType(AbilityType.Supernatural).SetRange(AbilityRange.Personal)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Swift)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new QqyxBeltOfBattleRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[]{new QqyxBeltOfBattleGrant()} } })
            .Configure();

        var enchant=EquipmentEnchantmentConfigurator.New("QqyxBeltOfBattleInitiative",EnchantmentGuid)
            .AddComponent(new AddStatBonusEquipment {
                name="$BeltOfBattle$Initiative",Stat=StatType.Initiative,
                Descriptor=ModifierDescriptor.Competence,Value=InitiativeBonus,
            }).Configure();

        var item=ItemEquipmentBeltConfigurator.New("QqyxBeltOfBattleItem",ItemGuid)
            .SetDisplayNameText(title).SetDescriptionText(detail).SetIcon(stock.Icon)
            .SetCost(Price).SetWeight(0f).SetCasterLevel(9)
            .SetAbility(AbilityGuid).SetSpendCharges(true).SetCharges(DailyUses).SetRestoreChargesOnRest(true)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>())
            .AddComponent(new CustomItemAbilityActionType {
                name="$BeltOfBattle$Swift",m_ActionType=UnitCommand.CommandType.Swift,
            });
        if(stock.EquipmentEntity!=null)
            item.SetEquipmentEntity(stock.EquipmentEntity.ToReference<KingmakerEquipmentEntityReference>());
        item.Configure();

        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(WoljifTableGuid))
            .AddComponent(new LootItemsPackFixed {
                name="$Vendor$Woljif$BeltOfBattle",
                m_Item=new LootItem { m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(ItemGuid) },
                m_Count=1,
            }).Configure();
        Ready=true;
    }
}

public sealed class QqyxBeltOfBattleRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ability?.SourceItem?.Blueprint?.AssetGuid.ToString()==BeltOfBattle.ItemGuid &&
        TurnActionCredit.CanGrant(ability.Caster?.Unit);

    public string GetAbilityRestrictionUIText()=>PsionClass.Text(
        "Activate on your own unmounted turn when no other extra action is already in use.",
        "请在自己未骑乘的回合中使用；须先用完已经获得的额外动作。");
}

public sealed class QqyxBeltOfBattleGrant : ContextAction {
    public override string GetCaption()=> "Grant one extra full-round action in the existing native turn";
    public override void RunAction()=>TurnActionCredit.Grant(Context?.MaybeCaster,TurnActionCredit.Kind.FullRound);
}
#endif

