#if QQYX_3R_112
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Localization;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Qqyx3RExpansion.Counterspells;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Reactions;

[Flags]
public enum ReactionTrigger { None=0, TargetedAttack=1, EnemySpell=2, AllyTargetedAttack=4 }
public enum ReactionActionBudget { Invoke, Standard, Move }

// Register by placing this component on the ability, independent of its name or owning class.
// Invoke runs the ability through the native cast command, including its own costs and effects.
// Standard/Move directly grant the budget; built-ins spend a native spell slot first.
public sealed class ReactionAbilityProfile : BlueprintComponent, IAbilityRestriction {
    public ReactionActionBudget Budget=ReactionActionBudget.Invoke;
    public ReactionTrigger SupportedTriggers=ReactionTriggerRules.Common;
    // An intrinsic trigger's mask is immutable. The player can still mute its prompt.
    public bool FixedTriggers;
    public LocalizedString FixedTriggerText;
    public bool RequiresPreparation;
    public bool RequiresSpellbook;
    public bool RequiresEquippedItem;
    // A map-only reaction must not accidentally target the creature or object under the mouse.
    public bool GroundTargetOnly;
    public LocalizedString TargetingText;
    // For a genuine immediate spell, also keep the vanilla Swift cast on one's own turn.
    public bool AllowOnOwnTurn;
    public bool UsesSwiftDebt=true;
    public bool DazeAfterUse;
    internal ReactionTrigger EffectiveTriggers(ReactionTrigger configured)=>
        ReactionTriggerRules.EffectiveMask(SupportedTriggers,configured,FixedTriggers);
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>RequiresPreparation ||
        ReactionRuntime.IsCheckingSource(ability) || ReactionRuntime.IsExecutingSource(ability) ||
        (AllowOnOwnTurn && ReactionRuntime.CanUseNormalSwift(ability));
    public string GetAbilityRestrictionUIText()=>ReactionSpells.L("Use the Reaction UI.","请通过反应 UI 使用。");
}

// Optional on a fixed-trigger ability; narrows an already detected command-start event.
// It cannot produce a trigger, modify the pending command or add a new combat hook.
public interface IReactionTriggerFilter {
    bool MatchesReactionTrigger(UnitCommand command,UnitEntityData reactor,ReactionTrigger observed);
}

internal static class ReactionTriggerRules {
    internal const ReactionTrigger Common=ReactionTrigger.TargetedAttack|ReactionTrigger.AllyTargetedAttack|ReactionTrigger.EnemySpell;

    internal static ReactionTrigger EffectiveMask(ReactionTrigger supported,ReactionTrigger configured,bool fixedTriggers)=>
        fixedTriggers?supported:(supported&configured);

    // An attack can describe oneself OR another ally, never both; false/false does not trigger.
    internal static ReactionTrigger AttackFor(bool ownTarget,bool allyTarget)=>
        ownTarget?ReactionTrigger.TargetedAttack:allyTarget?ReactionTrigger.AllyTargetedAttack:ReactionTrigger.None;

    internal static bool IsEnemyMagic(AbilityType type,bool itemSourced)=>
        !itemSourced && type is AbilityType.Spell or AbilityType.SpellLike or AbilityType.Supernatural;
}

internal sealed record ReactionOption(AbilityData Ability,ReactionAbilityProfile Rules,bool Armed=false,
    string PromptGroup=null,string PromptTitle=null) {
    internal string Key=>Ability.Blueprint.AssetGuid.ToString();
    internal string Title=>Ability.Name;
    private AbilityData SettingsParent=>Rules.FixedTriggers && Ability.ConvertedFrom?.AbilityVariants!=null
        ? Ability.ConvertedFrom : null;
    internal string SettingsKey=>PromptGroup??SettingsParent?.Blueprint.AssetGuid.ToString()??Key;
    internal string SettingsTitle=>PromptTitle??SettingsParent?.Name??Title;
    internal ReactionActionBudget Budget=>Rules.Budget;
}

internal static class ReactionCatalog {
    internal static ReactionAbilityProfile Profile(AbilityData source)=>
        source?.Blueprint?.GetComponent<ReactionAbilityProfile>();

    internal static bool MatchesContext(ReactionOption option,UnitCommand command,UnitEntityData reactor,ReactionTrigger observed) {
        if(!option.Rules.FixedTriggers)return true;
        var components=option.Ability.Blueprint.ComponentsArray;
        if(components==null)return true;
        try {
            foreach(var component in components)
                if(component is IReactionTriggerFilter filter && !filter.MatchesReactionTrigger(command,reactor,observed))
                    return false;
            return true;
        } catch(Exception error) {
            // One broken filter cannot stop the enemy command or other valid reactions.
            Main.Log?.Log("[Reaction] rejected fixed trigger for "+option.Key+": "+error.Message);
            return false;
        }
    }

    internal static IEnumerable<AbilityData> OwnAbilities(UnitEntityData unit,bool reactionsOnly=false) {
        if(unit?.Descriptor==null)yield break;
        foreach(var fact in unit.Abilities.Enumerable)
            if(fact.Active && fact.Data is { Spellbook:null } granted)
                foreach(var available in ReactionVariants(granted,reactionsOnly))
                    if(!reactionsOnly || Profile(available)?.RequiresEquippedItem!=true)yield return available;
        // Use the actual equipped item's AbilityData and restored fact, not a synthetic
        // blueprint instance that would lose SourceItem and skip native charge spending.
        if(reactionsOnly && unit.Body!=null)
            foreach(var slot in unit.Body.CurrentEquipmentSlots)
                if(slot?.MaybeItem?.Ability is { Active:true } equipped && equipped.Data is { } itemCast)
                    foreach(var available in ReactionVariants(itemCast,true))
                        if(Profile(available)?.RequiresEquippedItem==true &&
                            HasEquippedSource(available,unit))yield return available;
        foreach(var book in unit.Descriptor.Spellbooks) {
            if(book.Blueprint.Spontaneous) {
                foreach(var a in book.GetAllKnownSpells())
                    if(a?.Spellbook==book && book.CanSpend(a))
                        foreach(var available in ReactionVariants(a,reactionsOnly))yield return available;
            } else {
                foreach(var slot in book.GetAllMemorizedSpells())
                    if(slot.Available && slot.SpellShell is { } a && a.Spellbook==book && book.CanSpend(a))
                        foreach(var available in ReactionVariants(a,reactionsOnly))yield return available;
            }
        }
    }

    private static IEnumerable<AbilityData> ReactionVariants(AbilityData parent,bool reactionsOnly) {
        if(!reactionsOnly) { yield return parent; yield break; }
        if(Profile(parent)!=null)yield return parent;
        if(parent.AbilityVariants is not { } choices)yield break;
        foreach(var bp in choices.Variants)
            if(bp!=null && bp.GetComponent<ReactionAbilityProfile>()!=null)
                // Use the same converted-from constructor as the native action bar.
                // This preserves the owning fact/slot and original disabled state.
                yield return new AbilityData(parent,bp);
    }

    private static bool HasEquippedSource(AbilityData a, UnitEntityData unit) {
        var item=a.SourceItem;
        var slot=item?.HoldingSlot;
        return slot!=null && ReferenceEquals(slot.Owner,unit.Descriptor) && ReferenceEquals(slot.MaybeItem,item) &&
            unit.Body?.CurrentEquipmentSlots?.Contains(slot)==true && item.Ability is { Active:true } ability &&
            (ReferenceEquals(ability.Data,a) || ReferenceEquals(ability.Data,a.ConvertedFrom)) &&
            (!item.IsSpendCharges || item.Charges>0);
    }

    // The parent is the learned/memorized spell. The counter child exists only
    // to target and resolve the counter; it is never a spell on a spell list.
    private static AbilityData SpellbookPaymentSource(AbilityData ability) {
        var expected = ability.Blueprint?.AssetGuid.ToString() switch {
            CounterspellContent.DispelMagicCounterGuid => CounterspellContent.DispelMagicGuid,
            CounterspellContent.GreaterDispelMagicCounterGuid => CounterspellContent.GreaterDispelMagicGuid,
            _ => null,
        };
        if(expected==null)return ability;
        var parent=ability.ConvertedFrom;
        return parent?.Blueprint?.AssetGuid.ToString()==expected && parent.Spellbook==ability.Spellbook
            ? parent : null;
    }

    internal static bool HasResources(AbilityData a) {
        if(a?.Caster?.Unit is not { } unit || a.TemporarilyDisabled)return false;
        if(Profile(a)?.RequiresEquippedItem==true && !HasEquippedSource(a,unit))return false;
        if(a.Spellbook is { } book) {
            var payment=SpellbookPaymentSource(a);
            if(payment==null || !book.CanSpend(payment))return false;
        }
        if(PsionicAbilityAdapter.Mark(a)==null || PsionicHarmonyPatches.HasReservation(a))return true;
        return PsionicAbilityAdapter.TryPlan(a,out var plan) &&
            unit.Get<UnitPartPsionicPool>()?.Available>=plan.TotalCost;
    }

    internal static IEnumerable<ReactionOption> Options(UnitEntityData unit,bool configuring=false,
        Func<ReactionOption,bool> include=null) {
        foreach(var a in OwnAbilities(unit,true)) {
            var rule=Profile(a);
            if(rule==null || rule.SupportedTriggers==ReactionTrigger.None)continue;
            var option=new ReactionOption(a,rule);
            if((include==null || include(option)) && ReactionRuntime.CanActivate(option,configuring))yield return option;
        }
    }
}
#endif
