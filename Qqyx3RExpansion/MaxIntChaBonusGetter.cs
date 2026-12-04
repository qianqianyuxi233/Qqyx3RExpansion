using System;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Mechanics.Properties;

namespace Qqyx3RExpansion;

/// <summary>
/// 取「智力调整值与魅力调整值中较高的那个」。
///
/// <para>
/// 3.5 原文里很多能力的 DC 用「施法者属性调整值」，但 WotR 的 <c>ContextValue</c>
/// 没有「属性调整值」这种类型（<c>ContextValueType</c> 里没有 StatBonus），也没法取 max。
/// 唯一的办法是自定义一个 <see cref="PropertyValueGetter"/>，
/// 挂到 <c>BlueprintUnitProperty</c> 上，再用 <c>ContextValueType.CasterCustomProperty</c> 引用它。
/// </para>
/// </summary>
[TypeId("c931ac85391b47eb96e57aaca1c071d7")]
public class MaxIntChaBonusGetter : PropertyValueGetter {

    public override int GetBaseValue(UnitEntityData unit) {
        if (unit == null || unit.Stats == null) {
            return 0;
        }

        int intelligence = unit.Stats.Intelligence.Bonus;
        int charisma = unit.Stats.Charisma.Bonus;
        return Math.Max(intelligence, charisma);
    }
}
