using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「超魔风暴（Metamagic Storm）」——3.5《Complete Mage》里的地点奖励，
/// 在「传说地点」商店出售。5000 GP，库存 99。
///
/// <para>
/// 原文：一个成功从超魔风暴中抽取能量的施法者能拿到一个超魔专长作为奖励专长
/// （必须满足该专长的先决条件）。
/// </para>
///
/// <para>
/// 由于原版没有「非升级时弹出专长选择」的机制，这里按「一个超魔专长一个商品」处理。
/// 并且每份超魔风暴**只能吃一次**：
/// </para>
///
/// <list type="number">
/// <item>使用任意一份 → 获得该份对应的超魔专长 + 标记特性「超魔风暴（已激活）」；</item>
/// <item>标记存在期间，再用任何一份超魔风暴都**无效**；</item>
/// <item>「超魔风暴（已激活）」自带能力「**遣散超魔风暴力量**」——
/// 使用后删掉当初拿到的那个专长与标记，才能重新吃新的超魔风暴。</item>
/// </list>
/// </summary>
internal static class MetamagicStorm {

    /// <summary>一个超魔风暴商品。</summary>
    private sealed class Def {
        public string Key;
        public string Name;
        public string FeatGuid;
        public string ItemGuid;
        public string AbilityGuid;
    }

    private const int Cost = 5000;

    // ---------- 框架蓝图 GUID ----------
    /// <summary>「超魔风暴（已激活）」标记特性</summary>
    private const string MarkerGuid = "8aa916c63c744f7d9a0ebfc0651c992f";
    /// <summary>「遣散超魔风暴力量」能力</summary>
    private const string DispelAbilityGuid = "97906f52eb814f5b88ef1d569ec06ad4";

    /// <summary>纯原版 11 个超魔专长。</summary>
    private static readonly Def[] Defs = {
        new Def { Key = "Empower", Name = "法术强效",
            FeatGuid = FeatureRefs.EmpowerSpellFeat.ToString(),
            ItemGuid = "fc48019c85074b77be81fee77ff7b7f7", AbilityGuid = "96eb8903d525444fa8bbdb46a6640479" },
        new Def { Key = "Maximize", Name = "法术极效",
            FeatGuid = FeatureRefs.MaximizeSpellFeat.ToString(),
            ItemGuid = "de358a717216481fbc4f93c99a953541", AbilityGuid = "fa4f68e58fa941368a133fecea5b6759" },
        new Def { Key = "Extend", Name = "法术延时",
            FeatGuid = FeatureRefs.ExtendSpellFeat.ToString(),
            ItemGuid = "78755df7b2d34fe0b3b1240ca48e5f10", AbilityGuid = "e157c624c1b644679eca194628408d27" },
        new Def { Key = "Quicken", Name = "法术瞬发",
            FeatGuid = FeatureRefs.QuickenSpellFeat.ToString(),
            ItemGuid = "6da34725db79439bb84eba5d6b52d7d5", AbilityGuid = "61ef9134a73e45bb96b1e7f5e1d18b95" },
        new Def { Key = "Persistent", Name = "法术顽强",
            FeatGuid = FeatureRefs.PersistentSpellFeat.ToString(),
            ItemGuid = "59252d5378da42448f6032df81f2874d", AbilityGuid = "e14ac5db3c1c4141b7da1a9245eefff0" },
        new Def { Key = "Reach", Name = "法术及远",
            FeatGuid = FeatureRefs.ReachSpellFeat.ToString(),
            ItemGuid = "593c098eaaf04fb4bd60d0dcce6b7d1a", AbilityGuid = "a35472746a264085b7ef7306e9998d32" },
        new Def { Key = "Selective", Name = "法术甄选",
            FeatGuid = FeatureRefs.SelectiveSpellFeat.ToString(),
            ItemGuid = "a27e78589df24e2bb0e532d78d974565", AbilityGuid = "ba5c8e4a00e14a09888298567d964ef3" },
        new Def { Key = "Heighten", Name = "法术升阶",
            FeatGuid = FeatureRefs.HeightenSpellFeat.ToString(),
            ItemGuid = "cb715c51422348f983a76d2cbb9538d8", AbilityGuid = "24ca7ab65dd14ebfa86ed9a6a66dab2e" },
        new Def { Key = "Bolstered", Name = "法术增福",
            FeatGuid = FeatureRefs.BolsteredSpellFeat.ToString(),
            ItemGuid = "6e647c8b733848a3888be0b96892bb2e", AbilityGuid = "d67a169d6e7c4d79affbd3439a3bf2c3" },
        new Def { Key = "CompletelyNormal", Name = "完全正常法术",
            FeatGuid = FeatureRefs.CompletelyNormalSpellFeat.ToString(),
            ItemGuid = "d8fa84640ae0427baf2c4d5d815c2490", AbilityGuid = "626222253128464eba15ae9fca6d71f1" },
        new Def { Key = "Intensified", Name = "法术强化",
            FeatGuid = FeatureRefs.IntensifiedSpell.ToString(),
            ItemGuid = "2727fd1f81374250a46c914db5ad51a2", AbilityGuid = "d9d1191d33724558a3efa74da830d67d" },
    };

    internal static void Configure() {
        var icon = LegendaryPlaceItem.BookIcon();

        // 1) 「遣散超魔风暴力量」能力
        var dispel = AbilityConfigurator.New("DispelMetamagicStorm", DispelAbilityGuid)
            .SetDisplayName(LocalizationTool.CreateString("MetamagicStorm.Dispel.Name", "遣散超魔风暴力量"))
            .SetDescription(LocalizationTool.CreateString("MetamagicStorm.Dispel.Description",
                "你散去超魔风暴留在体内的力量：删掉它曾经赋予你的超魔专长，\n"
                + "并移除「超魔风暴（已激活）」。之后你可以再次从超魔风暴中获取力量。"))
            .SetIcon(icon)
            .SetType(AbilityType.Supernatural)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .AddComponent(new AbilityEffectRunAction {
                name = "$MetamagicStorm$DispelAction",
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionDispelMetamagicStorm {
                            name = "$MetamagicStorm$Dispel",
                            m_Marker = BlueprintTool.GetRef<BlueprintFeatureReference>(MarkerGuid),
                        },
                    },
                },
            })
            .Configure();

        // 2) 标记特性「超魔风暴（已激活）」，自带遣散能力
        FeatureConfigurator.New("MetamagicStormActivated", MarkerGuid)
            .SetDisplayName(LocalizationTool.CreateString("MetamagicStorm.Marker.Name", "超魔风暴（已激活）"))
            .SetDescription(LocalizationTool.CreateString("MetamagicStorm.Marker.Description",
                "超魔风暴的力量仍在你体内流动。\n"
                + "在你遣散它之前，再使用新的超魔风暴不会有效果。"))
            .SetIcon(icon)
            .SetIsClassFeature()
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                BlueprintTool.GetRef<BlueprintUnitFactReference>(DispelAbilityGuid),
            })
            .Configure();

        // 3) 11 份超魔风暴商品
        foreach (var def in Defs) {
            var grant = new ContextActionGrantMetamagicStorm {
                name = "$MetamagicStorm$Grant",
                m_Feature = BlueprintTool.GetRef<BlueprintFeatureReference>(def.FeatGuid),
                m_Marker = BlueprintTool.GetRef<BlueprintFeatureReference>(MarkerGuid),
            };

            LegendaryPlaceItem.Create("MetamagicStorm" + def.Key,
                "超魔风暴（" + def.Name + "）",
                "超魔风暴就像夜空中一片多重色彩的闪烁光芒：绿色、蓝色、红色和紫色的光芒以无尽的排列闪烁，"
                + "在漆黑的天幕中形成一抹宝石般的阴影。它没有声音，但下方的土地上弥漫着一阵甜美的香气。\n"
                + "你成功从中抽取了能量，获得「超魔：" + def.Name + "」作为奖励专长，"
                + "并获得「超魔风暴（已激活）」——在遣散之前无法再次获得超魔风暴的好处。",
                def.FeatGuid, def.ItemGuid, def.AbilityGuid, Cost, grant);
        }

        Main.Log?.Log("[超魔风暴] 已注册 11 份商品 + 「已激活」标记 + 遣散能力");
    }
}
