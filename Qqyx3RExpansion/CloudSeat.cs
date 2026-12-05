using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using BlueprintCore.Utils.Types;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.ElementsSystem;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「云座（Cloud Seat）」——3.5《Complete Mage》里的地点奖励，在「传说地点」商店出售。2000 GP。
///
/// <para>
/// 原文：每日一次，获得云座力量的施法者可以以一个迅捷动作施展 2 级或更低的预言法术，
/// 忽略它原本的动作。
/// </para>
///
/// <para>
/// 实现：
/// </para>
/// <list type="number">
/// <item>消耗品使用后给永久特性「云座之力」（带每日 1 次的资源和能力「云座的洞察」）；</item>
/// <item>「云座的洞察」以自由动作准备效果，持续 1 轮；</item>
/// <item>下一次被云座加速的 0–2 环预言法术以迅捷动作施放，并消耗效果和每日次数。</item>
/// </list>
/// </summary>
internal static class CloudSeat {

    // ---------- 本 mod 新增蓝图 GUID ----------
    private const string FeatureGuid    = "ebd491fedb84472e9d956078dc8e3015";
    private const string ResourceGuid   = "31c8608be39f48a198cc7c5118836d89";
    private const string AbilityGuid    = "1d9dbc2a32c649a08881213d0b0c5552";
    private const string BuffGuid      = "66bbe8aede3f40afafe17062236634df";
    internal static BlueprintBuff InsightBuff { get; private set; }

    // 消耗品
    private const string ItemGuid     = "973c57e3aef14bd99caef4bfbb0102ba";
    private const string ItemAbilityGuid = "dc02677bd51241d199f91a83a4f21a90";

    private const int Cost = 2000;

    internal static void Configure() {
        var icon = LegendaryPlaceItem.BookIcon();

        // 1) 每日 1 次的资源
        AbilityResourceConfigurator.New("CloudSeatResource", ResourceGuid)
            .SetMaxAmount(ResourceAmountBuilder.New(1))
            .Configure();

        var resource = BlueprintTool.GetRef<BlueprintAbilityResourceReference>(ResourceGuid);

        // 2) 「云座的洞察」buff：在实际以迅捷动作施放符合条件的法术后消耗。
        InsightBuff = BuffConfigurator.New("CloudSeatInsightBuff", BuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("CloudSeat.Buff.Name", "云座的洞察"))
            .SetDescription(LocalizationTool.CreateString("CloudSeat.Buff.Description",
                "本轮内，你可以用一个迅捷动作施放一个原本需要标准动作或移动动作的 0–2 环预言系法术。"))
            .SetIcon(icon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new CloudSeatChargeOnCast { name = "$CloudSeat$ChargeOnCast", Resource = resource })
            .Configure();

        // 3) 「云座的洞察」只准备效果，不占用迅捷动作，也不立即消耗资源。
        AbilityConfigurator.New("CloudSeatInsight", AbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("CloudSeat.Ability.Name", "云座的洞察"))
            .SetDescription(LocalizationTool.CreateString("CloudSeat.Ability.Description",
                "本轮内，你可以用一个迅捷动作施放一个原本需要标准动作或移动动作的 0–2 环预言系法术。\n"
                + "每日可因此加速一次施法。"))
            .SetIcon(icon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Free)
            .SetCanTargetSelf(true)
            .AddComponent(new AbilityEffectRunAction {
                name = "$CloudSeat$ApplyBuff",
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionApplyBuff {
                            name = "$CloudSeat$Buff",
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
                                    ValueType = ContextValueType.Simple,
                                    Value = 1,
                                },
                            },
                            DurationSeconds = 0f,
                            IsFromSpell = false,
                            IsNotDispelable = false,
                            ToCaster = true,
                            AsChild = false,
                            SameDuration = false,
                        },
                    },
                },
            })
            .AddComponent(new CloudSeatDeferredResourceLogic {
                name = "$CloudSeat$Cost",
                m_RequiredResource = resource,
                m_IsSpendResource = true,
                Amount = 1,
            })
            .Configure();

        // 4) 「云座之力」永久特性
        FeatureConfigurator.New("CloudSeatFeature", FeatureGuid)
            .SetDisplayName(LocalizationTool.CreateString("CloudSeat.Feature.Name", "云座之力"))
            .SetDescription(LocalizationTool.CreateString("CloudSeat.Feature.Description",
                "云座像是一张云形成的凳子、椅子，甚至是王座，色泽从颜料到宝石应有尽有。\n"
                + "每日一次，你可以以一个迅捷动作施展 2 级或更低的预言法术，忽略它原本的动作。"))
            .SetIcon(icon)
            .SetIsClassFeature()
            .AddComponent(new AddAbilityResources {
                name = "$CloudSeat$Resource",
                m_Resource = BlueprintTool.GetRef<BlueprintAbilityResourceReference>(ResourceGuid),
                RestoreAmount = true,
            })
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(AbilityGuid),
            })
            .Configure();

        // 5) 商店里的消耗品
        LegendaryPlaceItem.Create("CloudSeat",
            "云座",
            "云座像是一张云形成的凳子或是椅子，甚至是王座。它的色泽从颜料到宝石应有尽有。\n"
            + "虽然它看上去没有实体，但是它可以支撑一个不大于大型的生物的重量。\n"
            + "每日一次，获得云座力量的施法者可以以一个迅捷动作施展 2 级或更低的预言法术，忽略它原本的动作。",
            FeatureGuid, ItemGuid, ItemAbilityGuid, Cost);

        Main.Log?.Log("[云座] 已注册（2000 GP，商店 99 件）");
    }
}
