using System;
using System.Runtime.CompilerServices;
using Kingmaker;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem;
using Kingmaker.Items;
using Newtonsoft.Json;

namespace ThreeR.Crystals;

// This part belongs to the outer inventory entity, even for shields.
// The detached simple item is serialized as a child, just as shield components are.
[JsonObject(MemberSerialization.OptIn)]
[TypeId("5c9c36476b354befaa09108c6afdbbda")]
public sealed class CrystalSocket : EntityPart<ItemEntity> {
    [JsonProperty] internal ItemEntity Crystal;
    [JsonProperty] internal string FactId;
    [JsonIgnore] internal Kingmaker.UnitLogic.Mechanics.MechanicsContext Pending;
    internal bool Attaching => Pending != null;

    internal static ItemEntity Carrier(ItemEntity root) => root is ItemEntityShield s ? s.ArmorComponent : root;

    // The socket is the only serialized owner. This inverse lookup is by object
    // identity, never by blueprint or by an ID that can recur across game loads.
    private static readonly ConditionalWeakTable<ItemEntity, CrystalSocket> Parents = new();

    internal bool Bind(ItemEntity gem) {
        if (Parents.GetValue(gem, _ => this) != this) return false;
        Crystal = gem;
        return true;
    }

    internal ItemEntity Release() {
        var gem = Crystal;
        Crystal = null;
        if (gem == null || !Parents.TryGetValue(gem, out var parent) || parent != this) return null;
        Parents.Remove(gem);
        return gem;
    }

    private static bool Detached(ItemEntity item) =>
        item is ItemEntitySimple { IsDisposed: false, Count: 1, Collection: null, HoldingSlot: null };

    // Ownership continues during an inventory return transaction. GC only treats
    // the detached subset as children; stacking must also guard the staged return.
    internal static CrystalSocket OwnerOf(ItemEntity item) =>
        item != null && Parents.TryGetValue(item, out var socket) && !socket.IsDisposed && socket.Crystal == item &&
        socket.Owner is { IsDisposed: false } root && root.Get<CrystalSocket>() == socket ? socket : null;

    internal static CrystalSocket ParentOf(ItemEntity item) => Detached(item) ? OwnerOf(item) : null;

    internal bool Matches(ItemEnchantment fact) =>
        !IsDisposed && Owner is { IsDisposed: false } && Owner.Get<CrystalSocket>() == this &&
        Detached(Crystal) &&
        fact.Owner == Carrier(Owner) && fact.ParentContext != null && !fact.IsTemporary &&
        CrystalApi.Definition(Crystal)?.Effect == fact.Blueprint &&
        fact.Owner.Facts.List.Contains(fact) && (Attaching ? fact.ParentContext == Pending :
            !string.IsNullOrEmpty(FactId) && fact.UniqueId == FactId);

    public override void OnPreSave() => Crystal?.PreSave();
    public override void OnPostLoad() {
        var gem = Crystal;
        if (!Detached(gem)) return;
        // Restore the reverse edge before PostLoad registers the child with EntityService.
        if (string.IsNullOrEmpty(gem.UniqueId) ||
            EntityService.Instance?.GetEntity(gem.UniqueId) is { } registered && registered != gem || !Bind(gem)) {
            Crystal = null; // Never register a duplicate ID or claim another socket's child.
            return;
        }
        if (!gem.IsPostLoadExecuted) gem.PostLoad();
    }
    public override void OnApplyPostLoadFixes() => Crystal?.ApplyPostLoadFixes();
    public override void OnTurnOn() {
        if (Crystal is { IsTurnedOn: false }) Crystal.TurnOn();
    }
    public override void OnTurnOff() {
        if (Crystal is { IsTurnedOn: true }) Crystal.TurnOff();
    }
    public override void OnDispose() {
        if (Release() is { Collection: null, HoldingSlot: null, IsDisposed: false } gem) gem.Dispose();
    }
}

// No character-specific pool. Compare against the campaign's persisted rest time,
// so items in inactive vendor inventories or unloaded loot need no rest listener.
[JsonObject(MemberSerialization.OptIn)]
[TypeId("8d4932ab5bae4806ba0e8f8cf7404c4a")]
public sealed class CrystalLedger : EntityPart<ItemEntity> {
    [JsonProperty] private int spent;
    [JsonProperty] private long spentAt;

    private static long LastRest => Game.Instance?.Player?.MainCharacter.Value?.Descriptor?.LastRestTime?.Ticks ?? -1L;
    internal static int Remaining(ItemEntity crystal, int limit) =>
        limit == 0 ? int.MaxValue : crystal.Get<CrystalLedger>()?.Available(limit) ?? limit;
    private int Available(int limit) => LastRest > spentAt ? limit : Math.Max(0, limit - Math.Max(0, spent));

    internal bool Spend(int limit, int actual) {
        var player = Game.Instance?.Player;
        if (player == null || Owner?.Count != 1 || actual <= 0) return false;
        int available = Available(limit);
        if (actual > available) return false;
        spent = limit - available + actual;
        spentAt = player.GameTime.Ticks;
        return true;
    }
}
