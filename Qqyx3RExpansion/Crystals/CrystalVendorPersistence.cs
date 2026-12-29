using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Loot;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Persistence.JsonUtility;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Qqyx3RExpansion;

namespace ThreeR.Crystals;

// SharedVendorTables deliberately compresses ordinary inventory to
// LootEntry(Blueprint, Count). This subclass preserves only our stateful
// entities; TypeNameHandling.Auto in the native save serializer persists it.
[JsonObject(MemberSerialization.OptIn)]
public sealed class CrystalVendorEntry : LootEntry {
    [JsonProperty] public string InstanceJson { get; set; }
}

internal static class CrystalVendorPersistence {
    private static readonly FieldInfo CacheField = AccessTools.Field(typeof(SharedVendorTables), "m_Dictionary");
    private static readonly FieldInfo TablesField = AccessTools.Field(typeof(SharedVendorTables), "m_PersistentTables");
    private static IDictionary Cache(SharedVendorTables tables) => (IDictionary)CacheField.GetValue(tables);
    private static object Find(SharedVendorTables tables, BlueprintSharedVendorTable bp) {
        foreach (var entry in (IList)TablesField.GetValue(tables))
            if (ReferenceEquals(AccessTools.Field(entry.GetType(), "Table").GetValue(entry), bp)) return entry;
        return null;
    }
    private static List<LootEntry> Entries(object table) =>
        (List<LootEntry>)AccessTools.Field(table.GetType(), "Entries").GetValue(table);
    private static FieldInfo Known(object table) => AccessTools.Field(table.GetType(), "KnownItems");

    private static bool NeedsSnapshot(ItemEntity item) {
        if (item?.Parts == null) return false;
        if (item.Get<CrystalSocket>()?.Crystal != null) return true;
        var def = CrystalApi.Definition(item);
        return def != null && !CrystalStacking.Full(item, def);
    }

    // Native EntityDataBase/Facts/Parts converters and the normal opt-in policy
    // are retained. Exclude inventory/holding-slot backedges so a single
    // deposited item cannot accidentally serialize the whole shop or party.
    private sealed class DetachedResolver : OptInContractResolver {
        public override IList<JsonProperty> CreateProperties(Type type, MemberSerialization serialization) {
            var properties = base.CreateProperties(type, serialization);
            if (typeof(ItemEntity).IsAssignableFrom(type))
                foreach (var prop in properties)
                    if (prop.UnderlyingName == nameof(ItemEntity.Collection) ||
                        prop.UnderlyingName == nameof(ItemEntity.HoldingSlot)) prop.Ignored = true;
            return properties;
        }
    }

    private static JsonSerializerSettings Settings() {
        var native = DefaultJsonSettings.DefaultSettings;
        return new JsonSerializerSettings {
            Converters = native.Converters.ToList(),
            ContractResolver = new DetachedResolver(),
            TypeNameHandling = native.TypeNameHandling,
            PreserveReferencesHandling = native.PreserveReferencesHandling,
            ReferenceLoopHandling = native.ReferenceLoopHandling,
            DefaultValueHandling = native.DefaultValueHandling,
            NullValueHandling = native.NullValueHandling
        };
    }

    private static CrystalVendorEntry Capture(ItemEntity item) {
        if (item is not { Count: 1, IsDisposed: false, HoldingSlot: null, Wielder: null } ||
            string.IsNullOrEmpty(item.UniqueId))
            throw new InvalidOperationException("Cannot persist a non-single or wielded stateful vendor crystal item.");
        item.PreSave();
        string data = JsonConvert.SerializeObject(item, typeof(ItemEntity), Settings());
        if (string.IsNullOrEmpty(data)) throw new InvalidOperationException("Empty stateful vendor snapshot.");
        return new CrystalVendorEntry { Item = item.Blueprint, Count = 1, InstanceJson = data };
    }

    private sealed record SavedTable(object Table, ItemEntity[] Live, Dictionary<int, CrystalVendorEntry> Stateful);

    [HarmonyPatch(typeof(SharedVendorTables), nameof(SharedVendorTables.PreSave))]
    private static class Save {
        static void Prefix(SharedVendorTables __instance, out List<SavedTable> __state) {
            __state = new();
            // Capture before native clears Entries. A serialization error fails
            // the save loudly, rather than silently degrading the daily pool.
            foreach (DictionaryEntry pair in Cache(__instance)) {
                var items = ((ItemsCollection)pair.Value).Items.ToArray();
                var data = Find(__instance, (BlueprintSharedVendorTable)pair.Key);
                if (data == null) continue;
                var snapshots = new Dictionary<int, CrystalVendorEntry>();
                for (int i = 0; i < items.Length; i++)
                    if (NeedsSnapshot(items[i])) snapshots.Add(i, Capture(items[i]));
                if (snapshots.Count != 0) __state.Add(new(data, items, snapshots));
            }
        }

        static void Postfix(List<SavedTable> __state) {
            foreach (var saved in __state) {
                var entries = Entries(saved.Table);
                if (entries.Count != saved.Live.Length)
                    throw new InvalidOperationException("Shared vendor inventory changed during save.");
                foreach (var pair in saved.Stateful) {
                    var original = entries[pair.Key];
                    if (original.Item != pair.Value.Item || original.Count != 1)
                        throw new InvalidOperationException("Shared vendor native entry did not match the captured instance.");
                    entries[pair.Key] = pair.Value;
                }
            }
        }
    }

    private sealed class RestoreState {
        internal object Table;
        internal BlueprintSharedVendorTable Blueprint;
        internal List<(LootEntry Entry, int Count)> Original;
        internal object OldKnown;
        internal List<(CrystalVendorEntry Entry, ItemEntity Instance)> Decoded;
        internal ItemsCollection Created;
    }

    private static void VerifyId(ItemEntity item, HashSet<string> unique) {
        if (item == null || string.IsNullOrEmpty(item.UniqueId) || !unique.Add(item.UniqueId) ||
            EntityService.Instance?.GetEntity(item.UniqueId) is { } existing && existing != item)
            throw new InvalidOperationException("Duplicate or invalid saved vendor item identity.");
    }

    private static ItemEntity Decode(CrystalVendorEntry entry, HashSet<string> unique) {
        if (entry.Count != 1 || entry.Item == null || string.IsNullOrEmpty(entry.InstanceJson))
            throw new InvalidOperationException("Invalid instance-aware vendor entry.");
        var item = JsonConvert.DeserializeObject<ItemEntity>(entry.InstanceJson, Settings());
        if (item is not { Collection: null, HoldingSlot: null, Wielder: null, Count: 1, IsDisposed: false } ||
            item.Blueprint != entry.Item ||
            CrystalApi.Definition(item) == null && item.Get<CrystalSocket>()?.Crystal == null)
            throw new InvalidOperationException("Saved vendor snapshot does not match a crystal or socketed equipment.");
        VerifyId(item, unique);
        if (item.Get<CrystalSocket>()?.Crystal is { } child) {
            if (child is not ItemEntitySimple { Count: 1, Collection: null, HoldingSlot: null, IsDisposed: false })
                throw new InvalidOperationException("Saved vendor socket has an invalid child.");
            VerifyId(child, unique);
        }
        return item;
    }

    private static void InsertInstance(ItemsCollection bag, ItemEntity item) {
        var socket = item.Get<CrystalSocket>();
        var child = socket?.Crystal;
        // Establish real collection ownership before the item registers during
        // PostLoad. Do not merge an unhydrated record, and never create a twin.
        bag.Insert(item, false);
        if (item.Collection != bag || !bag.Items.Contains(item) || item.IsDisposed)
            throw new InvalidOperationException("Failed to restore the exact vendor entity.");
        if (!item.IsPostLoadExecuted) item.PostLoad();
        if (!item.IsTurnedOn) item.TurnOn();
        if (!item.IsPostLoadExecuted || item.IsDisposed || item.Collection != bag)
            throw new InvalidOperationException("Vendor entity post-load failed.");
        if (child != null && (socket.Crystal != child || CrystalSocket.ParentOf(child) != socket ||
            child.IsDisposed || !child.IsPostLoadExecuted))
            throw new InvalidOperationException("Vendor socket ownership failed to restore.");
    }

    [HarmonyPatch(typeof(SharedVendorTables), nameof(SharedVendorTables.GetTable))]
    private static class Load {
        static void Prefix(SharedVendorTables __instance, BlueprintSharedVendorTable blueprint, out RestoreState __state) {
            __state = null;
            if (blueprint == null || Cache(__instance).Contains(blueprint)) return;
            var table = Find(__instance, blueprint);
            if (table == null) return;
            var entries = Entries(table);
            var stateful = entries.OfType<CrystalVendorEntry>().ToArray();
            if (stateful.Length == 0) return;

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var decoded = stateful.Select(entry => (entry, Decode(entry, ids))).ToList();
            __state = new RestoreState {
                Table = table, Blueprint = blueprint, Original = entries.Select(e => (e, e.Count)).ToList(),
                OldKnown = Known(table).GetValue(table), Decoded = decoded
            };
            // Native count differences apply only to normal fixed stock. Sold
            // stateful entities are independent; never expand one to a stack.
            entries.RemoveAll(entry => entry is CrystalVendorEntry);
        }

        static void Postfix(ItemsCollection __result, RestoreState __state) {
            if (__state != null) {
                if (__result == null) throw new InvalidOperationException("Shared vendor failed to create inventory.");
                __state.Created = __result;
                foreach (var pair in __state.Decoded) InsertInstance(__result, pair.Instance);
                // The cached collection now owns each exact instance, so
                // GetTable on this same table cannot restore them a second time.
                Entries(__state.Table).AddRange(__state.Decoded.Select(p => p.Entry));
                CrystalStacking.Coalesce(__result);
            }
        }

        static Exception Finalizer(SharedVendorTables __instance, Exception __exception, RestoreState __state) {
            if (__exception == null || __state == null) return __exception;
            try {
                var cache = Cache(__instance);
                // Prefix only runs when this table has no cache; dispose only
                // the newly materialized one on a failed load, never existing stock.
                if (cache.Contains(__state.Blueprint)) {
                    var created = (ItemsCollection)cache[__state.Blueprint];
                    cache.Remove(__state.Blueprint);
                    created?.Dispose();
                }
                foreach (var pair in __state.Decoded)
                    if (!pair.Instance.IsDisposed && pair.Instance.IsPostLoadExecuted && pair.Instance.Collection == null)
                        pair.Instance.Dispose();
            } catch (Exception e) { Main.Log?.Error("[Crystals] Shared vendor restore rollback: " + e); }
            finally {
                // Keep the original records and stock counts for a later retry.
                var entries = Entries(__state.Table);
                entries.Clear();
                foreach (var old in __state.Original) { old.Entry.Count = old.Count; entries.Add(old.Entry); }
                Known(__state.Table).SetValue(__state.Table, __state.OldKnown);
            }
            Main.Log?.Error("[Crystals] Shared vendor state restore failed: " + __exception);
            return __exception;
        }
    }
}
