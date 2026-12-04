using System.Linq;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.PubSubSystem;

namespace Qqyx3RExpansion;

/// <summary>
/// 「拣选命运」：buff 存续期间，所有 d20 检定（攻击、技能、属性、豁免）掷两次取高。
///
/// <para>
/// 直接用 <c>RuleRollDice.Reroll(fact, takeBest: true)</c> —— 这就是游戏原生的「重掷取高」机制。
/// 在 <c>OnEventAboutToTrigger</c> 里调用，此时骰子还没掷。
/// </para>
///
/// <para>
/// 防递归：如果这次检定已经记录过本 fact 的重掷，就不再添加，
/// 否则 <c>Reroll</c> 可能触发新的 d20 规则导致无限递归。
/// </para>
/// </summary>
[TypeId("e7af680931f7437dadebf08f0b9e2ea8")]
public class ChooseDestinyFortune : UnitBuffComponentDelegate, IInitiatorRulebookHandler<RuleRollD20> {

    public void OnEventAboutToTrigger(RuleRollD20 evt) {
        var unit = base.Owner;
        if (unit == null || evt.Initiator != unit) {
            return;
        }

        // 已经由本 fact 加过重掷就不再叠加（防递归）
        if (evt.Rerolls != null && evt.Rerolls.Any(r => r.Source == base.Fact)) {
            return;
        }

        evt.Reroll(base.Fact, true);
    }

    public void OnEventDidTrigger(RuleRollD20 evt) {
    }
}
