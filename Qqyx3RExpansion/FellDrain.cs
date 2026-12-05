using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.PubSubSystem;
using System.Linq;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Abilities;
using TabletopTweaks.Core.MechanicsChanges;
using TabletopTweaks.Core.Utilities;
using TabletopTweaks.Core.ModLogic;

namespace Qqyx3RExpansion;

/// <summary>
/// 「衰败吸取（Fell Drain）」——3.5《Libris Mortis》，超魔专长。
///
/// <para>
/// 效果：把一个造成伤害的法术改成「伤害 + 给目标 1 个负向等级」；
/// 若目标负向等级总数超过其生命骰，它当场死亡；
/// 否则负向等级在 min(15, 施法者等级) 小时后消失（不需要强韧检定）。
/// 占用高两级法术位。
/// </para>
///
/// <para>
/// 实现基于 <see cref="CustomMetamagicFramework"/>：游戏原版 <c>Metamagic</c> 枚举
/// 12 个位全占，但高位空闲，可以像 TTT-Core 那样注册「自定义超魔」。
/// 专长本身是标准超魔专长：<c>AddMetamagicFeat { Metamagic = 自定义位 }</c>。
/// 实际效果由 <see cref="FellDrainMechanics"/>（全局订阅 <c>RuleDealDamage</c>）实现。
/// </para>
/// </summary>
internal static class FellDrain {

    /// <summary>「衰败吸取」专长</summary>
    internal const string FeatGuid = "c7faef596d9f4f8abf2ef0d1560d6a86";

    /// <summary>自定义超魔位：2^27，TTT 的枚举最高到 2^26（Twin）</summary>
    internal static readonly Metamagic FellDrainBit = (Metamagic)134217728;

    /// <summary>占用高两级法术位</summary>
    private const int SpellLevelCost = 2;

    private const string FeatName = "衰败吸取";
    private const string FeatDescription =
        "（超魔）你可以改变一个对敌人造成伤害的法术：在造成伤害的同时，给目标一个负向等级。\n"
        + "如果目标身上所有负向等级的总数超过它的生命骰，它会立即死亡。\n"
        + "若目标存活，负向等级会在 min(15, 你的施法者等级) 小时后消失，不需要强韧豁免。\n"
        + "衰败吸取的法术占用高两级的法术位。";

    /// <summary>
    /// TTT-Core 的 <c>Main</c> 是 internal，但 <c>TTTContext</c> 字段是 public static，
    /// 反射拿一次。
    /// </summary>
    private static ModContextBase GetTttContext() {
        try {
            var type = typeof(MetamagicExtention).Assembly.GetType("TabletopTweaks.Core.Main");
            var field = type?.GetField("TTTContext",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            return field?.GetValue(null) as ModContextBase;
        } catch (System.Exception e) {
            Main.Log?.Error("[衰败吸取] 拿 TTTContext 失败: " + e.Message);
            return null;
        }
    }

    /// <summary>递归检查法术的 action 里有没有造成伤害的动作（含豁免分支里的）。</summary>
    private static bool SpellDealsDamage(BlueprintAbility spell) {
        if (spell == null || spell.ComponentsArray == null) {
            return false;
        }

        foreach (var component in spell.ComponentsArray) {
            if (component is AbilityEffectRunAction runAction && HasDamageAction(runAction.Actions)) {
                return true;
            }
        }

        return false;
    }

    private static bool HasDamageAction(ActionList list) {
        if (list == null || list.Actions == null) {
            return false;
        }

        foreach (var action in list.Actions) {
            if (action is ContextActionDealDamage) {
                return true;
            }
            if (action is ContextActionSavingThrow savingThrow && HasDamageAction(savingThrow.Actions)) {
                return true;
            }
            if (action is ContextActionConditionalSaved saved
                && (HasDamageAction(saved.Succeed) || HasDamageAction(saved.Failed))) {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 照抄 TTT-Base 的 <c>IntensifiedSpell.UpdateSpells</c>：
    /// 用 <c>SpellTools.GetAllSpells(false)</c> + <c>AbilityAndVariants</c> + <c>AbilityAndStickyTouch</c>
    /// 展开所有法术与变体，再用 TTT 的 <c>FlattenAllActions</c> 递归找 <c>ContextActionDealDamage</c>，
    /// 只有确实造成伤害的法术才开放这一位。
    /// </summary>
    private static void OpenOnDamageSpells() {
        int opened = 0;
        int already = 0;
        try {
            foreach (var spell in SpellTools.GetAllSpells(false)
                .SelectMany(s => BlueprintExtentions.AbilityAndVariants(s))
                .SelectMany(s => BlueprintExtentions.AbilityAndStickyTouch(s))
                .ToArray()) {
                if (spell == null) {
                    continue;
                }

                if (MetamagicHelper.HasMetamagic(spell.AvailableMetamagic, FellDrainBit)) {
                    already++;
                    continue;
                }

                bool dealsDamage = BlueprintExtentions.FlattenAllActions(spell)
                    .OfType<ContextActionDealDamage>()
                    .Any();
                if (!dealsDamage) {
                    continue;
                }

                spell.AvailableMetamagic |= FellDrainBit;
                opened++;
            }
        } catch (System.Exception e) {
            Main.Log?.Error("[衰败吸取] 遍历法术失败: " + e.Message);
        }

        Main.Log?.Log("[衰败吸取] 开放 " + opened + " 个法术（检测到 ContextActionDealDamage）；"
            + already + " 个原本已有");
    }

    internal static void Configure() {
        // 视觉上沿用「顽强法术」的超魔图标（同一套超魔底板）
        var icon = Metamagic.Persistent.SpellIcon();

        // 1) 专长：标准超魔专长形态（Metamagic 用 TTT 体系允许的高位）
        var feat = FeatureConfigurator.New("FellDrain", FeatGuid)
            .SetDisplayName(LocalizationTool.CreateString("FellDrain.Name", FeatName))
            .SetDescription(LocalizationTool.CreateString("FellDrain.Description", FeatDescription))
            .SetIcon(icon)
            .SetIsClassFeature()
            .AddComponent(new AddMetamagicFeat {
                name = "$FellDrain$Metamagic",
                Metamagic = FellDrainBit,
            })
            .Configure();

        // 2) 注册到 TabletopTweaks-Core（它负责收集 / 环数 / 图标 / UI 文本）
        MetamagicExtention.RegisterMetamagic(
            GetTttContext(),
            FellDrainBit,
            FeatName,
            icon,
            SpellLevelCost,
            null,
            new FellDrainMechanics(),
            feat);

        // 3) 加入专长池
        try {
            FeatPools.AddToBasicFeats(feat);
        } catch (System.Exception e) {
            Main.Log?.Error("[衰败吸取] 加入专长池失败: " + e.Message);
        }

//         // 4) 给「能造成伤害」的法术开放这一位。
        //    原版超魔（强效 / 极效）是在每个法术蓝图里手写 AvailableMetamagic 的，
        //    我们没有那个条件逐个改，就用 TTT 的 GetAllSpells 遍历：
        //    凡是 AvailableMetamagic 含 Empower 的（即能强效的、有可变数值的伤害法术），
        //    都加上我们的位。
        OpenOnDamageSpells();



        Main.Log?.Log("[衰败吸取] 已通过 TTT 注册：+2 环自定义超魔");
    }
}
