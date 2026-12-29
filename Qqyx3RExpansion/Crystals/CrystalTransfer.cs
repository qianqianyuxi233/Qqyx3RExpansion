using System;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Mechanics;
using Qqyx3RExpansion;
using static ThreeR.Crystals.CrystalRules;

namespace ThreeR.Crystals;

// All writes, including compensation, run synchronously on the game thread.
// Inventory events can re-enter UI callbacks before a native call returns.
internal static class CrystalTransfer {
    internal static bool Busy { get; private set; }

    internal static bool TryChange(UnitEntityData unit, ItemEntity root, ItemEntity gem, bool removing, out string message) {
        message = L("An operation is already in progress.", "已有操作正在进行。");
        if (Busy) return false;
        Busy = true;
        try {
            message = Check(unit, root, gem, removing);
            if (message != null) return false;
            var bag = Game.Instance.Player.Inventory;
            if (removing) Remove(unit, root, gem, bag);
            else Install(unit, root, gem, bag);
            message = removing ? L("Crystal returned to inventory.", "晶体已归还背包。") : L("Crystal installed.", "镶嵌成功。");
            return true;
        } catch (Exception error) {
            Main.Log?.Error("[Crystals] " + error);
            message = L("Operation interrupted. Check the item and inventory.", "操作中断，请核对装备和背包。");
            return false;
        } finally {
            Busy = false;
        }
    }

    private static void Verify(bool condition, string step) {
        if (!condition) throw new InvalidOperationException("Crystal transfer failed at " + step);
    }

    private static bool InBag(ItemsCollection bag, ItemEntity gem) =>
        gem.Collection == bag && !gem.IsDisposed && bag.Items.Contains(gem);

    private static bool Equipped(UnitEntityData unit, ItemEntity root) =>
        !InCombat(unit) && unit.IsDirectlyControllable && Equipment(unit).Contains(root);

    private static void Clear(ItemEntity root, CrystalSocket socket) {
        // Remove calls TurnOff and Dispose. Release the child first.
        socket.Release();
        socket.FactId = null;
        root.Parts.Remove(socket);
    }

    private static ItemEntity TakeOne(ItemEntity source, ItemsCollection bag) {
        if (source.Count == 1) return source;
        int before = source.Count, total = bag.Count(source.Blueprint);
        try {
            return source.Split(1);
        } catch {
            // Split decrements before CreateEntity. Compensate only the proven
            // one-unit deficit, never an already inserted split or a spent item.
            if (InBag(bag, source) && source.Count == before - 1 && bag.Count(source.Blueprint) == total - 1)
                source.IncrementCount(1, true);
            throw;
        }
    }

    private static void Install(UnitEntityData unit, ItemEntity root, ItemEntity source, ItemsCollection bag) {
        var def = CrystalApi.Definition(source);
        var host = CrystalSocket.Carrier(root);
        var context = new MechanicsContext(null, unit.Descriptor, def.Effect);
        // Split first so we still hold the exact detached entity if an inventory
        // listener throws inside Remove. Only currently full stacks can enter here.
        var gem = TakeOne(source, bag);
        Verify(gem?.Count == 1 && InBag(bag, gem) && CrystalApi.Definition(gem) == def, "split");
        var socket = root.Ensure<CrystalSocket>();
        Verify(socket.Crystal == null, "socket occupied");
        try {
            // Remove extracts before notifying listeners. Own the exact instance
            // across those callbacks, including a failed removal or compensation.
            Verify(socket.Bind(gem), "crystal already bound");
            Verify(!gem.IsStackable, "bound instance must not merge");
            Verify(bag.Remove(gem, 1) == gem && gem.Collection == null && !gem.IsDisposed &&
                !bag.Items.Contains(gem) && gem.Count == 1, "extract");
            Verify(Equipped(unit, root) && !host.Enchantments.Any(f => CrystalApi.IsEffect(f.Blueprint)), "recheck");
            socket.Pending = context;
            ItemEnchantment fact;
            try {
                fact = host.AddEnchantment(def.Effect, context, null);
            } finally {
                socket.Pending = null;
            }
            Verify(fact != null && fact.ParentContext == context && fact.Blueprint == def.Effect, "add effect");
            fact.RemoveOnUnequipItem = false;
            socket.FactId = fact.UniqueId;
            Verify(Equipped(unit, root) && fact.IsTurnedOn && CrystalApi.TryResolve(fact, out var link) &&
                   link.Crystal == gem, "activate");
        } catch {
            // Context identity is a per-operation receipt, including when Add
            // threw in OnEnchantmentAdded before handing back the fact.
            var created = host.Enchantments.FirstOrDefault(f => f.ParentContext == context && f.Blueprint == def.Effect);
            if (created != null) {
                socket.FactId = created.UniqueId;
                try { host.RemoveEnchantment(created); }
                catch (Exception e) { Main.Log?.Error("[Crystals] Undo effect: " + e); }
                if (host.Enchantments.Contains(created)) throw; // keep crystal with the surviving effect
            }
            if (!gem.IsDisposed && gem.Collection == null) {
                try { bag.Add(gem); }
                catch (Exception e) { Main.Log?.Error("[Crystals] Undo inventory: " + e); }
            }
            // If the inventory rejected the item before insertion, keep the
            // physical crystal recoverable from this socket via Remove.
            if (gem.Collection != null || gem.IsDisposed) {
                Clear(root, socket);
                CrystalStacking.CoalesceOne(gem, bag);
            }
            throw;
        }
    }

    private static void Remove(UnitEntityData unit, ItemEntity root, ItemEntity gem, ItemsCollection bag) {
        var socket = root.Get<CrystalSocket>();
        var host = CrystalSocket.Carrier(root);
        Verify(CrystalSocket.ParentOf(gem) == socket, "crystal ownership");
        var fact = string.IsNullOrEmpty(socket.FactId) ? null : host.Enchantments.FirstOrDefault(f => f.UniqueId == socket.FactId);
        // A missing effect may be recovered. Never remove an unrelated fact
        // with the same blueprint or a corrupted, mismatched id.
        Verify(fact == null ? !host.Enchantments.Any(f => f.Blueprint == CrystalApi.Definition(gem).Effect)
                            : socket.Matches(fact), "effect identity");
        Verify(!gem.IsStackable, "return single crystal");
        try {
            // Stage the return first. If this fails the original native fact
            // and all its component data are still intact.
            Verify(bag.Add(gem) == gem && InBag(bag, gem) && gem.Count == 1, "return");
            Verify(Equipped(unit, root) && socket.Crystal == gem, "recheck");
            if (fact != null) {
                host.RemoveEnchantment(fact);
                Verify(!host.Enchantments.Contains(fact), "remove effect");
            }
        } catch {
            if (fact != null && !host.Enchantments.Contains(fact) && InBag(bag, gem)) {
                // Native removal completed before a stats callback threw.
                Clear(root, socket);
                CrystalStacking.CoalesceOne(gem, bag);
            } else if (InBag(bag, gem)) {
                try { bag.Remove(gem, 1); }
                catch (Exception e) { Main.Log?.Error("[Crystals] Undo return: " + e); }
                if (InBag(bag, gem)) bag.Extract(gem);
            }
            throw;
        }
        // Only after the completed transaction is the returned crystal a loose
        // item again. Full crystals may now coalesce; depletion remains distinct.
        Clear(root, socket);
        CrystalStacking.CoalesceOne(gem, bag);
    }
}
