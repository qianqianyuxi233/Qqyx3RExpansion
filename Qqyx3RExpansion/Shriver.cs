using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「忏悔匣（The Shriver）」——3.5《Complete Mage》里的地点奖励，在「传说地点」商店出售。36000 GP。
///
/// <para>
/// 原文：根据受害者的 HD，每两个 HD 获得一项新能力，不同能力累加。
/// 能力仅会在前往该魔法地点时一次性获得，后续 HD 成长不会自动获得新能力。
/// </para>
///
/// <table>
/// <tr><td>1</td><td>不会被战栗</td></tr>
/// <tr><td>2</td><td>不会陷入惊惧或反胃</td></tr>
/// <tr><td>3</td><td>不会陷入畏缩或恶心，强韧 +2</td></tr>
/// <tr><td>4</td><td>不会陷入困惑或疲乏</td></tr>
/// <tr><td>5</td><td>不会陷入力竭，意志 +2</td></tr>
/// <tr><td>6</td><td>快速医疗 2</td></tr>
/// <tr><td>7</td><td>每天一次树肤术（CL 5），快速医疗 3</td></tr>
/// <tr><td>8</td><td>快速医疗 5</td></tr>
/// <tr><td>9</td><td>快速医疗 10，反射 +2</td></tr>
/// </table>
///
/// <para>
/// 快速医疗不随等级叠加（原文是「提高至」），由 <see cref="ContextActionGrantShriver"/>
/// 按 HD 快照只挂一个档位的 buff。
/// </para>
/// </summary>
internal static class Shriver {

    private const int Cost = 36000;

    // ---------- 9 个等级能力 ----------
    private static readonly string[] FeatureGuids = {
        "520c7a6532104e8594c7776d4c87013c", // 1
        "8ae3f258bfcc4c64845b5f0cfc7d5502", // 2
        "57b28cb4cff140e2947f2cd6319f16a3", // 3
        "0e3d83c2679a4f5ea3f4cc1a2975738c", // 4
        "2e6099073004441d9f3d5c2ff8272306", // 5
        "222393bdb9ee43da8aef10bbe225c6b4", // 6
        "a19208376e0d4aaab972809cd0d9792b", // 7
        "0579a94a4cf0461c86c306bd2d149fb3", // 8
        "86598e5efecb4b64b24c3a60235da9a1", // 9
    };

    // ---------- 5 个快速医疗 buff（1 / 2 / 3 / 5 / 10）----------
    internal static readonly string[] FastHealingGuids = {
        "a13c3ff4f7434486b3268742c9f20395",
        "9dfe5ab516924d3b8124c4e2dd1fb46e",
        "2b42a148fd7d4eeca74e0c3150708af9",
        "ff68ff10ef154c7a98669322dbd82ccc",
        "208b7c5c66cb47ae9248960a028056e4",
    };

    // ---------- 树肤术（CL 5，每日一次）----------
    private const string BarkskinBuffGuid = "3e15f3bd21bc4ec9a213b78fa285ff7d";
    private const string BarkskinAbilityGuid = "6828ad1e9bf145cd83abf7906145e5c3";
    private const string BarkskinResourceGuid = "3201378c314346c5af6cfe017c0a57fa";

    // ---------- 消耗品 ----------
    private const string ItemGuid = "84c0b215064b4948aba4e471b56967be";
    private const string ItemAbilityGuid = "e36f3901f4174b5fa46c17ab027f8245";

    internal static void Configure() {
        var icon = LegendaryPlaceItem.BookIcon();

        ConfigureFastHealing();
        ConfigureBarkskin();
        var features = ConfigureFeatures();

        // 消耗品：使用后按当前 HD 一次性发放
        var grant = new ContextActionGrantShriver {
            name = "$Shriver$Grant",
            m_Features = ToRefs(features),
            m_FastHealing = ToBuffRefs(FastHealingGuids),
        };

        LegendaryPlaceItem.Create("Shriver",
            "忏悔匣",
            "忏悔匣是由一座类似于床的框架，以及竖立在上面的数百件机械驱动的利刃、烙铁、铁锯，"
            + "以及爪子般的机件组合而成的。一旦被皮带彻底捆绑好，此装置便开始切割、撕扯、劈砍他的血肉之躯。\n"
            + "你从这场折磨中活了下来。根据你当前的 HD，每 2 HD 获得一项能力（最多 9 项）：\n"
            + "1 免疫战栗；2 免疫惊惧与反胃；3 免疫畏缩与恶心、强韧 +2；4 免疫困惑与疲乏；\n"
            + "5 免疫力竭、意志 +2；6 快速医疗 2；7 每日一次树肤术（CL 5）、快速医疗 3；\n"
            + "8 快速医疗 5；9 快速医疗 10、反射 +2。\n"
            + "能力一次性获得，之后 HD 成长不会追加。",
            FeatureGuids[0], ItemGuid, ItemAbilityGuid, Cost, grant);

        Main.Log?.Log("[忏悔匣] 已注册（36000 GP，按 HD 发能力的消耗品）");
    }

    // ---------- 快速医疗 buff ----------

    private static void ConfigureFastHealing() {
        int[] values = { 1, 2, 3, 5, 10 };
        var icon = LegendaryPlaceItem.BookIcon();

        for (int i = 0; i < FastHealingGuids.Length; i++) {
            BuffConfigurator.New("ShriverFastHealing" + (i + 1), FastHealingGuids[i])
                .SetDisplayName(LocalizationTool.CreateString(
                    "Shriver.FastHealing" + (i + 1) + ".Name", "忏悔匣·快速医疗 " + values[i]))
                .SetDescription(LocalizationTool.CreateString(
                    "Shriver.FastHealing" + (i + 1) + ".Description",
                    "每轮开始时恢复 " + values[i] + " 点生命值。"))
                .SetIcon(icon)
                .AddComponent(new AddEffectFastHealing {
                    name = "$Shriver$FastHealing",
                    Heal = values[i],
                    Bonus = new ContextValue { ValueType = ContextValueType.Simple, Value = 0 },
                })
                .Configure();
        }
    }

    // ---------- 树肤术 ----------

    private static void ConfigureBarkskin() {
        var icon = LegendaryPlaceItem.BookIcon();

        BuffConfigurator.New("ShriverBarkskinBuff", BarkskinBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("Shriver.Barkskin.Name", "树肤术"))
            .SetDescription(LocalizationTool.CreateString("Shriver.Barkskin.Description",
                "皮肤变得像树皮一样坚硬：AC 获得 +3 天生防御增强加值。"))
            .SetIcon(icon)
            .AddComponent(new AddStatBonus {
                name = "$Shriver$BarkskinAC",
                Stat = Kingmaker.EntitySystem.Stats.StatType.AC,
                Descriptor = ModifierDescriptor.NaturalArmorEnhancement,
                Value = 3,
            })
            .Configure();

        AbilityResourceConfigurator.New("ShriverBarkskinResource", BarkskinResourceGuid)
            .SetMaxAmount(ResourceAmountBuilder.New(1))
            .Configure();

        AbilityConfigurator.New("ShriverBarkskin", BarkskinAbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("Shriver.Barkskin.AbilityName", "树肤术"))
            .SetDescription(LocalizationTool.CreateString("Shriver.Barkskin.AbilityDescription",
                "每天一次，以一个标准动作施展树肤术（施法者等级 5）：AC 获得 +3 天生防御增强加值，持续 5 分钟。"))
            .SetIcon(icon)
            .SetType(AbilityType.SpellLike)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .AddComponent(new AbilityEffectRunAction {
                name = "$Shriver$BarkskinApply",
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionApplyBuff {
                            name = "$Shriver$BarkskinBuff",
                            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BarkskinBuffGuid),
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
                                    ValueType = ContextValueType.Simple,
                                    Value = 5,
                                },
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
            .AddComponent(new AbilityResourceLogic {
                name = "$Shriver$BarkskinCost",
                m_RequiredResource = BlueprintTool.GetRef<BlueprintAbilityResourceReference>(BarkskinResourceGuid),
                m_IsSpendResource = true,
                Amount = 1,
            })
            .Configure();
    }

    // ---------- 9 个等级能力 ----------

    private static BlueprintFeature[] ConfigureFeatures() {
        var icon = LegendaryPlaceItem.BookIcon();
        var result = new List<BlueprintFeature>();

        result.Add(MakeFeature(0, "忏悔匣（1）", "你不会被战栗。", null, null, icon));
        result.Add(MakeFeature(1, "忏悔匣（2）", "你不会陷入惊惧或反胃。", null, null, icon,
            UnitCondition.Frightened, UnitCondition.Nauseated));
        result.Add(MakeFeature(2, "忏悔匣（3）", "你不会陷入畏缩或恶心，强韧豁免 +2。",
            StatType.SaveFortitude, null, icon, UnitCondition.Cowering, UnitCondition.Sickened));
        result.Add(MakeFeature(3, "忏悔匣（4）", "你不会陷入困惑或疲乏。", null, null, icon,
            UnitCondition.Confusion, UnitCondition.Fatigued));
        result.Add(MakeFeature(4, "忏悔匣（5）", "你不会陷入力竭，意志豁免 +2。",
            StatType.SaveWill, null, icon, UnitCondition.Exhausted));
        result.Add(MakeFeature(5, "忏悔匣（6）", "你的快速医疗提高至 2 点。", null, null, icon));
        result.Add(MakeFeature(6, "忏悔匣（7）", "每天一次，你可以以一个标准动作施展树肤术（CL 5）。",
            null, BarkskinAbilityGuid, icon));
        result.Add(MakeFeature(7, "忏悔匣（8）", "你的快速医疗提高至 5 点。", null, null, icon));
        result.Add(MakeFeature(8, "忏悔匣（9）", "你的快速医疗提高至 10 点，反射豁免 +2。",
            StatType.SaveReflex, null, icon));

        return result.ToArray();
    }

    private static BlueprintFeature MakeFeature(int index, string name, string description,
            StatType? save, string extraFactGuid, UnityEngine.Sprite icon, params UnitCondition[] immunities) {
        var builder = FeatureConfigurator.New("ShriverTier" + (index + 1), FeatureGuids[index])
            .SetDisplayName(LocalizationTool.CreateString("Shriver.Tier" + (index + 1) + ".Name", name))
            .SetDescription(LocalizationTool.CreateString("Shriver.Tier" + (index + 1) + ".Description", description))
            .SetIcon(icon)
            .SetIsClassFeature();

        if (save.HasValue) {
            builder = builder.AddComponent(new AddStatBonus {
                name = "$Shriver$Save" + (index + 1),
                Stat = save.Value,
                Descriptor = ModifierDescriptor.UntypedStackable,
                Value = 2,
            });
        }

        for (int i = 0; i < immunities.Length; i++) {
            builder = builder.AddComponent(new AddConditionImmunity {
                name = "$Shriver$Immune" + (index + 1) + "_" + i,
                Condition = immunities[i],
            });
        }

        if (!string.IsNullOrEmpty(extraFactGuid)) {
            builder = builder.AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(extraFactGuid),
            });
        }

        return builder.Configure();
    }

    // ---------- 工具 ----------

    private static BlueprintFeatureReference[] ToRefs(BlueprintFeature[] features) {
        var refs = new BlueprintFeatureReference[features.Length];
        for (int i = 0; i < features.Length; i++) {
            refs[i] = features[i].ToReference<BlueprintFeatureReference>();
        }
        return refs;
    }

    private static BlueprintBuffReference[] ToBuffRefs(string[] guids) {
        var refs = new BlueprintBuffReference[guids.Length];
        for (int i = 0; i < guids.Length; i++) {
            refs[i] = BlueprintTool.GetRef<BlueprintBuffReference>(guids[i]);
        }
        return refs;
    }
}
