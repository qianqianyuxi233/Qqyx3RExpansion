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
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;

namespace Qqyx3RExpansion;

/// <summary>
/// 「拣选命运（Choose Destiny）」——3.5《Spell Compendium》，预言系，命运领域 9 环。
///
/// <para>
/// 原文：你得到极限洞察力察知那些将你导向成功的道路。在法术持续的时间内的任何时候，
/// 当你在进行攻击、技能、属性或者豁免检定时，可以进行两次掷骰并选择更高的那个。
/// 迅捷动作，个人，1 轮/每等级。
/// </para>
///
/// <para>
/// <b>游戏里没有命运领域</b>（Cleric Domains 下只有 Air / Animal / Artifice / Chaos / Charm /
/// Community / Darkness / Death / Destruction / Earth / Evil / Fire / Glory / Good / Healing /
/// Knowledge / Law / Liberation / Luck / Madness / Magic / Nobility / Plant / Protection /
/// Repose / Rune / Scalykind / Strength / Sun / Travel / Trickery / War / Water / Weather），
/// 所以做成**牧师 9 环**的神术。
/// </para>
///
/// <para>
/// 效果实现：buff 挂 <see cref="ChooseDestinyFortune"/>，
/// 对所有 d20 检定调用 <c>RuleRollDice.Reroll(fact, takeBest: true)</c>。
/// </para>
/// </summary>
internal static class ChooseDestiny {

    private const string SpellGuid = "fece27a8a7de4b7398fb016b9699cd55";
    private const string BuffGuid = "57670c30f98c4c489fd295c74ccae75e";

    private const int SpellLevel = 9;

    private const string SpellName = "拣选命运";
    private const string SpellDescription =
        "你得到极限洞察力，察知那些将你导向成功的道路。\n"
        + "法术持续时间内，当你进行攻击、技能、属性或豁免检定时，可以掷两次骰并选择更高的那个。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.TrueSeeing.ToString());

        // 1) buff：所有 d20 掷两次取高
        BuffConfigurator.New("ChooseDestinyBuff", BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("ChooseDestiny.Buff.Name", "拣选命运"))
            .SetDescription(LocalizationTool.CreateString("ChooseDestiny.Buff.Description",
                "你看见通向成功的每一条道路。\n"
                + "攻击、技能、属性与豁免检定掷两次骰，取更高的一次。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new ChooseDestinyFortune { name = "$ChooseDestiny$Fortune" })
            .Configure();

        // 2) 法术：迅捷动作、个人、1 轮/等级
        AbilityConfigurator.New("ChooseDestiny", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("ChooseDestiny.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("ChooseDestiny.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Swift)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new SpellComponent {
                name = "$ChooseDestiny$SpellComponent",
                School = SpellSchool.Divination,
            })
            .AddComponent(new ContextRankConfig {
                name = "$ChooseDestiny$Rank",
                m_Type = AbilityRankType.Default,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$ChooseDestiny$ApplyBuff",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionApplyBuff {
                            name = "$ChooseDestiny$Buff",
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
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ClericSpellList.ToString()))
            // 规则 A1：牧师表的法术必须同环进萨满表
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ShamanSpelllist.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;   // 自身增益，不过 SR
                bp.LocalizedDuration = LocalizationTool.CreateString("ChooseDestiny.Duration", "1轮/等级");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("ChooseDestiny.SavingThrow", "无");
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[拣选命运] 已注册：牧师 9 环（游戏无命运领域）");
    }
}
