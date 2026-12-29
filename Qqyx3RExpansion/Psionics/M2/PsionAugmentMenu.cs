using Kingmaker.EntitySystem.Entities;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionAugmentMenu {
    private sealed class Settings {
        internal readonly Dictionary<string, int> Steps = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> Menus = new(StringComparer.Ordinal);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData, Settings> Choices = new();
    private static bool ExactCost(string id) => id is "deceleration" or "demoralize" or PsionLevelOneChoices.Construct
        || PsionLevelOneChoices.UsesTiming(id) || PsionL2Choices.Exact(id)
        || PsionL4Choices.HasPanel(id) || id == PsionL4Choices.Forecast
        || id is "recall-agony" or "swarm-of-crystals" or "ego-whip" or "energy-stun" or "foresee-danger" or "psionic-repair-damage";

    internal static int Budget(UnitEntityData unit, UnitPartPsionicPool pool,string powerId=null) =>
        PsionicManifesting.LinkBudget(Psiotheurgist.PowerML(unit,powerId)+PsionM4CastSettings.BonusMl(unit,powerId),
            pool.Available,PsionM4CastSettings.ExtraCost(unit,powerId),pool.AvailableLinks,PsionLearning.BaseCostFor(powerId));

    internal static int MaximumExtra(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power) {
        int limit = Budget(unit, pool,power.Id) - power.Cost;
        if (power.Id is PsionPowers.Ectoplasm or "deceleration") limit = Math.Min(limit, PsionPowers.EctoplasmMaximumExtra);
        if (power.Id == PsionLevelOneChoices.Construct)
            limit = Math.Min(limit, PsionLevelOneChoices.ConstructMaximumExtra);
        limit = Math.Min(limit, PsionL2Choices.Cap(power.Id));
        if (power.Id==PsionAzataMythicBook.Time) return PsionAzataTimeActions.FloorExtra(limit);
        if (power.Step<=0) return 0;
        int highest=Math.Max(0,limit/power.Step)*power.Step;
        // A larger shared PP budget does not override a power's own tier rules.
        // Only offer upper steps the power can actually resolve.
        while(highest>0 && !PsionicAbilityAdapter.AllowsAugment(power.Id,highest))
            highest-=power.Step;
        return highest;
    }

    internal static PsionicCastOptions Selection(UnitEntityData unit, string powerId) {
        Settings choices = null;
        if (unit != null) Choices.TryGetValue(unit, out choices);
        int menu = 0;
        bool set=choices!=null && choices.Menus.TryGetValue(powerId,out menu);
#if QQYX_3R_112
        if (!set && powerId==PsionL4Choices.Morph) menu=-1;
#endif
        if(!set && powerId==PsionL4Choices.Planar && unit!=null && !PsionL4Buffs.ValidPlanar(unit,0)
            && PsionL4Buffs.ValidPlanar(unit,1)) menu=1;
        if (powerId == PsionL2Choices.Animal) return new PsionicCastOptions(PsionL2Choices.AnimalExtra(menu == 0 ? 1 : menu), menu == 0 ? 1 : menu);
        if (powerId == PsionL2Choices.EnergyAdaptation) return new PsionicCastOptions(0, menu == 0 ? 1 : menu);
        if (choices == null) {
            return powerId == PsionL3Choices.Purification || PsionL3Choices.EnergyMenu(powerId)
                ? new PsionicCastOptions(0, 1) : new PsionicCastOptions(0,menu);
        }
        if (menu == 0 && (powerId == PsionL3Choices.Purification || PsionL3Choices.EnergyMenu(powerId))) menu = 1;
        if (powerId == PsionLevelOneChoices.Charm)
            return new PsionicCastOptions(PsionLevelOneChoices.CharmExtra(menu), menu);
        choices.Steps.TryGetValue(powerId, out int stored);
        if (ExactCost(powerId)) return new PsionicCastOptions(stored, menu);
        var power = PsionLearning.AllPowers.FirstOrDefault(p => p.Id == powerId);
        var pool = unit.Get<UnitPartPsionicPool>();
        int clamped=power != null && pool != null ? Math.Min(stored, MaximumExtra(unit, pool, power)) : 0;
        return new PsionicCastOptions(powerId==PsionAzataMythicBook.Time?PsionAzataTimeActions.FloorExtra(clamped):clamped);
    }

#if QQYX_3R_112
    internal static bool ChooseMetamorphosisForm(UnitEntityData unit,UnitPartPsionicPool pool,int form) {
        if(unit==null || pool?.KnownFor(unit).ContainsKey(PsionL4Choices.Morph)!=true
            || !PsionL4Utility.FormUnlocked(unit,form)) return false;
        var choices=Choices.GetOrCreateValue(unit);
        choices.Menus[PsionL4Choices.Morph]=form;
        return true;
    }
#endif

    internal static bool CanNudgeL4(UnitEntityData unit,UnitPartPsionicPool pool,PsionLearning.Power power,int axis,int direction) {
        if(unit==null||pool==null||!PsionL4Choices.HasPanel(power.Id)||!pool.KnownFor(unit).ContainsKey(power.Id)) return false;
        var old=Selection(unit,power.Id);
        var next=PsionL4Choices.Nudge(power.Id,old,axis,direction);
        if(!PsionL4Choices.Accepts(power.Id,next)) return false;
        if(power.Id=="time-hop-mass" && next.MenuOption>=Psiotheurgist.PowerML(unit,power.Id))return false;
        if(power.Id==PsionL5Feedback.Id && !PsionL5Feedback.Valid(unit,Psiotheurgist.PowerML(unit,power.Id),next.MenuOption,true)) return false;
        if(power.Id==PsionL4Choices.Planar && !PsionL4Buffs.ValidPlanar(unit,next.MenuOption)) return false;
        if(power.Id==PsionL4Choices.Morph && direction>0 && PsionL4Utility.FormHitDice(next.MenuOption)>Math.Min(15,Psiotheurgist.PowerML(unit,power.Id))) return false;
        return next.Extra<=old.Extra || power.Cost+next.Extra<=Budget(unit,pool,power.Id);
    }

    internal static void NudgeL4(UnitEntityData unit,UnitPartPsionicPool pool,PsionLearning.Power power,int axis,int direction) {
        if(!CanNudgeL4(unit,pool,power,axis,direction)) return;
        var next=PsionL4Choices.Nudge(power.Id,Selection(unit,power.Id),axis,direction);
        var choices=Choices.GetOrCreateValue(unit);
        choices.Menus[power.Id]=next.MenuOption;
        choices.Steps[power.Id]=next.Extra;
    }

    internal static int Extra(UnitEntityData unit, string powerId) => Selection(unit, powerId).Extra;

    internal static bool CanAdjust(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power, int direction) {
        if (unit == null || pool == null || power.Step <= 0 || direction == 0
            || !pool.KnownFor(unit).ContainsKey(power.Id)) return false;
        int current = Extra(unit, power.Id);
        return direction < 0 ? current > (power.Id == PsionL3Choices.Barrier ? 4 * Selection(unit, power.Id).MenuOption : 0)
            : unit.Stats.Intelligence.ModifiedValue >= 10 + power.Rank && current < MaximumExtra(unit, pool, power);
    }

    internal static void Adjust(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power, int direction) {
        if (!CanAdjust(unit, pool, power, direction)) return;
        var settings = Choices.GetOrCreateValue(unit);
        var prior = Selection(unit, power.Id);
        int extra = power.Id==PsionAzataMythicBook.Time ? PsionAzataTimeActions.AdjustExtra(prior.Extra,direction) : prior.Extra + Math.Sign(direction) * power.Step;
        if (power.Id == PsionLevelOneChoices.Construct) {
            int tier = PsionAstralMenu.Tier(extra + 1);
            int oldTier = PsionAstralMenu.Tier(prior.Extra + 1);
            if (PsionAstralMenu.Budget(tier) != PsionAstralMenu.Budget(oldTier))
                settings.Menus[power.Id] = PsionAstralMenu.WithSwift(PsionAstralMenu.Default(tier),PsionAstralMenu.Swift(prior.MenuOption));
        }
        settings.Steps[power.Id] = extra;
    }

    internal static bool CanChooseMenu(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power, int menu) {
        if (unit == null || pool == null || !pool.KnownFor(unit).ContainsKey(power.Id)) return false;
        if (power.Id == PsionLevelOneChoices.Construct) return (!PsionAstralMenu.Swift(menu) || PsionAstralArchetype.CanCastSwift(unit))
            && PsionAstralMenu.Partial(PsionAstralMenu.Tier(Extra(unit, power.Id) + 1), menu,PsionAstralArchetype.BoostRank(unit));
        if (power.Id == PsionL2Choices.EnergyAdaptation) return menu is >= 1 and <= 5;
        if (power.Id == PsionL3Choices.Purification) return menu is >= 1 and <= 6;
        if (PsionL3Choices.EnergyMenu(power.Id)) return menu is >= 1 and <= 4;
        if (power.Id == PsionL3Choices.Transfer) return menu is >= 0 and <= 90;
        if (power.Id == PsionL3Choices.Barrier) {
            var old = Selection(unit, power.Id);
            return menu is 0 or 1 && (menu <= old.MenuOption || power.Cost + old.Extra + 4 <= Budget(unit, pool,power.Id));
        }
        if (power.Id == PsionL2Choices.Animal) {
            int modifier = PsionL2Choices.AnimalExtra(menu);
            return menu is >= 1 and <= 63 && (modifier <= Extra(unit, power.Id) || power.Cost + modifier <= Budget(unit, pool,power.Id));
        }
        if (power.Id != PsionLevelOneChoices.Charm || menu is < 0 or > 5) return false;
        int extra = PsionLevelOneChoices.CharmExtra(menu);
        // Lowering a selection remains possible when a previously chosen cast has become unaffordable.
        return extra <= Extra(unit, power.Id) || power.Cost + extra <= Budget(unit, pool,power.Id);
    }

    internal static bool CanAdjustSplit(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power, bool second, int delta) {
        var prior = Selection(unit, power.Id);
        int invested = second ? prior.MenuOption : prior.Extra / 2 - prior.MenuOption;
        return PsionL2Choices.Split(power.Id) && unit != null && pool != null && pool.KnownFor(unit).ContainsKey(power.Id)
            && (delta < 0 ? invested > 0 : power.Cost + prior.Extra + 2 <= Budget(unit, pool,power.Id))
            && PsionL2Choices.Accepts(power.Id, new PsionicCastOptions(prior.Extra+2*Math.Sign(delta),
                prior.MenuOption+(second?Math.Sign(delta):0)));
    }

    internal static void AdjustSplit(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power, bool second, int delta) {
        if (!CanAdjustSplit(unit, pool, power, second, delta)) return;
        var prior = Selection(unit, power.Id);
        var settings = Choices.GetOrCreateValue(unit);
        settings.Steps[power.Id] = prior.Extra + 2 * Math.Sign(delta);
        if (second) settings.Menus[power.Id] = prior.MenuOption + Math.Sign(delta);
    }

    internal static void ChooseMenu(UnitEntityData unit, UnitPartPsionicPool pool, PsionLearning.Power power, int menu) {
        if (!CanChooseMenu(unit, pool, power, menu)) return;
        var settings = Choices.GetOrCreateValue(unit);
        if (power.Id == PsionL3Choices.Barrier) {
            var prior = Selection(unit,power.Id);
            settings.Steps[power.Id] = prior.Extra + 4 * (menu - prior.MenuOption);
        }
        settings.Menus[power.Id] = menu;
    }
}

