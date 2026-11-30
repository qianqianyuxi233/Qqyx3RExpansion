using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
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
///
/// <para>
/// 游戏的 <c>WeaponAttackTypeDamageBonus</c> 也能按攻击类型加伤害，但它只认
/// <c>WeaponRangeType</c>（Ranged / Touch…），不区分「弓」和「弩 / 投掷物」。
/// 灵箭是弓专属，所以这里自己做武器类别过滤。
/// </para>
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
