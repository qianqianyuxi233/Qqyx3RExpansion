using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;

namespace Qqyx3RExpansion;

/// <summary>
/// 「箭矢散裂（Arrowsplit）」——3.5《万法大全》游侠 3 环。
///
/// <para>
/// 原文：咒法系（创造）；言语、材料；1 个迅捷动作；目标自身；无豁免；法术抗力可。
/// 使下一次射出的箭矢或弩矢分裂成 <b>1d4+1</b> 支相同的箭矢，全部击中同一目标，
/// 每支分别进行攻击检定；必须在施法当轮内射出，否则法器消散。
/// </para>
///
/// <para>
/// 实现：一个 1 轮的 buff，挂着 <see cref="ArrowsplitAttack"/>；
/// 射出第一箭并结算后掷 1d4+1，用规则系统补打剩余箭数，然后移除 buff。
/// </para>
///
/// <para>
/// 房规：游戏里没有真正的箭矢物品，所以不实现「精制箭矢」的 +1 攻击加值；
/// 补打的每一箭沿用本次攻击的攻击加值。SR 对武器攻击无意义，法术标记为不检查。
/// </para>
/// </summary>
internal static class Arrowsplit {

    // ---------- 本 mod 新增蓝图 GUID ----------
    private const string SpellGuid = "004d8d71bd2a4e9ca0facbac7ba33893";
    private const string BuffGuid  = "c0668af42e984f3da5babfc72ead59c5";

    // ---------- 原版参照 ----------
    /// <summary>Classes/Ranger/RangerSpellList</summary>
    private const string RangerSpellListGuid = "29f3c338532390546bc5347826a655c4";
    /// <summary>Feats/Manyshot —— 借图标（多重射击，最贴切）</summary>
    private const string ManyshotGuid = "adf54af2a681792489826f7fd1b62889";
    /// <summary>Spells/Level2/CatsGrace —— 个人距离、标准动作的借字段参照</summary>
    private const string CatsGraceGuid = "de7a025d48ad5da4991e7d3c682cf69d";

    private const int SpellLevel = 3;

    private const string SpellName = "箭矢散裂";
    private const string SpellDescription =
        "你下一次射出的箭矢或弩矢会分裂成 1d4+1 支相同的箭矢。\n"
        + "所有箭矢都击中同一个目标，每一支都需要分别进行攻击检定。\n"
        + "你必须在施放本法术的当轮内射出，否则法术消散。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintFeature>(ManyshotGuid);

        BuffConfigurator.New("ArrowsplitBuff", BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("Arrowsplit.Buff.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("Arrowsplit.Buff.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .OnConfigure(bp => {
                bp.Components = new List<BlueprintComponent> {
                    new ArrowsplitAttack { name = "$Arrowsplit$Attack" },
                }.ToArray();
            })
            .Configure();

        AbilityConfigurator.New("Arrowsplit", SpellGuid)
            // 只复制字段：Range = Personal、动画、可用超魔
            .CopyFrom(BlueprintTool.GetRef<BlueprintAbilityReference>(CatsGraceGuid), c => false)
            .SetType(AbilityType.Spell)
            .SetIcon(icon == null ? null : icon.Icon)
            .SetDisplayName(LocalizationTool.CreateString("Arrowsplit.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("Arrowsplit.Description", SpellDescription))
            .AddComponent(new SpellComponent {
                name = "$Arrowsplit$SpellComponent",
                // 咒法系（创造）
                School = SpellSchool.Conjuration,
            })
            // 迅捷动作
            .SetActionType(UnitCommand.CommandType.Swift)
            .AddComponent(new AbilityEffectRunAction {
                name = "$Arrowsplit$ApplyBuff",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionApplyBuff {
                            name = "$Arrowsplit$Buff",
                            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BuffGuid),
                            Permanent = false,
                            UseDurationSeconds = false,
                            // 「施法当轮内射出」→ 1 轮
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
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(RangerSpellListGuid))
            // 原文「法术抗力：可」，但这是武器攻击，SR 无意义 —— 标记为不检查
            .OnConfigure(bp => {
                bp.Range = AbilityRange.Personal;
                bp.ActionType = UnitCommand.CommandType.Swift;
                bp.CanTargetSelf = true;
                bp.CanTargetFriends = false;
                bp.CanTargetEnemies = false;
                bp.CanTargetPoint = false;
                bp.SpellResistance = false;
                bp.EffectOnEnemy = AbilityEffectOnUnit.None;
                bp.EffectOnAlly = AbilityEffectOnUnit.None;
                bp.NotOffensive = false;
                bp.LocalizedDuration = LocalizationTool.CreateString("Arrowsplit.Duration", "1轮");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("Arrowsplit.SavingThrow", "无");
            })
            .Configure();

        Main.Log?.Log("[箭矢散裂] 已注册：游侠 3 环，迅捷动作，下一次射击分裂成 1d4+1 支");
    }
}
