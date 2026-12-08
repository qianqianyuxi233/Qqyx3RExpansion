using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.FactLogic;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionAstralCombatTraits {
    internal static BlueprintComponent[] Build(string id, int hd) {
        BlueprintComponent trait = id switch {
            "energy-fire" => Energy(DamageEnergyType.Fire),
            "energy-cold" => Energy(DamageEnergyType.Cold),
            "energy-acid" => Energy(DamageEnergyType.Acid),
            "energy-electricity" => Energy(DamageEnergyType.Electricity),
            "pounce" => new AddMechanicsFeature { m_Feature = AddMechanicsFeature.MechanicsFeatureType.Pounce },
            "smite" => new PsionAstralSmite { HitDice = Math.Max(1, hd) },
            "rend" => new PsionAstralRend(),
            _ => null,
        };
        return trait == null ? null : new[] { trait };
    }

    private static PsionAstralEnergyTouch Energy(DamageEnergyType type) =>
        new() { Element = type };

    // RulePrepareDamage also runs for damage that is not from a real hit.
    internal static bool EligibleStrike(UnitEntityData owner, RulePrepareDamage evt) {
        var hit = evt?.ParentRule?.AttackRoll;
        return owner != null && evt?.ParentRule != null && !evt.ParentRule.IsFake
            && hit != null && !hit.IsFake && hit.IsHit && hit.AttackType == AttackType.Melee
            && ReferenceEquals(hit.Initiator, owner) && evt.Target != null && owner.IsEnemy(evt.Target)
            && PsionL1Astral.IsAstralConstruct(owner)
            && PsionL1Astral.IsConstructWeapon(hit.Weapon?.Blueprint);
    }
}

public sealed class PsionAstralEnergyTouch : UnitFactComponentDelegate, IInitiatorRulebookHandler<RulePrepareDamage> {
    public DamageEnergyType Element;

    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        if (!PsionAstralCombatTraits.EligibleStrike(Owner, evt)) return;
        // Independent energy dice preserve native immunity/resistance and do not become
        // a rider on unrelated damage, equipment, spells, or the separate rend hit.
        var element = new EnergyDamage(new DiceFormula(1, DiceType.D4), 0, Element) { SourceFact = Fact };
        evt.Add(element);
    }

    public void OnEventDidTrigger(RulePrepareDamage evt) { }
}

public sealed class PsionAstralSmite : UnitFactComponentDelegate, IInitiatorRulebookHandler<RulePrepareDamage> {
    public int HitDice;

    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        if (!PsionAstralCombatTraits.EligibleStrike(Owner, evt)) return;
        if (evt.DamageBundle.WeaponDamage is not PhysicalDamage damage) return;
        var toggle = PsionAstralPlayerControl.SmiteFor(Owner);
        if (PsionAstralPlayerControl.HasPlayerOwner(Owner) && toggle?.IsOn != true) return;
        var state = Owner.Parts.Ensure<PsionAstralCombatState>();
        if (!state.TrySpendSmite()) return;
        toggle?.TurnOffImmediately();
        // Flat HD, not multiplied by a critical hit.
        damage.PostCritIncrements.AddBonusModifier(HitDice, Fact);
    }

    public void OnEventDidTrigger(RulePrepareDamage evt) { }
}

public sealed class PsionAstralRend : UnitFactComponentDelegate, IInitiatorRulebookHandler<RuleAttackWithWeapon> {
    public void OnEventAboutToTrigger(RuleAttackWithWeapon evt) { }

    public void OnEventDidTrigger(RuleAttackWithWeapon evt) {
        var hit = evt?.AttackRoll;
        var owner = Owner;
        var victim = evt?.Target;
        if (owner == null || victim == null || !owner.IsEnemy(victim)
            || hit == null || hit.IsFake || !hit.IsHit || hit.AttackType != AttackType.Melee
            || !ReferenceEquals(evt.Initiator, owner) || !PsionL1Astral.IsAstralConstruct(owner)
            || !PsionL1Astral.IsConstructWeapon(hit.Weapon?.Blueprint, clawOnly: true)
            || evt.IsRend)
            return;

        var state = owner.Parts.Ensure<PsionAstralCombatState>();
        if (!state.RecordClawHit(victim.UniqueId) || victim.State.IsDead) return;

        int bonus = (int)Math.Floor(owner.Stats.Strength.Bonus * 1.5);
        var damage = new PhysicalDamage(new ModifiableDiceFormula(new DiceFormula(2, DiceType.D6)), bonus, PhysicalDamageForm.Slashing) { SourceFact = Fact };
        // The damage is a rider, not another attack roll. No iterative chaining
        // or recursive trigger into Rend, Energy Touch or Smite.
        Game.Instance.Rulebook.TriggerEvent(new RuleDealDamage(owner, victim, damage));
    }
}

// Unit part and its payload are saved with this particular summoned instance.
public sealed class PsionAstralCombatState : UnitPart, IUnitNewCombatRoundHandler, IUnitRestHandler {
    [JsonProperty] private bool smiteSpent;
    [JsonProperty] private Dictionary<string, byte> clawHits = new(StringComparer.Ordinal);

    internal bool SmiteAvailable => !smiteSpent;

    internal bool TrySpendSmite() {
        if (smiteSpent) return false;
        smiteSpent = true;
        return true;
    }

    internal bool RecordClawHit(string target) {
        if (string.IsNullOrEmpty(target)) return false;
        clawHits ??= new Dictionary<string, byte>(StringComparer.Ordinal);
        clawHits.TryGetValue(target, out byte hitCount);
        if (hitCount >= 2) return false;
        clawHits[target] = ++hitCount;
        return hitCount == 2;
    }

    public void HandleNewCombatRound(UnitEntityData unit) {
        if (ReferenceEquals(Owner, unit)) clawHits?.Clear();
    }

    public void HandleUnitRest(UnitEntityData unit) {
        if (!ReferenceEquals(Owner, unit)) return;
        smiteSpent = false;
        clawHits?.Clear();
    }
}
