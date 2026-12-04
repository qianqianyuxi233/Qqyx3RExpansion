using System.Collections.Generic;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Mechanics.Properties;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;

namespace Qqyx3RExpansion;

/// <summary>
/// 「冰封凝视（Freezing Glance）」——3.5《Complete Mage》，惑控系，术士 / 法师 6 环。
///
/// <para>
/// 原文：你的双眼变得如坟墓般寒冷。你获得一种凝视攻击，以一个迅捷动作，
/// 可以指定一个 60 尺内的生物，他必须成功通过意志豁免否则会冰冻在原地。
/// 被冰冻的生物不能移动、攻击、施法或自我防卫，无法动弹，AC 失去敏捷与盾牌加值，
/// 并在 AC 上受到 -4 减值；持续 1 分钟/每施法者等级。
/// </para>
///
/// <para>
/// 实现：法术给施法者挂 1 轮/CL 的「冰封凝视」buff，buff 带出凝视能力；
/// 凝视是迅捷动作、选 60 尺内敌人，意志豁免失败挂「冰冻」buff
/// （`Paralyzed` 条件 + AC -4），持续 1 分钟/CL。
/// 游戏里没有「每轮一次」的通用刷新资源，所以凝视能力做成不限次数，
/// 由玩家自己按每轮一次使用（房规）。
/// </para>
/// </summary>
internal static class FreezingGlance {

    private const string SpellGuid = "72c295925052485da5ec82162cefea55";
    private const string BuffGuid = "a6428c8e5e8e46a085c96a2cf681c7a1";
    private const string GazeAbilityGuid = "457f71219d5b4092bce571cf59650cf0";
    private const string FrozenBuffGuid = "731e5c64349c4b378344d43c77a46114";
    /// <summary>凝视豁免 DC 计算用的自定义属性（16 + max(智力, 魅力) 调整值）</summary>
    private const string FreezingGlanceDCPropertyGuid = "9537867a506342f582c0883bac2f127e";

    private const int SpellLevel = 6;

    private const string SpellName = "冰封凝视";
    private const string SpellDescription =
        "你的双眼变得如坟墓般寒冷，摧毁你所凝视者的生命之火。\n"
        + "你获得一种凝视攻击：以一个迅捷动作，指定一个 60 尺内的生物，"
        + "他必须成功通过意志豁免，否则会冰冻在原地。\n"
        + "被冰冻的生物不能移动、攻击、施法或自我防卫；它在 AC 上失去敏捷与盾牌加值，"
        + "并受到 -4 减值。冰冻持续 1 分钟/每施法者等级。";

    internal static void Configure() {
        // DC 属性：16（10 + 6 环）+ max(智力, 魅力) 调整值
        var dcProperty = BlueprintTool.Create<BlueprintUnitProperty>(
            "FreezingGlanceDCProperty", FreezingGlanceDCPropertyGuid);
        dcProperty.BaseValue = 16;
        dcProperty.ComponentsArray = new BlueprintComponent[] { new MaxIntChaBonusGetter() };

        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.HoldPerson.ToString());

        // 1) 冰冻 buff：不能行动 + AC -4
        BuffConfigurator.New("FreezingGlanceFrozenBuff", FrozenBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("FreezingGlance.Frozen.Name", "冰冻"))
            .SetDescription(LocalizationTool.CreateString("FreezingGlance.Frozen.Description",
                "你被冻结在原地：不能移动、攻击、施法或自我防卫。\n"
                + "你在 AC 上失去敏捷与盾牌加值，并受到 -4 减值。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new AddCondition {
                name = "$FreezingGlance$Paralyzed",
                Condition = UnitCondition.Paralyzed,
            })
            .AddComponent(new AddStatBonus {
                name = "$FreezingGlance$ACPenalty",
                Stat = Kingmaker.EntitySystem.Stats.StatType.AC,
                Descriptor = ModifierDescriptor.Penalty,
                Value = -4,
            })
            .Configure();

        // 2) 凝视能力：迅捷动作，目标一个生物，意志豁免
        AbilityConfigurator.New("FreezingGlanceGaze", GazeAbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("FreezingGlance.Gaze.Name", "冰封凝视"))
            .SetDescription(LocalizationTool.CreateString("FreezingGlance.Gaze.Description",
                "以一个迅捷动作凝视 60 尺内的一个生物。它必须通过意志豁免，"
                + "否则冰冻在原地 1 分钟/每施法者等级。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Long)
            .SetActionType(UnitCommand.CommandType.Swift)
            .SetCanTargetEnemies(true)
            .SetCanTargetFriends(false)
            .SetCanTargetSelf(false)
            .AddComponent(new AbilityEffectRunAction {
                name = "$FreezingGlance$GazeAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Will,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionSavingThrow {
                            name = "$FreezingGlance$WillSave",
                            Type = Kingmaker.EntitySystem.Stats.SavingThrowType.Will,
                            // DC = 10 + 6 环 + max(智力, 魅力) 调整值。
                            // 基础 16 写在自定义 UnitProperty 的 BaseValue 里，属性调整值由
                            // MaxIntChaBonusGetter 提供（ContextValue 本身不支持取属性调整值）。
                            HasCustomDC = true,
                            CustomDC = new ContextValue {
                                ValueType = ContextValueType.CasterCustomProperty,
                                m_CustomProperty = BlueprintTool.GetRef<BlueprintUnitPropertyReference>(
                                    FreezingGlanceDCPropertyGuid),
                            },
                            Actions = new ActionList {
                                Actions = new GameAction[] {
                                    new ContextActionConditionalSaved {
                                        name = "$FreezingGlance$Saved",
                                        Succeed = new ActionList { Actions = new GameAction[0] },
                                        Failed = new ActionList {
                                            Actions = new GameAction[] {
                                                new ContextActionApplyBuff {
                                                    name = "$FreezingGlance$ApplyFrozen",
                                                    m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(FrozenBuffGuid),
                                                    Permanent = false,
                                                    UseDurationSeconds = false,
                                                    DurationValue = new ContextDurationValue {
                                                        Rate = DurationRate.Minutes,
                                                        DiceType = DiceType.Zero,
                                                        DiceCountValue = new ContextValue {
                                                            ValueType = ContextValueType.Simple,
                                                            Value = 0,
                                                        },
                                                        BonusValue = new ContextValue {
                                                            ValueType = ContextValueType.Rank,
                                                            ValueRank = AbilityRankType.Default,
                                                        },
                                                    },
                                                    DurationSeconds = 0f,
                                                    IsFromSpell = true,
                                                    IsNotDispelable = false,
                                                    ToCaster = false,
                                                    AsChild = false,
                                                    SameDuration = false,
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            })
            // 1 分钟/CL 的 rank
            .AddComponent(new ContextRankConfig {
                name = "$FreezingGlance$Rank",
                m_Type = AbilityRankType.Default,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .Configure();

        // 3) 「冰封凝视」buff：带出凝视能力
        BuffConfigurator.New("FreezingGlanceBuff", BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("FreezingGlance.Buff.Name", "冰封凝视"))
            .SetDescription(LocalizationTool.CreateString("FreezingGlance.Buff.Description",
                "你的双眼如坟墓般寒冷：你可以以一个迅捷动作凝视 60 尺内的一个生物，"
                + "意志豁免失败则冰冻在原地 1 分钟/每施法者等级。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(GazeAbilityGuid),
            })
            .Configure();

        // 4) 法术：标准动作、目标自身，给自己挂 1 轮/CL 的凝视 buff
        AbilityConfigurator.New("FreezingGlance", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("FreezingGlance.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("FreezingGlance.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new SpellComponent {
                name = "$FreezingGlance$SpellComponent",
                School = SpellSchool.Enchantment,
            })
            .AddComponent(new ContextRankConfig {
                name = "$FreezingGlance$DurationRank",
                m_Type = AbilityRankType.Default,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$FreezingGlance$ApplyBuff",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionApplyBuff {
                            name = "$FreezingGlance$Buff",
                            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BuffGuid),
                            Permanent = false,
                            UseDurationSeconds = false,
                            DurationValue = new ContextDurationValue {
                                Rate = DurationRate.Rounds,
                                DiceType = DiceType.Zero,
                                DiceCountValue = new ContextValue {
                                    ValueType = ContextValueType.Simple,
                                    Value = 0,
                                },
                                BonusValue = new ContextValue {
                                    ValueType = ContextValueType.Rank,
                                    ValueRank = AbilityRankType.Default,
                                },
                                m_IsExtendable = true,
                            },
                            DurationSeconds = 0f,
                            IsFromSpell = true,
                            IsNotDispelable = false,
                            ToCaster = true,
                            AsChild = false,
                            SameDuration = false,
                        },
                    },
                },
            })
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            // 规则 B：奥术法术加巫师表；6 环（≤6）加炼金术士与魔战士
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WitchSpellList.ToString()))
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.AlchemistSpellList.ToString()))
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.MagusSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;   // 法术本体是自身增益，不该过 SR
                bp.LocalizedDuration = LocalizationTool.CreateString("FreezingGlance.Duration", "1轮/等级");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("FreezingGlance.SavingThrow", "意志过则无效");
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[冰封凝视] 已注册：术士/法师 6 环");
    }
}
