using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.FactLogic;

namespace Qqyx3RExpansion;

/// <summary>
/// 「真名」：施法时把施法关键属性的调整值额外加一次到 DC 与施法者等级上。
///
/// <para>
/// 游戏里 DC = 10 + 环级 + 施法属性调整值（`RuleCalculateAbilityParams`）。
/// 原文的「DC 增加一倍调整值」= 再加一次调整值；
/// 「施法者等级增加调整值」= `AbilityParams.CasterLevel += bonus`（克服 SR 与解除检定都用它）。
/// </para>
///
/// <para>
/// 施法属性遵循原版规则：优先使用显式覆盖，否则读取法术书的施法属性。
/// </para>
/// </summary>
[TypeId("941fab2fb2ec4b8c81ebde7e29176cd9")]
public class TrueNameBonus : UnitFactComponentDelegate, IInitiatorRulebookHandler<RuleCalculateAbilityParams> {

    public void OnEventAboutToTrigger(RuleCalculateAbilityParams evt) {
    }

    public void OnEventDidTrigger(RuleCalculateAbilityParams evt) {
        var caster = evt.Initiator;
        var spell = evt.Spell;
        if (caster == null || spell?.IsSpell != true || evt.Result == null || spell.GetComponent<Psionics.PsionicAbilityComponent>() != null) {
            return;
        }

        int bonus;
        if (evt.ReplaceStatBonusModifier is int replacement) {
            bonus = replacement;
        } else {
            var stat = evt.ReplaceStat ?? evt.Spellbook?.Blueprint.CastingAttribute ?? StatType.Charisma;
            if (evt.ReplaceStat.HasValue && caster.State.Features.DomainsByIntelligenceFeature && spell.IsDomainAbility) {
                stat = StatType.Intelligence;
            }
            bonus = stat == StatType.BaseAttackBonus
                ? caster.Stats.BaseAttackBonus
                : (caster.Stats.GetStat<ModifiableValueAttributeStat>(stat) ?? caster.Stats.Charisma).Bonus;
        }
        if (bonus <= 0) {
            return;
        }

        if (!evt.IgnoreDCBonuses) {
            evt.Result.DC += bonus;
        }
        evt.Result.CasterLevel += bonus;
    }
}
