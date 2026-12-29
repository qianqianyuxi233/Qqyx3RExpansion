using Kingmaker.Blueprints;
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionicAbilityAdapter {
    private static readonly Dictionary<string, Func<UnitEntityData, PsionicSource>> Sources = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, PsionicPowerDefinition> Powers = new(StringComparer.Ordinal);
    private static readonly List<Func<UnitEntityData, int>> OtherPoints = new();

    public static void RegisterSource(string id, Func<UnitEntityData, PsionicSource> source) => Sources.Add(id, source);
    public static void RegisterPower(PsionicPowerDefinition power) => Powers.Add(power.Id, power);
    public static void RegisterAdditionalPoints(Func<UnitEntityData, int> points) => OtherPoints.Add(points);
    internal static bool AllowsAugment(string id,int extra) =>
        Powers.TryGetValue(id,out var power) && power.Augment(extra,out _);

    public static int Maximum(UnitEntityData unit) => PsionicProgression.MaximumPoints(
        Sources.Values.Select(get => get(unit)).Where(source => source != null),
        OtherPoints.Sum(get => get(unit)));

    public static PsionicAbilityComponent Mark(AbilityData ability) => ability?.Blueprint.GetComponent<PsionicAbilityComponent>();

    public static bool TryPlan(AbilityData ability, out ManifestPlan plan, PsionicCastOptions? choiceOverride = null,
        PsionicResourceTransaction reservation = null) {
        // Reject stale ability references and restored commands before any PP transaction.
        if (!Main.ExpandedPsionicsEnabled && Mark(ability) is { } expansion &&
            (PsionAzataMythicBook.IsExclusive(expansion.PowerId) || PsionL10.IsExpandedDestructionVariant(ability.Blueprint) || PsionL10LegendaryDispel.IsFreeCounter(ability))) { plan=null; return false; }
        if (!choiceOverride.HasValue && PsionicHarmonyPatches.TryGetCommandPlan(ability, out plan)) return true;
        plan = null;
        var mark = Mark(ability);
        var unit = ability?.Caster?.Unit;
        if (mark == null || unit == null || !Sources.TryGetValue(mark.SourceId, out var source)
            || !Powers.TryGetValue(mark.PowerId, out var power)) return false;
        var choice = choiceOverride ?? SelectedChoice(ability);
        if(choice.Overchannel>PsionM4Overchannel.Max(unit) ||
            (choice.Empowered&&(!PsionM4Feats.HasEmpower(unit)||!PsionM4Empower.Supports(power.Id))) ||
            (choice.Extended&&(!PsionM4Feats.HasDelay(unit)||!PsionM4Delay.Supports(power.Id))) ||
            !PsionM4Metapsionics.Allows(ability,power.Id,choice) ||
            (ability.SourceItem!=null&&(choice.MetaCost>0||choice.Overchannel>0)))return false;
        if (ability.SourceItem!=null) choice=choice with { LinkShards=0 };
        var pool=unit.Get<UnitPartPsionicPool>();
        var manifestationSource = source(unit);
        int linkedLevel = ability.SourceItem == null ? Psiotheurgist.BonusForPower(unit, power.Id) : 0;
        if (manifestationSource != null && linkedLevel > 0)
            manifestationSource = manifestationSource with { ManifesterLevel = manifestationSource.ManifesterLevel + linkedLevel };
        if (!PsionicManifesting.TryPlan(manifestationSource, power, choice, out plan, PsionM4Metapsionics.Capacity(unit))
            || (plan.LinkUsed>0 && (reservation==null ? pool?.CanReserveLinks(plan)!=true
                : pool?.HasReservedLinks(reservation,plan)!=true))) {
            plan=null;
            return false;
        }
        int trueName = TrueName.IsKnownBy(unit) ? Math.Max(0, plan.Source.KeyModifier) : 0;
        plan = plan with {
            OverchannelDamageDice = PsionM4Overchannel.DamageDice(unit, choice.Overchannel),
            DifficultyClass = plan.DifficultyClass + trueName,
            TrueNameBonus = trueName,
        };
        if (mark.Energy == PsionEnergy.Electricity && mark.PowerId is not (PsionM3.Ray or "energy-barrage" or PsionL10.Destruction))
            plan = plan with { DifficultyClass = plan.DifficultyClass + 2 };
        return true;
    }

    internal static PsionicCastOptions SelectedChoice(AbilityData ability) {
        var mark = Mark(ability);
        if (mark == null) return default;
        var choice = mark.Dynamic ? PsionAugmentMenu.Selection(ability.Caster?.Unit, mark.PowerId)
            : new PsionicCastOptions(mark.ExtraPoints);
        return PsionM4CastSettings.Merge(ability.Caster?.Unit,mark.PowerId,
            choice with { Extra=checked(choice.Extra+mark.FixedExtraPoints),
                LinkShards=ability.SourceItem==null?(ability.Caster?.Unit.Get<UnitPartPsionicPool>()?.AvailableLinks??0):0 });
    }

    // A restored ongoing effect can lack the original in-memory manifestation plan.
    internal static int TrueNamePenetration(AbilityData ability, UnitEntityData caster) =>
        TrueName.IsKnownBy(caster) && Mark(ability) is { } mark && Sources.TryGetValue(mark.SourceId, out var source)
            ? Math.Max(0, source(caster)?.KeyModifier ?? 0) : 0;

    public static AbilityParams Parameters(ManifestPlan plan, UnitEntityData unit) => new() {
        CasterLevel = plan.Source.ManifesterLevel,
        SpellLevel = plan.PowerLevel,
        DC = plan.DifficultyClass,
        Concentration = unit.Stats.Constitution.Bonus,
    };
}



