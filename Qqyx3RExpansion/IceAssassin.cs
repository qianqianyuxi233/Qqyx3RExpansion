using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「冰魅杀手（Ice Assassin）」——3.5《Complete Mage》，幻术系，术士 / 法师 9 环。
///
/// <para>
/// 原文：造出一个逼真的生物——某个现有生物近乎完美的复制品，完全由冰组成。
/// 冰魅杀手拥有本体生物的所有技能、属性和记忆，但只有一个意图：杀死本体。
/// 它有寒系亚种特性（免疫寒冷、火焰脆弱），处于你的绝对控制之下；
/// 同一时间只能有一个，再造第二个时第一个立即消失。
/// </para>
///
/// <para>
/// <b>简化实现</b>：目标接触后，用目标的 <c>BlueprintUnit</c> 生成一个复制品
/// （`EntityCreator.SpawnUnit`，Toybox 的 Copy Unit 同款 API），
/// 切换为**玩家阵营**，并挂「寒系构造体」buff（免疫寒冷）。
/// 同一时间只保留一个。
/// </para>
///
/// <para>
/// <b>做不到的部分</b>（写在这里备查，玩家描述不写）：
/// 蓝图级复制不带目标当前的临时 buff / 临时装备；
/// 火焰易伤（双倍火伤）没有现成组件，未实现；
/// 死亡时 20 尺 1d6/CL 寒冷爆裂未实现（需要死亡 hook）；
/// 20000 GP 钻石材料成分游戏里没有对应机制。
/// </para>
/// </summary>
internal static class IceAssassin {

    private const string SpellGuid = "32019f8722f44fbda97e9f74664d4a2f";
    private const string FrostBuffGuid = "6a7781dda0da42378cf8f4010e492cf8";

    private const int SpellLevel = 9;

    private const string SpellName = "冰魅杀手";
    private const string SpellDescription =
        "你造出一个近乎完美的生物复制品，完全由冰组成。\n"
        + "冰之复制品受你控制，为你作战；它是寒系构造体，免疫寒冷伤害。\n"
        + "同一时间你只能拥有一个冰魅杀手，创造第二个时第一个会立即瓦解。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.IcyPrisonMass.ToString());

        // 1) 寒系构造体 buff：免疫寒冷
        BuffConfigurator.New("IceAssassinFrostBuff", FrostBuffGuid)
            .SetDisplayName(LocalizationTool.CreateString("IceAssassin.Frost.Name", "寒系构造体"))
            .SetDescription(LocalizationTool.CreateString("IceAssassin.Frost.Description",
                "这具躯体完全由冰构成：免疫寒冷伤害。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new AddEnergyImmunity {
                name = "$IceAssassin$ColdImmune",
                Type = DamageEnergyType.Cold,
            })
            .Configure();

        // 2) 法术：9 环、接触、目标一个生物
        AbilityConfigurator.New("IceAssassin", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("IceAssassin.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("IceAssassin.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Touch)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetEnemies(true)
            .SetCanTargetFriends(false)
            .SetCanTargetSelf(false)
            .AddComponent(new SpellComponent {
                name = "$IceAssassin$SpellComponent",
                School = SpellSchool.Illusion,
            })
            .AddComponent(new SpellDescriptorComponent {
                name = "$IceAssassin$Descriptor",
                Descriptor = SpellDescriptor.Cold,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$IceAssassin$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        new ContextActionSpawnIceAssassin {
                            name = "$IceAssassin$Spawn",
                            m_FrostBuff = BlueprintTool.GetRef<BlueprintBuffReference>(FrostBuffGuid),
                        },
                    },
                },
            })
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;
                bp.LocalizedDuration = LocalizationTool.CreateString("IceAssassin.Duration", "立即");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("IceAssassin.SavingThrow", "无");
                bp.AvailableMetamagic = Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[冰魅杀手] 已注册：术士/法师 9 环（简化版）");
    }
}
