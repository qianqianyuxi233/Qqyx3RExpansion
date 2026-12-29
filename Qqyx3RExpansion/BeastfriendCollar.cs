using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Controllers;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem;
using Kingmaker.Items;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion;

internal static class BeastfriendCollar {
    internal const string ItemGuid="9afd864a8be24203b46e1ea0d32af9c1";
    private const string FeatureGuid="9afd864a8be24203b46e1ea0d32af9c2";
    private const string EnchantGuid="9afd864a8be24203b46e1ea0d32af9c3";
    private const string AbilityGuid="9afd864a8be24203b46e1ea0d32af9c4";
    private const string Woljif="a8c181f20ae888b4aa7227c2903207e4";
    private static BlueprintFeature feature;
    internal static void Configure(){
        var icon=IconLoader.Load("beastfriend_collar.png")??BlueprintTool.Get<BlueprintItemEquipmentNeck>("209960f8d60e23a4c8e75d14e2261263").Icon;
        var name=LocalizationTool.CreateString("Qqyx.BeastfriendCollar.Name","伙伴项圈");
        var desc=LocalizationTool.CreateString("Qqyx.BeastfriendCollar.Description","佩戴者对自身施放的法术及类法术也对30尺内属于自己的永久伙伴生效（不包括灵能及临时召唤物）。效果只在施法时共享，之后离开范围不移除。佩戴者可以以迅捷动作与30尺内自己的伙伴交换位置，冷却时间5轮。");
        var swapText=LocalizationTool.CreateString("Qqyx.BeastfriendCollar.Swap.Desc","以迅捷动作与30尺内自己的永久伙伴交换位置。双方必须在场且未骑乘，落点必须有效；每5轮一次。");
        var ability=AbilityConfigurator.New("QqyxBeastfriendCollarSwap",AbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("Qqyx.BeastfriendCollar.Swap.Name","伙伴换位"))
            .SetDescription(swapText).SetIcon(icon).SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Custom).SetCustomRange(30.Feet())
            .SetCanTargetFriends(true).SetCanTargetSelf(false).SetCanTargetEnemies(false).SetCanTargetPoint(false)
            .SetActionType(UnitCommand.CommandType.Swift)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new BeastfriendSwapEffect()).Configure();
        feature=FeatureConfigurator.New("QqyxBeastfriendCollarFeature",FeatureGuid)
            .SetDisplayName(name).SetDescription(desc).SetIcon(icon)
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {AbilityGuid}).Configure();
        var enchant=EquipmentEnchantmentConfigurator.New("QqyxBeastfriendCollarEnchant",EnchantGuid)
            .AddComponent(new AddUnitFeatureEquipment{name="$Beastfriend$Feature",m_Feature=feature.ToReference<BlueprintFeatureReference>()}).Configure();
        ItemEquipmentNeckConfigurator.New("QqyxBeastfriendCollarItem",ItemGuid)
            .SetDisplayNameText(name).SetDescriptionText(desc).SetCost(17500).SetWeight(0f).SetIcon(icon)
            .SetEnchantments(enchant.ToReference<BlueprintEquipmentEnchantmentReference>())
            .AddComponent(new CustomItemAbilityActionType{name="$Beastfriend$Swift",m_ActionType=UnitCommand.CommandType.Swift}).Configure();
        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(Woljif))
            .AddComponent(new LootItemsPackFixed{name="$Vendor$Woljif$BeastfriendCollar",
                m_Item=new LootItem{m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(ItemGuid)},m_Count=1}).Configure();
    }
    internal static bool Wearing(UnitEntityData u)=>u!=null&&feature!=null&&u.Descriptor.HasFact(feature)&&u.Body.Neck.MaybeItem?.Blueprint.AssetGuid.ToString()==ItemGuid;
    internal static bool Legal(UnitEntityData owner,UnitEntityData pet){
        if(owner==null||pet==null||pet==owner||!owner.IsInGame||!pet.IsInGame||
            pet.IsSummoned()||pet.Master!=owner||pet.IsEnemy(owner)||pet.State.IsDead||pet.View==null||owner.View==null)return false;
        var part=pet.Get<UnitPartPet>();if(part==null||part.Type==PetType.Clone)return false;
        // Native permanent companions + exact PF APG eidolon identity. Other temporary
        // summons must never qualify merely because their faction or owner matches.
        if(part.Type!=PetType.AnimalCompanion&&part.Type!=PetType.MythicSkeletalChampion&&
            part.Type!=PetType.AzataHavocDragon&&part.Type!=PetType.NightHag&&(int)part.Type!=0x072E7603)return false;
        return owner.Pets.Any(p=>p.Entity==pet);
    }
    internal static bool InRange(UnitEntityData owner,UnitEntityData pet)=>owner.DistanceTo(pet)<=30.Feet().Meters+owner.Corpulence+pet.Corpulence;
    internal static bool CanShare(AbilityExecutionContext c,UnitEntityData owner,TargetWrapper target){
        var a=c?.Ability;
        return a!=null&&owner!=null&&Wearing(owner)&&target?.Unit==owner&&
            (a.TargetAnchor==AbilityTargetAnchor.Owner||c.ClickedTarget?.Unit==owner)&&
            !a.IsAOE&&!a.Blueprint.StickyTouch&&a.Blueprint.IsSpell&&a.Blueprint.EffectOnAlly!=AbilityEffectOnUnit.Harmful&&
            !PsionAzataPowers.IsPower(a);
    }
    // Native DoApplyEffect is the exact delivery function used by SharePersonalSpellsWithPets.
    // No spell-slot/charge/PP expenditure and no second cast. Native saving throw/SR/FX/events
    // remain in force. Exclude targets already shared by native at their actual reach.
    [HarmonyPatch(typeof(AbilityExecutionProcess),"DoApplyEffect")]
    private static class Share {
        private static void Postfix(AbilityExecutionContext context,TargetWrapper target,AbilityApplyEffect applyEffect){
            var caster=context?.MaybeCaster;
            if(!CanShare(context,caster,target)||applyEffect==null)return;
            foreach(var entity in caster.Pets.ToArray()){
                var pet=entity.Entity;
                if(!Legal(caster,pet)||!InRange(caster,pet))continue;
                if(caster.State.Features.SharePersonalSpellsWithPets&&context.Ability.TargetAnchor==AbilityTargetAnchor.Owner&&
                    caster.DistanceTo(pet)<=caster.Stats.ReachRange.Meters+caster.Corpulence+pet.Corpulence)continue;
                // Recursive delivery has a pet target, not the original caster, hence cannot re-share.
                try{AbilityExecutionProcess.DoApplyEffect(context,pet,applyEffect);}
                catch(Exception ex){Main.Log?.Warning("[Beastfriend] Native share: "+ex.Message);}
            }
        }
    }
    internal static bool SwapReady(UnitEntityData u){
        if(!Wearing(u)||Game.Instance==null)return false;
        long now=Game.Instance.TimeController.GameTime.Ticks;
        return (u.Get<BeastfriendCooldown>()?.Until??0)<=now
            &&(u.Body.Neck.MaybeItem.Get<BeastfriendItemCooldown>()?.Until??0)<=now;
    }
    internal static bool CanSwap(UnitEntityData u,UnitEntityData pet){
        if(!SwapReady(u)||!Legal(u,pet)||!InRange(u,pet)||u.State.IsUnconscious||pet.State.IsUnconscious||
            u.GetSaddledUnit()!=null||u.GetRider()!=null||pet.GetSaddledUnit()!=null||pet.GetRider()!=null)return false;
        if(!ObstacleAnalyzer.IsPointInsideNavMesh(u.Position)||!ObstacleAnalyzer.IsPointInsideNavMesh(pet.Position))return false;
        if(FogOfWarController.IsInFogOfWar(pet.Position)||FogOfWarController.IsInFogOfWar(u.Position))return false;
        foreach(var other in Game.Instance.State.Units){
            if(other==null||other==u||other==pet||!other.IsInGame||other.State.IsDead||other.View==null)continue;
            if(other.DistanceTo(pet.Position)<other.Corpulence+u.Corpulence||other.DistanceTo(u.Position)<other.Corpulence+pet.Corpulence)return false;
        }
        return true;
    }
    internal static void Swap(UnitEntityData owner,UnitEntityData pet){
        if(!CanSwap(owner,pet))return;
        var ownerPosition=owner.Position;var petPosition=pet.Position;
        try{
            pet.Commands.InterruptAll();
            owner.Translocate(petPosition,null);pet.Translocate(ownerPosition,null);
            long until=Game.Instance.TimeController.GameTime.Ticks+TimeSpan.FromSeconds(30).Ticks;
            owner.Ensure<BeastfriendCooldown>().Until=until;
            owner.Body.Neck.MaybeItem.Ensure<BeastfriendItemCooldown>().Until=until;
        }catch(Exception e){
            owner.Translocate(ownerPosition,null);pet.Translocate(petPosition,null);
            Main.Log?.Warning("[Beastfriend] Swap reverted: "+e.Message);
        }
    }
}
[TypeId("9afd864a8be24203b46e1ea0d32af9c5")]
public sealed class BeastfriendCooldown:UnitPart {
    [JsonProperty] internal long Until;
}
[TypeId("9afd864a8be24203b46e1ea0d32af9c7")]
public sealed class BeastfriendItemCooldown:EntityPart<ItemEntity> {
    [JsonProperty] internal long Until;
}
[TypeId("9afd864a8be24203b46e1ea0d32af9c6")]
public sealed class BeastfriendSwapEffect:AbilityApplyEffect,IAbilityTargetRestriction,IAbilityCasterRestriction {
    public bool IsCasterRestrictionPassed(UnitEntityData caster)=>BeastfriendCollar.SwapReady(caster);
    public string GetAbilityCasterRestrictionUIText()=> "伙伴换位尚未冷却或未佩戴伙伴项圈。";
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>BeastfriendCollar.CanSwap(caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>"请选择30尺内合法的永久伙伴。";
    public override void Apply(AbilityExecutionContext context,TargetWrapper target)=>BeastfriendCollar.Swap(context?.MaybeCaster,target?.Unit);
}
