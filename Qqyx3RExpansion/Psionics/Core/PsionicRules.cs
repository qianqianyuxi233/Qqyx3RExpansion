using System;
using System.Collections.Generic;

namespace Qqyx3RExpansion.Psionics;

internal sealed record PsionicSource(
    string Id, int ClassLevel, int ManifesterLevel, int KeyAbilityScore,
    int BasePoints, int BonusManifesterLevel, int MaximumPowerLevel,
    IReadOnlyDictionary<string, int> KnownPowers) {
    public int KeyModifier => (KeyAbilityScore - 10) >> 1;
    public int BonusPoints => Math.Max(0, KeyModifier) * Math.Max(0, BonusManifesterLevel) / 2;
}

internal static class PsionicProgression {
    public static int MaximumPoints(IEnumerable<PsionicSource> sources, int otherPoints) {
        int total = otherPoints;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources) {
            if (!seen.Add(source.Id)) throw new ArgumentException("Duplicate manifester source.");
            total = checked(total + source.BasePoints + source.BonusPoints);
        }
        return Math.Max(0, total);
    }
}

internal sealed record PsionicEffect(int DamageDice, int MaximumTargets, int DurationRounds, int DifficultyBonus, string EffectKey);
internal delegate bool PsionicAugmentation(int extraPoints, out PsionicEffect effect);

internal sealed record PsionicPowerDefinition(
    string Id, int BaseCost, bool AllowsResistance, bool Dispellable,
    PsionicAugmentation Augment);

internal sealed record ManifestPlan(PsionicSource Source, PsionicPowerDefinition Power, int PowerLevel,
    int Cost, int DifficultyClass, PsionicEffect Effect, int MenuOption = 0,
    int Overchannel = 0, bool Empowered = false, bool Extended = false, int LinkShards = 0,
    int OverchannelDamageDice = -1, bool Maximized = false, bool Quickened = false, bool Twinned = false, bool Bolstered = false) {
    // Cost is the manifestation cost, without feat surcharge; existing power effects
    // use it as the augmentation budget. Only the transaction should use TotalCost.
    internal int TrueNameBonus { get; init; }
    internal int LinkUsed=>PsionicManifesting.LinkUsed(Cost-Power.BaseCost,LinkShards);
    internal int TotalCost=>Cost+Options.MetaCost-PsionicManifesting.LinkCredit(Cost-Power.BaseCost,LinkShards);
    internal PsionicCastOptions Options=>new(Cost-Power.BaseCost,MenuOption,Overchannel,Empowered,Extended,LinkShards,Maximized,Quickened,Twinned,Bolstered);
}
internal readonly record struct PsionicCastOptions(int Extra, int MenuOption = 0,int Overchannel = 0,
    bool Empowered = false,bool Extended = false,int LinkShards = 0,
    bool Maximized = false, bool Quickened = false, bool Twinned = false, bool Bolstered = false) {
    internal int MetaCost=>(Empowered?2:0)+(Extended?2:0)+(Maximized?4:0)+(Quickened?6:0)+(Twinned?6:0)+(Bolstered?2:0);
    internal int MetaCount=>(Empowered?1:0)+(Extended?1:0)+(Maximized?1:0)+(Quickened?1:0)+(Twinned?1:0)+(Bolstered?1:0);
}

internal static class PsionicRules {
    internal static TimeSpan ExtendDuration(TimeSpan duration) => duration.Ticks > 0 && duration.Ticks <= TimeSpan.MaxValue.Ticks / 2 ? TimeSpan.FromTicks(duration.Ticks * 2) : duration;
    public static int SaveDC(int powerLevel, int keyModifier, int augmentBonus) => 10 + powerLevel + keyModifier + augmentBonus;
    public static int ResistanceCheckTotal(int roll, int manifesterLevel, int penetration) => roll + manifesterLevel + penetration;
    public static int DispelDifficulty(int originatingLevel) => 11 + originatingLevel;
    public static bool IsSuppressed(bool inSuppressingField, bool subjectToTransparency) => inSuppressingField && subjectToTransparency;
}

internal static class PsionicManifesting {
    // Implant limits and activated charges are separate: an existing implant
    // stays bound even if the owner later loses a level or respecializes.
    internal static int ImplantLimit(int ml) => Math.Max(0, ml);
    internal static int ImplantHealthCost(int installed) => -Math.Max(0, installed);
    internal static bool CanImplantLink(int installed, int ml, int permanentHp) =>
        installed >= 0 && installed < ImplantLimit(ml) && permanentHp > 1;

    internal static int LinkUsed(int extra, int shards) =>
        (int)Math.Min(Math.Max(0, shards), (Math.Max(0, extra) + 1L) / 2);
    internal static int LinkCredit(int extra, int shards) =>
        (int)Math.Min(Math.Max(0, extra), 2L * Math.Max(0, shards));
    internal static int LinkBudget(int ml, int available, int meta, int shards, int baseCost=1) {
        long paid = (long)Math.Min(ml, available) - Math.Max(0, meta);
        return paid < baseCost ? (int)Math.Max(0, paid) : (int)Math.Min(int.MaxValue, paid + 2L * Math.Max(0, shards));
    }
    internal static int ChargedLinks(IList<int> charges) {
        int charged = 0;
        foreach (int uses in charges) if (uses > 0) charged++;
        return charged;
    }
    internal static bool SpendLinkCharges(IList<int> charges, int count, int daily) {
        if (count < 0 || count > ChargedLinks(charges) || (count > 0 && daily <= 0)) return false;
        if (count == 0) return true;
        // Use each shard at most once per cast, favoring the fullest across all implants.
        for (int uses = daily; uses > 0 && count > 0; uses--)
            for (int i = 0; i < charges.Count && count > 0; i++)
                if (charges[i] >= uses) { charges[i] = -charges[i]; count--; }
        for (int i = 0; i < charges.Count; i++)
            if (charges[i] < 0) charges[i] = -charges[i] - 1;
        return true;
    }
    public static bool TryPlan(PsionicSource source, PsionicPowerDefinition power, int extraPoints, out ManifestPlan plan) =>
        TryPlan(source, power, new PsionicCastOptions(extraPoints), out plan);

    public static bool TryPlan(PsionicSource source, PsionicPowerDefinition power, PsionicCastOptions choice, out ManifestPlan plan, int metapsionicCapacity = 1) {
        plan = null;
        int extraPoints = choice.Extra;
        if(choice.Overchannel is <0 or >4 || choice.LinkShards < 0 || choice.MetaCount > Math.Min(3,metapsionicCapacity))return false;
        if(source!=null && choice.Overchannel>0)source=source with {ManifesterLevel=source.ManifesterLevel+choice.Overchannel};
        if (source == null || power == null || power.BaseCost <= 0 || extraPoints < 0
            || !source.KnownPowers.TryGetValue(power.Id, out var level) || level < 0
            || level > source.MaximumPowerLevel || source.KeyAbilityScore < 10 + level
            || source.ManifesterLevel < power.BaseCost || extraPoints - LinkCredit(extraPoints,choice.LinkShards) > source.ManifesterLevel - power.BaseCost - choice.MetaCost
            || (long)power.BaseCost+extraPoints+choice.MetaCost > int.MaxValue
            || (choice.Bolstered && !PsionM4Bolster.Supports(power.Id))
            || !PsionLevelOneChoices.Accepts(power.Id, choice)
            || !power.Augment(extraPoints, out var effect) || effect == null) return false;

        plan = new ManifestPlan(source, power, level, power.BaseCost + extraPoints,
            PsionicRules.SaveDC(level, source.KeyModifier, effect.DifficultyBonus + PsionL2Choices.ExtraDifficulty(power.Id, choice)), effect, choice.MenuOption,choice.Overchannel,choice.Empowered,choice.Extended,choice.LinkShards,
            Maximized:choice.Maximized,Quickened:choice.Quickened,Twinned:choice.Twinned,Bolstered:choice.Bolstered);
        return true;
    }
}
