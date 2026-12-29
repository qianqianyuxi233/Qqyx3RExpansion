using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.NineSwords;

[TypeId("8023aacdf36c4c769c3aff4129e1ed66")]
public sealed class CrusaderResolvePart : UnitPart, IUnitCombatHandler, IUnitLifeStateChanged, IUnitNewCombatRoundHandler, IUnitRestHandler {
    // Two buckets encode relative true-turn deadlines and survive combat saving without retaining Rulebook objects.
    [JsonProperty] private int nextTurn;
    [JsonProperty] private int followingTurn;
    [JsonProperty] private long lastRound = -1;
    [JsonProperty] private UnitReference nextSource, followingSource;
    [JsonProperty] internal bool DebtFirst { get; set; }
    internal int Pending => nextTurn + followingTurn;
    internal int Defer(int capacity, int hpDamage, bool inOwnTurn, UnitEntityData source) {
        int amount = CrusaderResolvePolicy.Deferred(capacity, Pending, hpDamage);
        if (amount == 0) return 0;
        if (inOwnTurn) { followingTurn += amount; followingSource = new UnitReference(source); }
        else { nextTurn += amount; nextSource = new UnitReference(source); }
        return amount;
    }
    internal int Heal(int amount) {
        int healed = CrusaderResolvePolicy.HealDebt(ref nextTurn, ref followingTurn, amount);
        if (nextTurn == 0) nextSource = default;
        if (followingTurn == 0) followingSource = default;
        return healed;
    }
    internal void EndTurn(long round) {
        if (round == lastRound) return;
        lastRound = round;
        var source = nextSource;
        nextSource = followingSource;
        followingSource = default;
        int payment = CrusaderResolvePolicy.Mature(ref nextTurn, ref followingTurn);
        CrusaderResolve.Repay(Owner, payment, source);
    }
    internal void Flush() {
        int payment = Pending;
        var source = nextTurn > 0 ? nextSource : followingSource;
        Clear();
        CrusaderResolve.Repay(Owner, payment, source);
    }
    private void Clear() {
        nextTurn = followingTurn = 0;
        nextSource = followingSource = default;
    }
    public void HandleUnitJoinCombat(UnitEntityData unit) {}
    public void HandleUnitLeaveCombat(UnitEntityData unit) { if (unit == Owner) { lastRound = -1; Flush(); } }
    public void HandleNewCombatRound(UnitEntityData unit) { if (unit == Owner && !WhiteRaven.IsTb) Flush(); }
    public void HandleUnitRest(UnitEntityData unit) { if (unit == Owner) { lastRound = -1; Flush(); } }
    public void HandleUnitLifeStateChanged(UnitEntityData unit, UnitLifeState previousState) {
        if (unit == Owner && unit.State.IsDead) Clear();
    }
}

internal static class CrusaderResolve {
    // Both Steel Resolve and Immortal Fortitude share the native HP write.
    internal static bool DamageHookInstalled { get; private set; }
    internal static int Capacity(UnitEntityData unit) {
        int level = unit == null ? 0 : MartialSourceDispatch.ClassLevel(unit, MartialTrack.Crusader);
        return CrusaderResolvePolicy.Capacity(level);
    }
    internal static int Pending(UnitEntityData unit) => unit?.Get<CrusaderResolvePart>()?.Pending ?? 0;
    internal static bool HealDebtFirst(UnitEntityData unit) => unit?.Get<CrusaderResolvePart>()?.DebtFirst ?? false;
    internal static void SetHealDebtFirst(UnitEntityData unit, bool debtFirst) {
        if (Capacity(unit)>0 && !unit.CombatState.IsInCombat) unit.Ensure<CrusaderResolvePart>().DebtFirst = debtFirst;
    }
    internal static int Bonus(UnitEntityData unit) {
        int pool = Pending(unit);
        return CrusaderResolvePolicy.Counterstrike(pool);
    }
    private static bool IsNativeTurn(UnitEntityData unit) =>
        WhiteRaven.IsTb && Game.Instance?.TurnBasedCombatController?.CurrentTurn is { } turn &&
        unit != null && (turn.Rider == unit || turn.Mount == unit) && Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(turn);
    internal static bool IsOwnTurn(UnitEntityData unit) => IsNativeTurn(unit) &&
        Game.Instance.TurnBasedCombatController.CurrentTurn is { } turn && (turn.IsActing || turn.CanEndTurn());
    internal static void EndTurn(UnitEntityData unit, long round) {
        if (round >= 0) unit?.Get<CrusaderResolvePart>()?.EndTurn(round);
    }
    internal static void Repay(UnitEntityData unit, int amount, UnitReference source) {
        if (amount <= 0 || unit == null || unit.State.IsDead) return;
        // Re-enter native life-state calculation, not damage rulebook: no second DR/temp HP,
        // additional on-hit triggers, retaliation, or another deferred packet.
        var previous = unit.LastHandledDamage;
        var attacker = source.Value;
        if (attacker != null)
            unit.LastHandledDamage = new RuleDealDamage(attacker, unit, new DamageBundle(new DirectDamage(DiceFormula.Zero, amount)));
        try {
            // This is damage already resolved by the original hit. Apply death
            // protection, but do not trigger a second damage packet or defer it again.
            unit.Damage = DevotedSpiritRemaining.LimitByImmortalFortitude(unit, unit.Damage + amount, null);
            UnitLifeController.ForceTickOnUnit(unit);
        }
        finally { if (!unit.State.IsDead) unit.LastHandledDamage = previous; }
    }
    private static readonly Action<RuleHealDamage,int> SetHealValue =
        AccessTools.MethodDelegate<Action<RuleHealDamage,int>>(AccessTools.PropertySetter(typeof(RuleHealDamage), nameof(RuleHealDamage.Value)));

    private static void ApplyDamage(UnitEntityData unit, int newDamage, RuleDealDamage rule) {
        int finalHp = newDamage - unit.Damage;
        if (finalHp > 0 && unit == rule.Target && !rule.IsFake && !rule.MinHPAfterDamage.HasValue && !unit.State.IsDead &&
            WhiteRaven.Available && WhiteRaven.IsTb && unit.CombatState.IsInCombat &&
            rule.Initiator is { } source && source != unit && source.IsEnemy(unit) &&
            (rule.AttackRoll != null || rule.Reason?.Context?.SourceAbility != null || !rule.DamageBundle.Any(d => d is DirectDamage)) &&
            Capacity(unit) is var cap && cap > 0) {
            newDamage -= unit.Ensure<CrusaderResolvePart>().Defer(cap, finalHp, IsNativeTurn(unit), source);
        }
        // Keep the originally resolved hit/result (e.g. poison and attached save effects aren't postponed).
        unit.Damage = !rule.IsFake && unit.IsInCombat
            ? DevotedSpiritRemaining.LimitByImmortalFortitude(unit, newDamage, rule.Reason)
            : newDamage;
    }
    private static void ApplyHealing(UnitEntityData unit, int newDamage, RuleHealDamage rule) {
        var pool = unit.Get<CrusaderResolvePart>();
        if (pool?.Pending > 0 && unit == rule.Target && !unit.State.IsDead) {
            int existing = unit.Damage;
            int total = Math.Max(0, rule.ValueWithoutReduction);
            var (hp, debt) = CrusaderResolvePolicy.SplitHealing(existing, pool.Pending, total, pool.DebtFirst);
            pool.Heal(debt);
            newDamage = existing - hp;
            SetHealValue(rule, hp);
        }
        unit.Damage = newDamage;
    }

    private static IEnumerable<CodeInstruction> ReplaceSetter(IEnumerable<CodeInstruction> code, string helper) {
        var instructions = code.ToList();
        var setter = AccessTools.PropertySetter(typeof(UnitEntityData), nameof(UnitEntityData.Damage));
        bool matched = setter != null && instructions.Count(x => x.Calls(setter)) == 1;
        if (helper == nameof(ApplyDamage)) DamageHookInstalled = matched;
        if (!matched) {
            Main.Log?.Error("[NineSwords] Crusader resolution disabled for unfamiliar IL: " + helper);
            return instructions;
        }
        var body = AccessTools.Method(typeof(CrusaderResolve), helper);
        var result = new List<CodeInstruction>(instructions.Count+1);
        foreach (var ins in instructions) {
            if (!ins.Calls(setter)) { result.Add(ins); continue; }
            var load = new CodeInstruction(OpCodes.Ldarg_0);
            load.labels.AddRange(ins.labels);
            load.blocks.AddRange(ins.blocks);
            result.Add(load);
            result.Add(new CodeInstruction(OpCodes.Call, body));
        }
        return result;
    }

    [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
    private static class DeferDamage {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => ReplaceSetter(instructions, nameof(ApplyDamage));
    }
    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class SplitHealing {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => ReplaceSetter(instructions, nameof(ApplyHealing));
    }
}

[AllowedOn(typeof(BlueprintFeature), false)]
[TypeId("3e253acc03d144efad59ec0c3fdbca90")]
public sealed class CrusaderFuriousCounterstrike : UnitFactComponentDelegate,
    IInitiatorRulebookHandler<RuleCalculateAttackBonus>, IInitiatorRulebookHandler<RulePrepareDamage> {
    public void OnEventAboutToTrigger(RuleCalculateAttackBonus evt) {
        int bonus = CrusaderResolve.Bonus(evt.Initiator);
        if (bonus > 0 && CrusaderResolve.IsOwnTurn(evt.Initiator))
            evt.AddModifier(bonus, Fact, ModifierDescriptor.UntypedStackable);
    }
    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        int bonus = CrusaderResolve.Bonus(evt.Initiator);
        if (bonus <= 0 || !CrusaderResolve.IsOwnTurn(evt.Initiator)) return;
        var roll = evt.ParentRule.AttackRoll;
        var attack = roll?.RuleAttackWithWeapon;
        if (attack == null || roll.IsFake || !roll.IsHit || attack.SkipMainDamage ||
            evt.DamageBundle.Weapon != attack.Weapon || evt.ParentRule.Reason?.Rule != attack) return;
        evt.DamageBundle.FirstOrDefault()?.AddModifier(new Modifier(bonus, Fact, ModifierDescriptor.UntypedStackable));
    }
    public void OnEventDidTrigger(RuleCalculateAttackBonus evt) {}
    public void OnEventDidTrigger(RulePrepareDamage evt) {}
}
