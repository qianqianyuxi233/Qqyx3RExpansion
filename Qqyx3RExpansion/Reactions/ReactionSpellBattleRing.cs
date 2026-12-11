#if QQYX_3R_112
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Reactions;

internal static class ReactionSpellBattleRing {
    internal const string ItemGuid="844c90a4490e4b278e63138590616de8";
    internal const string CounterGuid="4ee8d9c748d948f3902ff4b4acb39e1e";
    private const string IconRingGuid="072ddfdddd30f3c428e18cb70b566493"; // Stock Chameleon Ring.
    private const string WoljifTableGuid="a8c181f20ae888b4aa7227c2903207e4";
    internal const int Price=9600, CasterLevel=14, DailyUses=1, TriggerRangeFeet=60;
    private static bool Ready;

    internal static bool IsCounter(AbilityData ability) =>
        ability?.Blueprint?.AssetGuid.ToString()==CounterGuid;

    // The reaction intercepts the actual pending spell rather than issuing a second cast.
    internal static bool TrySpend(AbilityData ability) =>
        IsCounter(ability) && ReactionCatalog.HasResources(ability) &&
        ability.SourceItem is { IsSpendCharges:true,Charges:>0 } source &&
        source.Blueprint.AssetGuid.ToString()==ItemGuid && source.SpendCharges(ability.Caster);

    internal static void Configure() {
        if(Ready)return;
        var icon=BlueprintTool.Get<BlueprintItemEquipmentRing>(IconRingGuid).Icon;
        var title=PsionClass.L("SpellBattleRing.Name","Ring of Spell-Battle","战法戒指");
        var detail=PsionClass.L("SpellBattleRing.Desc",
            "This ring detects spells cast within 60 feet. In turn-based combat, when an enemy within 60 feet starts casting a spell, you can attempt to counter it as an immediate action, as with Dispel Magic. The ring can be used once per rest, and an attempt spends its charge even if it fails.",
            "此戒指能感知 60 尺内施展的法术。在回合制战斗中，60 尺内的敌人即将施法时，你可以用一个直觉动作尝试反制，按解除魔法结算。每次休息后可使用 1 次，即使反制失败也会消耗次数。");

        AbilityConfigurator.New("QqyxSpellBattleRingCounter",CounterGuid)
            .SetDisplayName(title).SetDescription(detail)
            .SetIcon(icon).SetType(AbilityType.Supernatural).SetRange(AbilityRange.Personal)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Swift)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new ReactionAbilityProfile {
                Budget=ReactionActionBudget.Invoke,RequiresEquippedItem=true,UsesSwiftDebt=true,
                FixedTriggers=true,SupportedTriggers=ReactionTrigger.EnemySpell,
                FixedTriggerText=PsionClass.L("SpellBattleRing.Trigger","Before an enemy within 60 feet casts a spell","当 60 尺内的敌人即将施展法术时"),
            })
            .AddComponent(new QqyxSpellBattleRingTrigger())
            .Configure();

        ItemEquipmentRingConfigurator.New("QqyxSpellBattleRingItem",ItemGuid)
            .SetDisplayNameText(title).SetDescriptionText(detail).SetIcon(icon)
            .SetCost(Price).SetCasterLevel(CasterLevel)
            .SetAbility(CounterGuid).SetSpendCharges(true).SetCharges(DailyUses).SetRestoreChargesOnRest(true)
            .AddComponent(new CustomItemAbilityActionType {
                name="$SpellBattleRing$Swift",m_ActionType=UnitCommand.CommandType.Swift,
            })
            .Configure();

        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(WoljifTableGuid))
            .AddComponent(new LootItemsPackFixed {
                name="$Vendor$Woljif$SpellBattleRing",
                m_Item=new LootItem { m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(ItemGuid) },
                m_Count=1,
            }).Configure();
        Ready=true;
    }
}

public sealed class QqyxSpellBattleRingTrigger : BlueprintComponent,IReactionTriggerFilter {
    public bool MatchesReactionTrigger(UnitCommand command,UnitEntityData reactor,ReactionTrigger observed) {
        if(observed!=ReactionTrigger.EnemySpell || reactor==null || command is not UnitUseAbility cast ||
           cast.Executor?.IsEnemy(reactor)!=true || cast.Ability?.Blueprint?.Type!=AbilityType.Spell ||
           cast.Ability.SourceItem!=null || cast.Ability.SourceItemForTouch!=null)return false;
        var range=ReactionSpellBattleRing.TriggerRangeFeet.Feet().Meters;
        return (cast.Executor.Position-reactor.Position).sqrMagnitude<=range*range;
    }
}
#endif
