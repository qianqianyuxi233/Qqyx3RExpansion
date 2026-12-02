using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Newtonsoft.Json;

namespace Qqyx3RExpansion;

/// <summary>
/// 「箭矢散裂」的运行时状态。放在 buff 的 Data 里，不挂在组件实例上
/// （蓝图组件是共享的，运行时状态必须进 Data）。
/// </summary>
public class ArrowsplitData {
    /// <summary>已经看到本次射击、等它结算完再补打。</summary>
    [JsonProperty]
    public bool Armed;

    /// <summary>正在补打额外箭矢，期间不再响应（防递归）。</summary>
    [JsonProperty]
    public bool Busy;
}

/// <summary>
/// 箭矢散裂（Arrowsplit）：下一次射出的箭矢 / 弩矢分裂成 1d4+1 支，
/// 全部打向同一目标，每支分别做攻击检定；射出后法术消散。
///
/// <para>
/// 实现要点：
/// <list type="number">
/// <item>订阅 <see cref="RuleAttackWithWeapon"/> 的发起者规则；
/// <see cref="OnEventAboutToTrigger"/> 里确认「是弓或弩」并置 <c>Armed</c>；</item>
/// <item><see cref="OnEventDidTrigger"/> 里（第一箭已结算完）掷 1d4+1，
/// 用 <c>Rulebook.Trigger</c> 补打剩余箭数 —— 和游戏原版
/// <c>AbilityCustomCleave</c> / <c>ContextActionAttackWithWeapon</c> 的写法一致；</item>
/// <item>补打期间置 <c>Busy</c>，额外攻击不会再次进入本组件；</item>
/// <item>补打结束后移除 buff —— 原文「必须在施放当轮射出，否则消散」，
/// 射中就立即消耗。</item>
/// </list>
/// </para>
///
/// <para>
/// 房规：游戏里不存在真正的箭矢物品，所以不实现「精制箭矢」的 +1 攻击加值，
/// 补打的每一箭都用本次攻击的攻击加值（<see cref="RuleAttackWithWeapon.AttackBonusPenalty"/> 原样传递）。
/// </para>
/// </summary>
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("c7079beeee8c4b4192746267875e3546")]
public class ArrowsplitAttack : UnitBuffComponentDelegate<ArrowsplitData>,
        IInitiatorRulebookHandler<RuleAttackWithWeapon> {

    public void OnEventAboutToTrigger(RuleAttackWithWeapon evt) {
        if (base.Data.Busy) return;
        if (!IsBowOrCrossbow(evt.Weapon)) return;

        base.Data.Armed = true;
    }

    public void OnEventDidTrigger(RuleAttackWithWeapon evt) {
        if (base.Data.Busy || !base.Data.Armed) return;

        base.Data.Armed = false;
        base.Data.Busy = true;
        try {
            int count = Rulebook.Trigger(new RuleRollDice(
                evt.Initiator, new DiceFormula(1, DiceType.D4))).Result + 1;

            for (int i = 1; i < count; i++) {
                Rulebook.Trigger(new RuleAttackWithWeapon(
                    evt.Initiator, evt.Target, evt.Weapon, evt.AttackBonusPenalty));
            }

            Main.Log?.Log("[箭矢散裂] " + evt.Initiator.CharacterName
                + " 的射击分裂成 " + count + " 支");
        } finally {
            base.Data.Busy = false;
        }

        // 一箭射出，法术结束
        base.Owner.RemoveFact(base.Fact.Blueprint as BlueprintUnitFact);
    }

    /// <summary>原文「箭矢或者弩矢」：长弓、短弓，以及各种弩。</summary>
    private static bool IsBowOrCrossbow(ItemEntityWeapon weapon) {
        if (weapon == null || weapon.Blueprint == null) return false;

        switch (weapon.Blueprint.Category) {
        case WeaponCategory.Longbow:
        case WeaponCategory.Shortbow:
        case WeaponCategory.LightCrossbow:
        case WeaponCategory.HeavyCrossbow:
        case WeaponCategory.HandCrossbow:
        case WeaponCategory.LightRepeatingCrossbow:
        case WeaponCategory.HeavyRepeatingCrossbow:
            return true;
        default:
            return false;
        }
    }
}
