#if QQYX_3R_112
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Components;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Polymorph3R;

/// <summary>
/// Override active physical base scores at the calculating seam (before modifiers).
/// Never write the stat's underlying BaseValue; level-up and reversion keep that value.
/// Zero means that this form leaves that score alone.
/// </summary>
[TypeId("27b0a3100bb448e5a9fc9bea874a288b")]
internal sealed class ThreeRPhysicalStats : UnitBuffComponentDelegate {
    public int Strength, Dexterity, Constitution;

    public override void OnActivate() => Register();
    public override void OnDeactivate() => Unregister();
    public override void OnPostLoad() {
        if (Buff is { Active: true, IsSuppressed: false }) Register();
        else Unregister();
    }

    private void Register() {
        if (Buff == null || Owner?.Descriptor == null || (Strength <= 0 && Dexterity <= 0 && Constitution <= 0)) return;
        Owner.Ensure<ThreeRPhysicalStatsPart>().Set(Buff.UniqueId, Strength, Dexterity, Constitution);
    }

    private void Unregister() {
        if (Buff != null)
            Owner?.Get<ThreeRPhysicalStatsPart>()?.Remove(Buff.UniqueId);
    }

    // Only the native cast/effect transition calls this after a new shape succeeds.
    // Do not invoke it from Buff activation; loading, replacement bookkeeping and
    // a real antimagic buff resumption must not give free repeated healing.
    internal static void HealAsRest(UnitEntityData unit) {
        if (unit == null || unit.State.IsDead || unit.Destroyed || unit.DestroyMark) return;
        int hd = unit.Descriptor.Progression.CharacterLevel; // Native WotR HD gate uses the same value.
        int healed = Math.Min(unit.Damage, Math.Max(0, hd));
        if (healed > 0) unit.Damage -= healed;
    }

    [HarmonyPatch(typeof(ModifiableValueAttributeStat), "CalculateBaseValue")]
    private static class EffectivePhysicalBase {
        private static void Postfix(ModifiableValueAttributeStat __instance, ref int __result) {
            if (__instance.Disabled || __instance.Type is not (StatType.Strength or StatType.Dexterity or StatType.Constitution))
                return;
            var part = __instance.Owner?.Unit?.Get<ThreeRPhysicalStatsPart>();
            if (part != null && part.TryGet(__instance.Type, out int score)) __result = score;
        }
    }
}

/// <summary>
/// Per-buff ordered sources are persisted to preserve the most recent active shape
/// across saves. Facts add/remove by per-instance ID, not type or raw score.
/// </summary>
public sealed class ThreeRPhysicalStatsPart : UnitPart {
    [JsonProperty] private List<Source> sources = new();
    [JsonIgnore] private bool refreshing;

    internal void Set(string id, int strength, int dexterity, int constitution) {
        if (string.IsNullOrEmpty(id)) return;
        var old = sources.FirstOrDefault(s => s.FactId == id);
        if (old != null) {
            if (old.Strength == strength && old.Dexterity == dexterity && old.Constitution == constitution) return;
            old.Strength = strength;
            old.Dexterity = dexterity;
            old.Constitution = constitution;
        } else {
            sources.Add(new Source { FactId = id, Strength = strength, Dexterity = dexterity, Constitution = constitution });
        }
        Refresh();
    }

    internal void Remove(string id) {
        if (sources.RemoveAll(s => s.FactId == id) != 0) Refresh();
    }

    internal bool TryGet(StatType stat, out int value) {
        for (int i = sources.Count - 1; i >= 0; i--) {
            var source = sources[i];
            value = stat switch {
                StatType.Strength => source.Strength,
                StatType.Dexterity => source.Dexterity,
                StatType.Constitution => source.Constitution,
                _ => 0,
            };
            if (value > 0) return true;
        }
        value = 0;
        return false;
    }

    public override void OnPostLoad() {
        // Stateless update: recompute the native cached attributes and their dependent
        // AC, saves, skills and HP. The saved wound counter is not altered by this.
        Refresh();
    }

    // The unit-level post-load fix runs after fact components have restored their registrations.
    [HarmonyPatch(typeof(UnitEntityData),"OnApplyPostLoadFixes")]
    private static class PruneMissingShapes {
        private static void Postfix(UnitEntityData __instance) {
            var part=__instance.Get<ThreeRPhysicalStatsPart>();
            if(part==null || __instance.Descriptor?.Buffs==null) return;
            var ids=new HashSet<string>(__instance.Buffs.Enumerable
                .Where(b=>b!=null && b.Active && !b.IsSuppressed).Select(b=>b.UniqueId));
            if(part.sources.RemoveAll(s=>!ids.Contains(s.FactId))>0) part.Refresh();
        }
    }

    private void Refresh() {
        var stats = Owner?.Descriptor?.Stats;
        if (refreshing || stats == null || Owner.IsDisposed) return;
        refreshing = true;
        try {
            stats.Strength.UpdateValue();
            stats.Dexterity.UpdateValue();
            stats.Constitution.UpdateValue(); // Native HP dependency uses the new CON.
        } finally {
            refreshing = false;
        }
    }

    [JsonObject(MemberSerialization.OptIn)]
    private sealed class Source {
        [JsonProperty] internal string FactId;
        [JsonProperty] internal int Strength, Dexterity, Constitution;
    }
}
#endif
