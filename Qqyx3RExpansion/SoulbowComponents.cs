using System.Collections.Generic;
using System.Linq;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>灵箭类能力共用的「这是不是一把弓」判定。</summary>
internal static class SoulbowWeapons {

    /// <summary>弓类武器（长弓 / 短弓；复合长弓的 Category 也是 Longbow）。</summary>
    internal static bool IsBow(ItemEntityWeapon weapon) {
        if (weapon == null || weapon.Blueprint == null) return false;
        var category = weapon.Blueprint.Category;
        return category == WeaponCategory.Longbow || category == WeaponCategory.Shortbow;
    }
}

/// <summary>
/// 灵箭：用弓攻击时，额外造成等于**感知调整值**的伤害。
///
/// 挂在灵箭 buff 上，走 <see cref="RuleCalculateWeaponStats"/>（武器伤害结算阶段），
/// 所以加成会跟武器伤害写在同一行，也会被重击倍率放大 —— 与规则「额外造成感知调整值的伤害」一致。
/// </summary>
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("4e9d51c4aa95476e898884841c996aec")]
public class MindArrowDamage : UnitBuffComponentDelegate, IInitiatorRulebookHandler<RuleCalculateWeaponStats> {

    public void OnEventAboutToTrigger(RuleCalculateWeaponStats evt) {
        if (!SoulbowWeapons.IsBow(evt.Weapon)) return;

        int wisdom = base.Owner.Stats.Wisdom.Bonus;
        if (wisdom == 0) return;

        evt.AddDamageModifier(wisdom, base.Fact, ModifierDescriptor.UntypedStackable);
    }

    public void OnEventDidTrigger(RuleCalculateWeaponStats evt) {
    }
}

/// <summary>
/// 灵箭增强的单个选项：这个 buff 生效时，灵箭就带上 <see cref="m_Enchant"/> 这个附魔。
/// 由 <see cref="MindArrowEnchantSync"/> 汇总，不参与游戏自带的附魔池。
/// </summary>
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("3e8a8bf207c342bdb67c55be97e20fba")]
public class MindArrowEnchantChoice : UnitBuffComponentDelegate {

    [SerializeField]
    public BlueprintItemEnchantmentReference m_Enchant;

    public BlueprintItemEnchantment Enchant {
        get {
            var reference = m_Enchant;
            return reference == null ? null : reference.Get();
        }
    }
}

/// <summary>
/// 灵箭附魔的运行时数据。故意不序列化：
/// 读档时 buff 会重新激活，<see cref="MindArrowEnchantSync.OnActivate"/> 会重新算一遍。
/// </summary>
public class MindArrowEnchantData {
    public readonly List<ItemEnchantment> Applied = new List<ItemEnchantment>();
    public ItemEntityWeapon Weapon;
}

/// <summary>
/// 把「灵箭增强」落成弓上的真实附魔。每次攻击前同步一次，规则：
///
/// <list type="number">
/// <item><b>基础增强</b>：魂之弓 3 级 +1、7 级 +2（7 级替换 3 级，不叠加）；</item>
/// <item><b>自选增强</b>：身上处于激活状态、带 <see cref="MindArrowEnchantChoice"/> 的 buff，
/// 按 <c>EnchantmentCost</c> 累加，总和不超过额度 ——
/// 额度 = 1 +（6 级 +1）+（10 级 +1），所以 10 级时可以「一个 +3」或「三个 +1」。</item>
/// </list>
///
/// 只在目标集合（或武器）发生变化时才重建附魔，避免每次攻击都反复增删。
/// </summary>
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("9b35547cc8ab4b97a8fe7f234ba5fc0a")]
public class MindArrowEnchantSync : UnitBuffComponentDelegate<MindArrowEnchantData>,
        IInitiatorRulebookHandler<RuleAttackRoll> {

    [SerializeField]
    public BlueprintCharacterClassReference m_Class;

    /// <summary>+1 增强附魔（3 级起）</summary>
    [SerializeField]
    public BlueprintItemEnchantmentReference m_Enhancement1;

    /// <summary>+2 增强附魔（7 级起）</summary>
    [SerializeField]
    public BlueprintItemEnchantmentReference m_Enhancement2;

    public override void OnActivate() {
        base.OnActivate();
        Sync();
    }

    public override void OnTurnOn() {
        base.OnTurnOn();
        Sync();
    }

    public override void OnTurnOff() {
        base.OnTurnOff();
        Clear();
    }

    public override void OnDeactivate() {
        base.OnDeactivate();
        Clear();
    }

    public void OnEventAboutToTrigger(RuleAttackRoll evt) {
        Sync();
    }

    public void OnEventDidTrigger(RuleAttackRoll evt) {
    }

    // ---------- 内部 ----------

    private int ClassLevel {
        get {
            var charClass = m_Class == null ? null : m_Class.Get();
            return charClass == null ? 0 : base.Owner.Progression.GetClassLevel(charClass);
        }
    }

    /// <summary>自选附魔的等价加值额度：1 级 1，6 级 2，10 级 3。</summary>
    public static int BudgetForLevel(int level) {
        int budget = 1;
        if (level >= 6) budget++;
        if (level >= 10) budget++;
        return budget;
    }

    private List<BlueprintItemEnchantment> BuildTarget() {
        var result = new List<BlueprintItemEnchantment>();
        int level = ClassLevel;

        // ① 基础增强：3 级 +1、7 级 +2
        if (level >= 7) {
            AddIfNotNull(result, m_Enhancement2);
        } else if (level >= 3) {
            AddIfNotNull(result, m_Enhancement1);
        }

        // ② 自选增强：按额度累加
        int budget = BudgetForLevel(level);
        int spent = 0;
        foreach (var choice in base.Owner.Buffs.SelectFactComponents<MindArrowEnchantChoice>()) {
            var enchant = choice.Enchant;
            if (enchant == null) continue;
            if (result.Contains(enchant)) continue;
            if (spent + enchant.EnchantmentCost > budget) continue;

            result.Add(enchant);
            spent += enchant.EnchantmentCost;
        }

        return result;
    }

    private void Sync() {
        var weapon = base.Owner.Body.PrimaryHand.MaybeWeapon;

        if (!SoulbowWeapons.IsBow(weapon)) {
            Clear();
            return;
        }

        var target = BuildTarget();

        // 目标没变、武器也没变 → 什么都不做
        if (base.Data.Weapon == weapon
                && base.Data.Applied.Count == target.Count
                && base.Data.Applied.All(e => e != null
                    && target.Any(t => t.AssetGuid == e.Blueprint.AssetGuid))) {
            return;
        }

        Clear();

        var context = base.Fact.MaybeContext;
        foreach (var enchant in target) {
            var applied = weapon.AddEnchantment(enchant, context, null);
            if (applied != null) base.Data.Applied.Add(applied);
        }
        base.Data.Weapon = weapon;
    }

    private void Clear() {
        var weapon = base.Data.Weapon;
        if (weapon != null) {
            foreach (var enchant in base.Data.Applied) {
                if (enchant != null) weapon.RemoveEnchantment(enchant);
            }
        }
        base.Data.Applied.Clear();
        base.Data.Weapon = null;
    }

    private static void AddIfNotNull(List<BlueprintItemEnchantment> list, BlueprintItemEnchantmentReference reference) {
        var enchant = reference == null ? null : reference.Get();
        if (enchant != null && !list.Contains(enchant)) list.Add(enchant);
    }
}

/// <summary>
/// 相位箭（8 级）：全力攻击的**第一箭**无视护甲，视为接触攻击。
///
/// <see cref="RuleAttackWithWeapon.IsFirstAttack"/> 正是「整轮攻击序列的第一下」，
/// 改动这次 <see cref="RuleAttackRoll.AttackType"/> 不会影响后续攻击（每次攻击都是新的规则实例）。
/// </summary>
[AllowedOn(typeof(BlueprintUnitFact), false)]
[TypeId("5188bb171fbc46b5a09beb60495e34f2")]
public class SoulbowPhaseArrow : UnitFactComponentDelegate, IInitiatorRulebookHandler<RuleAttackRoll> {

    [SerializeField]
    public BlueprintCharacterClassReference m_Class;

    public void OnEventAboutToTrigger(RuleAttackRoll evt) {
        if (evt.AttackType != AttackType.Ranged) return;
        if (!SoulbowWeapons.IsBow(evt.Weapon)) return;

        var attack = evt.RuleAttackWithWeapon;
        if (attack == null || !attack.IsFirstAttack) return;

        var charClass = m_Class == null ? null : m_Class.Get();
        if (charClass == null) return;
        if (base.Owner.Progression.GetClassLevel(charClass) < 8) return;

        evt.AttackType = AttackType.RangedTouch;
    }

    public void OnEventDidTrigger(RuleAttackRoll evt) {
    }
}
