using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;

namespace Qqyx3RExpansion;

/// <summary>
/// 「反魔场（Antimagic Field）」——3.5 核心规则，防护系。
/// 牧师 8 / 术士·法师 6 / 魔法领域 6 / 保护领域 6。
///
/// <para>
/// 标准动作，10 尺半径弥漫，10 分钟/等级，无豁免，SR 见说明。
/// </para>
///
/// <para>
/// <b>本次实现的部分</b>：区域存在 + 召唤生物 / 虚体不死进入或位于区域内时直接消失
/// （按用户要求简化为杀死，见 <see cref="AntimagicFieldLogic"/>）。
/// </para>
///
/// <para>
/// <b>未实现</b>（写在代码里备查）：区域内法术/类法术/超自然能力压制、
/// 魔法物品失效、「解除魔法无效」、力墙术/虹光法球例外、神器/神祇例外。
/// 压制部分理论上可以用 <c>UnitCondition.SpellcastingForbidden</c> 等条件实现，
/// 但需要区域对每个单位挂条件 buff，本轮先不做。
/// </para>
/// </summary>
internal static class AntimagicField {

    private const string SpellGuid = "89b8b651be3d42df9032f5d2cb9e29e2";
    private const string BuffGuid = "aad48c12e5df4c91b6f5340b925fee9c";
    private const string AreaGuid = "f62860cbe04a47c985f9558ba3483557";
    /// <summary>游戏自带的「反魔场压制」buff：Units/NPC/…/AntimagicFieldEffectBuff</summary>
    private const string VanillaEffectBuffGuid = "10adb6e25f8f4c52afe826179febfde8";

    private const int ClericLevel = 8;
    private const int ArcaneLevel = 6;

    private const string SpellName = "反魔场";
    private const string SpellDescription =
        "你周围造出隐形的力场，并随你移动。力场半径 10 尺，内部空间不受大多数魔法效应影响。\n"
        + "召唤生物与虚体不死生物进入力场时会消失。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.AntimagicFieldAbility.ToString());

        // 1) 区域效果：10 尺 = 2 格
        // 压制效果复用游戏自带的反魔场 buff（AntimagicFieldEffectBuff，10adb6e2…）：
        // SuppressSpellSchool(全部学派) + SuppressBuffs(全部学派) + AddSpellImmunity(AllSpells)
        AbilityAreaEffectConfigurator.New("AntimagicFieldArea", AreaGuid)
            .SetSizeInCells(2)
            .AddComponent(new AbilityAreaEffectBuff {
                name = "$AntimagicField$Suppress",
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(VanillaEffectBuffGuid),
                CheckConditionEveryRound = false,
            })
            .AddComponent(new AntimagicFieldLogic { name = "$AntimagicField$Logic" })
            .Configure();

        // 2) buff：随施法者移动的区域
        BuffConfigurator.New("AntimagicFieldBuff", BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("AntimagicField.Buff.Name", "反魔场"))
            .SetDescription(LocalizationTool.CreateString("AntimagicField.Buff.Description",
                "你周围 10 尺内的空间不受大多数魔法效应影响。\n"
                + "召唤生物与虚体不死生物进入力场时会消失。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new AddAreaEffect {
                name = "$AntimagicField$Area",
                m_AreaEffect = BlueprintTool.GetRef<BlueprintAbilityAreaEffectReference>(AreaGuid),
            })
            .Configure();

        // 3) 法术本体
        AbilityConfigurator.New("AntimagicField", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("AntimagicField.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("AntimagicField.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new SpellComponent {
                name = "$AntimagicField$SpellComponent",
                School = SpellSchool.Abjuration,
            })
            .AddComponent(new ContextRankConfig {
                name = "$AntimagicField$Rank",
                m_Type = AbilityRankType.Default,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$AntimagicField$ApplyBuff",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionApplyBuff {
                            name = "$AntimagicField$Buff",
                            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BuffGuid),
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
                                m_IsExtendable = true,
                            },
                            DurationSeconds = 0f,
                            IsFromSpell = true,
                            IsNotDispelable = true,   // 原文：解除魔法无法解除
                            ToCaster = true,
                            AsChild = false,
                            SameDuration = false,
                        },
                    },
                },
            })
            .AddToSpellList(ClericLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ClericSpellList.ToString()))
            .AddToSpellList(ClericLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ShamanSpelllist.ToString()))
            .AddToSpellList(ArcaneLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;   // 原文：SR 见说明（本文简化）
                bp.LocalizedDuration = LocalizationTool.CreateString("AntimagicField.Duration", "10分钟/等级");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("AntimagicField.SavingThrow", "无");
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[反魔场] 已注册：牧师 8 / 术士法师 6（简化版：召唤生物与虚体不死消失）");
    }
}
