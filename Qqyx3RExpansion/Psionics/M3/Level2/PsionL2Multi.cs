using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Multi {
    internal const string Concussion = "concussion-blast", Pain = "inflict-pain";
    internal const string ConcussionBlueprint = "3b77e8d9c2b44be0b1d3d67ce7b36fe3", PainBlueprint = "9aadaef597e74c9a92f0051ee8f045ab";
    internal const string SeverePain = "2b2e2f34cd214365b25c3c86126906aa", LesserPain = "2dc54419786b46c9ad3e6de6700e3bcd";
    private static bool ready;

    internal static void Configure() {
        if (ready) return;
        var concussionIcon = PsionPowers.RequireIcon("icon_concussion_blast.png");
        var painIcon = PsionPowers.RequireIcon("icon_inflict_pain.png");
        Register(Concussion, false);
        Register(Pain, true);
        PainBuff(SeverePain, "Inflict Pain", "造成痛苦", "-4", painIcon);
        PainBuff(LesserPain, "Inflict Pain (partial)", "造成痛苦（部分）", "-2", painIcon);

        Ability(Concussion, ConcussionBlueprint, "Concussion Blast", "冲击波",
            "Deals 1d6 lethal force damage to a living creature. For each extra 2 PP, add one damage die or one hand-picked target. Chosen targets must be within 15 ft. of every other chosen target. Partial cover and concealment do not cause a miss. No saving throw.",
            "对一个活物造成 1d6 致命力场伤害。每额外 2 PP，任选增加 1 颗伤害骰或 1 个手选目标；目标两两相距不得超过 15 英尺。部分掩蔽或隐蔽不造成失手。无豁免。",
            concussionIcon, AbilityRange.Medium, SpellDescriptor.Force)
            .AddComponent(Action(new PsionL2ConcussionEffect()))
            .Configure();

        Ability(Pain, PainBlueprint, "Inflict Pain", "造成痛苦",
            "For 1 round per ML, the target takes -4 on attacks, skill and ability checks. A successful Will save reduces this to -2. Each extra 2 PP increases DC by 1 and permits one more hand-picked target within 15 ft. of an existing target. This never lowers the actual ability scores.",
            "每 ML 持续 1 轮；目标的攻击、技能和属性检定受 −4 减值，意志通过改为 −2。每额外 2 PP，DC +1，并可再手选一个距离某个已选目标不超过 15 英尺的目标。不降低属性值本身。",
            painIcon, AbilityRange.Close, SpellDescriptor.MindAffecting)
            .SetLocalizedSavingThrow(SavingThrow.WillPartial)
            .AddComponent(Action(new PsionL2PainEffect(), SavingThrowType.Will))
            .Configure();
        ready = true;
    }

    private static void Register(string id, bool pain) {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 3, true, pain,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(pain ? 0 : 1 + extra / 2, 1 + extra / 2, 0, pain ? extra / 2 : 0, id);
                return extra >= 0 && extra % 2 == 0;
            }));
    }

    private static AbilityConfigurator Ability(string id, string guid, string en, string zh, string enDesc, string zhDesc,
        Sprite icon, AbilityRange range, SpellDescriptor descriptor) =>
        AbilityConfigurator.New("QqyxPsionL2." + id, guid)
            .SetDisplayName(PsionClass.L(id + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(id, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.m_AutoUseIsForbidden = true;
                bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                bp.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            })
            .AddComponent(new SpellDescriptorComponent { Descriptor = descriptor })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true })
            .AddComponent(new PsionL2FrozenDelivery());

    private static AbilityEffectRunAction Action(ContextAction action, SavingThrowType save = SavingThrowType.Unknown) =>
        new() { SavingThrowType = save, Actions = new ActionList { Actions = new GameAction[] { action } } };

    private static void PainBuff(string guid, string en, string zh, string penalty, Sprite icon) {
        BuffConfigurator.New("QqyxPsionL2.PainBuff" + penalty, guid)
            .SetDisplayName(PsionClass.L(guid + ".Name", en, zh))
            .SetDescription(PsionClass.L(guid + ".Description", penalty + " on attack rolls, skill checks and ability checks.",
                "攻击检定、技能检定与属性检定 " + penalty + "。"))
            .SetIcon(icon)
            // Keep independent lifetimes; the rule handler elects one strongest live fact.
            .OnConfigure(buff => buff.Stacking = StackingType.Stack)
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting })
            .AddComponent(new PsionL2PainPenalty())
            .Configure();
    }
}

public sealed class PsionL2FrozenDelivery : AbilityDeliverEffect {
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper _) {
        if (!PsionicHarmonyPatches.TryGetPlan(context, out var plan)) yield break;
        int maximum = plan.Power.Id switch {
            PsionL2Multi.Concussion => 1 + plan.MenuOption,
            PsionL2Multi.Pain => 1 + (plan.Cost - plan.Power.BaseCost) / 2,
            _ => 0,
        };
        var selected = PsionL2Targeting.Targets(context);
        if (selected == null || selected.Count == 0 || selected.Count > maximum) yield break;
        // Each yield gives the native AbilityExecutionProcess exactly one independent
        // resistance/immunity check, and a new per-target save/action scope. No extra cast.
        foreach (var unit in selected) {
            if (unit != null && unit.IsInGame && !unit.State.IsDead)
                yield return new AbilityDeliveryTarget(new TargetWrapper(unit));
        }
    }
}

public sealed class PsionL2ConcussionEffect : ContextAction {
    public override string GetCaption() => "Apply chosen concussion blast dice";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        if (cast == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || plan.Power.Id != PsionL2Multi.Concussion) return;
        int dice = 1 + (plan.Cost - plan.Power.BaseCost) / 2 - plan.MenuOption;
        if (dice < 1) return;
        new ContextActionDealDamage {
            DamageType = new DamageTypeDescription { Type = DamageType.Force },
            Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = dice, BonusValue = 0 },
        }.RunAction();
    }
}

public sealed class PsionL2PainEffect : ContextAction {
    public override string GetCaption() => "Apply full or partial pain after the target's Will save";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        if (cast == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || plan.Power.Id != PsionL2Multi.Pain || Context.SavingThrow == null) return;
        var guid = Context.SavingThrow.IsPassed ? PsionL2Multi.LesserPain : PsionL2Multi.SeverePain;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(guid), UseDurationSeconds = true,
            DurationSeconds = 6f * plan.Source.ManifesterLevel,
        }, plan.Power).RunAction();
    }
}

public sealed class PsionL2PainPenalty : UnitFactComponentDelegate,
    IInitiatorRulebookHandler<RuleCalculateAttackBonus>, IInitiatorRulebookHandler<RuleSkillCheck>,
    IInitiatorRulebookHandler<RuleInitiativeRoll>, IRulebookHandler<RuleCalculateAttackBonus>,
    IRulebookHandler<RuleSkillCheck>, IRulebookHandler<RuleInitiativeRoll>, ISubscriber, IInitiatorRulebookSubscriber {
    private int ActivePenalty() {
        var severe = Owner.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionL2Multi.SeverePain));
        if (severe != null) return ReferenceEquals(severe, Fact) ? -4 : 0;
        var lesser = Owner.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionL2Multi.LesserPain));
        return ReferenceEquals(lesser, Fact) ? -2 : 0;
    }

    public void OnEventAboutToTrigger(RuleCalculateAttackBonus evt) {
        int penalty = ActivePenalty();
        if (penalty != 0) evt.AddModifier(penalty, Fact, ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleCalculateAttackBonus evt) { }

    public void OnEventAboutToTrigger(RuleSkillCheck evt) {
        // RuleStatCheck.Create routes both standard skills and bare ability checks
        // here. The actual roll uses Bonus, not the unit's persistent ability score.
        int penalty = ActivePenalty();
        if (penalty != 0) evt.Bonus.AddModifier(penalty, Fact, ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleSkillCheck evt) { }

    public void OnEventAboutToTrigger(RuleInitiativeRoll evt) { }
    public void OnEventDidTrigger(RuleInitiativeRoll evt) {
        // Native initiative is a separate Dexterity-check event. Explicit forced
        // initiative values (scripts, cutscenes) must remain untouched.
        if (!evt.IsOverriden) evt.Modifier += ActivePenalty();
    }
}
