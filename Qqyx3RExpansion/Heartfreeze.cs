using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「心脏冻毙（Heartfreeze）」——3.5《Complete Mage》，死灵系[寒冷]，
/// 术士 / 法师 6 环。
///
/// <para>
/// 原文：你将目标的心脏用冰霜包裹住。目标立刻变得筋疲力尽，并在 1d3+2 轮后死亡；
/// 强韧豁免成功则只受 5d8 点寒冷伤害，且不会力竭。距离近距，持续时间瞬时，SR 可。
/// </para>
///
/// <para>
/// 实现：施法时对目标做一次强韧豁免 ——
/// 成功 → 直接 5d8 寒冷伤害；
/// 失败 → 挂「心脏冻毙」buff（`Exhausted` + `HeartfreezeDeath`），
/// 持续 1d3+2 轮，buff 到期时宿主心脏碎裂而死。
/// </para>
/// </summary>
internal static class Heartfreeze {

    private const string SpellGuid = "219878414d984b218318288a58ebc167";
    private const string BuffGuid = "593565773d1242ce8455f586f76a8edf";

    private const int SpellLevel = 6;

    private const string SpellName = "心脏冻毙";
    private const string SpellDescription =
        "你将目标的心脏用冰霜包裹住。\n"
        + "目标立刻变得筋疲力尽，并在 1d3+2 轮后死亡。\n"
        + "目标若通过强韧豁免，则只受到 5d8 点寒冷伤害，并且不会力竭。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.Snowball.ToString());
        var snowball = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.Snowball.ToString());

        // 1) 「心脏冻毙」buff：力竭 + 到期死亡
        BuffConfigurator.New("HeartfreezeBuff", BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("Heartfreeze.Buff.Name", "心脏冻毙"))
            .SetDescription(LocalizationTool.CreateString("Heartfreeze.Buff.Description",
                "你的心脏被冰霜包裹，筋疲力尽。\n"
                + "在 1d3+2 轮后，你的心脏会冻碎。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new AddCondition {
                name = "$Heartfreeze$Exhausted",
                Condition = UnitCondition.Exhausted,
            })
            .AddComponent(new HeartfreezeDeath { name = "$Heartfreeze$Death" })
            .Configure();

        // 2) 法术：近距、一个生物、强韧部分
        AbilityConfigurator.New("Heartfreeze", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("Heartfreeze.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("Heartfreeze.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetEnemies(true)
            .SetCanTargetFriends(false)
            .SetCanTargetSelf(false)
            .AddComponent(new SpellComponent {
                name = "$Heartfreeze$SpellComponent",
                School = SpellSchool.Necromancy,
            })
            .AddComponent(new SpellDescriptorComponent {
                name = "$Heartfreeze$Descriptor",
                Descriptor = SpellDescriptor.Cold,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$Heartfreeze$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Fortitude,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionSavingThrow {
                            name = "$Heartfreeze$Fort",
                            Type = Kingmaker.EntitySystem.Stats.SavingThrowType.Fortitude,
                            Actions = new ActionList {
                                Actions = new GameAction[] {
                                    new ContextActionConditionalSaved {
                                        name = "$Heartfreeze$Saved",
                                        // 成功：只吃 5d8 寒冷伤害，不力竭
                                        Succeed = new ActionList {
                                            Actions = new GameAction[] {
                                                new ContextActionDealDamage {
                                                    name = "$Heartfreeze$ColdDamage",
                                                    m_Type = ContextActionDealDamage.Type.Damage,
                                                    DamageType = new DamageTypeDescription {
                                                        Type = DamageType.Energy,
                                                        Energy = DamageEnergyType.Cold,
                                                    },
                                                    Value = new ContextDiceValue {
                                                        DiceType = DiceType.D8,
                                                        DiceCountValue = new ContextValue {
                                                            ValueType = ContextValueType.Simple,
                                                            Value = 5,
                                                        },
                                                        BonusValue = new ContextValue {
                                                            ValueType = ContextValueType.Simple,
                                                            Value = 0,
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                        // 失败：力竭 + 1d3+2 轮后死亡
                                        Failed = new ActionList {
                                            Actions = new GameAction[] {
                                                new ContextActionApplyBuff {
                                                    name = "$Heartfreeze$ApplyBuff",
                                                    m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BuffGuid),
                                                    Permanent = false,
                                                    UseDurationSeconds = false,
                                                    DurationValue = new ContextDurationValue {
                                                        Rate = DurationRate.Rounds,
                                                        DiceType = DiceType.D3,
                                                        DiceCountValue = new ContextValue {
                                                            ValueType = ContextValueType.Simple,
                                                            Value = 1,
                                                        },
                                                        BonusValue = new ContextValue {
                                                            ValueType = ContextValueType.Simple,
                                                            Value = 2,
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
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            // 规则 B：奥术法术加巫师表；6 环（≤6）加炼金术士与魔战士
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WitchSpellList.ToString()))
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.AlchemistSpellList.ToString()))
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.MagusSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.LocalizedDuration = LocalizationTool.CreateString("Heartfreeze.Duration", "瞬时");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("Heartfreeze.SavingThrow", "强韧豁免部分");
                bp.AvailableMetamagic = Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[心脏冻毙] 已注册：术士/法师 6 环");
    }
}
