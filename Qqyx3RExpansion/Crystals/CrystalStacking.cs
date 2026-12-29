using System;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Rest;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Qqyx3RExpansion;

namespace ThreeR.Crystals;

/// <summary>Only interchangeable, fully available loose crystals represent
/// more than one physical unit. A lowered pool stays with its precise entity.</summary>
internal static class CrystalStacking {
    internal static bool Full(ItemEntity item, CrystalDefinition definition) =>
        definition != null && item?.Parts != null &&
        (definition.DailyLimit == 0 || CrystalLedger.Remaining(item, definition.DailyLimit) == definition.DailyLimit);

    internal static bool CanStack(ItemEntity item) =>
        item is ItemEntitySimple { IsDisposed: false, HoldingSlot: null, Count: > 0 } &&
        CrystalSocket.OwnerOf(item) == null && Full(item, CrystalApi.Definition(item));

    // Invoke only after a committed transfer, not while a socket still owns the
    // instance. Native TryMerge owns the count adjustment and recipient choice.
    internal static void CoalesceOne(ItemEntity gem, ItemsCollection bag) {
        if (bag == null || gem == null || gem.Collection != bag || !bag.Items.Contains(gem) ||
            !CanStack(gem) || !gem.IsStackable) return;
        try { gem.TryMergeInCollection(); }
        catch (Exception e) {
            // The transfer already committed. Never retry an Add or create a
            // replacement if a native merge listener threw.
            Main.Log?.Warning("[Crystals] Post-commit stack consolidation: " + e.Message);
        }
    }

    internal static void Coalesce(ItemsCollection bag) {
        if (bag == null || CrystalTransfer.Busy) return;
        foreach (var gem in bag.Items.ToArray()) CoalesceOne(gem, bag);
    }

    [HarmonyPatch(typeof(ItemsCollection), nameof(ItemsCollection.PostLoad))]
    private static class Loaded {
        static void Postfix(ItemsCollection __instance) {
            var player = Game.Instance?.Player;
            if (__instance.IsVendorTable || player != null &&
                (__instance == player.Inventory || __instance == player.SharedStash))
                Coalesce(__instance);
        }
    }

    [HarmonyPatch(typeof(RestController), nameof(RestController.HealAndApplyRest))]
    private static class Rested {
        static void Postfix(UnitEntityData unit) {
            var player = Game.Instance?.Player;
            if (player != null && player.MainCharacter.Value == unit) {
                Coalesce(player.Inventory);
                Coalesce(player.SharedStash);
            }
        }
    }

    [HarmonyPatch(typeof(VendorLogic), nameof(VendorLogic.BeginTrading))]
    private static class OpenShop {
        static void Postfix(VendorLogic __instance, bool __result) {
            if (!__result) return;
            Coalesce(__instance.StoreItems);
            Coalesce(Game.Instance?.Player?.Inventory);
        }
    }
}
