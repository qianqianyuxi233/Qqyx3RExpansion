using System;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Parts;

namespace Qqyx3RExpansion;

/// <summary>对实际经过「衰败汲取」超魔的法术伤害应用临时负向等级。</summary>
internal sealed class FellDrainMechanics : IGlobalRulebookHandler<RuleDealDamage> {
    public void OnEventAboutToTrigger(RuleDealDamage evt) {
    }

    public void OnEventDidTrigger(RuleDealDamage evt) {
        // SourceAbility 由法术的伤害动作填写，排除借用施法上下文的武器伤害（如法术打击）。
        if (evt.IsFake || evt.Result <= 0 || evt.SourceAbility?.IsSpell != true) {
            return;
        }

        var context = evt.Reason?.Context;
        var caster = evt.Initiator;
        var target = evt.Target;
        if (context == null || !context.HasMetamagic(FellDrain.FellDrainBit)
            || caster == null || context.MaybeCaster != caster || target == null
            || target.Descriptor.State.IsDead || target.Descriptor.IsUndead) {
            return;
        }

        int hours = Math.Min(15, context.Params.CasterLevel);
        if (hours <= 0) {
            return;
        }

        // 走原版规则，以应用死亡防护等能量吸取免疫及难度设置。临时吸取不需要豁免。
        var drain = context.TriggerRule(new RuleDrainEnergy(caster, target, EnergyDrainType.Temporary,
            TimeSpan.FromHours(hours), DiceFormula.Zero, 1) { ParentContext = context });
        if (drain.Result <= 0) {
            return;
        }

        // 保留按伤害事件处理：本次吸取生效后，负向等级总计超过目标生命骰才死亡。
        int levels = target.Get<UnitPartNegativeLevels>()?.Count ?? 0;
        if (levels > target.Progression.CharacterLevel) {
            target.Descriptor.State.MarkedForDeath = true;
            Main.Log?.Log($"[衰败汲取] {target.CharacterName} 的负向等级（{levels}）超过其生命骰（{target.Progression.CharacterLevel}），死亡");
        }
    }
}
