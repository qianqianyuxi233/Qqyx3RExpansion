using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker;
using HarmonyLib;
using UnityEngine;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Loot;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialGear {
    internal sealed record Grant(string Key,string Name,string Slot,string Move,MartialTrack Template);
    internal const int Price=3000;
    internal static readonly Grant[] Grants={
        new("crown","白鸦之冠","head","lead",MartialTrack.Warblade),
        new("ring","钢魂之戒","ring","dmEmerald",MartialTrack.Warblade),
        new("gloves","影手手套","gloves","shJaunt",MartialTrack.Swordsage),
        new("belt","石龙腰带","belt","sd-mountain-hammer",MartialTrack.Warblade),
        new("bracers","虎爪护腕","wrist","tigerWolfFang",MartialTrack.Warblade),
        new("vest","铁心马甲","shirt","ironWind",MartialTrack.Warblade),
        new("cloak","漠风之袍","shoulders","dw-brand",MartialTrack.Swordsage),
        new("amulet","虔心护符","neck","devotedCrusaderStrike",MartialTrack.Crusader),
        new("shoes","暮日之鞋","feet","sun-mighty",MartialTrack.Swordsage),
    };
    private static readonly Dictionary<string,Grant> ById=new(StringComparer.Ordinal);
    private static bool ready;
    internal static string ItemId(string key)=>NineSwordsContent.Id("gear."+key+".item");
    internal static int Initiator(UnitEntityData u)=>(u?.Descriptor.Progression.CharacterLevel ?? 0)/2;
    internal static int Initiator(UnitEntityData u,MechanicsContext c) {
        var id=c?.SourceAbility?.GetComponent<MartialGearRestriction>()?.ItemId;
        return id!=null && ById.TryGetValue(id,out var g) ? Initiator(u,School(g)) : Initiator(u);
    }
    private static int Initiator(UnitEntityData u,string school)=>
        Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>()
            .Where(t=>NineSwordsIndex.HasFlow(t,school) && MartialSourceDispatch.ClassLevel(u,t)>0)
            .Select(t=>MartialSourceDispatch.Initiator(u,t)).DefaultIfEmpty(Initiator(u)).Max();
    internal static bool IsGear(MechanicsContext c)=>c?.SourceAbility?.GetComponent<MartialGearRestriction>()!=null;
    private static string School(Grant g)=>NineSwordsIndex.Canonical(WhiteRaven.Find(g.Move)?.Flow);
    private static readonly Dictionary<string,WhiteRavenMove[]> Choices=new(StringComparer.Ordinal);
    internal static bool Eligible(UnitEntityData u,WhiteRavenMove m) {
        if(u==null || m==null || m.Rank>3 || m.Stance || m.Reactive || m.AutoTriggered ||
            m.Rank>MartialGearAttunementPolicy.MaximumRank(Initiator(u,NineSwordsIndex.Canonical(m.Flow))) || !NineSwordsContent.LearningAllowed(u,m.Key))return false;
        return m.Prerequisite<=0 || MartialTrainingFeats.Known(u.Descriptor).Distinct(StringComparer.Ordinal)
            .Count(k=>k!=m.Key && WhiteRaven.Find(k) is {} known &&
                NineSwordsIndex.Canonical(known.Flow)==NineSwordsIndex.Canonical(m.Flow))>=m.Prerequisite;
    }

    internal static void Configure(){
        if(ready)return;
        foreach(var g in Grants) {
            var first=WhiteRaven.Find(g.Move)?.For(g.Template);
            if(first==null)throw new InvalidOperationException("Missing gear icon source "+g.Move);
            var itemIcon=IconLoader.Load("Items/nineswords_"+g.Key+".png")??first.Icon;
            string itemId=ItemId(g.Key), abilityId=NineSwordsContent.Id("gear."+g.Key+".use");
            var title=WhiteRaven.L("gear."+g.Key+".name",g.Name+"（新手）");
            var desc=WhiteRaven.L("gear."+g.Key+".desc",
                "装备后，在九剑「奇物同调」界面选择一个符合前置的本派 1–3 环招式。保持佩戴 24 个游戏小时完成同调；卸下或更换招式需重新同调。每场战斗可用一次，不进入武道家职业的已知与备招栏。");
            var options=WhiteRaven.Moves.Where(m=>!m.Stance && !m.Reactive && !m.AutoTriggered && m.Rank<=3 &&
                    NineSwordsIndex.Canonical(m.Flow)==School(g))
                .Select(m=>(move:m,stock:m.For(g.Template)??Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>().Select(t=>m.For(t)).FirstOrDefault(a=>a!=null)))
                .Where(x=>x.stock!=null).OrderBy(x=>x.move.Rank).ThenBy(x=>x.move.Name,StringComparer.Ordinal).ToArray();
            Choices[itemId]=options.Select(opt=>opt.move).ToArray();
            var variants=new List<BlueprintAbilityReference>();
            foreach(var (move,stock) in options){
                var child=AbilityConfigurator.New("QqyxMartialGear."+g.Key+"."+move.Key,NineSwordsContent.Id("gear."+g.Key+".variant."+move.Key))
                    .SetDisplayName(WhiteRaven.L("gear."+g.Key+".action."+move.Key,move.Name+"（"+g.Name+"）"))
                    .SetDescription(WhiteRaven.L("gear."+g.Key+".variant."+move.Key,move.Text))
                    .SetIcon(stock.Icon).SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(stock.ActionType).SetRange(stock.Range)
                    .SetCanTargetEnemies(stock.CanTargetEnemies).SetCanTargetFriends(stock.CanTargetFriends)
                    .SetCanTargetPoint(stock.CanTargetPoint).SetCanTargetSelf(stock.CanTargetSelf)
                    .SetIsFullRoundAction(stock.IsFullRoundAction).SetParent(abilityId).OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
                    .AddComponent(new MartialGearRestriction{ItemId=itemId,Move=move.Key});
                if(stock.GetComponent<NineSwordsCustomTarget>() is {} t)
                    child.AddComponent(new NineSwordsCustomTarget{Key=t.Key,RequiresEnemy=t.RequiresEnemy,Melee=t.Melee});
                if(stock.GetComponent<WhiteRavenTarget>() is {} w)
                    child.AddComponent(new WhiteRavenTarget{Key=w.Key});
                if(NineSwordsAreaPreview.For(move.Key) is {} area) child.AddComponent(area);
                if(stock.GetComponent<WhiteRavenChargeDelivery>() is {} charge)
                    child.AddComponent(new WhiteRavenChargeDelivery{Key=charge.Key,SourceTrack=charge.SourceTrack,GearItemId=itemId});
                else child.AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new MartialGearActivate{ItemId=itemId,Move=move.Key}}}});
                var bp=child.Configure();
                MartialAnimations.Register(bp,move);
                variants.Add(bp.ToReference<BlueprintAbilityReference>());
            }
            if(variants.Count==0)throw new InvalidOperationException("No novice gear maneuvers for "+g.Key);
            AbilityConfigurator.New("QqyxMartialGear."+g.Key+".Use",abilityId)
                .SetDisplayName(title).SetDescription(desc).SetIcon(itemIcon).SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetRange(AbilityRange.Personal)
                .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
                .AddComponent(new AbilityVariants{m_Variants=variants.ToArray()}).Configure();

            var action=new CustomItemAbilityActionType{name="$QqyxMartialGear$"+g.Key,m_ActionType=UnitCommand.CommandType.Standard};
            var id="QqyxMartialGear."+g.Key;
            switch(g.Slot){
                case "head": ItemEquipmentHeadConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "ring": ItemEquipmentRingConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "gloves": ItemEquipmentGlovesConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "belt": ItemEquipmentBeltConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "wrist": ItemEquipmentWristConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "shirt": ItemEquipmentShirtConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "shoulders": ItemEquipmentShouldersConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "neck": ItemEquipmentNeckConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                case "feet": ItemEquipmentFeetConfigurator.New(id,itemId).SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(itemIcon).SetCost(Price).SetAbility(abilityId).AddComponent(action).Configure();break;
                default: throw new InvalidOperationException("Unknown Martial Gear slot "+g.Slot);
            }
            SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>("a8c181f20ae888b4aa7227c2903207e4"))
                .AddComponent(new LootItemsPackFixed {
                    name="$Vendor$Woljif$NineSwordsGear$"+g.Key,
                    m_Item=new LootItem{m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(itemId)},
                    m_Count=1,
                }).Configure();
            ById.Add(itemId,g);
        }
        ready=true;
        Main.Log?.Log("[NineSwords] Martial gear: "+ById.Count+" novice item sources.");
    }

    private static bool Equipped(UnitEntityData u,ItemEntity i,string guid) =>
        i?.Blueprint?.AssetGuid.ToString()==guid && i.HoldingSlot is {} slot &&
        ReferenceEquals(slot.Owner,u.Descriptor) && ReferenceEquals(slot.MaybeItem,i) &&
        u.Body?.CurrentEquipmentSlots?.Contains(slot)==true && i.Ability is {Active:true};
    private static bool PhysicalItemSpent(UnitEntityData u,ItemEntity i){
        if(u.Get<MartialGearSpent>()?.HasItem(i.UniqueId)==true)return true;
        return Game.Instance.Player.PartyAndPets.Any(a=>a!=u && a.Get<MartialGearSpent>()?.HasItem(i.UniqueId)==true);
    }
    private static ItemEntity Source(AbilityData a)=>a?.SourceItem??a?.ConvertedFrom?.SourceItem;
    private static TimeSpan Now=>Game.Instance?.Player?.GameTime??TimeSpan.Zero;
    internal static bool IsLoading=>Game.Instance?.IsLoadingSave != false;
    private static IEnumerable<ItemEntity> EquippedGear(UnitEntityData u) =>
        (u?.Body?.CurrentEquipmentSlots?.AsEnumerable()??Enumerable.Empty<ItemSlot>())
        .Select(s=>s.MaybeItem).Where(i=>i!=null && ById.ContainsKey(i.Blueprint.AssetGuid.ToString()));
    internal static bool HasGear(UnitEntityData u)=>EquippedGear(u).Any();
    internal static bool CanUse(AbilityData a,string guid,string key){
        var u=a?.Caster?.Unit;var item=Source(a);
        return u?.IsInCombat==true && u.State.CanAct && u.IsDirectlyControllable &&
            Equipped(u,item,guid) && WhiteRaven.Find(key) is {} move && Eligible(u,move) &&
            u.Get<MartialGearSpent>()?.IsReady(item.UniqueId,key,Now)==true && NineSwordsContent.Available(u,key) &&
            u.Get<MartialGearSpent>()?.HasKind(guid)!=true && !PhysicalItemSpent(u,item);
    }
    internal static bool Pay(AbilityExecutionContext c,string guid,string key) =>
        CanUse(c?.Ability,guid,key) && c.MaybeCaster.Ensure<MartialGearSpent>().Pay(guid,Source(c.Ability).UniqueId);
    internal static void Use(AbilityExecutionContext c,string guid,string key,TargetWrapper target){
        var u=c?.MaybeCaster;
        if(!WhiteRavenRules.CanResolveManeuver(u,key,target) || !Pay(c,guid,key))return;
        WhiteRavenRules.ResolvePaidManeuver(u,key,target,c);
    }

    private static string panelUnit, selection;
    private static Vector2 scroll;
    private static Rect window=new(220,170,540,480);
    internal static void TogglePanel(UnitEntityData u){
        if(!HasGear(u))return;
        panelUnit=panelUnit==u.UniqueId?null:u.UniqueId;
        selection=null;scroll=Vector2.zero;
    }
    internal static void DrawWindow(UnitEntityData u){
        if(u==null || panelUnit!=u.UniqueId || !HasGear(u))return;
        window=GUILayout.Window(0x35788,window,_=>DrawPanel(u),"九剑 · 奇物同调");
    }
    private static void DrawPanel(UnitEntityData u){
        if(GUILayout.Button("关闭")){panelUnit=null;return;}
        GUILayout.Label("战斗外选招并连续佩戴 24 游戏小时；换招或卸下都要重新同调。");
        var items=EquippedGear(u).ToArray();
        foreach(var item in items){
            var guid=item.Blueprint.AssetGuid.ToString();
            if(GUILayout.Button(ById[guid].Name))selection=item.UniqueId;
        }
        var active=items.FirstOrDefault(i=>i.UniqueId==selection)??items.FirstOrDefault();
        if(active!=null) {
            var guid=active.Blueprint.AssetGuid.ToString();
            var gear=ById[guid];
            var saved=u.Get<MartialGearSpent>()?.Current(active.UniqueId);
            GUILayout.Label("有效武道家等级 "+Initiator(u,School(gear))+" · 当前："+(WhiteRaven.Find(saved?.Move)?.Name??"未选择"));
            if(saved!=null)GUILayout.Label(saved.ReadyAt>Now?
                "还需 "+Math.Ceiling((saved.ReadyAt-Now).TotalHours)+" 游戏小时" : "同调完成");
            scroll=GUILayout.BeginScrollView(scroll,GUILayout.ExpandHeight(true));
            bool was=GUI.enabled;
            foreach(var m in Choices[guid]){
                GUI.enabled=was && !u.IsInCombat && Game.Instance?.Player?.IsInCombat==false && !IsLoading &&
                    Eligible(u,m) && saved?.Move!=m.Key;
                if(GUILayout.Button(m.Rank+" 环 · "+m.Name+"（同派前置 "+m.Prerequisite+"）"))
                    u.Ensure<MartialGearSpent>().Select(active.UniqueId,m.Key,Now);
                GUILayout.Label(m.Text);
            }
            GUI.enabled=was;
            GUILayout.EndScrollView();
        }
        GUI.DragWindow(new Rect(0,0,10000,22));
    }

    // Native items otherwise impose the parent item action type on each variant.
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetDefaultActionType))]
    private static class GearVariantAction {
        private static void Postfix(AbilityData __instance,ref UnitCommand.CommandType __result) {
            if(__instance.Blueprint?.GetComponent<MartialGearRestriction>()!=null)
                __result=__instance.Blueprint.ActionType;
        }
    }
}

[TypeId("2197fb8d355c40268b7b73df4146c901")]
public sealed class MartialGearRestriction: BlueprintComponent,IAbilityRestriction {
    public string ItemId,Move;
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>MartialGear.CanUse(ability,ItemId,Move);
    public string GetAbilityRestrictionUIText()=>"需佩戴对应奇物、满足前置并完成同调；处于战斗中且本场尚未使用。";
}
[TypeId("2197fb8d355c40268b7b73df4146c902")]
public sealed class MartialGearActivate: ContextAction {
    public string ItemId,Move;
    public override string GetCaption()=>"Resolve equipment-granted Nine Swords maneuver";
    public override void RunAction()=>MartialGear.Use(Context as AbilityExecutionContext,ItemId,Move,Target);
}
[TypeId("2197fb8d355c40268b7b73df4146c903")]
public sealed class MartialGearSpent: UnitPart,IUnitCombatHandler,IUnitEquipmentHandler {
    [JsonProperty] private List<string> kinds=new();
    [JsonProperty] private List<string> items=new();
    [JsonProperty] private Dictionary<string,Attuned> tuned=new(StringComparer.Ordinal);
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class Attuned {
        [JsonProperty] internal string Move;
        [JsonProperty] internal TimeSpan ReadyAt;
    }
    internal Attuned Current(string uid)=>uid!=null && tuned?.TryGetValue(uid,out var state)==true ? state : null;
    internal bool IsReady(string uid,string move,TimeSpan now)=>Current(uid) is {} state && MartialGearAttunementPolicy.Ready(state.Move,move,state.ReadyAt,now);
    internal void Select(string uid,string move,TimeSpan now){
        if(string.IsNullOrEmpty(uid)||!MartialGearAttunementPolicy.StartTimer(Current(uid)?.Move,move))return;
        (tuned??=new())[uid]=new Attuned{Move=move,ReadyAt=MartialGearAttunementPolicy.Deadline(now)};
    }
    internal bool HasKind(string guid)=>kinds?.Contains(guid)==true;
    internal bool HasItem(string uid)=>items?.Contains(uid)==true;
    internal bool Pay(string guid,string uid){
        if(string.IsNullOrEmpty(uid)||HasKind(guid)||HasItem(uid))return false;
        (kinds??=new()).Add(guid);
        (items??=new()).Add(uid);
        return true;
    }
    public void HandleEquipmentSlotUpdated(ItemSlot slot,ItemEntity previousItem){
        if(MartialGear.IsLoading || !ReferenceEquals(slot?.Owner,Owner?.Descriptor) ||
            previousItem?.UniqueId is not {} uid || ReferenceEquals(previousItem,slot.MaybeItem))return;
        tuned?.Remove(uid);
    }
    public void HandleUnitJoinCombat(UnitEntityData unit){}
    public void HandleUnitLeaveCombat(UnitEntityData unit){
        if(unit!=Owner)return;
        kinds?.Clear();items?.Clear();
    }
}
