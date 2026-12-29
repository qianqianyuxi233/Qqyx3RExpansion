using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Kingmaker.View;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL8 {
    internal const string Hop = "time-hop-mass", Blank = "mind-blank-psionic",
        Death = "recall-death", Metabolism = "true-metabolism";
    private const string Prefix = "7d58979ad3ed4aebafde136e571d";
    private const string BlankBuffId = Prefix + "8102", MetabolismBuffId = Prefix + "8104";
    internal static readonly PsionLearning.Power[] Powers = {
        new(Hop, Prefix+"8001", "Mass Time Hop", "群体时间跳跃", 8, 15, 0, 4),
        new(Blank, Prefix+"8002", "Psionic Mind Blank", "心灵屏障", 8, 15, 0),
        new(Death, Prefix+"8003", "Recall Death", "体验死亡", 8, 15, 0),
        new(Metabolism, Prefix+"8004", "True Metabolism", "真实自塑术", 8, 15, 0),
    };
    private static BlueprintFeature undead, construct;
    internal static BlueprintBuff MindBlankBuff, TrueMetabolismBuff;
    internal static bool Ready { get; private set; }
    private const SpellDescriptor Mental = SpellDescriptor.MindAffecting | SpellDescriptor.Emotion | SpellDescriptor.NegativeEmotion
        | SpellDescriptor.Fear | SpellDescriptor.Charm | SpellDescriptor.Compulsion;
    internal static bool HasConstitution(UnitEntityData unit) => unit?.IsInGame == true && !unit.State.IsDead
        && unit.Stats.Constitution.ModifiedValue > 0 && (undead == null || !unit.HasFact(undead))
        && (construct == null || !unit.HasFact(construct));
    private static bool StandardTarget(UnitEntityData unit) => unit?.IsInGame == true
        && !unit.Suppressed && !unit.Destroyed && !unit.DestroyMark && !unit.State.IsDead && !PsionL3TimeHop.Away(unit);
    private static bool Willing(UnitEntityData caster, UnitEntityData unit) =>
        caster != null && (caster == unit || caster.IsAlly(unit));
    internal static int MassHours(ManifestPlan plan) => plan?.Power.Id == Hop && plan.MenuOption >= 0
        && plan.MenuOption < plan.Source.ManifesterLevel ? plan.MenuOption + 1 : 0;
    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) {
        if (plan == null || caster == null) return false;
        var unit = target?.Unit;
        int ml = plan.Source.ManifesterLevel;
        return plan.Power.Id switch {
            Hop => MassHours(plan) > 0 && ValidMassRecipient(caster, unit, ml),
            Blank => StandardTarget(unit) && Willing(caster, unit) && Reaches(caster, unit, 25 + 5 * (ml / 2)),
            Death => StandardTarget(unit) && caster.IsEnemy(unit) && Reaches(caster, unit, 100 + 10 * ml),
            Metabolism => caster == unit && StandardTarget(unit) && HasConstitution(unit),
            _ => true,
        };
    }
    internal static bool ValidMassRecipient(UnitEntityData caster, UnitEntityData unit, int ml) =>
        Willing(caster, unit) && PsionL3TimeHop.Allows(unit, (int)Size.Colossal-(int)Size.Medium)
        && Reaches(caster, unit, 25 + 5 * (ml / 2));
    private static bool Reaches(UnitEntityData caster, UnitEntityData unit, int feet) =>
        caster == unit || (caster.DistanceTo(unit) <= feet.Feet().Meters + caster.Corpulence + unit.Corpulence && caster.HasLOS(unit));

    internal static void Configure() {
        if (Ready) return;
        undead = FeatureRefs.UndeadType.Reference.Get();
        construct = FeatureRefs.ConstructType.Reference.Get();
        var hop = PsionPowers.RequireIcon("icon_time_hop_mass.png");
        var blank = PsionPowers.RequireIcon("icon_mind_blank_psionic.png");
        var death = PsionPowers.RequireIcon("icon_recall_death.png");
        var metabolism = PsionPowers.RequireIcon("icon_true_metabolism.png");
        foreach (var p in Powers) {
            var id = p.Id;
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 15, false, id is Blank or Metabolism,
                (int extra, out PsionicEffect effect) => {
                    effect = new PsionicEffect(id == Death ? 5 : 0, 1, 0, 0, id);
                    // Immediate manifestation costs 21 PP and needs a real off-turn reaction.
                    // Do not offer a standard or swift cast at that price.
                    return extra == 0;
                }));
        }
        MindBlankBuff = Buff(Blank, BlankBuffId, blank)
            .AddComponent(new SpellImmunityToSpellDescriptor { Descriptor = Mental })
            .AddComponent(new BuffDescriptorImmunity { Descriptor = Mental }).Configure();
        TrueMetabolismBuff = Buff(Metabolism, MetabolismBuffId, metabolism)
            .AddComponent(new PsionL8MetabolismTick()).Configure();

        Power(Hop, hop, AbilityRange.Close,
            "Choose any number of willing creatures within close range, including yourself, to vanish for 1 hour to 1 hour per ML. Durations of existing effects continue to elapse. Once per round, press Alt+Shift+T to attempt a DC 15 Wisdom check to return early. At least one controllable party member must stay behind. Manifesting takes a standard action and costs 15 PP.",
            "从近距内选择任意数量的自愿生物，可包含自己。它们暂时离场，持续 1 小时至每 ML 1 小时；原有效果继续计时。每轮可按 Alt+Shift+T 尝试一次 DC 15 感知检定，成功则提前返回。须至少留下一名可操控的队友。显能为标准动作，消耗 15 PP。")
            .SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(bp => bp.EffectOnAlly = AbilityEffectOnUnit.Helpful)
            .AddComponent(new PsionL8MassDelivery()).AddComponent(Action(new PsionL8Apply { Id = Hop })).Configure();
        Power(Blank, blank, AbilityRange.Close,
            "For 24 hours, one willing creature is immune to mind-affecting effects, including fear, charm, compulsion, and emotion effects.",
            "一名自愿生物在 24 小时内免疫影响心灵的效果，包括恐惧、魅惑、胁迫和情绪效果。")
            .SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(bp => { bp.SpellResistance = true; bp.EffectOnAlly = AbilityEffectOnUnit.Helpful; })
            .AddComponent(Action(new PsionL8Apply { Id = Blank })).Configure();
        Power(Death, death, AbilityRange.Medium,
            "Reveal a fatal moment to one enemy. A failed Will save kills the target; a successful save instead deals 5d6 direct damage. This is a death and mind-affecting effect.",
            "令一名敌人体验致死瞬间。意志豁免失败则即死；成功则改受5d6直接伤害。属于死亡和影响心灵效果。")
            .SetCanTargetEnemies(true).SetLocalizedSavingThrow(SavingThrow.WillPartial)
            .OnConfigure(bp => { bp.SpellResistance = true; bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful; })
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.Death | SpellDescriptor.MindAffecting })
            .AddComponent(Action(new PsionL8Apply { Id = Death }, SavingThrowType.Will)).Configure();
        Power(Metabolism, metabolism, AbilityRange.Personal,
            "Full-round manifestation. For 1 minute per ML, the target recovers up to 10 lost hit points each round. The target must have a Constitution score. This power does not revive the dead, heal ability damage, or remove conditions.",
            "需整轮显能，每 ML 持续 1 分钟。目标必须有体质属性，每轮恢复至多 10 点已损生命值。不复活死者，不恢复属性伤害，也不解除状态。")
            .SetCanTargetSelf(true).OnConfigure(bp => bp.SetIsFullRoundAction(true))
            .AddComponent(Action(new PsionL8Apply { Id = Metabolism })).Configure();
        Ready = true;
    }
    private static BuffConfigurator Buff(string id, string guid, UnityEngine.Sprite icon) {
        var p = Powers.Single(v => v.Id == id);
        return BuffConfigurator.New("QqyxPsionL8.Buff." + id, guid)
            .SetDisplayName(PsionClass.L("L8." + id + ".Buff.Name", p.En, p.Zh))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace);
    }
    private static AbilityConfigurator Power(string id, UnityEngine.Sprite icon, AbilityRange range, string en, string zh) {
        var p = Powers.Single(v => v.Id == id);
        return AbilityConfigurator.New("QqyxPsionL8." + id, p.Guid)
            .SetDisplayName(PsionClass.L("L8." + id + ".Name", p.En, p.Zh))
            .SetDescription(PsionLearning.Description(id, en, zh)).SetIcon(icon)
            .SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true })
            .AddComponent(new PsionL8Target { Id = id });
    }
    private static AbilityEffectRunAction Action(GameAction action, SavingThrowType save = SavingThrowType.Unknown) =>
        new() { SavingThrowType = save, Actions = new() { Actions = new[] { action } } };

    internal static void AddDispelBuff(UnitEntityData unit, BlueprintBuff blueprint, MechanicsContext ctx, TimeSpan length) {
        var buff = unit.Buffs.AddBuff(blueprint, ctx, length);
        if (buff != null) buff.IsFromSpell = true;
    }
}

public sealed class PsionL8Target : BlueprintComponent, IAbilityTargetRestriction {
    public string Id;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        var unit = target?.Unit;
        if (caster == null || unit?.IsInGame != true || unit.State.IsDead || PsionL3TimeHop.Away(unit)) return false;
        return Id switch {
            PsionL8.Hop => (caster == unit || caster.IsAlly(unit))
                && PsionL3TimeHop.Allows(unit, (int)Size.Colossal-(int)Size.Medium),
            PsionL8.Blank => caster == unit || caster.IsAlly(unit),
            PsionL8.Death => caster.IsEnemy(unit),
            PsionL8.Metabolism => caster == unit && PsionL8.HasConstitution(unit),
            _ => false,
        };
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Invalid recipient for this psionic power.", "此目标不符合该异能的要求。");
}

public sealed class PsionL8MassDelivery : AbilityDeliverEffect {
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper _) {
        if (!PsionicHarmonyPatches.TryGetPlan(context, out var plan) || PsionL8.MassHours(plan) <= 0) yield break;
        var caster = context.MaybeCaster;
        var units = PsionL2Targeting.Targets(context);
        // Self goes last: suppressing the caster before the remaining deliveries may cancel them.
        foreach (var unit in units.Distinct().OrderBy(u => u == caster))
            if (PsionL8.ValidMassRecipient(caster, unit, plan.Source.ManifesterLevel))
                yield return new AbilityDeliveryTarget(new TargetWrapper(unit));
    }
}

public sealed class PsionL8Apply : ContextAction {
    public string Id;
    public override string GetCaption() => "Apply an eighth-level psionic power";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        var caster = cast?.MaybeCaster;
        var unit = Target?.Unit;
        if (cast == null || caster == null || unit == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || plan.Power.Id != Id || !PsionL8.ValidTarget(plan, caster, Target)) return;
        int ml = plan.Source.ManifesterLevel;
        switch (Id) {
            case PsionL8.Hop:
                int hours = PsionL8.MassHours(plan);
                if (hours <= 0 || PsionL3TimeHop.Absence == null) return;
                var absence = unit.Descriptor.AddBuff(PsionL3TimeHop.Absence, Context, null);
                if (absence != null)
                    unit.Parts.Ensure<PsionTimeHopAbsence>().Begin(absence.UniqueId, ml, TimeSpan.FromHours(hours));
                break;
            case PsionL8.Blank:
                PsionL8.AddDispelBuff(unit, PsionL8.MindBlankBuff, Context, TimeSpan.FromDays(1));
                break;
            case PsionL8.Death:
                if (Context.SavingThrow?.IsPassed == false) new ContextActionKill().RunAction();
                else if (Context.SavingThrow?.IsPassed == true) {
                    new ContextActionDealDamage {
                        DamageType = new DamageTypeDescription { Type = DamageType.Direct },
                        Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = 5, BonusValue = 0 },
                    }.RunAction();
                }
                break;
            case PsionL8.Metabolism:
                PsionL8.AddDispelBuff(unit, PsionL8.TrueMetabolismBuff, Context, TimeSpan.FromMinutes(ml));
                break;
        }
    }
}

public sealed class PsionL8MetabolismTick : UnitBuffComponentDelegate, Kingmaker.Controllers.Units.ITickEachRound {
    public void OnNewRound() {
        if (PsionL8.HasConstitution(Owner) && Owner.Damage > 0)
            Kingmaker.Designers.GameHelper.HealDamage(Owner, Owner, 10, Fact);
    }
}

