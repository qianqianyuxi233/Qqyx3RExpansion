using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace Qqyx3RExpansion;

/// <summary>Discover actual Channel Energy abilities on the current (including level-up preview) unit.</summary>
internal static class SacredChannelFuel {
    private const SpellDescriptor Channel = SpellDescriptor.ChannelPositiveHeal | SpellDescriptor.ChannelPositiveHarm
        | SpellDescriptor.ChannelNegativeHeal | SpellDescriptor.ChannelNegativeHarm;
    private const string ClericResourceGuid = "5e2bba3e07c37be42909a12945c27de7";

    internal sealed class Pool {
        internal readonly BlueprintAbilityResource Resource;
        internal readonly int CostPerUse;
        internal readonly int Current;
        internal int Uses => Math.Max(0, Current) / CostPerUse;

        internal Pool(BlueprintAbilityResource resource, int costPerUse, int current) {
            Resource = resource;
            CostPerUse = costPerUse;
            Current = current;
        }
    }

    internal static IReadOnlyList<Pool> GetPools(UnitDescriptor unit) {
        if (unit?.Unit == null || unit.Abilities == null || unit.Resources == null)
            return Array.Empty<Pool>();

        var pools = new Dictionary<BlueprintGuid, Pool>();
        foreach (var fact in unit.Abilities.RawFacts) {
            if (fact == null || !fact.IsActive || fact.SourceItem != null || fact.Data.TemporarilyDisabled)
                continue;
            var data = fact.Data;
            if (!data.Blueprint.HasVariants) {
                Add(data);
                continue;
            }

            // Variant parents are menus, not casts. Consult only real children, just like the action bar.
            var seen = new HashSet<BlueprintGuid> { data.Blueprint.AssetGuid };
            AddVariants(data, seen);
        }
        return pools.Values.OrderBy(x => Priority(x.Resource.AssetGuid))
            .ThenBy(x => x.Resource.AssetGuid.ToString(), StringComparer.Ordinal)
            .ToArray();

        void AddVariants(AbilityData parent, HashSet<BlueprintGuid> seen) {
            var variants = parent.AbilityVariants;
            if (variants == null)
                return;
            foreach (var blueprint in variants.Variants) {
                if (blueprint == null || !seen.Add(blueprint.AssetGuid))
                    continue;
                var child = new AbilityData(parent, blueprint);
                if (blueprint.HasVariants)
                    AddVariants(child, seen);
                else
                    Add(child);
            }
        }

        void Add(AbilityData ability) {
            var blueprint = ability.Blueprint;
            // These four native flags identify Channel Energy, not every positive/negative
            // energy effect. No localized-name or profession assumptions; spell and item
            // versions never give you a channel pool.
            if ((blueprint.Type != AbilityType.Supernatural && blueprint.Type != AbilityType.Special)
                || (blueprint.SpellDescriptor & Channel) == 0)
                return;
            if (ability.ResourceLogic?.IsSpendResource != true
                || ability.RequiredResource is not BlueprintAbilityResource resource
                || !unit.Resources.ContainsResource(resource))
                return;

            // Paladin channeling and Warpriest channeling cost 2 points of the shared
            // Lay on Hands/Fervor resource for one use; Oracle and cleric normally cost 1.
            int costPerUse = ability.ResourceCost;
            if (costPerUse <= 0)
                return;
            var id = resource.AssetGuid;
            if (pools.TryGetValue(id, out var old) && old.CostPerUse <= costPerUse)
                return;
            pools[id] = new Pool(resource, costPerUse, unit.Resources.GetResourceAmount(resource));
        }
    }

    // Preserve the original order for characters already mixing cleric and Exorcist;
    // all additional sources follow in a stable order.
    private static int Priority(BlueprintGuid id) {
        string guid = id.ToString();
        if (guid == ClericResourceGuid) return 0;
        if (guid == SacredExorcist.ChannelResourceGuid) return 1;
        return 2;
    }

    internal static long AvailableUses(IReadOnlyList<Pool> pools) {
        long uses = 0;
        foreach (var pool in pools)
            uses += pool.Uses;
        return uses;
    }

    internal static bool TrySpend(UnitDescriptor unit, int requiredUses) {
        if (requiredUses <= 0) return false;
        var pools = GetPools(unit);
        if (AvailableUses(pools) < requiredUses) return false;

        // Verify total first so an unaffordable activation never drains part of a pool.
        // The same resource is only represented once, even with several channel abilities.
        int remaining = requiredUses;
        foreach (var pool in pools) {
            int take = Math.Min(pool.Uses, remaining);
            if (take <= 0) continue;
            unit.Resources.Spend(pool.Resource, take * pool.CostPerUse);
            remaining -= take;
            if (remaining == 0) break;
        }
        return true;
    }
}

[TypeId("6c7b1d4062554f2b9e3fa4a5e8d1e54b")]
[AllowedOn(typeof(BlueprintFeature), false)]
public sealed class SacredMetamagicChannelPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        SacredChannelFuel.GetPools(unit).Count != 0;

    public override string GetUITextInternal(UnitDescriptor unit) =>
        LocalizationTool.CreateString("SacredMetamagic.ChannelPrerequisite", "拥有引导正能量或负能量的能力").ToString();
}

[AllowedOn(typeof(BlueprintAbility), false)]
[TypeId("8fb595283bd84d65bca61adc3e333e6b")]
public class SacredMetamagicResourceLogic : AbilityResourceLogic, IAbilityRestriction, IAbilityResourceLogic {
    // There is no single RequiredResource: its caster's real pools fund the activation.
    // Keep the inherited AbilityResourceLogic so AbilityData invokes this Spend override.
    public override bool IsAbilityRestrictionPassed(AbilityData ability) => GetAvailableUses(ability) > 0;

    public override void Spend(AbilityData ability) {
        var unit = ability?.Caster?.Unit;
        if (unit == null || unit.Blueprint.IsCheater)
            return;
        SacredChannelFuel.TrySpend(unit.Descriptor, Amount);
    }

    public override string GetAbilityRestrictionUIText() => LocalizedTexts.Instance.Reasons.NoResources;

    internal int GetAvailableUses(AbilityData ability) => Amount <= 0 ? 0 :
        (int)Math.Min(int.MaxValue, SacredChannelFuel.AvailableUses(SacredChannelFuel.GetPools(ability?.Caster)) / Amount);
}

// The stock counter can only divide one pool's amount by one cost. Restrict this
// correction to DMM and still honor other native cast-count constraints if present.
[HarmonyPatch(typeof(AbilityCastRateUtils), nameof(AbilityCastRateUtils.GetAvailableForCastCount))]
internal static class SacredMetamagicResourceCounterPatch {
    [HarmonyPostfix]
    private static void Postfix(AbilityData ability, ref int __result) {
        if (ability?.ResourceLogic is not SacredMetamagicResourceLogic logic)
            return;
        int available = logic.GetAvailableUses(ability);
        __result = __result < 0 ? available : Math.Min(__result, available);
    }
}
