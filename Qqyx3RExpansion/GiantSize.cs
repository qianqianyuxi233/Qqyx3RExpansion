using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Components;

namespace Qqyx3RExpansion;

/// <summary>
/// 「巨兽术（Giant Size）」——3.5《Spell Compendium》，变化系，法师 7 环。
///
/// <para>
/// 标准动作，个人，1 分钟。施法者变成超大型 / 巨型 / 超巨型（取决于施法者等级）：
/// </para>
///
/// <table>
/// <tr><td>CL</td><td>体型</td><td>力量</td><td>敏捷</td><td>体质</td><td>天防</td></tr>
/// <tr><td>1–15</td><td>超大型</td><td>+16</td><td>−2</td><td>+4</td><td>+3</td></tr>
/// <tr><td>16–18</td><td>巨型</td><td>+24</td><td>−2</td><td>+4</td><td>+7</td></tr>
/// <tr><td>19+</td><td>超巨型</td><td>+32</td><td>−2</td><td>+12</td><td>+12</td></tr>
/// </table>
///
/// <para>
/// 实现：三个 buff（Huge / Gargantuan / Colossal），
/// 档案各自挂 <c>ChangeUnitSize</c> + 属性加值 + 天生防御；
/// 法术按施法者等级选一个，用原版法术动作挂上。
/// </para>
/// </summary>
internal static partial class GiantSize {

    private const string SpellGuid = "e880635150524ab3a79917b8364307b4";
    private const string HugeBuffGuid = "2f29ee19d59d4e07b560e30425bb0016";
    private const string GargantuanBuffGuid = "aa88850f97f04333a365710cd311a40c";
    private const string ColossalBuffGuid = "29154ee353874baaacd7b5feb7944353";

    private const int SpellLevel = 7;

    private const string SpellName = "巨兽术";
    private const string SpellDescription =
        "你变成了一个庞然巨物。根据你的施法者等级，你的体型变为超大型（1–15 级）、"
        + "巨型（16–18 级）或超巨型（19 级以上），并获得相应的力量、敏捷、体质与天防调整。\n"
        + "力量 +16/+24/+32，敏捷 −2，体质 +4/+4/+12，天防 +3/+7/+12。";

    internal static void Configure() {
        var icon = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.EnlargePerson.ToString());

        // 1) 三个体型 buff
        var huge = ConfigureBuff("GiantSizeHuge", "巨兽术（超大型）", HugeBuffGuid, Size.Huge,
            strength: 16, con: 4, naturalArmor: 3, icon);
        var gargantuan = ConfigureBuff("GiantSizeGargantuan", "巨兽术（巨型）", GargantuanBuffGuid, Size.Gargantuan,
            strength: 24, con: 4, naturalArmor: 7, icon);
        var colossal = ConfigureBuff("GiantSizeColossal", "巨兽术（超巨型）", ColossalBuffGuid, Size.Colossal,
            strength: 32, con: 12, naturalArmor: 12, icon);

        // 2) 法术
        AbilityConfigurator.New("GiantSize", SpellGuid)
            .SetDisplayName(LocalizationTool.CreateString("GiantSize.Name", SpellName))
            .SetDescription(LocalizationTool.CreateString("GiantSize.Description", SpellDescription))
            .SetIcon(icon == null ? null : icon.Icon)
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new SpellComponent {
                name = "$GiantSize$SpellComponent",
                School = SpellSchool.Transmutation,
            })
            .AddComponent(new ContextRankConfig {
                name = "$GiantSize$CasterLevel",
                m_Type = AbilityRankType.Default,
                m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction {
                name = "$GiantSize$RunAction",
                SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Unknown,
                Actions = new ActionList {
                    Actions = new GameAction[] {
                        AtCasterLevel(19, ApplySizeBuff(colossal),
                            AtCasterLevel(16, ApplySizeBuff(gargantuan), ApplySizeBuff(huge))),
                    },
                },
            })
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            // 规则 B：奥术法术加巫师表
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WitchSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;   // 自身增益
                bp.LocalizedDuration = LocalizationTool.CreateString("GiantSize.Duration", "1分钟");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("GiantSize.SavingThrow", "无");
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .Configure();

        Main.Log?.Log("[巨兽术] 已注册：法师 7 环");
    }

    private static BlueprintBuff ConfigureBuff(string key, string name, string guid, Size size,
            int strength, int con, int naturalArmor, BlueprintAbility icon) {
        return BuffConfigurator.New(key, guid)
            .SetDisplayName(LocalizationTool.CreateString(key + ".Name", name))
            .SetDescription(LocalizationTool.CreateString(key + ".Description",
                "你的体型变为" + name.Replace("巨兽术（", "").Replace("）", "")
                + "：力量 " + (strength >= 0 ? "+" : "") + strength
                + "，敏捷 −2，体质 +" + con + "，天防 +" + naturalArmor + "。"))
            .SetIcon(icon == null ? null : icon.Icon)
            .AddComponent(new ChangeUnitSize {
                name = "$GiantSize$Size",
                // Giant Size 设为绝对体型，不像动物异变术那样在原体型上加减。
                m_Type = ChangeUnitSize.ChangeType.Value,
                Size = size,
            })
            .AddComponent(new AddGenericStatBonus {
                name = "$GiantSize$Strength",
                Stat = Kingmaker.EntitySystem.Stats.StatType.Strength,
                Value = strength,
                Descriptor = ModifierDescriptor.Size,
            })
            .AddComponent(new AddGenericStatBonus {
                name = "$GiantSize$Dexterity",
                Stat = Kingmaker.EntitySystem.Stats.StatType.Dexterity,
                Value = -2,
                Descriptor = ModifierDescriptor.Size,
            })
            .AddComponent(new AddGenericStatBonus {
                name = "$GiantSize$Constitution",
                Stat = Kingmaker.EntitySystem.Stats.StatType.Constitution,
                Value = con,
                Descriptor = ModifierDescriptor.Size,
            })
            .AddComponent(new AddStatBonus {
                name = "$GiantSize$NaturalArmor",
                Stat = Kingmaker.EntitySystem.Stats.StatType.AC,
                Descriptor = ModifierDescriptor.NaturalArmor,
                Value = naturalArmor,
            })
            .Configure();
    }
}
