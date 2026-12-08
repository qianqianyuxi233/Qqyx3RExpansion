using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Rest;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Basic {
    internal const string TalentId = "9e318758c5424ffa829e855d44ea0822";
    internal const string BodyId = "860bf8ca90f44a6ca6926d9ab8a1d920";
    internal const string PenetrationId = "c69bc651cad74d2785574305739133b6";
    internal const string GreaterId = "e7ee7fa32737417b8bea1927b392cf36";
    private static BlueprintFeature talent, body, penetration, greater;
    internal static BlueprintFeature[] Features { get; private set; } = Array.Empty<BlueprintFeature>();

    internal static void Configure() {
        if (Features.Length != 0) return;
        talent = Feat("psionic-talent", TalentId, "Psionic Talent", "灵能天赋",
                "Requires a power-point reserve. Gain +2 maximum PP the first time you select this feat, +3 the second time, +4 the third time, and so on. These gains accumulate. This does not grant any powers or increase ML.",
                "需要已有灵能点储备。首次选择使 PP 上限 +2，第二次再 +3，第三次再 +4，以此类推；各次增量累加。不授予异能，也不提高 ML。",
                "cd9f19775bd9d3343a31a065e93f0c47")
            // 64 exceeds the attainable feat picks, including WotR Legend levels.
            .SetRanks(64).AddComponent(new QqyxM4PrerequisitePowerReserve())
            .AddComponent(new QqyxM4TalentLifecycle()).Configure();
        body = Feat("psionic-body", BodyId, "Psionic Body", "灵能躯体",
                "+2 maximum HP per owned psionic feat, including this one. Each selection of a repeatable psionic feat counts separately.",
                "每拥有一项灵能专长，最大 HP +2，包含本专长。可重复灵能专长的每次选择分别计数。",
                "d09b20029e9abfe4480b356c92095623")
            .AddComponent(new QqyxM4BodyHealth()).Configure();
        penetration = Feat("power-penetration", PenetrationId, "Power Penetration", "异能穿透",
                "+4 on resistance checks for psionic powers. Does not affect spellcasting. Does not stack with Greater Power Penetration.",
                "异能的抗力检定 +4。普通法术不受益；不与高等异能穿透叠加。",
                "ee7dc126939e4d9438357fbd5980d459").Configure();
        greater = Feat("greater-power-penetration", GreaterId, "Greater Power Penetration", "高等异能穿透",
                "Requires Power Penetration. Your bonus to psionic resistance checks is +8 total instead of +4. Does not affect spellcasting.",
                "需要异能穿透。异能抗力检定的加值由 +4 提高为总计 +8；普通法术不受益。",
                "1978c3f91cfbbc24b9c9b0d017f4beec").AddComponent(new PrerequisiteFeature {
                    m_Feature = BlueprintTool.GetRef<BlueprintFeatureReference>(PenetrationId),
                }).Configure();
        Features = new[] { talent, body, penetration, greater };
        PsionicAbilityAdapter.RegisterAdditionalPoints(TalentBonus);
    }

    private static FeatureConfigurator Feat(string key, string guid, string en, string zh, string desc, string cn, string icon) =>
        FeatureConfigurator.New("QqyxPsionM4." + key, guid).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("M4." + key + ".Description", desc, cn))
            .SetIcon(IconLoader.Load(System.IO.Path.Combine("Psionics", "icon_" + key.Replace('-', '_') + ".png"))
                ?? BlueprintTool.Get<BlueprintFeature>(icon)?.Icon)
            .SetRanks(1).SetGroups(FeatureGroup.Feat);

    internal static int TalentBonus(UnitEntityData unit) {
        int rank = talent != null ? unit?.Descriptor?.Progression?.Features?.GetRank(talent) ?? 0 : 0;
        if (rank <= 0) return 0;
        int standard = rank * (rank + 3) / 2;
        return PsionMythicFeats.HasTalent(unit) ? 2 * standard : standard;
    }
    internal static bool HasReserve(UnitEntityData unit) =>
        unit != null && PsionicAbilityAdapter.Maximum(unit) > TalentBonus(unit);

    internal static int CountOwned(UnitEntityData unit) =>
        unit?.Descriptor?.Progression?.Features?.Enumerable
            .Where(f => f != null && f.Rank > 0 && PsionM4Feats.IsPsionic(f.Blueprint)).Sum(f => f.Rank) ?? 0;

    [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.OnTrigger))]
    private static class NativePowerPenetration {
        private static void Prefix(RuleSpellResistanceCheck __instance) {
            var ability = __instance.Context?.SourceAbilityContext?.Ability;
            var caster = __instance.Initiator;
            if (caster == null || ability?.Blueprint.SpellResistance != true
                || (PsionicAbilityAdapter.Mark(ability) == null && ability.Blueprint.GetComponent<PsionGemstoneRestriction>() == null)) return;
            // A single additive contribution. Greater replaces only this feat's base bonus;
            // elemental and power-specific penetration, and other independent modifiers, remain.
            var feats = caster.Descriptor.Progression.Features;
            bool regular = penetration != null && feats.GetRank(penetration) > 0;
            int bonus = greater != null && feats.GetRank(greater) > 0 ? 8 : regular ? 4 : 0;
            if (regular && PsionMythicFeats.HasPenetration(caster)) bonus *= 2;
            if (bonus > 0) __instance.AddSpellPenetration(bonus);
        }
    }
}

[TypeId("faa4fdb3b839475a84eb9be4be3e7ea8")]
public sealed class QqyxM4PrerequisitePowerReserve : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        PsionM4Basic.HasReserve(unit?.Unit);
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("Power-point reserve (maximum PP greater than zero)", "拥有灵能点储备（PP 上限大于 0）");
}

[TypeId("d440e2094b1d474b93313c837152cdb9")]
public sealed class QqyxM4BodyHealth : UnitFactComponentDelegate, IFactCollectionUpdatedHandler, IFeatureRankHandler {
    public override void OnTurnOn() => Refresh();
    public override void OnTurnOff() => Owner?.Stats.HitPoints.RemoveModifiersFrom(Runtime);
    public override void OnPostLoad() { if (Fact.IsActive) Refresh(); }
    public override void OnRecalculate() { if (Fact.IsActive) Refresh(); }
    public void HandleFactCollectionUpdated(EntityFactsProcessor collection) {
        if (Fact.IsActive && ReferenceEquals(collection, Owner?.Descriptor.Progression.Features)) Refresh();
    }
    public void HandleUnitGainFeatureRank(Feature feature) => RankChanged(feature);
    public void HandleUnitLostFeatureRank(Feature feature) => RankChanged(feature);
    private void RankChanged(Feature feature) {
        if (Fact.IsActive && ReferenceEquals(feature?.Owner?.Unit, Owner) && PsionM4Feats.IsPsionic(feature.Blueprint))
            Refresh();
    }
    private void Refresh() {
        var hp = Owner?.Stats.HitPoints;
        if (hp == null) return;
        // Find this one native fact-owned modifier, including an existing deserialized
        // instance. Never stack another copy on reapply, add/remove or save/load.
        int bonus = 2 * PsionM4Basic.CountOwned(Owner);
        var mod = hp.Modifiers.FirstOrDefault(m => ReferenceEquals(m.Source, Fact)
            && m.SourceComponent == Runtime.SourceBlueprintComponentName);
        if (bonus <= 0) {
            if (mod != null) hp.RemoveModifiersFrom(Runtime);
        } else if (mod == null) hp.AddModifierUnique(bonus, Runtime, ModifierDescriptor.UntypedStackable);
        else if (mod.ModValue != bonus) {
            mod.ModValue = bonus;
            hp.UpdateValue();
        }
    }
}

[TypeId("2d6e505b9cb64d069d046093e518e229")]
public sealed class QqyxM4TalentLifecycle : UnitFactComponentDelegate, IFeatureRankHandler {
    public override void OnTurnOn() => Refresh(credit: true);
    public override void OnDeactivate() => Refresh(credit: false);
    public override void OnPostLoad() => Refresh(credit: false);
    public void HandleUnitGainFeatureRank(Feature feature) {
        if (ReferenceEquals(feature, Fact)) Refresh(credit: true);
    }
    public void HandleUnitLostFeatureRank(Feature feature) {
        if (ReferenceEquals(feature, Fact)) Refresh(credit: false);
    }
    private void Refresh(bool credit) {
        var unit = Owner;
        if (unit == null || unit.PreviewOf != null || !unit.IsInGame || unit.IsDisposingNow) return;
        var level = Game.Instance?.LevelUpController;
        if (level?.Unit == unit && level.State.Mode == LevelUpState.CharBuildMode.Respec) credit = false;
        if (unit.Get<UnitPartPsionicPool>() != null) unit.Ensure<QqyxM4TalentTally>().Sync(credit);
    }
}

// Credit only actual new gains above the day's highest awarded Talent bonus. A temporary
// removal/respec cannot mint PP repeatedly; loading sets a quiet baseline instead of paying.
public sealed class QqyxM4TalentTally : UnitPart, IUnitRestHandler {
    [JsonProperty] private int credited;
    [JsonProperty] private int previous;
    internal void Sync(bool credit) {
        if (Owner?.Get<UnitPartPsionicPool>() is not {} pool) return;
        int current = PsionM4Basic.TalentBonus(Owner);
        int gained = credit ? Math.Max(0, current - Math.Max(previous, credited)) : 0;
        previous = current;
        credited = Math.Max(credited, current);
        if (gained > 0) {
            pool.Initialize(); // an uninitialized pool already includes the first grant
            pool.Recover(gained);
        }
        else pool.Reconcile();
    }
    public override void OnPostLoad() {
        // Do not initialize current PP here. The pool's deserializer/owner controls that.
        previous = PsionM4Basic.TalentBonus(Owner);
        credited = Math.Max(credited, previous);
    }
    public void HandleUnitRest(UnitEntityData unit) {
        if (unit == Owner && unit.Descriptor.CanRestoreResourcesOnRest())
            credited = previous = PsionM4Basic.TalentBonus(unit);
    }
}
