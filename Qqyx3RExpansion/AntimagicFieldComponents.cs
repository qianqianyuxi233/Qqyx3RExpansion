using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;

namespace Qqyx3RExpansion;

/// <summary>
/// 「反魔场」区域逻辑：进入区域或在区域内时，
/// **召唤生物**和**虚体不死生物**直接消失（这里用「标记死亡」实现）。
///
/// <para>
/// 判定方式：
/// <list type="bullet">
/// <item>召唤生物：<c>unit.Get&lt;UnitPartSummonedMonster&gt;() != null</c>；</item>
/// <item>虚体不死生物：<b>必须同时满足</b>下面两条，不是「或」关系——
///   <list type="bullet">
///   <item>不死：<c>unit.Descriptor.IsUndead</c>（内部检查 <c>UndeadType</c> fact）；</item>
///   <item>虚体：单位的任一 feature 带 <c>AddIncorporealDamageDivisor</c> 或
///   <c>IncorporealACBonus</c> 组件（游戏没有专门的「虚体」标记 fact）。</item>
///   </list>
/// </item>
/// </list>
/// </para>
///
/// <para>
/// 原文是「暂时消失，力场结束后在原处出现」；这里按用户要求简化为**直接杀死**
/// （游戏没有「暂时移出战场再放回」的机制）。
/// </para>
/// </summary>
[TypeId("1cb3a6519ffe4ebb870f1805d8daa4d4")]
public class AntimagicFieldLogic : AbilityAreaEffectLogic {

    public override void OnUnitEnter(MechanicsContext context, AreaEffectEntityData areaEffect,
            UnitEntityData unit) {
        TryBanish(unit);
    }

    public override void OnRound(MechanicsContext context, AreaEffectEntityData areaEffect) {
        if (areaEffect == null) {
            return;
        }

        foreach (var unit in areaEffect.InGameUnitsInside) {
            TryBanish(unit);
        }
    }

    private static void TryBanish(UnitEntityData unit) {
        if (unit == null || unit.Descriptor == null || unit.Descriptor.State.IsDead) {
            return;
        }

        bool summoned = unit.Get<UnitPartSummonedMonster>() != null;
        bool incorporealUndead = unit.Descriptor.IsUndead && IsIncorporeal(unit);
        if (!summoned && !incorporealUndead) {
            return;
        }

        unit.Descriptor.State.MarkedForDeath = true;
        Main.Log?.Log("[反魔场] " + unit.CharacterName
            + (summoned ? "（召唤生物）" : "（虚体不死）") + " 在反魔场中消失");
    }

    private static bool IsIncorporeal(UnitEntityData unit) {
        var features = unit.Descriptor.Progression.Features;
        if (features == null) {
            return false;
        }

        foreach (var feature in features) {
            var blueprint = feature.Blueprint;
            if (blueprint == null || blueprint.ComponentsArray == null) {
                continue;
            }

            foreach (var component in blueprint.ComponentsArray) {
                if (component is AddIncorporealDamageDivisor || component is IncorporealACBonus) {
                    return true;
                }
            }
        }

        return false;
    }
}
