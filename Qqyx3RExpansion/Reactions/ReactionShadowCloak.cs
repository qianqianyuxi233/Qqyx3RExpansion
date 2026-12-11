#if QQYX_3R_112
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Controllers;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Kingmaker.View;
using Qqyx3RExpansion.Psionics;
using UnityEngine;

namespace Qqyx3RExpansion.Reactions;

internal static class ReactionShadowCloak {
    internal const string ItemGuid="5d789793e89f4dc1ac2389ef4730111a";
    internal const string AbilityGuid="30b623f88d6b411e8cf1119dfb78802d";
    private const string EnchantmentGuid="5767747c9d7f460b8aeec9786eac786d";
    private const string WoljifTableGuid="a8c181f20ae888b4aa7227c2903207e4";
    internal const int RangeFeet=15, ChargesPerRest=3, Price=5500, CasterLevel=12;
    private static bool Ready;

    internal static void Configure() {
        if(Ready)return;
        var stock=BlueprintTool.Get<BlueprintItemEquipmentShoulders>(ItemEquipmentShouldersRefs.CloakOfShadows.ToString());
        var name=PsionClass.L("ShadowCloak.Name","Shadow Cloak","阴影斗篷");
        var description=PsionClass.L("ShadowCloak.Desc",
            "While equipped, this cloak grants a +1 deflection bonus to AC. When you are about to be attacked, you can teleport up to 15 feet to an unoccupied point as an immediate action. This movement does not provoke attacks of opportunity. The cloak can be used three times before resting.",
            "穿戴时，你的 AC 获得 +1 偏斜加值。即将受到攻击时，你可以一个即时动作传送到 15 尺内未被占据的位置。这次传送不会引发借机攻击。每次休息前最多使用 3 次。");
        AbilityConfigurator.New("QqyxShadowCloakReaction",AbilityGuid)
            .SetDisplayName(name).SetDescription(description).SetIcon(stock.Icon)
            .SetType(AbilityType.Supernatural).SetRange(AbilityRange.Custom)
            .SetCustomRange(RangeFeet.Feet()).SetCanTargetPoint(true)
            .SetCanTargetSelf(false).SetCanTargetFriends(false).SetCanTargetEnemies(false)
            .SetActionType(UnitCommand.CommandType.Swift).OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new ReactionAbilityProfile {
                Budget=ReactionActionBudget.Invoke,RequiresEquippedItem=true,UsesSwiftDebt=true,
                FixedTriggers=true,SupportedTriggers=ReactionTrigger.TargetedAttack,
                FixedTriggerText=PsionClass.L("ShadowCloak.Trigger","Before an enemy attack against the wearer","当佩戴者即将受到攻击时"),
                GroundTargetOnly=true,
                TargetingText=PsionClass.L("ShadowCloak.Target","Choose a usable ground position within 15 feet.","在地图上选择 15 尺内可以站立的地面。"),
            })
            .AddComponent(new QqyxShadowCloakDestination())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[]{new QqyxShadowCloakTeleport()} } })
            .Configure();

        var enchant=EquipmentEnchantmentConfigurator.New("QqyxShadowCloakDeflection",EnchantmentGuid)
            .AddComponent(new AddStatBonusEquipment {
                name="$ShadowCloak$Deflection",Stat=StatType.AC,Descriptor=ModifierDescriptor.Deflection,Value=1
            })
            .Configure();

        var item=ItemEquipmentShouldersConfigurator.New("QqyxShadowCloakItem",ItemGuid)
            .SetDisplayNameText(name).SetDescriptionText(description).SetIcon(stock.Icon)
            .SetCost(Price).SetWeight(1f).SetCasterLevel(CasterLevel)
            .SetAbility(AbilityGuid).SetSpendCharges(true).SetCharges(ChargesPerRest).SetRestoreChargesOnRest(true)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>())
            .AddComponent(new CustomItemAbilityActionType {
                name="$ShadowCloak$Swift",m_ActionType=UnitCommand.CommandType.Swift,
            });
        if(stock.EquipmentEntity!=null)
            item.SetEquipmentEntity(stock.EquipmentEntity.ToReference<KingmakerEquipmentEntityReference>());
        item.Configure();

        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(WoljifTableGuid))
            .AddComponent(new LootItemsPackFixed {
                name="$Vendor$Woljif$ShadowCloak",
                m_Item=new LootItem { m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(ItemGuid) },
                m_Count=1,
            }).Configure();
        Ready=true;
    }
}

public sealed class QqyxShadowCloakDestination : BlueprintComponent,IAbilityTargetRestriction {
    internal static bool WithinRange(float distanceSquared,float maxMeters)=>
        distanceSquared>0.0025f && distanceSquared<=maxMeters*maxMeters;
    internal static UnitEntityData SaddlePartner(UnitEntityData unit)=>unit.GetSaddledUnit()??unit.GetRider();
    internal static bool Valid(UnitEntityData caster,TargetWrapper target) {
        if(caster?.View==null || target==null || target.IsUnit || Game.Instance?.State==null)return false;
        var origin=caster.Position;
        var point=target.Point;
        float range=ReactionShadowCloak.RangeFeet.Feet().Meters;
        float distance=(point-origin).sqrMagnitude;
        if(!WithinRange(distance,range) ||
           !ValidGround(target))return false;

        var saddle=SaddlePartner(caster);
        var saddlePoint=saddle==null?point:saddle.Position+point-origin;
        if(saddle!=null && (saddle.View==null || !ValidGround(new TargetWrapper(saddlePoint))))return false;
        foreach(var other in Game.Instance.State.Units) {
            if(other==null || other==caster || other==saddle || other.View==null || !other.IsInGame || other.State.IsDead)continue;
            if(Overlaps(point,caster.Corpulence,other) || (saddle!=null && Overlaps(saddlePoint,saddle.Corpulence,other)))return false;
        }
        return true;
    }

    private static bool ValidGround(TargetWrapper target)=>
        ObstacleAnalyzer.IsPointInsideNavMesh(target.Point) &&
        !FogOfWarController.IsInFogOfWar(target.Point) &&
        !AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(target);

    private static bool Overlaps(Vector3 point,float radius,UnitEntityData unit)=>
        (point-unit.Position).sqrMagnitude<(radius+unit.Corpulence)*(radius+unit.Corpulence);

    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>Valid(caster,target);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        ReactionSpells.L("Choose unoccupied ground within 15 feet.","请选择 15 尺内没有被占据的地面。");
}

public sealed class QqyxShadowCloakTeleport : ContextAction {
    public override string GetCaption()=>"Shadow Cloak: teleport without movement";
    public override void RunAction() {
        var unit=Context?.MaybeCaster;
        var destination=Target;
        if(!QqyxShadowCloakDestination.Valid(unit,destination))return;
        var saddle=QqyxShadowCloakDestination.SaddlePartner(unit);
        var point=destination.Point;
        if(saddle!=null)Relocate(saddle,saddle.Position+point-unit.Position);
        Relocate(unit,point);
    }

    private static void Relocate(UnitEntityData unit,Vector3 point) {
        // Same positional primitive as native Dimension Door, without its animation,
        // transitional immunity buff, movement spending, or a new turn.
        unit.View.StopMoving();
        unit.CombatState.PreventAttacksOfOpporunityNextFrame=true;
        unit.Position=point;
    }
}
#endif
