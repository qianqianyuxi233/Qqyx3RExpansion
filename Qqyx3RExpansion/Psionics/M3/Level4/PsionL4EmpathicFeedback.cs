using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4EmpathicFeedback {
    internal const string Id = "empathic-feedback", Blueprint = "279a171f8750481daab14f8882d727ba";
    private const string FeedbackBuff = "a418c27980e14484903582e47b1a5a8d";
    internal static BlueprintBuff Feedback { get; private set; }

    internal static void Configure() {
        if (Feedback != null) return;
        var icon = PsionPowers.RequireIcon("icon_empathic_feedback.png");
        Feedback = BuffConfigurator.New("QqyxPsionL4.EmpathicFeedbackBuff", FeedbackBuff)
            .SetDisplayName(PsionClass.L(Id + ".Buff.Name", "Empathic Feedback", "伤痛反馈"))
            .SetDescription(PsionClass.L(Id + ".Buff.Desc", "Reflects damage from a single melee hit back to its attacker.",
                "把单次近战命中的实际伤害返还给攻击者。"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new PsionFeedbackCap()).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 7, true, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, Id);
                return extra >= 0;
            }));
        AbilityConfigurator.New("QqyxPsionL4.EmpathicFeedback", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Empathic Feedback", "伤痛反馈"))
            .SetDescription(PsionLearning.Description(Id,
                "For 10 minutes/ML, a melee weapon or natural melee hit reflects its actual damage as untyped damage, at most 5 per hit. Each extra PP increases the cap by 1. Misses, ranged attacks and reflected damage do not trigger feedback.",
                "持续 10 分钟／ML。近战武器或天生近战命中时，按实际伤害返还无类型伤害，每次命中最多 5 点。每额外投入 1 PP，提高上限 1。未命中、远程攻击和反伤均不触发。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] { new PsionFeedbackApply() } } })
            .Configure();
    }

    private sealed class Hit {
        public int Amount;
        public UnitEntityData Attacker, Defender;
        public Buff Source;
    }

    private static readonly ConditionalWeakTable<RuleAttackRoll, Hit> Pending = new();

    [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
    private static class AccumulatePostedDamage {
        private static void Postfix(RuleDealDamage __instance) {
            var roll = __instance.AttackRoll;
            var attack = roll?.RuleAttackWithWeapon;
            var defender = __instance.Target;
            if (__instance.IsFake || __instance.Result <= 0 || roll?.IsHit != true || attack == null
                || !attack.Weapon.Blueprint.IsMelee || attack.Initiator != __instance.Initiator
                || defender == __instance.Initiator || defender == null) return;
            var struck = attack.ReplaceTarget ? attack.NewTarget : attack.Target;
            if (struck != defender) return;
            var source = defender.Buffs.Enumerable.FirstOrDefault(b => b.Blueprint == Feedback
                && b is { Active: true, IsSuppressed: false });
            if (source == null) return;
            var state = Pending.GetValue(roll, _ => new Hit { Attacker = __instance.Initiator, Defender = defender, Source = source });
            int cap = 5;
            source.CallComponents<PsionFeedbackCap>(component => cap = component.ReflectionCap);
            state.Amount += Math.Min(Math.Max(0, cap - state.Amount), __instance.Result);
        }
    }

    [HarmonyPatch(typeof(RulebookEvent), nameof(RulebookEvent.OnDidTrigger))]
    private static class SettleWholeMeleeHit {
        private static void Prefix(RulebookEvent __instance) {
            if (__instance is not RuleAttackWithWeapon { AttackRoll: { } roll }
                || !Pending.TryGetValue(roll, out var state)) return;
            Pending.Remove(roll); // Claim before the reverse-direction rule is dispatched.
            if (state.Amount <= 0 || state.Attacker.State.IsDead) return;
            // No AttackRoll on direct damage, so neither this effect nor an opposing
            // copy can reflect a feedback packet. Native direct damage avoids energy/DR.
            Rulebook.Trigger(new RuleDealDamage(state.Defender, state.Attacker,
                new DirectDamage(new DiceFormula(0, DiceType.Zero), state.Amount)) {
                Reason = state.Source, ForceUseReasonAsSource = true, IgnoreDamageReduction = true,
            });
        }
    }
}

public sealed class PsionFeedbackData {
    [Newtonsoft.Json.JsonProperty] public int Cap = 5;
}

public sealed class PsionFeedbackCap : UnitBuffComponentDelegate<PsionFeedbackData> {
    internal int ReflectionCap => Data.Cap;
    public override void OnActivate() {
        var cast = Context?.SourceAbilityContext;
        if (cast != null && PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            && plan.Power.Id == PsionL4EmpathicFeedback.Id) Data.Cap = 5 + plan.Cost - plan.Power.BaseCost;
    }
}

public sealed class PsionFeedbackApply : ContextAction {
    public override string GetCaption() => "Apply the per-hit damage feedback buff";
    public override void RunAction() {
        if (Context?.MaybeCaster is not { } caster || Context.SourceAbilityContext is not { } cast
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || plan.Power.Id != PsionL4EmpathicFeedback.Id) return;
        caster.Descriptor.AddBuff(PsionL4EmpathicFeedback.Feedback, Context,
            TimeSpan.FromMinutes(10d * plan.Source.ManifesterLevel));
    }
}

