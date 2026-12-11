using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionSkinDamping {
    internal const string BuffGuid = "ed92526425b1470098eec9b1f9f9c470";
    internal static BlueprintBuff Buff { get; private set; }

    private static readonly ConditionalWeakTable<RuleDealDamage, BaseDamage> DirectActionDamage = new();
    [ThreadStatic] private static bool statDamage;
    [ThreadStatic] private static MechanicsContext durationContext;
    [ThreadStatic] private static UnitEntityData durationTarget;
    [ThreadStatic] private static (MechanicsContext Context, UnitEntityData Target) trapResidue;

    internal static void Configure() {
        if (Buff != null) return;
        // Install explicitly after blueprint initialization rather than binding fragile private
        // methods during Main.PatchAll. Reflection failure is local to this skin.
        var harmony = new Harmony("Qqyx3RExpansion.PsionicSkin.Damping");
        var damageAction = AccessTools.Method(typeof(ContextActionDealDamage), "DealHitPointsDamage");
        var damageFactory = AccessTools.Method(typeof(ContextActionDealDamage), "GetDamageRule",
            new[] { AccessTools.Inner(typeof(ContextActionDealDamage), "DamageInfo"), typeof(int).MakeByRefType() });
        var damageValue = AccessTools.Method(typeof(RuleCalculateDamage), "CalculateDamageValue");
        var statRoll = AccessTools.Method(typeof(RuleDealStatDamage), "RollDamage");
        var buffDuration = AccessTools.Method(typeof(ContextActionApplyBuff), "CalculateDuration");
        var hooks = new (MethodBase original, string prefix, string postfix, string finalizer)[] {
            (damageAction, nameof(EnterNativeDamageAction), null, nameof(LeaveNativeDamageAction)),
            (damageFactory, null, nameof(TagNativeDamage), null),
            (damageValue, nameof(EnterDamageValue), null, nameof(LeaveDamageValue)),
            (AccessTools.Method(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger)), nameof(EnterHealing), null, null),
            (AccessTools.Method(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.OnTrigger)), nameof(EnterStatDamage), null, nameof(LeaveStatDamage)),
            (statRoll, nameof(MinimumStatRoll), null, null),
            (AccessTools.Method(typeof(RuleDrainEnergy), nameof(RuleDrainEnergy.OnTrigger)), nameof(EnterEnergyDrain), null, null),
            (AccessTools.Method(typeof(ContextValueHelper), nameof(ContextValueHelper.CalculateDiceValue)), nameof(MinimumContextRoll), null, null),
            (buffDuration, nameof(EnterBuffDuration), null, nameof(LeaveBuffDuration)),
            (AccessTools.Method(typeof(RuleRollDice), nameof(RuleRollDice.OnTrigger)), nameof(MinimumAuditedPowerRoll), null, null),
            (AccessTools.Method(typeof(PsionL6TrapArea), "Residue"), nameof(EnterTrapResidue), null, nameof(LeaveTrapResidue)),
        };
        foreach (var hook in hooks)
            if (hook.original == null) throw new MissingMethodException("No matching power damping hook: " + (hook.prefix ?? hook.postfix));
        try {
            foreach (var hook in hooks) {
                HarmonyMethod Find(string name) => name == null ? null :
                    new HarmonyMethod(AccessTools.Method(typeof(PsionSkinDamping), name)) { priority = Priority.Last };
                harmony.Patch(hook.original, prefix: Find(hook.prefix), postfix: Find(hook.postfix), finalizer: Find(hook.finalizer));
            }
            Buff = BuffConfigurator.New("QqyxPsionSkinOfPowerDampingEffect", BuffGuid)
                .SetDisplayName(PsionClass.L("Skin.Damping.Buff.Name", "Power Damping", "抑能外皮"))
                .SetDescription(PsionClass.L("Skin.Damping.Buff.Desc",
                    "For 1 round, rolled numeric effects of spells, spell-like abilities, and psionic abilities affecting you use the lowest roll. This includes beneficial effects. Attack and saving throw rolls are unchanged.",
                    "持续 1 轮。影响你的法术、类法术能力及灵能，其掷骰决定的数值效果取最低值，有益效果也不例外。攻击检定与豁免检定不变。"))
                .SetIcon(PsionPowers.RequireIcon("icon_skin_damping.png"))
                .OnConfigure(bp => bp.Stacking = StackingType.Replace)
                .Configure();
        } catch {
            harmony.UnpatchAll(harmony.Id);
            throw;
        }
    }

    private static bool Active(UnitEntityData unit) =>
        Buff != null && unit != null
        && unit.Buffs.GetFact(Buff) is { IsActive: true, IsSuppressed: false };

    internal static bool Eligible(BlueprintAbility source) => source != null
        && (source.Type is AbilityType.Spell or AbilityType.SpellLike
            || source.GetComponent<PsionicAbilityComponent>() != null);

    private static bool Eligible(RulebookEvent evt, MechanicsContext explicitContext = null) =>
        Eligible(evt.Reason?.Ability?.Blueprint ?? evt.Reason?.Context?.SourceAbility ?? explicitContext?.SourceAbility);

    private static bool IsVariable(DiceFormula formula) => formula.Rolls > 0 && formula.Dice > DiceType.One;

    // Native multi-target damage caches one original roll. Do not replace that
    // shared value with the protected recipient's personal minimum.
    private static void EnterNativeDamageAction(ContextActionDealDamage __instance,
        out (MechanicsContext Context, bool HadValue, int? Value) __state) {
        __state = default;
        var scope = ContextData<MechanicsContext.Data>.Current;
        var context = scope?.Context;
        if (context == null || !__instance.IsAoE || __instance.ReadPreRolledFromSharedValue
            || !Active(scope.CurrentTarget?.Unit) || !Eligible(context.SourceAbility)) return;
        var existing = context.AoEDamage.TryGetValue(__instance, out var value);
        __state = (context, existing, value);
        context.AoEDamage.Remove(__instance);
    }

    private static void LeaveNativeDamageAction(ContextActionDealDamage __instance,
        (MechanicsContext Context, bool HadValue, int? Value) __state) {
        if (__state.Context == null) return;
        if (__state.HadValue) __state.Context.AoEDamage[__instance] = __state.Value;
        else __state.Context.AoEDamage.Remove(__instance);
    }

    private static void TagNativeDamage(RuleDealDamage __result) {
        if (__result == null || !Active(__result.Target) || !Eligible(__result.SourceAbility)) return;
        if (__result.DamageBundle.First is { } primary) DirectActionDamage.Add(__result, primary);
    }

    private static void EnterDamageValue(RuleCalculateDamage __instance, BaseDamage damage,
        out (ValueWithSource<DamageCalculationType> Calculation, ValueWithSource<float> Empower) __state) {
        __state = default;
        var evt = __instance.ParentRule;
        if (evt.IsFake || !Active(evt.Target) || damage.Precision
            || damage.PreRolledValue.HasValue || !IsVariable(damage.Dice.ModifiedValue)) return;
        if (DirectActionDamage.TryGetValue(evt, out var primary)) {
            if (!ReferenceEquals(damage, primary)) return;
        } else {
            // Typed native spells/rays go through ContextActionDealDamage above;
            // do not treat ordinary attack damage or its added dice as spells.
            if (evt.DamageBundle.Weapon != null || !ReferenceEquals(damage, evt.DamageBundle.First)
                || !Eligible(evt.SourceAbility ?? evt.Reason?.Ability?.Blueprint ?? evt.Reason?.Context?.SourceAbility)) return;
        }
        __state = (new ValueWithSource<DamageCalculationType>(DamageCalculationType.Normal), new ValueWithSource<float>(1f));
        __state.Calculation.Copy(damage.CalculationType);
        __state.Empower.Copy(damage.EmpowerBonus);
        damage.CalculationType.Set(DamageCalculationType.Minimized, (Metamagic)0);
        damage.EmpowerBonus.CopySources(damage.EmpowerBonus, 1f);
    }

    private static void LeaveDamageValue(BaseDamage damage,
        (ValueWithSource<DamageCalculationType> Calculation, ValueWithSource<float> Empower) __state) {
        if (__state.Calculation == null) return;
        damage.CalculationType.Copy(__state.Calculation);
        damage.EmpowerBonus.Copy(__state.Empower);
    }

    private static void EnterHealing(RuleHealDamage __instance) {
        if (__instance.IsFake || !Active(__instance.Target) || !Eligible(__instance)
            || !IsVariable(__instance.HealFormula.ModifiedValue)) return;
        __instance.CalculationType.Set(DamageCalculationType.Minimized, (Metamagic)0);
        __instance.Empower.Set(false, (Metamagic)0);
    }

    private static void EnterStatDamage(RuleDealStatDamage __instance, out bool __state) {
        __state = statDamage;
        statDamage = Active(__instance.Target) && Eligible(__instance) && IsVariable(__instance.Dices);
        if (statDamage) {
            __instance.Maximize = false; // Suppresses M4's combined-roll bridge as well.
            __instance.Empower = false;
        }
    }

    private static void LeaveStatDamage(bool __state) => statDamage = __state;

    private static bool MinimumStatRoll(DiceFormula damageFormula, int criticalModifier, ref int __result) {
        if (!statDamage || !IsVariable(damageFormula)) return true;
        __result = damageFormula.Rolls * criticalModifier;
        return false;
    }

    private static void EnterEnergyDrain(RuleDrainEnergy __instance) {
        if (!Active(__instance.Target) || !Eligible(__instance, __instance.ParentContext)
            || !IsVariable(__instance.DrainDice)) return;
        __instance.DrainDice = new DiceFormula(__instance.DrainDice.Rolls, DiceType.One);
        __instance.Maximize = true; // Native deterministic branch: one point per original die.
        __instance.Empower = false;
    }

    private static void EnterBuffDuration(ContextActionApplyBuff __instance, MechanicsContext context,
        out (MechanicsContext Context, UnitEntityData Target) __state) {
        __state = (durationContext, durationTarget);
        durationContext = context;
        durationTarget = __instance.GetBuffTarget(context);
    }

    private static void LeaveBuffDuration((MechanicsContext Context, UnitEntityData Target) __state) {
        durationContext = __state.Context;
        durationTarget = __state.Target;
    }

    private static void EnterTrapResidue(MechanicsContext ctx, UnitEntityData unit,
        out (MechanicsContext Context, UnitEntityData Target) __state) {
        __state = trapResidue;
        trapResidue = (ctx, unit);
    }

    private static void LeaveTrapResidue((MechanicsContext Context, UnitEntityData Target) __state) => trapResidue = __state;

    // These are explicitly audited custom magnitude rolls, not a blanket d20 or
    // crit/proc override. Their original power scripts still apply all transforms.
    private static bool MinimumAuditedPowerRoll(RuleRollDice __instance) {
        var formula = __instance.DiceFormula;
        if (!IsVariable(formula) || __instance.Reason?.Context is not { } context) return true;
        var mark = PsionicAbilityAdapter.Mark(context.SourceAbilityContext?.Ability);
        var scope = ContextData<MechanicsContext.Data>.Current;
        UnitEntityData recipient = null;
        if (formula.Dice == DiceType.D4 && mark?.PowerId is "ego-whip" or PsionL6Offense.Stygian
            && ReferenceEquals(scope?.Context, context)) recipient = scope.CurrentTarget?.Unit;
        else if (formula.Dice == DiceType.D6 && mark?.PowerId == PsionL6Offense.Trap
            && ReferenceEquals(trapResidue.Context, context)) recipient = trapResidue.Target;
        if (!Active(recipient)) return true;
        __instance.Override(formula.Rolls);
        return false;
    }

    private static bool MinimumContextRoll(DiceType diceType, ContextValue diceCountValue,
        ContextValue bonusValue, MechanicsContext context, ref int __result) {
        if (diceType <= DiceType.One || context == null || !Eligible(context.SourceAbility)) return true;
        var scope = ContextData<MechanicsContext.Data>.Current;
        // A point or an unrelated ambient context is not a recipient. Do not
        // apply the caster's skin to an AoE, range, summon count or common roll.
        var target = ReferenceEquals(context, durationContext) ? durationTarget
            : ReferenceEquals(context, scope?.Context) ? scope.CurrentTarget?.Unit : null;
        if (!Active(target)) return true;
        var count = diceCountValue.Calculate(context);
        if (count <= 0) return true;
        __result = count + bonusValue.Calculate(context);
        return false;
    }
}
