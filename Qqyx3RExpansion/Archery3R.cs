using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;

namespace Qqyx3RExpansion;

internal static class Archery3R {
    internal const string HunterSpell = "3ac8df7e24154576a5687516bd807501";
    internal const string HunterBuff = "de18311560a6419a8f84ae0603a175ec";
    internal const string DeadEyeFeat = "13acbf3aa76748dcbf47a4316e0ab473";
    internal static BlueprintFeature WeaponFocus;

    internal static void Configure() {
        ConfigureHunter();
        ConfigureDeadEye();
    }

    private static void ConfigureHunter() {
        const string name = "猎者之眼";
        const string description = "你的目光能看清敌人的要害。持续 1 轮，你的偷袭伤害每 3 个施法者等级增加 1d6。此加值与已有的偷袭伤害叠加，攻击仍须满足正常的偷袭条件。";
        var title = LocalizationTool.CreateString("Archery3R.HuntersEye.Name", name);
        var detail = LocalizationTool.CreateString("Archery3R.HuntersEye.Description", description);
        var icon = IconLoader.Load("Art2026/hunters_eye.png");
        BuffConfigurator.New("QqyxHuntersEyeBuff", HunterBuff)
            .SetDisplayName(title).SetDescription(detail).SetIcon(icon)
            .SetStacking(StackingType.Replace)
            .AddComponent(new ContextRankConfig {
                m_Type = AbilityRankType.Default, m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.DivStep, m_StepLevel = 3,
            })
            .AddComponent(new AddContextStatBonus {
                Stat = StatType.SneakAttack, Descriptor = ModifierDescriptor.UntypedStackable, Multiplier = 1,
                Value = new ContextValue { ValueType = ContextValueType.Rank, ValueRank = AbilityRankType.Default },
            }).Configure();

        AbilityConfigurator.New("QqyxHuntersEye", HunterSpell)
            .CopyFrom(BlueprintTool.GetRef<BlueprintAbilityReference>("de7a025d48ad5da4991e7d3c682cf69d"), _ => false)
            .SetType(AbilityType.Spell).SetDisplayName(title).SetDescription(detail).SetIcon(icon)
            .SetActionType(UnitCommand.CommandType.Swift)
            .AddComponent(new SpellComponent { School = SpellSchool.Divination })
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] {
                    new ContextActionApplyBuff {
                        m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(HunterBuff),
                        ToCaster = true, IsFromSpell = true,
                        DurationValue = new ContextDurationValue {
                            Rate = DurationRate.Rounds, DiceType = DiceType.Zero,
                            DiceCountValue = new ContextValue { ValueType = ContextValueType.Simple, Value = 0 },
                            BonusValue = new ContextValue { ValueType = ContextValueType.Simple, Value = 1 },
                            m_IsExtendable = true,
                        },
                    },
                } },
            })
            .AddToSpellList(2, BlueprintTool.GetRef<BlueprintSpellListReference>("29f3c338532390546bc5347826a655c4"))
            .OnConfigure(bp => {
                bp.Range = AbilityRange.Personal; bp.CanTargetSelf = true;
                bp.CanTargetFriends = bp.CanTargetEnemies = bp.CanTargetPoint = false;
                bp.SpellResistance = false; bp.NotOffensive = true;
                bp.EffectOnEnemy = AbilityEffectOnUnit.None; bp.EffectOnAlly = AbilityEffectOnUnit.Helpful;
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Heighten | Metamagic.CompletelyNormal;
                bp.LocalizedDuration = LocalizationTool.CreateString("Archery3R.HuntersEye.Duration", "1轮");
                bp.LocalizedSavingThrow = LocalizationTool.CreateString("Archery3R.HuntersEye.Save", "无");
            }).Configure();
    }

    private static void ConfigureDeadEye() {
        WeaponFocus = BlueprintTool.Get<BlueprintFeature>(ParametrizedFeatureRefs.WeaponFocus.ToString());
        var feat = FeatureConfigurator.New("QqyxDeadEye", DeadEyeFeat).SkipAddToSelections()
            .SetDisplayName(LocalizationTool.CreateString("Archery3R.DeadEye.Name", "鹰眼"))
            .SetDescription(LocalizationTool.CreateString("Archery3R.DeadEye.Description",
                "使用你已取得武器专攻的远程武器命中 30 尺内的目标时，额外造成等同于你的敏捷加值的精准伤害。"))
            .SetIcon(IconLoader.Load("Art2026/dead_eye.png"))
            .SetGroups(FeatureGroup.Feat)
            .AddPrerequisiteStatValue(StatType.Dexterity, 17)
            .AddPrerequisiteStatValue(StatType.BaseAttackBonus, 1)
            .AddPrerequisiteFeature(BlueprintTool.GetRef<BlueprintFeatureReference>("0da0c194d6e1d43419eb8d990b28e0ab"))
            .AddComponent(new DeadEyeWeaponFocusRequirement())
            .AddComponent(new DeadEyeDamage())
            .Configure();
        FeatPools.AddToBasicFeats(feat);
    }
}

[TypeId("cd0746f9132545e8a04b96b25b4cffd2")]
public sealed class DeadEyeWeaponFocusRequirement : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        Archery3R.WeaponFocus != null && unit?.Progression.Features.Enumerable.Any(f =>
            f.Blueprint == Archery3R.WeaponFocus && f.Param.WeaponCategory is WeaponCategory cat && IsRanged(cat)) == true;

    private static bool IsRanged(WeaponCategory cat) => cat is WeaponCategory.Longbow or WeaponCategory.Shortbow
        or WeaponCategory.LightCrossbow or WeaponCategory.HeavyCrossbow or WeaponCategory.Dart
        or WeaponCategory.Javelin or WeaponCategory.ThrowingAxe or WeaponCategory.SlingStaff or WeaponCategory.Sling
        or WeaponCategory.HandCrossbow or WeaponCategory.LightRepeatingCrossbow or WeaponCategory.HeavyRepeatingCrossbow
        or WeaponCategory.Shuriken;

    public override string GetUITextInternal(UnitDescriptor unit) => "武器专攻（任意远程武器）";
}

[TypeId("c4acb96c1fb4445f886514ccf6772ccd")]
public sealed class DeadEyeDamage : UnitFactComponentDelegate, IInitiatorRulebookHandler<RulePrepareDamage> {
    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        if (evt.ParentRule?.AttackRoll is not { IsFake: false, IsHit: true, RuleAttackWithWeapon: { } shot } r
            || shot.SkipMainDamage || r.Weapon?.Blueprint.IsRanged != true
            || evt.Target != r.Target || r.Initiator != Owner
            || evt.ParentRule.Reason?.Rule != shot || evt.DamageBundle.Weapon != r.Weapon
            || evt.DamageBundle.WeaponDamage is not BaseDamage primary
            || r.Initiator.DistanceTo(r.Target) > 9.144f) return;
        if (Archery3R.WeaponFocus == null || !Owner.Descriptor.Progression.Features.Enumerable.Any(f =>
            f.Blueprint == Archery3R.WeaponFocus && f.Param.WeaponCategory == r.Weapon.Blueprint.Category)) return;
        int dex = Owner.Stats.Dexterity.Bonus;
        if (dex <= 0) return;
        var damage = primary.CreateTypeDescription().CreateDamage(DiceFormula.Zero, 0);
        damage.Precision = true;
        // Native damage calculation clears ordinary bonuses on precision packets.
        damage.AddModifierTargetRelated(dex, Fact);
        evt.Add(damage);
    }

    public void OnEventDidTrigger(RulePrepareDamage evt) { }
}
