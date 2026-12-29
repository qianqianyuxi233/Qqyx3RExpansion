using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.Localization;
using Kingmaker.Localization.Shared;

namespace ThreeR.Crystals;

internal readonly struct CrystalQuality {
    internal readonly CrystalTargets Target;
    internal readonly bool Masterwork;
    internal readonly int Bonus;

    internal CrystalQuality(CrystalTargets target, bool masterwork, int bonus) {
        Target = target;
        Bonus = Math.Max(0, bonus);
        Masterwork = masterwork || Bonus > 0;
    }

    internal bool Allows(CrystalGrade grade) => grade switch {
        CrystalGrade.Least => Masterwork,
        CrystalGrade.Lesser => Bonus >= 1,
        CrystalGrade.Great => Bonus >= 3,
        _ => false
    };

    // No armor masterwork flag exists in WotR. These are the three native
    // adamantine armor enchantments. Mithral and singing steel have a marker.
    private static readonly HashSet<BlueprintGuid> Adamantine = new() {
        BlueprintGuid.Parse("5faa3aaee432ac444b101de2b7b0faf7"),
        BlueprintGuid.Parse("aa25531ab5bb58941945662aa47b73e7"),
        BlueprintGuid.Parse("933456ff83c454146a8bf434e39b1f93")
    };

    internal static CrystalQuality Read(ItemEntity root) {
        CrystalTargets target = root switch {
            ItemEntityWeapon => CrystalTargets.Weapon,
            ItemEntityShield => CrystalTargets.Shield,
            ItemEntityArmor => CrystalTargets.Armor,
            _ => 0
        };
        return FromNative(target, root is ItemEntityWeapon weapon && weapon.Blueprint.IsMasterwork,
            CrystalSocket.Carrier(root).Blueprint.Enchantments);
    }

    internal static CrystalQuality FromNative(CrystalTargets target, bool masterwork,
                                              IEnumerable<BlueprintItemEnchantment> enchantments) {
        int bonus = 0;
        // Only static item/type enchantments. Contextual bonuses (including
        // indefinite buffs), bash properties and the new effect never participate.
        foreach (var bp in enchantments) {
            if (bp == null || CrystalApi.IsEffect(bp)) continue;
            if (target == CrystalTargets.Weapon) {
                var enhancement = bp.GetComponent<WeaponEnhancementBonus>();
                if (enhancement is { Stack: false }) bonus = Math.Max(bonus, enhancement.EnhancementBonus);
            } else {
                bonus = Math.Max(bonus, bp.GetComponent<ArmorEnhancementBonus>()?.EnhancementValue ?? 0);
                masterwork |= bp.GetComponent<MithralEnchantment>() != null || Adamantine.Contains(bp.AssetGuid);
            }
        }
        return new CrystalQuality(target, masterwork, bonus);
    }
}

internal static class CrystalRules {
    internal static string L(string en, string zh) => LocalizationManager.CurrentLocale == Locale.zhCN ? zh : en;
    internal static string Target(CrystalTargets t) => t switch {
        CrystalTargets.Weapon => L("Weapon", "武器"),
        CrystalTargets.Shield => L("Shield", "盾牌"),
        CrystalTargets.Armor => L("Armor", "盔甲"),
        _ => L("Armor or shield", "盔甲或盾牌")
    };
    internal static string Grade(CrystalGrade grade) => grade switch {
        CrystalGrade.Lesser => L("Lesser · permanent +1", "次级 · 永久增强 +1 起"),
        CrystalGrade.Great => L("Great · permanent +3", "高级 · 永久增强 +3 起"),
        _ => L("Least · masterwork", "低级 · 精制品起")
    };
    internal static string Pool(ItemEntity gem, CrystalDefinition def) =>
        def.DailyLimit == 0 ? L("Unlimited", "不限次数") :
        (gem.Count > 1 ? L("Each today ", "每枚今日剩余 ") : L("Today ", "今日剩余 ")) + CrystalLedger.Remaining(gem, def.DailyLimit) + " / " + def.DailyLimit;

    internal static bool InCombat(UnitEntityData unit) =>
        Game.Instance?.Player?.IsInCombat != false || unit?.IsInCombat != false;

    internal static IEnumerable<ItemEntity> Equipment(UnitEntityData unit) {
        if (unit?.Body == null) yield break;
        foreach (ItemSlot slot in new ItemSlot[] { unit.Body.PrimaryHand, unit.Body.SecondaryHand, unit.Body.Armor }) {
            if (slot?.Active != true || slot.IsItemFake || slot.Owner != unit.Descriptor) continue;
            var item = slot.MaybeItem;
            if (item == null || item.IsDisposed || item.HoldingSlot != slot || item.IsPartOfAnotherItem ||
                item.Count != 1 || item.Wielder != unit.Descriptor || item.RemoveFromSlotInProgress ||
                item.Collection != unit.Inventory || item.Collection == null || !item.Collection.Items.Contains(item)) continue;
            if (item is ItemEntityWeapon w && !w.Blueprint.IsNatural && !w.Blueprint.IsUnarmed ||
                item is ItemEntityArmor a && a.Blueprint.IsArmor && !a.Blueprint.IsShield ||
                item is ItemEntityShield s && s.ArmorComponent is { IsDisposed: false } && s.ArmorComponent.Wielder == unit.Descriptor && s.ArmorComponent.Shield == s)
                yield return item;
        }
    }

    internal static bool Loose(ItemEntity gem, ItemsCollection bag) =>
        gem is ItemEntitySimple { IsDisposed: false, HoldingSlot: null, Count: > 0 } &&
        gem.Collection == bag && bag != null && CrystalApi.Definition(gem) != null &&
        CrystalSocket.OwnerOf(gem) == null && (gem.Count == 1 || (gem.IsStackable && CrystalStacking.CanStack(gem)));

    internal static string Check(UnitEntityData unit, ItemEntity root, ItemEntity gem, bool removing) {
        if (InCombat(unit)) return L("Read only during combat.", "战斗中只可查看。");
        if (!unit.IsDirectlyControllable || !Equipment(unit).Contains(root))
            return L("Equip the item first.", "请先让当前角色装备这件物品。");
        var bag = Game.Instance.Player.Inventory;
        if (bag == null || !bag.IsPushEnable) return L("Inventory unavailable.", "背包暂不可用。");
        var embedded = root.Get<CrystalSocket>()?.Crystal;
        if (removing) {
            if (embedded == null || embedded != gem || embedded.IsDisposed || embedded.Collection != null || embedded.HoldingSlot != null ||
                embedded.Count != 1 || CrystalApi.Definition(embedded) == null)
                return L("Socket changed or invalid.", "镶嵌状态已改变或不完整。");
            return null;
        }
        if (embedded != null) return L("Remove the current crystal first.", "每件装备限一枚，请先拆卸原晶体。");
        if (CrystalSocket.Carrier(root).Enchantments.Any(f => CrystalApi.IsEffect(f.Blueprint)))
            return L("An unlinked effect is present.", "已有未绑定的晶体附魔，已保留并停止操作。");
        if (!Loose(gem, bag) || !bag.Items.Contains(gem)) return L("Choose a crystal from inventory.", "请选择背包中的晶体。");
        var def = CrystalApi.Definition(gem);
        var quality = CrystalQuality.Read(root);
        if ((quality.Target & def.Targets) == 0) return L("Requires ", "适用于") + Target(def.Targets);
        if (!quality.Allows(def.Grade)) return L("Requires ", "条件未满足 · ") + Grade(def.Grade);
        return null;
    }
}
