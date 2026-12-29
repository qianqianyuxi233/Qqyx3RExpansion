using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Controllers.Rest;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

internal enum PsionSkinKind { Armor, Celestial, Fiend, Damping, Defender }

internal static class PsionSkins {
    private const string Prefix = "75b97ec6d76d4086ad2cd2353f9c";
    private const string WoljifShop = "a8c181f20ae888b4aa7227c2903207e4";
    private const int StockPerSkin = 6;
    private const string SlotEn = "\nImplant or remove this skin in the Psionics panel outside combat. Any party character can have one skin. This does not use an equipment slot.";
    private const string SlotZh = "\n任何队伍角色都能在战斗外通过灵能面板植入或褪下此灵皮。每个角色限植入一张，不占用装备栏。";

#if QQYX_3R_112
    private const UnitCommand.CommandType DampingAction = UnitCommand.CommandType.Swift;
    private const string DampingActivation = "Activate as an immediate action (swift on your turn)";
    private const string DampingActivationZh = "以直觉动作激活（自己回合内消耗迅捷动作）";
#else
    private const UnitCommand.CommandType DampingAction = UnitCommand.CommandType.Free;
    private const string DampingActivation = "Activate as a free action";
    private const string DampingActivationZh = "以自由动作激活";
#endif

    private sealed record Skin(PsionSkinKind Kind, string Name, string NameZh,
        string Details, string DetailsZh, string Icon, int Price, float Weight, int UsesPerRest, int Rounds,
        UnitCommand.CommandType Action);
    private static readonly Skin[] Catalog = {
        new(PsionSkinKind.Armor, "Skin of Ectoplasmic Armor", "星质护甲灵皮",
            "An argent sphere unfolds into a flexible suit of armor that hardens under blows. Use a standard action to extend or retract it, at will. While extended, gain a +8 armor bonus to AC (does not stack with other armor bonuses), maximum Dexterity bonus to AC +2, armor check penalty −6, and 25% arcane spell failure.",
            "柔软的银色星质遇到冲击就会硬化。以一个标准动作展开或收回，可随意使用。展开后获得 +8 AC 盔甲加值，不与其他盔甲加值叠加；AC 的最大敏捷加值为 +2，防具检定减值为 −6，奥术施法失败率为 25%。",
            "icon_skin_armor.png", 3000, 2, 0, 0, UnitCommand.CommandType.Standard),
        new(PsionSkinKind.Celestial, "Skin of the Celestial", "天界灵皮",
            "Activate as a swift action once per long rest for 7 rounds. Gain DR 5/magic, acid, cold and electricity resistance 10, and spell resistance 15. These defenses do not stack with their existing equivalents. The tabletop form also grants 60-foot darkvision, which has no combat effect in this game. Once during the form, arm Smite Evil before making a melee weapon attack. A hit against an evil target deals +10 weapon damage; a miss or wrong alignment still expends the smite.",
            "每次长休可用一次，以迅捷动作激活，持续 7 轮。获得伤害减免 5/魔法、强酸／寒冷／电击抗力各 10，以及法术抗力 15。同类防护取较高值。原规则同时给予 60 英尺黑暗视觉，在本游戏中无战斗效果。变身期间可预备一次破邪斩：下一次近战武器攻击命中邪恶生物时额外造成 10 点伤害；未命中或目标并非邪恶，也会消耗这次破邪斩。",
            "icon_skin_celestial.png", 6000, 2, 1, 7, UnitCommand.CommandType.Swift),
        new(PsionSkinKind.Fiend, "Skin of the Fiend", "炼狱外皮",
            "Activate as a swift action once per long rest for 15 rounds. Gain DR 5/magic, cold and fire resistance 10, and spell resistance 15. These defenses do not stack with their existing equivalents. The tabletop form also grants 60-foot darkvision, which has no combat effect in this game. Once during the form, arm Smite Good before making a melee weapon attack. A hit against a good target deals +10 weapon damage; a miss or wrong alignment still expends the smite.",
            "每次长休可用一次，以迅捷动作激活，持续 15 轮。获得伤害减免 5/魔法、寒冷／火焰抗力各 10，以及法术抗力 15。同类防护取较高值。原规则同时给予 60 英尺黑暗视觉，在本游戏中无战斗效果。变身期间可预备一次破善斩：下一次近战武器攻击命中善良生物时额外造成 10 点伤害；未命中或目标并非善良，也会消耗这次破善斩。",
            "icon_skin_fiend.png", 6000, 2, 1, 15, UnitCommand.CommandType.Swift),
        new(PsionSkinKind.Damping, "Skin of Power Damping", "抑能外皮",
            DampingActivation + " up to three times per long rest. For 1 round, recognizable effect dice of spells, spell-like abilities and psionic powers affecting you take their minimum values, whether harmful or beneficial. Other targets are unaffected. Attack rolls, saving throws and other checks are unchanged.",
            "每次长休可用三次，" + DampingActivationZh + "，持续 1 轮。在此期间，作用于穿戴者的法术、类法术和异能，其可识别的效果骰取最小值，无论有益或有害。其他目标照常结算；攻击、豁免和其他检定不变。",
            "icon_skin_damping.png", 10000, 2, 3, 1, DampingAction),
        new(PsionSkinKind.Defender, "Skin of the Defender", "防御者外皮",
            "A thick, barklike skin. While implanted, it grants a +4 enhancement bonus to natural armor (base natural armor counts as 0 if you have none). This effect is continuous and needs no activation.",
            "粗糙如树皮。植入期间持续给予 +4 天生护甲增强加值；没有天生护甲也能获得这一加值。不需要激活。",
            "icon_skin_defender.png", 32000, 2, 0, 0, UnitCommand.CommandType.Free),
    };

    private static readonly BlueprintItem[] Blueprints = new BlueprintItem[Catalog.Length];
    private static readonly BlueprintBuff[] Carriers = new BlueprintBuff[Catalog.Length];
    private static bool configured;

    internal static IReadOnlyList<BlueprintItem> Items => configured ? Blueprints : Array.Empty<BlueprintItem>();

    internal static void Configure() {
        if (configured) return;
        PsionSkinEffects.Configure();
        PsionSkinDamping.Configure();
        var shop = SharedVendorTableConfigurator.For(WoljifShop);
        foreach (var spec in Catalog) {
            int i = (int)spec.Kind;
            string key = "Skin." + spec.Kind;
            var icon = PsionPowers.RequireIcon(spec.Icon);
            var itemName = PsionClass.L(key + ".Name", spec.Name, spec.NameZh);
            var details = PsionClass.L(key + ".Description", spec.Details + SlotEn, spec.DetailsZh + SlotZh);
            var item = ItemConfigurator.New("QqyxPsionicSkin." + spec.Kind, Id(100 + i))
                .SetDisplayNameText(itemName).SetDescriptionText(details).SetIcon(IconLoader.Load("Items/" + spec.Icon) ?? icon)
                .SetCost(spec.Price).SetWeight(spec.Weight).SetForceStackable().Configure();
            Blueprints[i] = item;

            if (spec.Kind != PsionSkinKind.Defender) {
                string title = spec.Kind == PsionSkinKind.Armor ? "Extend / Retract " + spec.Name : "Activate " + spec.Name;
                string titleZh = spec.Kind == PsionSkinKind.Armor ? "展开／收回星质护甲" : "激活" + spec.NameZh;
                var ability = AbilityConfigurator.New("QqyxActivatePsionicSkin." + spec.Kind, Id(200 + i))
                    .SetDisplayName(PsionClass.L(key + ".Ability", title, titleZh)).SetDescription(details).SetIcon(icon)
                    .SetType(AbilityType.Supernatural).SetRange(AbilityRange.Personal).SetActionType(spec.Action)
                    .SetCanTargetSelf(true)
                    .AddComponent(new PsionSkinActivationRestriction { Kind = spec.Kind })
                    .AddComponent(PsionL4Attack.Run(new PsionSkinActivationAction { Kind = spec.Kind }));
#if QQYX_3R_112
                if (spec.Kind == PsionSkinKind.Damping) PsionSkinDampingReaction.ConfigureActivation(ability);
#endif
                var activation = ability.Configure();

                // A native, hidden equipment fact grants and removes the action-bar ability together.
                Carriers[i] = BuffConfigurator.New("QqyxImplantedPsionicSkin." + spec.Kind, Id(300 + i))
                    .SetDisplayName(itemName).SetDescription(details).SetIcon(icon)
                    .OnConfigure(bp => {
                        bp.m_Flags |= BlueprintBuff.Flags.HiddenInUi | BlueprintBuff.Flags.StayOnDeath;
                        bp.Stacking = StackingType.Ignore;
                    })
                    .AddComponent(new AddFacts { m_Facts = new[] { activation.ToReference<BlueprintUnitFactReference>() } })
                    .Configure();
            }
            shop.AddComponent(new LootItemsPackFixed {
                name = "$Vendor$Woljif$QqyxPsionicSkin$" + spec.Kind,
                m_Item = new LootItem { m_Type = LootItemType.Item, m_Item = item.ToReference<BlueprintItemReference>() },
                m_Count = StockPerSkin,
            });
        }
        shop.Configure();
        PatchPetRespec();
        PatchBackpackRest();
        configured = true;
    }

    private static void PatchPetRespec() {
        // Native respec replaces the old pet entity. Return its skin like native worn items.
        var target = AccessTools.DeclaredMethod(typeof(UnitHelper), "RespecOnCommit");
        var hook = AccessTools.DeclaredMethod(typeof(PsionSkins), nameof(ReturnRetiringPets));
        if (target == null || hook == null) throw new MissingMethodException("Could not identify pet replacement hook.");
        new Harmony("Qqyx3RExpansion.PsionicSkin.PetRespec").Patch(target, prefix: new HarmonyMethod(hook));
    }

    private static void PatchBackpackRest() {
        // The native long-rest interval also recharges items in the shared backpack.
        // Items in a skin socket are handled by that character's IUnitRestHandler.
        var target = AccessTools.DeclaredMethod(typeof(RestController), "ApplyRestInterval");
        var hook = AccessTools.DeclaredMethod(typeof(PsionSkins), nameof(RestoreBackpackAfterRest));
        if (target == null || hook == null) throw new MissingMethodException("Could not identify native backpack rest recharge.");
        new Harmony("Qqyx3RExpansion.PsionicSkin.Rest").Patch(target, postfix: new HarmonyMethod(hook));
    }

    private static void RestoreBackpackAfterRest() {
        var pack = Game.Instance?.Player?.Inventory;
        if (!configured || pack == null) return;
        foreach (var item in pack) RestoreCharges(item);
    }

    internal static void RestoreCharges(ItemEntity item) {
        if (RestUseLimit(item?.Blueprint) > 0 && item.Charges != 0)
            item.Charges = 0;
    }

    private static void ReturnRetiringPets(UnitEntityData[] petsToRemove) {
        if (!configured || petsToRemove == null) return;
        foreach (var pet in petsToRemove)
            if (pet != null && Equipped(pet) != null && !ReturnToPack(pet))
                Main.Log?.Log("[Psionics] Could not return a retiring pet's implanted skin.");
    }

    // Explicit pet detachment is a persistent change in the native relationship:
    // RemoveMaster removes both pet and companion parts. Ordinary area/party
    // transitions keep this relationship intact. Preview pets must never touch inventory.
    private static void ReturnDetachedPartyPet(UnitEntityData pet) {
        if (!configured || pet==null || pet.PreviewOf!=null || pet.IsDisposingNow ||
            pet.Master is not {} master || master.PreviewOf!=null ||
            Game.Instance?.Player?.PartyAndPets.Contains(master)!=true || Equipped(pet)==null) return;
        try {
            if(!ReturnToPack(pet)) Main.Log?.Error("[Psionics] Could not return the retiring pet's skin.");
        } catch(Exception e) { Main.Log?.Error("[Psionics] Returning pet skin failed: "+e); }
    }

    [HarmonyPatch(typeof(UnitEntityData),nameof(UnitEntityData.RemoveMaster))]
    private static class PetDetach {
        private static void Prefix(UnitEntityData __instance)=>ReturnDetachedPartyPet(__instance);
    }
    [HarmonyPatch(typeof(UnitEntityData),"OnMarkedForDestroy")]
    private static class PetDestroy {
        private static void Prefix(UnitEntityData __instance)=>ReturnDetachedPartyPet(__instance);
    }

    private static string Id(int suffix) => Prefix + suffix.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    internal static bool CanOperate(UnitEntityData unit) => configured && unit != null && unit.IsInGame
        && !unit.IsDisposingNow && unit.PreviewOf == null && unit.IsDirectlyControllable && !unit.State.IsUnconscious
        && Game.Instance?.Player?.PartyAndPets.Contains(unit) == true;

    internal static bool CanChange(UnitEntityData unit) => CanOperate(unit) && !unit.IsInCombat && !Game.Instance.Player.IsInCombat;
    private static int Index(BlueprintItem item) => !configured || item == null ? -1 : Array.IndexOf(Blueprints, item);
    internal static int RestUseLimit(BlueprintItem item) => Index(item) is var i && i >= 0 ? Catalog[i].UsesPerRest : 0;
    internal static BlueprintItem Equipped(UnitEntityData unit) => unit?.Parts.Get<UnitPartPsionicSkin>()?.Item?.Blueprint;
    internal static int InPack(UnitEntityData unit, BlueprintItem item) => CanOperate(unit) && Index(item) >= 0
        ? Game.Instance.Player.Inventory?.Count(item) ?? 0 : 0;

    internal static int UsesRemaining(UnitEntityData unit, BlueprintItem item) {
        var equipped = unit?.Parts.Get<UnitPartPsionicSkin>()?.Item;
        return equipped?.Blueprint == item && item != null
            ? PsionSkinCharges.Remaining(equipped.Charges, RestUseLimit(item)) : 0;
    }

    internal static bool Implant(UnitEntityData unit, BlueprintItem item) {
        int index = Index(item);
        if (index < 0 || !CanChange(unit) || Equipped(unit) != null) return false;
        var pack = Game.Instance.Player.Inventory;
        if (pack == null) return false;
        // Prefer the copy with most uses left. A partly used copy retains its own state when transferred.
        var source = pack.Where(x => x.Blueprint == item && x.HoldingSlot == null && x.Count > 0)
            .OrderByDescending(x => PsionSkinCharges.Remaining(x.Charges, Catalog[index].UsesPerRest)).FirstOrDefault();
        if (source == null) return false;
        var slot = unit.Parts.Ensure<UnitPartPsionicSkin>();
        var detached = pack.Remove(source, 1);
        try {
            slot.Put(detached);
            EnsureEquipmentFact(unit, index);
            return true;
        } catch (Exception ex) {
            ClearFacts(unit, index);
            pack.Add(slot.Take() ?? detached);
            Main.Log?.Log("[Psionics] Could not implant skin: " + ex);
            return false;
        }
    }

    internal static bool Remove(UnitEntityData unit) {
        return CanChange(unit) && ReturnToPack(unit);
    }

    private static bool ReturnToPack(UnitEntityData unit) {
        var slot = unit.Parts.Get<UnitPartPsionicSkin>();
        var pack = Game.Instance.Player.Inventory;
        var item = slot?.Item;
        int index = Index(item?.Blueprint);
        if (index < 0 || pack == null || !pack.IsPushEnable) return false;
        var detached = slot.Take();
        if (detached == null) return false;
        try { pack.Add(detached); }
        catch {
            if(detached.Collection==null)slot.Put(detached);
            throw;
        }
        ClearFacts(unit, index);
        return true;
    }

    internal static void ReconcileEquipment(UnitEntityData unit) {
        if (!configured || unit == null || unit.IsDisposingNow || unit.PreviewOf != null) return;
        int equipped = Index(Equipped(unit));
        for (int i = 0; i < Catalog.Length; i++) if (i != equipped) ClearFacts(unit, i);
        if (equipped >= 0) EnsureEquipmentFact(unit, equipped);
    }

    private static void EnsureEquipmentFact(UnitEntityData unit, int index) {
        var buff = Catalog[index].Kind == PsionSkinKind.Defender ? PsionSkinEffects.Defender : Carriers[index];
        if (buff == null) throw new InvalidOperationException("Missing skin equipment fact.");
        if (unit.Buffs.GetBuff(buff) != null) return;
        if (unit.Descriptor.AddBuff(buff, null, null) is not { } added)
            throw new InvalidOperationException("The skin equipment fact was not applied.");
        added.IsNotDispelable = true;
    }

    private static void ClearFacts(UnitEntityData unit, int index) {
        if (Carriers[index] is { } carrier) unit.Buffs.GetBuff(carrier)?.Remove();
        if (Effect(Catalog[index].Kind) is { } effect) unit.Buffs.GetBuff(effect)?.Remove();
    }

    private static BlueprintBuff Effect(PsionSkinKind kind) => kind switch {
        PsionSkinKind.Armor => PsionSkinEffects.Armor,
        PsionSkinKind.Celestial => PsionSkinEffects.Celestial,
        PsionSkinKind.Fiend => PsionSkinEffects.Fiend,
        PsionSkinKind.Damping => PsionSkinDamping.Buff,
        PsionSkinKind.Defender => PsionSkinEffects.Defender,
        _ => null,
    };

    internal static bool CanActivate(UnitEntityData caster, PsionSkinKind kind) {
        if (!CanOperate(caster) || kind == PsionSkinKind.Defender || Index(Equipped(caster)) != (int)kind) return false;
        var spec = Catalog[(int)kind];
        var effect = Effect(kind);
        if (effect == null) return false;
        return spec.UsesPerRest == 0 || (caster.Buffs.GetBuff(effect) == null
            && UsesRemaining(caster, Blueprints[(int)kind]) > 0);
    }

    internal static void Activate(UnitEntityData caster, PsionSkinKind kind, Kingmaker.UnitLogic.Mechanics.MechanicsContext context) {
        if (!CanActivate(caster, kind)) return;
        var spec = Catalog[(int)kind];
        var effect = Effect(kind);
        if (kind == PsionSkinKind.Armor && caster.Buffs.GetBuff(effect) is { } deployed) {
            deployed.Remove();
            return;
        }
        var item = caster.Parts.Get<UnitPartPsionicSkin>().Item;
        int oldCharges = item.Charges;
        if (spec.UsesPerRest != 0) item.Charges = PsionSkinCharges.Spend(oldCharges, spec.UsesPerRest);
        bool applied = false;
        try {
            TimeSpan? duration = spec.Rounds != 0 ? TimeSpan.FromSeconds(6 * spec.Rounds) : (TimeSpan?)null;
            var buff = caster.Descriptor.AddBuff(effect, context, duration);
            if (buff == null) return;
            buff.IsNotDispelable = true;
            applied = true;
        } finally {
            if (!applied) item.Charges = oldCharges;
        }
    }
}

// Store a real item entity, not a replacement blueprint or a character-wide cooldown. Native item
// split/merge preserves Charges and merges only matching values, including transfers through vendors.
public sealed class UnitPartPsionicSkin : UnitPart, IUnitPartSurviveRespec, IUnitRestHandler {
    [JsonProperty] private ItemsCollection socket;
    internal ItemEntity Item => socket?.Items.FirstOrDefault();
    public bool ShouldSurviveRespec => Item != null;

    internal void Put(ItemEntity item) {
        if (Item != null || item == null || item.Collection != null || item.Count != 1)
            throw new InvalidOperationException("Invalid skin slot transaction.");
        (socket ??= new ItemsCollection(Owner)).Add(item);
    }

    internal ItemEntity Take() => Item is { } item ? socket.Remove(item) : null;
    public void HandleUnitRest(UnitEntityData unit) {
        if (ReferenceEquals(Owner, unit) && unit.Descriptor.CanRestoreResourcesOnRest())
            PsionSkins.RestoreCharges(Item);
    }

    public override void OnPreSave() => socket?.PreSave();
    public override void OnPostLoad() => socket?.PostLoad();
    public override void OnApplyPostLoadFixes() => PsionSkins.ReconcileEquipment(Owner);

    public void CopyAfterRespec(UnitEntityData toUnit) {
        if (toUnit == null || Item == null) return;
        var next = toUnit.Parts.Ensure<UnitPartPsionicSkin>();
        if (ReferenceEquals(this, next) || next.Item != null) return;
        var moved = Take();
        next.Put(moved);
        // The rebuilt unit restores its equipment fact after its parts and buffs have loaded.
    }
}

[TypeId("75b97ec6d76d4086ad2cd2353f900401")]
internal sealed class PsionSkinActivationRestriction : BlueprintComponent, IAbilityCasterRestriction {
    public PsionSkinKind Kind;
    public bool IsCasterRestrictionPassed(UnitEntityData caster) => PsionSkins.CanActivate(caster, Kind);
    public string GetAbilityCasterRestrictionUIText() => PsionClass.L("Skin.Activation.Unavailable",
        "Requires the implanted skin, an unused activation, and no currently active form.",
        "需要植入此灵皮，且激活次数未用尽、效果未激活。").ToString();
}

[TypeId("75b97ec6d76d4086ad2cd2353f900402")]
internal sealed class PsionSkinActivationAction : ContextAction {
    public PsionSkinKind Kind;
    public override string GetCaption() => "Activate implanted psionic skin";
    public override void RunAction() {
        var context = Context;
        if (context?.MaybeCaster is { } caster) PsionSkins.Activate(caster, Kind, context);
    }
}
