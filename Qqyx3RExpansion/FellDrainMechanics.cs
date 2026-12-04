using System;
using BlueprintCore.Utils;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Parts;

namespace Qqyx3RExpansion;

/// <summary>
/// 「衰败吸取」的机制：你造成伤害时，给目标一个负向等级；
/// 若目标负向等级总数超过它的生命骰，立刻死亡。
///
/// <para>
/// 订阅 <see cref="RuleDealDamage"/>（全局），检查施法者是否拥有「衰败吸取」专长。
/// 负向等级用游戏原生的 <see cref="UnitPartNegativeLevels.Add"/>，
/// 持续 = min(15, 施法者等级) 小时，不需要强韧检定。
/// </para>
///
/// <para>
/// 「等级总数 > HD 就死」是 3.5 原文，游戏原版没有这条规则，这里自己加判定。
/// </para>
/// </summary>
internal class FellDrainMechanics : IInitiatorRulebookHandler<RuleDealDamage> {
    /// <summary>全局订阅（不绑定具体单位）。</summary>
    public UnitEntityData GetSubscribingUnit() {
        return null;
    }

    public void OnEventAboutToTrigger(RuleDealDamage evt) {
    }

    public void OnEventDidTrigger(RuleDealDamage evt) {
        var caster = evt.Initiator;
        var target = evt.Target;
        if (caster == null || target == null || caster.Descriptor == null || target.Descriptor == null) {
            return;
        }

        // 施法者必须有「衰败吸取」专长
        var feat = BlueprintTool.Get<Kingmaker.Blueprints.Classes.BlueprintFeature>(FellDrain.FeatGuid);
        if (feat == null || !caster.HasFact(feat)) {
            return;
        }

        // 目标必须是活物，且还活着
        if (target.Descriptor.State.IsDead || target.Descriptor.IsUndead) {
            return;
        }

        var levels = target.Ensure<UnitPartNegativeLevels>();
        int casterLevel = Math.Min(15, caster.Progression.CharacterLevel);

        levels.Add(
            EnergyDrainType.Temporary,
            1,
            null,
            TimeSpan.FromHours(casterLevel),
            Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown);

        Main.Log?.Log("[衰败吸取] " + target.CharacterName + " 获得 1 个负向等级（共 "
            + levels.Count + "），持续 " + casterLevel + " 小时");

        // 3.5：负向等级总数 > 生命骰 → 死亡
        if (levels.Count > target.Progression.CharacterLevel) {
            target.Descriptor.State.MarkedForDeath = true;
            Main.Log?.Log("[衰败吸取] " + target.CharacterName
                + " 的负向等级（" + levels.Count + "）超过其生命骰（"
                + target.Progression.CharacterLevel + "），死亡");
        }
    }
}
