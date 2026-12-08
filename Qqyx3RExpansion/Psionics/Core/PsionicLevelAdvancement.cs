using Kingmaker.EntitySystem.Entities;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Separate source-specific standard progression and actual manifesting level.</summary>
public static class PsionicLevelAdvancement {
    public const string PsionSource = "qqyx-psion";
    private static readonly Dictionary<(string Source, string Key), Func<UnitEntityData, int>> Standard = new();
    private static readonly Dictionary<(string Source, string Key), Func<UnitEntityData, int>> Manifesting = new();

    /// <summary>Add class progression, e.g. the number of advancing prestige levels assigned to this source.
    /// Register before leveling or loading a character. A provider should read only independent
    /// class / fact data, never the PP pool, SML or ML that depend on it.</summary>
    public static void RegisterStandardProgression(string source, string key, Func<UnitEntityData, int> levels) =>
        Register(Standard, source, key, levels);

    /// <summary>Add a signed ML-only modifier, e.g. a feat or temporary effect.
    /// Does not award PP, known-power selections or access to higher ranks.</summary>
    public static void RegisterManifestingModifier(string source, string key, Func<UnitEntityData, int> modifier) =>
        Register(Manifesting, source, key, modifier);

    private static void Register(Dictionary<(string Source, string Key), Func<UnitEntityData, int>> providers,
        string source, string key, Func<UnitEntityData, int> get) {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A progression source is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A unique provider key is required.", nameof(key));
        providers.Add((source, key), get ?? throw new ArgumentNullException(nameof(get)));
    }

    internal static int StandardLevel(UnitEntityData unit, string source, int classLevel) {
        if (unit == null || classLevel <= 0) return 0;
        long level = classLevel;
        foreach (var pair in Standard)
            if (pair.Key.Source == source) level += Math.Max(0, pair.Value(unit));
        return (int)Math.Min(int.MaxValue, level);
    }

    internal static int ManifestingLevel(UnitEntityData unit, string source, int sml) {
        if (unit == null || sml <= 0) return 0;
        long level = sml;
        foreach (var pair in Manifesting)
            if (pair.Key.Source == source) level += pair.Value(unit);
        return (int)Math.Max(0, Math.Min(int.MaxValue, level));
    }
}
