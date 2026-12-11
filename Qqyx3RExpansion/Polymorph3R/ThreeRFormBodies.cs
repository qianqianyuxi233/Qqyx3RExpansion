#if QQYX_3R_112
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
using System.Text;
using BlueprintCore.Blueprints.Configurators.Items.Weapons;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;

namespace Qqyx3RExpansion.Polymorph3R;

internal static class ThreeRFormBodies {
    private const string GenericBite = "a000716f88c969c499a535dadcf09286";
    private const string GenericClaw = "65eb73689b94d894080d33a768cdf645";
    private const string GenericSlam = "767e6932882a99c4b8ca95c88d823137";
    private const string HydraBite = "ec35ef997ed5a984280e1a6d87ae80a8";
    private const string TigerRake = "8afc47748d00b3e4a8aff2787d9ee350";

    private static readonly Dictionary<string, BlueprintItemWeapon> WeaponCache = new();
    internal static readonly HashSet<BlueprintItemWeapon> ChargeRakeWeapons = new();
    internal static readonly HashSet<Polymorph> BodyComponents = new();
    internal static readonly Dictionary<BlueprintWeaponType, int> ReachOverride = new();


    internal static bool HasVisual(Polymorph body, UnitEntityData unit) => ThreeRFormVisualScale.Available(body, unit);

    private static Polymorph.VisualTransitionSettings NewTransitionSettings() => new() {
        // Native StartFx reads Exists() on both links before enabling the incoming
        // view. An empty link skips VFX; null aborts the coroutine with the unit hidden.
        OldPrefabFX = new Kingmaker.ResourceLinks.PrefabLink(),
        NewPrefabFX = new Kingmaker.ResourceLinks.PrefabLink(),
        OldPrefabVisibilityTime = 0f,
        ScaleTime = 0f,
        ScaleOldPrefab = false,
        ScaleNewPrefab = false
    };


    internal static void PrepareTarget(UnitEntityData unit) {
        var rider = unit.Get<UnitPartRider>();
        if (rider?.SaddledUnit != null) rider.DismountForce();
        unit.Get<UnitPartSaddled>()?.Rider?.Get<UnitPartRider>()?.DismountForce();
    }

    internal static void AddTo(BuffConfigurator cfg, ThreeRFormSpec form) {
        var proxy = BlueprintTool.Get<BlueprintUnit>(form.ProxyUnitGuid)
            ?? throw new InvalidOperationException($"3R polymorph has no native body for {form.Id}");
        var body = proxy.Body;
        var parts = (body.m_AdditionalLimbs ?? Array.Empty<BlueprintItemWeaponReference>()).Dereference()
            .Concat((body.m_AdditionalSecondaryLimbs ?? Array.Empty<BlueprintItemWeaponReference>()).Dereference())
            .Concat(new[] { body.m_PrimaryHand?.Get() as BlueprintItemWeapon, body.m_SecondaryHand?.Get() as BlueprintItemWeapon })
            .Where(item => item != null && item.Type.IsNatural)
            .ToArray();

        var primary = new List<BlueprintItemWeaponReference>();
        var secondary = new List<BlueprintItemWeaponReference>();
        if (form.ClawCount > 0)
            AddAttacks("Claw", form.ClawCount, form.ClawDice, form.ClawDie, WeaponCategory.Claw, GenericClaw, false);
        if (form.BiteCount > 0)
            AddAttacks("Bite", form.BiteCount, form.BiteDice, form.BiteDie, WeaponCategory.Bite,
                form.BiteCount >= 5 ? HydraBite : GenericBite, form.SecondaryBite);
        if (form.SlamCount > 0)
            AddAttacks("Slam", form.SlamCount, form.SlamDice, form.SlamDie, WeaponCategory.Slam, GenericSlam, false);
        if (form.RakeCount > 0)
            AddAttacks("Rake", form.RakeCount, form.RakeDice, form.RakeDie, WeaponCategory.Claw, TigerRake, !form.Pounce);

        // Native polymorph owns the visual, size, equipment mode, reload and restoration.
        // No creature traits, AI or native stat modifiers are copied.
        var polymorph = new Polymorph {
            name = "$ThreeR$Body$" + form.Id,
            m_Prefab = proxy.Prefab,
            // Polymorph.GetPrefab dereferences the female link without a null check.
            m_PrefabFemale = proxy.Prefab ?? new Kingmaker.ResourceLinks.UnitViewLink(),
            m_KeepSlots = form.KeepHands && form.ClawCount == 0,
            m_SilentCaster = form.KeepHands && form.ClawCount == 0,
            Size = form.Size,
            NaturalArmor = form.NaturalArmor,
            UseSizeAsBaseForDamage = !form.KeepHands || form.ClawCount > 0,
            m_AdditionalLimbs = primary.ToArray(),
            m_SecondaryAdditionalLimbs = secondary.ToArray(),
            m_Facts = Array.Empty<BlueprintUnitFactReference>(),
            m_EnterTransition = NewTransitionSettings(),
            m_ExitTransition = NewTransitionSettings()
        };
        BodyComponents.Add(polymorph);
        ThreeRFormVisualScale.Register(polymorph, form, proxy);
        cfg.AddComponent(new ThreeRFormMovement {
            name = "$ThreeR$Movement$" + form.Id,
            // WotR does not provide free vertical flight control. The flight stat drives
            // on-map movement for winged forms; a separate fact marks them as airborne.
            SpeedFeet = form.FlyFeet > 0 ? form.FlyFeet : form.SpeedFeet
        });
        cfg.AddComponent(new AddCondition {
            name = "$ThreeR$NoRiding$" + form.Id,
            Condition = UnitCondition.DisableMountRiding
        });
        cfg.AddComponent(polymorph);

        void AddAttacks(string name, int count, int rolls, int die, WeaponCategory category, string fallback, bool isSecondary) {
            var template = name == "Rake" && form.Pounce ? BlueprintTool.Get<BlueprintItemWeapon>(TigerRake)
                : parts.FirstOrDefault(item => item.Category == category) ?? BlueprintTool.Get<BlueprintItemWeapon>(fallback);
            // Repeated references are separate slots/entities, so each hydra head rolls separately.
            var weapon = CreateAttack(form.Id, name, template, rolls, die, form.ReachFeet, isSecondary);
            if (name == "Rake" && form.Pounce) ChargeRakeWeapons.Add(weapon);
            var list = isSecondary ? secondary : primary;
            var weaponRef = weapon.ToReference<BlueprintItemWeaponReference>();
            for (int idx = 0; idx < count; idx++) list.Add(weaponRef);
        }
    }

    private static BlueprintItemWeapon CreateAttack(string id, string kind, BlueprintItemWeapon template, int count, int die, int reach, bool isSecondary) {
        string key = "Qqyx3RExpansion.ThreeRForm." + id + "." + kind;
        if (WeaponCache.TryGetValue(key, out var existing)) return existing;
        var type = template.Type.ToReference<BlueprintWeaponTypeReference>();
        if (reach > 0) {
            // Stock WeaponType subtracts 4 ft for a serialized range <= 10 ft.
            var attackType = WeaponTypeConfigurator.New(key + ".Type", StableGuid(key + ".Type"))
                .CopyFrom(type, _ => false)
                .OnConfigure(bp => bp.m_AttackRange = new Feet(reach <= 6 ? reach + 4 : reach))
                .Configure();
            type = attackType.ToReference<BlueprintWeaponTypeReference>();
            if (reach > 6 && reach <= 10) ReachOverride[attackType] = reach;
        }
        if (!Enum.TryParse("D" + die, out DiceType dice))
            throw new InvalidOperationException($"Unsupported {die}-sided natural weapon: {id}/{kind}.");
        var weapon = ItemWeaponConfigurator.New(key, StableGuid(key))
            .CopyFrom(template.ToReference<BlueprintItemWeaponReference>(), _ => false)
            .OnConfigure(bp => {
                bp.m_Type = type;
                bp.m_OverrideDamageDice = true;
                bp.m_AlwaysPrimary = !isSecondary;
                bp.KeepInPolymorph = false;
                bp.m_DamageDice = new DiceFormula(count, dice);
                bp.m_Enchantments = Array.Empty<BlueprintWeaponEnchantmentReference>();
            })
            .Configure();
        WeaponCache.Add(key, weapon);
        return weapon;
    }

    private static string StableGuid(string name) {
        using var md5 = MD5.Create();
        return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(name))).ToString("N");
    }
}

[TypeId("144fdb9e9faa45d6ade5935fd40233c9")]
internal sealed class ThreeRFormMovement : UnitFactComponentDelegate {
    public int SpeedFeet;

    public override void OnTurnOn() {
        if (SpeedFeet <= 0) return;
        var speed = Owner.Stats.Speed;
        speed.AddModifierUnique(SpeedFeet - speed.BaseValue, Runtime, ModifierDescriptor.UntypedStackable);
    }

    public override void OnTurnOff() => Owner.Stats.Speed.RemoveModifiersFrom(Runtime);
}

[HarmonyPatch(typeof(BlueprintWeaponType), nameof(BlueprintWeaponType.AttackRange), MethodType.Getter)]
internal static class ThreeRFormReachFix {
    private static void Postfix(BlueprintWeaponType __instance, ref Feet __result) {
        if (ThreeRFormBodies.ReachOverride.TryGetValue(__instance, out var reach))
            __result = new Feet(reach);
    }
}

[HarmonyPatch(typeof(ModifiableValue), nameof(ModifiableValue.AddModifier),
    new[] { typeof(int), typeof(EntityFactComponent), typeof(ModifierDescriptor) })]
internal static class ThreeRRemoveNativePhysicalBonuses {
    private static bool Prefix(EntityFactComponent source, ModifierDescriptor desc, ref ModifiableValue.Modifier __result) {
        if (desc is not (ModifierDescriptor.Polymorph or ModifierDescriptor.MasterShapeshifter)
            || source?.SourceBlueprintComponent is not Polymorph polymorph
            || !ThreeRFormBodies.BodyComponents.Contains(polymorph)) return true;
        // Native Polymorph retains returned modifiers until it deactivates. An unattached
        // empty Modifier is safe to remove and prevents even temporary CON/HP changes.
        __result = new ModifiableValue.Modifier();
        return false;
    }
}

[HarmonyPatch(typeof(UnitAttack), nameof(UnitAttack.CreateFullAttack))]
internal static class ThreeRFormRakes {
    private static void Postfix(UnitAttack __instance, List<AttackHandInfo> __result) {
        if (__instance.IsCharge || ThreeRFormBodies.ChargeRakeWeapons.Count == 0) return;
        __result.RemoveAll(attack => ThreeRFormBodies.ChargeRakeWeapons.Contains(attack.Weapon.Blueprint));
    }
}

internal static class ThreeRFormVisualScale {
    private sealed class Scale {
        public readonly float Value;
        public Scale(float value) => Value = value;
    }

    // Sources are animation/appearance only. The body contract retains its own
    // anatomy, size, scores and powers even when we choose a different visual.
    private static readonly Dictionary<Polymorph, (string Id, BlueprintUnit[] Models)> Visuals = new();
    private static readonly HashSet<string> ReportedAssets = new();
    private static readonly ConditionalWeakTable<UnitEntityView, Scale> Adjustments = new();

    internal static void Register(Polymorph body, ThreeRFormSpec form, BlueprintUnit proxy) {
        // For Troglodyte, use a visibly non-player stock corrupted mongrel instead of
        // the normal Lann doll (especially important when Lann himself casts).
        const string CruelMongrel = "f4379cfaa0ab9f5409a9c82e12faf551";
        const string MongrelGrunt = "16f5b968c9c2df54a8f5ec99b14ed333";
        string[] alternates = form.Id switch {
            "troglodyte" => new[] { CruelMongrel, MongrelGrunt },
            "azer" => new[] { "420ffddf687f4763a9abab8e70d2eee6" }, // dwarf kineticist
            "small-xorn" => new[] { "11d8e4b048acc0e4c8e42e76b8ab869d" }, // stone elemental
            "abyssal-eviscerator" => new[] { "b80f9014b742ea04ba27f897177bafc4" }, // another babau view
            "dwarf-ancestor" => new[] { "9998c620c698fff4d8d35cccda26db6d" },
            "bladerager-troll" or "cave-troll" => new[] { "9fa7bc6f42619e44ba4c8320fc6d470f" },
            "treant" => new[] { "b98ae409beb5e8543a75b82ecda082a7" }, // stock playable plant form
            "umber-hulk" => new[] { "55f39411dc3c9ef43aa61c2d7fe3bfc9" },
            "warden-archon" => new[] { "6af99c59cc046dc42be46ab1ebbf38d5" }, // movanic deva
            "hydra-eight" => new[] { "e135463f804adb541b402bae3f657af4" },
            "hydra-nine" => new[] { "68e28734693629841a336655091c4de4" },
            "succubus" => new[] { "b9026a153df2a5a4e89a0cccb6e158ba" }, // winged incubus
            "blood-lion" => new[] { "14a3463c9cf0a5c4d8563be4d92d44d9" }, // native playable cat view
            "assassin-devil" => new[] { "b9026a153df2a5a4e89a0cccb6e158ba" },
            _ => Array.Empty<string>()
        };
        var fallback = alternates.Select(guid => BlueprintTool.Get<BlueprintUnit>(guid)).Where(bp => bp != null);
        var sources = form.Id == "troglodyte" ? fallback.Concat(new[] { proxy }) : new[] { proxy }.Concat(fallback);
        var models = sources.Where(bp => !string.IsNullOrEmpty(bp.Prefab?.AssetId))
            .GroupBy(bp => bp.Prefab.AssetId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
        Visuals[body] = (form.Id, models);
    }

    internal static bool Available(Polymorph body, UnitEntityData unit) =>
        body == null || !Visuals.TryGetValue(body, out var entry) || Resolve(entry.Models, body, unit).View != null;

    private static (UnitEntityView View, int SizeSteps) Resolve(BlueprintUnit[] candidates, Polymorph body, UnitEntityData unit) {
        var original = unit?.OriginalBlueprint;
        string originalAsset = original?.Prefab?.AssetId;
        foreach (var candidate in candidates) {
            var link = candidate.Prefab;
            if (string.Equals(link.AssetId, originalAsset, StringComparison.Ordinal) &&
                original?.Size == body.Size) continue; // Require an observable model or size change.
            try {
                var view = link.Load(ignorePreloadWarning: true);
                if (view != null) return (view, (int)body.Size - (int)candidate.Size);
                LogAssetOnce(link.AssetId, "resource did not contain a UnitEntityView");
            } catch (Exception ex) {
                LogAssetOnce(link.AssetId, ex.Message);
            }
        }
        return (null, 0);
    }

    private static void LogAssetOnce(string id, string error) {
        if (ReportedAssets.Add(id))
            Main.Log?.Log($"[3R Polymorph] Missing stock view {id}: {error}");
    }

    [HarmonyPatch(typeof(Polymorph), nameof(Polymorph.CreatePolymorphView))]
    private static class NewFormView {
        private static bool Prefix(Polymorph __instance, UnitEntityData unit, ref UnitEntityView __result) {
            if (!Visuals.TryGetValue(__instance, out var entry)) return true;
            // Short-circuit just the model factory: the caller remains the stock
            // TryReplaceView, including player-avatar attach, view IDs, particles,
            // equipment, transition, post-load spawning and normal restoration.
            var resolved = Resolve(entry.Models, __instance, unit);
            if (resolved.View == null) {
                LogAssetOnce(entry.Id, "no distinct stock form available");
                __result = null;
                return false;
            }
            __result = BlueprintComponent.Instantiate(resolved.View);
            if (__result != null && resolved.SizeSteps != 0) {
                var coefficient = Math.Max(0.5f, __result.ResultReduceSizeScaleStep);
                Adjustments.Add(__result, new Scale((float)Math.Pow(coefficient, -resolved.SizeSteps)));
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(UnitEntityView), nameof(UnitEntityView.GetSizeScale), new Type[] { })]
    private static class EffectiveScale {
        private static void Postfix(UnitEntityView __instance, ref float __result) {
            if (__instance.DisableSizeScaling && Adjustments.TryGetValue(__instance, out var scale))
                __result = scale.Value;
        }
    }
}

#endif
