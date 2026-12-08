using Kingmaker.Blueprints;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

[AllowedOn(typeof(Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbility))]
public sealed class PsionicAbilityComponent : BlueprintComponent, IAbilityRestriction {
    public string SourceId;
    public string PowerId;
    public int ExtraPoints;
    // Surcharge belonging to the selected action-time variant; not a bonus step.
    public int FixedExtraPoints;
    public bool Dynamic;
    public PsionEnergy Energy;

    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var pool = ability?.Caster?.Unit.Get<UnitPartPsionicPool>();
        return PsionicHarmonyPatches.HasReservation(ability) || (pool != null && PsionicAbilityAdapter.TryPlan(ability, out var plan)
            && pool.Available >= plan.TotalCost);
    }

    public string GetAbilityRestrictionUIText() => "灵能点数、显能等级或异能来源不符合要求。";
}

// Keep the prior blueprint component type loadable for existing saves. The
// obsolete focus action is no longer available and cannot create a resource.
public sealed class PsionicFocusActionComponent : BlueprintComponent, IAbilityRestriction {
    public bool MoveAction;
    public bool IsAbilityRestrictionPassed(AbilityData ability) => false;
    public string GetAbilityRestrictionUIText() => PsionClass.Text(
        "This obsolete action is no longer available.", "此旧版动作已停用。");
}

public sealed class ContextActionGainPsionicFocus : ContextAction {
    public override string GetCaption() => "Legacy psionic action (inactive)";
    public override void RunAction() { }
}
