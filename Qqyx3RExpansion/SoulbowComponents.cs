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
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using TabletopTweaks.Core.NewComponents;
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

/// <summary>
/// 灵箭增强某个选项的「等价加值」，挂在对应 buff 上，用于统计当前已占用的额度。
/// </summary>
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("8d2e3f4a5b6c47d8a9e0f1b2c3d4e5f6")]
public class SoulbowEnchantCost : BlueprintComponent {

    public int Cost;
}

/// <summary>
/// 灵箭增强的额度限制：等价加值总额不得超过 1 +（6 级 +1）+（10 级 +1）。
///
/// 走 <see cref="IAbilityRestriction"/>，所以额度用满后子菜单里的选项会灰掉；
/// 但**已经激活的**选项一律放行 —— 否则玩家没法把它关掉。
/// </summary>
[AllowedOn(typeof(BlueprintAbility), false)]
[TypeId("9e3f4a5b6c7d48e9a0f1b2c3d4e5f6a7")]
public class SoulbowEnhancementRestriction : BlueprintComponent, IAbilityRestriction {

    [SerializeField]
    public BlueprintCharacterClassReference m_Class;

    /// <summary>本选项的等价加值。</summary>
    public int Cost;

    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var caster = ability == null ? null : ability.Caster;
        if (caster == null) return false;

        var charClass = m_Class == null ? null : m_Class.Get();
        if (charClass == null) return false;

        int level = caster.Progression.GetClassLevel(charClass);
        int budget = 1;
        if (level >= 6) budget++;
        if (level >= 10) budget++;

        // 已经激活 → 允许关闭
        var pseudo = ability.Blueprint == null ? null : ability.Blueprint.GetComponent<PseudoActivatable>();
        var buff = pseudo == null ? null : pseudo.Buff.Get();
        if (buff != null && caster.HasFact(buff)) return true;

        int used = 0;
        foreach (var cost in caster.Buffs.SelectFactComponents<SoulbowEnchantCost>()) {
            used += cost.Cost;
        }
        return used + Cost <= budget;
    }

    public string GetAbilityRestrictionUIText() {
        return "灵箭增强的等价加值总额已达上限";
    }
}
