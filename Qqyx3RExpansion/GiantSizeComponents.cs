using Kingmaker.Blueprints;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Conditions;

namespace Qqyx3RExpansion;

internal static partial class GiantSize {
    // 与原版 Ill Omen 相同：比较施法上下文中的等级 Rank，执行单一分支。
    private static Conditional AtCasterLevel(int minimum, GameAction ifTrue, GameAction ifFalse) {
        return new Conditional {
            name = $"$GiantSize$CL{minimum}",
            ConditionsChecker = new ConditionsChecker {
                Conditions = new Condition[] {
                    new ContextConditionCompare {
                        name = $"$GiantSize$CompareCL{minimum}",
                        m_Type = ContextConditionCompare.Type.GreaterOrEqual,
                        CheckValue = new ContextValue {
                            ValueType = ContextValueType.Rank,
                            ValueRank = AbilityRankType.Default,
                        },
                        TargetValue = new ContextValue { ValueType = ContextValueType.Simple, Value = minimum },
                    },
                },
            },
            IfTrue = new ActionList { Actions = new[] { ifTrue } },
            IfFalse = new ActionList { Actions = new[] { ifFalse } },
        };
    }

    private static ContextActionApplyBuff ApplySizeBuff(BlueprintBuff buff) {
        return new ContextActionApplyBuff {
            name = $"$GiantSize$Apply{buff.name}",
            m_Buff = buff.ToReference<BlueprintBuffReference>(),
            // 由原版动作将真实施法上下文传给 BuffCollection，延时也由原版处理。
            IgnoreParentContext = false,
            DurationValue = new ContextDurationValue {
                Rate = DurationRate.Minutes,
                DiceType = DiceType.Zero,
                // 原版即便不掷骰也会先读取骰数，不能留空。
                DiceCountValue = new ContextValue { ValueType = ContextValueType.Simple, Value = 0 },
                BonusValue = new ContextValue { ValueType = ContextValueType.Simple, Value = 1 },
                m_IsExtendable = true,
            },
            IsFromSpell = true,
            ToCaster = true,
            AsChild = false,
        };
    }
}
