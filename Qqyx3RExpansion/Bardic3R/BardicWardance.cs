#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using BlueprintCore.Blueprints.References;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.ElementsSystem;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Bardic3R;

internal static class BardicWardance {
    private const string Feat = "919db2605fb440cc884e080775bd50c0", Cast = "919db2605fb440cc884e080775bd50c1",
        Dance = "919db2605fb440cc884e080775bd50c2", Fatigue = "919db2605fb440cc884e080775bd50c3";
    internal static BlueprintAbilityResource Performance { get; private set; }
    internal static BlueprintBuff Dancing { get; private set; }
    internal static BlueprintBuff Tired { get; private set; }

    internal static void Configure() {
        if (Dancing != null) return;
        Performance = BlueprintTool.Get<BlueprintActivatableAbility>(ThreeRBardic.Courage)
            ?.GetComponent<ActivatableAbilityResourceLogic>()?.RequiredResource
            ?? throw new InvalidOperationException("Inspire Courage has no bardic performance resource.");
        var name=PsionClass.L("Bard3R.Wardance.Name","Snowflake Wardance","雪花战舞");
        var desc=PsionClass.L("Bard3R.Wardance.Desc",
            "As a free action, spend one round of bardic performance. For a number of rounds equal to your character level +3, add your Charisma modifier to attack rolls with slashing melee weapons wielded in one hand. You cannot use this feat with a shield, medium or heavy armor, or a medium or heavier personal load. You are fatigued for 10 minutes when it ends.",
            "以自由动作消耗 1 轮吟游演奏，使你使用单手持握的挥砍近战武器攻击时，命中额外加上魅力调整值。持盾、穿中甲或重甲，或个人负重达到中载时无法使用。持续轮数等于人物等级 +3，结束后疲乏 10 分钟。");
        var icon=IconLoader.Load("Art2026/bard_wardance.png") ?? IconLoader.Load("bard_dragonfire_inspiration.png");
        Tired=BlueprintTool.Get<BlueprintBuff>(BuffRefs.Fatigued.ToString());
        // Keep the old GUID readable in saves, but use the actual native status for all new applications.
        BuffConfigurator.New("Qqyx3R.WardanceFatigue",Fatigue)
            .CopyFrom(BlueprintTool.GetRef<BlueprintBuffReference>(BuffRefs.Fatigued.ToString()))
            .SetDisplayName(Tired.m_DisplayName).SetDescription(Tired.m_Description).SetIcon(Tired.Icon)
            .Configure();
        Dancing=BuffConfigurator.New("Qqyx3R.WardanceBuff",Dance)
            .SetDisplayName(name).SetDescription(desc).SetIcon(icon)
            .AddComponent(new BardicWardanceAttack()).Configure();
        AbilityConfigurator.New("Qqyx3R.Wardance",Cast).SetDisplayName(name).SetDescription(desc).SetIcon(icon)
            .SetType(AbilityType.Supernatural).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Free)
            .AddAbilityResourceLogic(amount:1,isSpendResource:true,requiredResource:Performance.ToReference<BlueprintAbilityResourceReference>())
            .AddComponent(new BardicWardanceRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[]{new BardicWardanceStart()} } })
            .Configure();
        var feat=FeatureConfigurator.New("Qqyx3R.SnowflakeWardance",Feat).SkipAddToSelections()
            .SetDisplayName(name).SetDescription(desc).SetIcon(icon).SetGroups(FeatureGroup.Feat)
            .AddPrerequisiteCharacterLevel(3).AddComponent(new BardicWardancePerformance())
            .AddComponent(new AddFacts { m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(Cast)} }).Configure();
        FeatPools.AddToBasicFeats(feat.ToReference<BlueprintFeatureReference>());
    }

    internal static bool GearOk(UnitEntityData unit) => unit?.Body is { } body &&
        body.PrimaryHand?.HasShield != true && body.SecondaryHand?.HasShield != true &&
        body.Armor?.MaybeArmor?.ArmorType() is not (ArmorProficiencyGroup.Medium or ArmorProficiencyGroup.Heavy) &&
        unit.Descriptor.Encumbrance is not (Encumbrance.Medium or Encumbrance.Heavy or Encumbrance.Overload);

    internal static bool QualifyingWeapon(ItemEntityWeapon w) =>
        w?.Blueprint is { IsMelee:true, IsNatural:false, IsTwoHanded:false } bp &&
        !w.IsShield && !w.HoldInTwoHands && (bp.DamageType.Physical.Form & PhysicalDamageForm.Slashing) != 0;
}

[TypeId("919db2605fb440cc884e080775bd50c4")]
internal sealed class BardicWardanceRestriction : BlueprintComponent,IAbilityCasterRestriction {
    public bool IsCasterRestrictionPassed(UnitEntityData caster) =>
        BardicWardance.GearOk(caster) && caster.Buffs.GetBuff(BardicWardance.Dancing)==null;
    public string GetAbilityCasterRestrictionUIText() => PsionClass.Text(
        "Requires light load, no shield or medium/heavy armor, and no active Snowflake Wardance.",
        "需要轻载、未持盾、未穿中甲或重甲，且雪花战舞尚未生效。");
}

[TypeId("919db2605fb440cc884e080775bd50c5")]
internal sealed class BardicWardanceStart : ContextAction {
    public override string GetCaption() => "Begin Snowflake Wardance";
    public override void RunAction() {
        if(Context?.MaybeCaster is { } caster && BardicWardance.GearOk(caster) && caster.Buffs.GetBuff(BardicWardance.Dancing)==null)
            caster.Descriptor.AddBuff(BardicWardance.Dancing,Context,TimeSpan.FromSeconds(6*(caster.Descriptor.Progression.CharacterLevel+3)));
    }
}

[TypeId("919db2605fb440cc884e080775bd50c6")]
public sealed class BardicWardanceAttack : UnitBuffComponentDelegate<BardicWardanceAttack.RuntimeData>,
    IInitiatorRulebookHandler<RuleCalculateAttackBonusWithoutTarget> {
    public sealed class RuntimeData {}
    public void OnEventAboutToTrigger(RuleCalculateAttackBonusWithoutTarget evt) {
        if (BardicWardance.GearOk(Owner) && BardicWardance.QualifyingWeapon(evt.Weapon) &&
            Owner.Stats.Charisma.Bonus is not 0 and var bonus)
            evt.AddModifier(bonus,Fact,ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleCalculateAttackBonusWithoutTarget evt) {}
    public override void OnRemoved() {
        if (Owner is { } owner && !owner.State.IsDead && !owner.IsDisposed && !owner.Destroyed)
            owner.Descriptor.AddBuff(BardicWardance.Tired,null,TimeSpan.FromMinutes(10));
    }
}

[TypeId("919db2605fb440cc884e080775bd50c7")]
public sealed class BardicWardancePerformance : Kingmaker.Blueprints.Classes.Prerequisites.Prerequisite {
    public override bool CheckInternal(Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState selectionState,
        UnitDescriptor unit, Kingmaker.UnitLogic.Class.LevelUp.LevelUpState state) =>
        BardicWardance.Performance != null && unit?.Resources.ContainsResource(BardicWardance.Performance)==true;
    public override string GetUITextInternal(UnitDescriptor unit) => PsionClass.Text("Bardic performance","吟游演奏");
}
#endif
