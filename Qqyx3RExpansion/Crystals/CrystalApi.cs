using System;
using System.Collections.Generic;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.EntitySystem;
using Kingmaker.Items;

namespace ThreeR.Crystals;

[Flags]
public enum CrystalTargets { Weapon = 1, Armor = 2, Shield = 4 }
public enum CrystalGrade { Least, Lesser, Great, Greater = Great }

internal sealed record CrystalDefinition(BlueprintItem Item, CrystalTargets Targets,
    BlueprintItemEnchantment Effect, CrystalGrade Grade, int DailyLimit);

/// <summary>Register once at blueprint initialization. Resolve against the actual native fact on the game thread.</summary>
public static class CrystalApi {
    private static readonly Dictionary<BlueprintGuid, CrystalDefinition> Items = new();
    private static readonly Dictionary<BlueprintGuid, CrystalDefinition> Effects = new();

    public static void Register(BlueprintItem item, CrystalTargets targets, BlueprintItemEnchantment effect,
                                CrystalGrade grade = CrystalGrade.Least, int dailyLimit = 0) {
        if (item == null || item.AssetGuid == default(BlueprintGuid)) throw new ArgumentException("Missing crystal blueprint", nameof(item));
        if (item is BlueprintItemEquipment || item.GetComponent<MoneyReplacement>() != null ||
            item.GetComponent<BuildPointsReplacement>() != null || item.GetComponent<ConsumableEventBonusReplacement>() != null)
            throw new ArgumentException("Crystal must be a reusable inventory entity", nameof(item));
        if (effect == null || effect.AssetGuid == default(BlueprintGuid) || effect.AssetGuid == item.AssetGuid)
            throw new ArgumentException("Missing or reused effect blueprint", nameof(effect));
        const CrystalTargets defense = CrystalTargets.Armor | CrystalTargets.Shield;
        if (!(targets == CrystalTargets.Weapon && effect is BlueprintWeaponEnchantment ||
              targets != 0 && (targets & ~defense) == 0 && effect is BlueprintArmorEnchantment))
            throw new ArgumentException("Weapon and armor effects require matching targets", nameof(targets));
        if ((uint)grade > (uint)CrystalGrade.Great) throw new ArgumentOutOfRangeException(nameof(grade));
        if (dailyLimit < 0) throw new ArgumentOutOfRangeException(nameof(dailyLimit));

        // EntityFact serializes its runtime components into a dictionary keyed by name.
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var component in effect.CollectComponents()) {
            if (component is IRuntimeEntityFactComponentProvider &&
                (string.IsNullOrEmpty(component.name) || !names.Add(component.name)))
                throw new ArgumentException("Runtime components require unique nonempty names for saves", nameof(effect));
        }
        var entry = new CrystalDefinition(item, targets, effect, grade, dailyLimit);
        if (Items.TryGetValue(item.AssetGuid, out var old) && old == entry) return;
        if (old != null || Effects.ContainsKey(effect.AssetGuid) || Items.ContainsKey(effect.AssetGuid) || Effects.ContainsKey(item.AssetGuid))
            throw new InvalidOperationException("Duplicate crystal or enchantment GUID: " + item.AssetGuid);
        Items.Add(item.AssetGuid, entry);
        Effects.Add(effect.AssetGuid, entry);
    }

    internal static CrystalDefinition Definition(ItemEntity item) =>
        item?.Blueprint != null && Items.TryGetValue(item.Blueprint.AssetGuid, out var d) ? d : null;
    internal static bool IsEffect(BlueprintItemEnchantment effect) => effect != null && Effects.ContainsKey(effect.AssetGuid);

    internal static bool Active(ItemEnchantment e) => e.IsActive && !e.Deactivating && !e.IsDisposed &&
        (e.IsTurnedOn || e.Activating);

    public static bool TryResolve(EntityFact fact, out CrystalLink link) {
        link = null;
        if (fact is not ItemEnchantment e || !Active(e) || e.IsTemporary ||
            e.Owner is not { IsDisposed: false, Wielder: not null } host || !IsEffect(e.Blueprint)) return false;
        ItemEntity root = (host as ItemEntityArmor)?.Shield ?? host;
        var socket = root.Get<CrystalSocket>();
        if (socket == null || !socket.Matches(e)) return false;
        link = new CrystalLink(socket, e);
        return true;
    }
}

public sealed class CrystalLink {
    private readonly CrystalSocket socket;
    internal CrystalLink(CrystalSocket socket, ItemEnchantment fact) {
        this.socket = socket;
        Fact = fact;
        Host = fact.Owner;
        Crystal = socket.Crystal;
        DailyLimit = CrystalApi.Definition(Crystal).DailyLimit;
    }
    public ItemEntity Host { get; }
    public ItemEntity Crystal { get; }
    public ItemEnchantment Fact { get; }
    public int DailyLimit { get; }
    private bool Current => CrystalApi.Active(Fact) && Host.Wielder != null &&
        socket.Crystal == Crystal && socket.Matches(Fact);
    public int Remaining => Current ? CrystalLedger.Remaining(Crystal, DailyLimit) : 0;
    public bool TrySpend(int actual) => actual >= 0 && Current &&
        (actual == 0 || DailyLimit == 0 || Crystal.Ensure<CrystalLedger>().Spend(DailyLimit, actual));
}
