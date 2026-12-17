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
using Kingmaker.UnitLogic.Mechanics.Components;

namespace Qqyx3RExpansion;

/// <summary>
/// 「光之矛（Lucent Lance）」——3.5《Spell Compendium》，变化系，牧师 6 / 术士·法师 5。
///
/// <para>
/// 标准动作，近距，射线，立即，无豁免，SR 可。
/// 远程接触攻击命中后：目盲 1 轮、目眩 1 轮/CL，并造成 1d6/CL（最多 15d6）伤害。
/// </para>
/// </summary>
internal static class LucentLance {

    private const string SpellGuid = "bc9c691a44df46d2a941f43c2ecf2e97";
    private const string BlindBuffGuid = "c3521eac0e574f188d6951c99c544e14";
    private const string DazzleBuffGuid = "8a6301a48b2a4d3a937ffae13a0569e1";

    // 原版灼热射线：投射物控制表现，射线虚拟武器负责远程接触攻击检定。
    private const string RayProjectileGuid = "8cc159ce94d29fe46a94b80ce549161f";
    private const string RayWeaponGuid = "f6ef95b1f7bb52b408a5b345a330ffe8";

    private const int ClericLevel = 6;
    private const int ArcaneLevel = 5;

    private const string SpellName = "光之矛";
    private const string SpellDescription =
        "你唤来光与暗的永恒力量，让周围的光聚集在手中的水晶棒上，迸发成一束如锋利长矛般闪耀的光芒。\n"
        + "对目标做一次远程接触攻击。命中则目标目盲 1 轮、目眩 1 轮/每施法者等级，"
        + "并受到每施法者等级 1d6（最多 15d6）的伤害。";

    internal static void Configure() {
        var icon = IconLoader.Load("Art2026/lucent_lance.png");

        // 1) 目盲 / 目眩 buff
        BuffConfigurator.New("LucentLanceBlindBuff", BlindBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("LucentLance.Blind.Name", "光之矛：目盲"))
            .SetDescription(LocalizationTool.CreateString("LucentLance.Blind.Description",
                "强烈的光芒刺瞎了你的双眼。"))
            .SetIcon(icon)
            .AddComponent(new AddCondition {
                name = "$LucentLance$Blind",
                Condition = UnitCondition.Blindness,
            })
            .Configure();

        BuffConfigurator.New("LucentLanceDazzleBuff", DazzleBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("LucentLance.Dazzle.Name", "光之矛：目眩"))
            .SetDescription(LocalizationTool.CreateString("LucentLance.Dazzle.Description",
                "你的眼睛被强光刺得发花。"))
            .SetIcon(icon)
            .AddComponent(new AddCondition {
                name = "$LucentLance$Dazzle",
                Condition = UnitCondition.Dazzled,
            })
            .Configure();

        // 2) 法术本体
        AbilityConfigurator.New("LucentLance", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("LucentLance.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("LucentLance.Description", SpellDescription))
            .SetIcon(icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetPoint(false)
            .SetCanTargetEnemies(true)
            .SetCanTargetFriends(false)
            .SetCanTargetSelf(false)
            .AddComponent(new SpellComponent {
                name = "$LucentLance$SpellComponent",
                School = SpellSchool.Transmutation,
            })
            .AddComponent(new AbilityDeliverProjectile {
                name = "$LucentLance$Deliver",
                m_Projectiles = new[] {
                    BlueprintTool.GetRef<BlueprintProjectileReference>(RayProjectileGuid),
                },
                Type = AbilityProjectileType.Simple,
                NeedAttackRoll = true,
                m_Weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(RayWeaponGuid),
            })
            .AddComponent(new ContextRankConfig {
                name = "$LucentLance$DamageRank",
                m_Type = AbilityRankType.DamageDice,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
                m_UseMax = true,
                m_Max = 15,
            })
            .AddComponent(new ContextRankConfig {
                name = "$LucentLance$DurationRank",
                m_Type = AbilityRankType.Default,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$LucentLance$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        // 1d6/CL（最多 15d6）
                        new ContextActionDealDamage {
                            name = "$LucentLance$Damage",
                            m_Type = ContextActionDealDamage.Type.Damage,
                            DamageType = new DamageTypeDescription {
                                Type = DamageType.Untyped,
                            },
                            Value = new ContextDiceValue {
                                DiceType = DiceType.D6,
                                DiceCountValue = new ContextValue {
                                    ValueType = ContextValueType.Rank,
                                    ValueRank = AbilityRankType.DamageDice,
                                },
                                BonusValue = new ContextValue {
                                    ValueType = ContextValueType.Simple,
                                    Value = 0,
                                },
                            },
                        },
                        // 目盲 1 轮
                        new ContextActionApplyBuff {
                            name = "$LucentLance$Blind",
                            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BlindBuffGuid),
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
                                    ValueType = ContextValueType.Simple,
                                    Value = 1,
                                },
                            },
                            DurationSeconds = 0f,
                            IsFromSpell = true,
                            IsNotDispelable = false,
                            ToCaster = false,
                            AsChild = false,
                            SameDuration = false,
                        },
                        // 目眩 1 轮/CL
                        new ContextActionApplyBuff {
                            name = "$LucentLance$Dazzle",
                            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(DazzleBuffGuid),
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
            })
            .AddToSpellList(ClericLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ClericSpellList.ToString()))
            // A1：牧师表 → 萨满同环
            .AddToSpellList(ClericLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ShamanSpelllist.ToString()))
            // A2：牧师表 + ≤6 环 + 战斗类型 → 审判者 / 战斗祭司
            .AddToSpellList(ClericLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.InquisitorSpellList.ToString()))
            .AddToSpellList(ClericLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WarpriestSpelllist.ToString()))
            .AddToSpellList(ArcaneLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            // B：奥术侧巫师表；≤6 环再加魔战士与炼金术士
            .AddToSpellList(ArcaneLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WitchSpellList.ToString()))
            .AddToSpellList(ArcaneLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.MagusSpellList.ToString()))
            .AddToSpellList(ArcaneLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.AlchemistSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = true;   // 原文：法术抗力：有
                bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                bp.LocalizedDuration = LocalizationTool.CreateString("LucentLance.Duration", "立即");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("LucentLance.SavingThrow", "无");
                bp.AvailableMetamagic = Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[光之矛] 已注册：牧师 6 / 术士·法师 5，萨满 6");
    }
}
