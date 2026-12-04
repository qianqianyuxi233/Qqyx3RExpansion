using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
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

namespace Qqyx3RExpansion;

/// <summary>
/// 「震慑射线（Stun Ray）」——3.5《Spell Compendium》，咒法系（创造）[电击]，
/// 术士 / 法师 7 环。
///
/// <para>
/// 标准动作，近距，射线，1d4+1 轮；强韧部分生效；SR 可。
/// 远程接触命中后，目标震慑 1d4+1 轮；通过强韧豁免则只震慑 1 轮。
/// </para>
/// </summary>
internal static class StunRay {

    private const string SpellGuid = "bb838551280942f7b6bd61172e851a27";
    private const string StunBuffGuid = "a195c8aaa5a7407296e1971aad829a84";

    /// <summary>灼热射线的射线投射物（8cc159ce…）</summary>
    private const string RayProjectileGuid = "8cc159ce94d29fe46a94b80ce549161f";

    private const int SpellLevel = 7;

    private const string SpellName = "震慑射线";
    private const string SpellDescription =
        "一道短促的电流从你举起的手中疾射而出，轻微的臭氧味在之后挥之不去。\n"
        + "对目标做一次远程接触攻击。命中后目标被震慑 1d4+1 轮；"
        + "若目标通过强韧豁免，则只会被震慑 1 轮。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.LightningBolt.ToString());

        // 1) 震慑 buff
        BuffConfigurator.New("StunRayStunBuff", StunBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("StunRay.Buff.Name", "震慑"))
            .SetDescription(LocalizationTool.CreateString("StunRay.Buff.Description",
                "电流窜过你的身体，你无法行动。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new AddCondition {
                name = "$StunRay$Stunned",
                Condition = UnitCondition.Stunned,
            })
            .Configure();

        // 2) 法术本体
        AbilityConfigurator.New("StunRay", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("StunRay.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("StunRay.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetEnemies(true)
            .SetCanTargetFriends(false)
            .SetCanTargetSelf(false)
            .AddComponent(new SpellComponent {
                name = "$StunRay$SpellComponent",
                School = SpellSchool.Conjuration,
            })
            .AddComponent(new SpellDescriptorComponent {
                name = "$StunRay$Descriptor",
                Descriptor = SpellDescriptor.Electricity,
            })
            .AddComponent(new AbilityDeliverProjectile {
                name = "$StunRay$Deliver",
                m_Projectiles = new[] {
                    BlueprintTool.GetRef<BlueprintProjectileReference>(RayProjectileGuid),
                },
                Type = AbilityProjectileType.Simple,
                NeedAttackRoll = true,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$StunRay$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Fortitude,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionSavingThrow {
                            name = "$StunRay$Fort",
                            Type = Kingmaker.EntitySystem.Stats.SavingThrowType.Fortitude,
                            Actions = new ActionList {
                                Actions = new GameAction[] {
                                    new ContextActionConditionalSaved {
                                        name = "$StunRay$Saved",
                                        // 成功：只震慑 1 轮
                                        Succeed = new ActionList {
                                            Actions = new GameAction[] {
                                                MakeApplyBuff("$StunRay$Stun1", 1, 0),
                                            },
                                        },
                                        // 失败：震慑 1d4+1 轮
                                        Failed = new ActionList {
                                            Actions = new GameAction[] {
                                                MakeApplyBuff("$StunRay$StunD4", 1, 1),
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
            // 规则 B：奥术法术加巫师表（7 环不触发炼金 / 魔战）
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WitchSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = true;   // 原文：法术抗力：可
                bp.LocalizedDuration = LocalizationTool.CreateString("StunRay.Duration", "1d4+1轮");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("StunRay.SavingThrow", "强韧豁免部分生效");
                bp.AvailableMetamagic = Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[震慑射线] 已注册：术士/法师 7 环");
    }

    private static ContextActionApplyBuff MakeApplyBuff(string name, int diceCount, int bonus) {
        return new ContextActionApplyBuff {
            name = name,
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(StunBuffGuid),
            Permanent = false,
            UseDurationSeconds = false,
            DurationValue = new ContextDurationValue {
                Rate = DurationRate.Rounds,
                DiceType = diceCount > 0 ? DiceType.D4 : DiceType.Zero,
                DiceCountValue = new ContextValue {
                    ValueType = ContextValueType.Simple,
                    Value = diceCount,
                },
                BonusValue = new ContextValue {
                    ValueType = ContextValueType.Simple,
                    Value = bonus,
                },
            },
            DurationSeconds = 0f,
            IsFromSpell = true,
            IsNotDispelable = false,
            ToCaster = false,
            AsChild = false,
            SameDuration = false,
        };
    }
}
