using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Items;
using Kingmaker.UI.MVVM._VM.Tooltip.Bricks;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UnitLogic.Mechanics;
using Owlcat.Runtime.UI.Tooltips;
using Qqyx3RExpansion;
using static ThreeR.Crystals.CrystalRules;

namespace ThreeR.Crystals;

// GarbageEntityController uses this virtual property for native sub-items.
// Leave its sweep, registration and all other items' answers intact.
[HarmonyPatch(typeof(ItemEntity), nameof(ItemEntity.IsPartOfAnotherItem), MethodType.Getter)]
internal static class CrystalChildPatch {
    private static void Postfix(ItemEntity __instance, ref bool __result) {
        if (!__result && CrystalSocket.ParentOf(__instance) != null) __result = true;
    }
}

[HarmonyPatch]
internal static class CrystalInventoryPatches {
    private static bool OtherProtected(ItemEntity item) =>
        item?.Parts != null && (item is ItemEntityWeapon or ItemEntityArmor or ItemEntityShield &&
            item.Get<CrystalSocket>()?.Crystal != null ||
            item is ItemEntitySimple && item.Get<CrystalLedger>() != null);

    private static bool NoMerge(ItemEntity item) => CrystalApi.Definition(item) != null
        ? !CrystalStacking.CanStack(item) : OtherProtected(item);

    // Do not force-stack a depleted crystal or a temporarily staged return,
    // even when a native transfer uses ForceStackable.
    [HarmonyPostfix, HarmonyPatch(typeof(ItemEntity), nameof(ItemEntity.IsMayBeStackable), MethodType.Getter)]
    private static void MayStack(ItemEntity __instance, ref bool __result) {
        if (__result && NoMerge(__instance)) __result = false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ItemEntity), nameof(ItemEntity.IsStackable), MethodType.Getter)]
    private static void CanStack(ItemEntity __instance, ref bool __result) {
        if (CrystalApi.Definition(__instance) != null)
            __result = CrystalStacking.CanStack(__instance) && __instance.IsIdentified && __instance.IsMayBeStackable;
        else if (__result && OtherProtected(__instance)) __result = false;
    }

    // Native CanBeMerged only checks the receiver's stackability. Check both.
    [HarmonyPostfix, HarmonyPatch(typeof(ItemEntity), nameof(ItemEntity.CanBeMerged))]
    private static void CanMerge(ItemEntity __instance, ItemEntity other, ref bool __result) {
        if (__result && (NoMerge(__instance) || NoMerge(other))) __result = false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(VendorLogic), "IsTrashItem")]
    private static void PreserveSold(ItemEntity item, ref bool __result) {
        if (__result && (CrystalApi.Definition(item) != null || OtherProtected(item))) __result = false;
    }

    // The persistent ParentContext keeps ApplyEnchantments(false) from treating
    // this effect as obsolete built-in data. Create a fresh active context with
    // the current wielder as caster when ownership changes.
    [HarmonyPrefix, HarmonyPatch(typeof(ItemEnchantment), nameof(ItemEnchantment.CreateContext))]
    private static void CurrentWielder(ItemEnchantment enchantment, ref MechanicsContext parentContext) {
        if (parentContext != null && CrystalApi.IsEffect(enchantment?.Blueprint) && enchantment.Owner is { } host) {
            ItemEntity root = (host as ItemEntityArmor)?.Shield ?? host;
            var part = root.Get<CrystalSocket>();
            if (part?.Crystal != null && (part.Pending == parentContext || part.FactId == enchantment.UniqueId)) parentContext = null;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(TooltipTemplateItem), nameof(TooltipTemplateItem.GetBody))]
    private static void Describe(TooltipTemplateItem __instance, ref IEnumerable<ITooltipBrick> __result) {
        try {
            var item = __instance.m_Item;
            if (item == null || item.IsDisposed) return;
            ItemEntity root = (item as ItemEntityArmor)?.Shield ?? item;
            var embedded = root.Get<CrystalSocket>()?.Crystal;
            var gem = embedded ?? item;
            var def = CrystalApi.Definition(gem);
            if (def == null) return;
            string heading = embedded == null ? L("Augment crystal", "增强晶体") :
                L("Socketed crystal · ", "镶嵌晶体 · ") + gem.Name;
            string text = Target(def.Targets) + "  ·  " + Grade(def.Grade) + "  ·  " + Pool(gem, def);
            if (embedded != null && !string.IsNullOrEmpty(gem.Description)) text += "\n" + gem.Description;
            __result = (__result ?? Array.Empty<ITooltipBrick>()).Concat(new ITooltipBrick[] {
                new TooltipBrickText(heading, TooltipTextType.Bold), new TooltipBrickText(text, TooltipTextType.Paragraph)
            });
        } catch (Exception e) {
            Main.Log?.Warning("[Crystals] Tooltip: " + e.Message);
        }
    }
}
