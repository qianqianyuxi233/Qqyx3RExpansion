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
/// 施法属性从 <c>evt.ReplaceStat</c> 取（法师智力、术士魅力、牧师感知……各自不同），
/// 所以不需要硬编码任何一个属性。
/// </para>
/// </summary>
[TypeId("941fab2fb2ec4b8c81ebde7e29176cd9")]
public class TrueNameBonus : UnitFactComponentDelegate, IInitiatorRulebookHandler<RuleCalculateAbilityParams> {

    public void OnEventAboutToTrigger(RuleCalculateAbilityParams evt) {
    }

    public void OnEventDidTrigger(RuleCalculateAbilityParams evt) {
        var caster = evt.Initiator;
        if (caster == null || evt.ReplaceStat == null) {
            return;
        }

        var stat = caster.Stats.GetStat<ModifiableValueAttributeStat>(evt.ReplaceStat.Value);
        if (stat == null) {
            return;
        }
        int bonus = stat.Bonus;
        if (bonus <= 0) {
            return;
        }

        evt.Result.DC += bonus;
        evt.Result.CasterLevel += bonus;
    }
}
