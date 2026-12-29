using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using BlueprintCore.Blueprints.References;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace Qqyx3RExpansion.Psionics;

internal static class Psiotheurgist {
    internal const string SelectionId = "b9df652dd909477a8b1f08f1ad9ba620";
    internal const string Prefix = "b9df652dd909477a8b1f08f1ad9ba62";
    private enum Part { All, Healing, Teleportation, OtherConjuration, Shadow, OtherIllusion, Creatures }
    private sealed record Pair(SpellSchool School, Part Classification, int Discipline, string En, string Zh, string DisciplineEn, string DisciplineZh);
    private static readonly Pair[] Pairs = {
        new(SpellSchool.Conjuration, Part.Healing, 3, "Conjuration (Healing)", "咒法（医疗）", "Psychometabolism", "心灵自塑系"),
        new(SpellSchool.Conjuration, Part.Teleportation, 4, "Conjuration (Teleportation)", "咒法（传送）", "Psychoportation", "心灵传送系"),
        new(SpellSchool.Conjuration, Part.OtherConjuration, 1, "Other Conjuration", "咒法（其他）", "Metacreativity", "心灵创造系"),
        new(SpellSchool.Divination, Part.All, 0, "Divination", "预言", "Clairsentience", "心灵预言系"),
        new(SpellSchool.Enchantment, Part.All, 5, "Enchantment", "惑控", "Telepathy", "心灵附魔系"),
        new(SpellSchool.Evocation, Part.All, 2, "Evocation", "塑能", "Psychokinesis", "心灵转化系"),
        new(SpellSchool.Illusion, Part.Shadow, 1, "Illusion (Shadow)", "幻术（幽影）", "Metacreativity", "心灵创造系"),
        new(SpellSchool.Illusion, Part.OtherIllusion, 5, "Other Illusion", "幻术（其他）", "Telepathy", "心灵附魔系"),
        new(SpellSchool.Transmutation, Part.Creatures, 3, "Transmutation (Creature-targeted)", "变化（仅以生物为目标）", "Psychometabolism", "心灵自塑系"),
    };

    // The catalog's discipline field restricts who can learn a power, not the actual school.
    // General powers therefore need explicit rules metadata rather than inheriting the Psion's specialty.
    private static readonly Dictionary<string, int> Disciplines = new(StringComparer.Ordinal);
    static Psiotheurgist() {
        Register(0, "synchronicity defensive-precognition offensive-precognition destiny-dissonance foresee-danger true-seeing-psionic power-resistance recall-agony mental-barrier recall-death");
        Register(1, "entangling-ectoplasm crystal-shard concealing-amorpha concealing-amorpha-greater crystalstorm swarm-of-crystals psionic-repair-damage grease-psionic astral-construct ectoplasmic-cocoon burrowing-bonds hail-of-crystals ectoplasmic-shambler energy-wall keen-edge-psionic");
        Register(2, "force-screen energy-ray energy-missile energy-stun concussion-blast energy-bolt energy-burst energy-retort energy-cone energy-flash energy-ball inertial-barrier control-object matter-agitation energy-push amethyst-burst intellect-fortress dispel-psionics energy-current energy-barrage null-psionic-field telekinetic-buffer tornado-blast stygian-bolt stygian-conflagration inertial-armor");
        Register(3, "vigor thicken-skin biofeedback energy-adaptation-specified animal-affinity body-adjustment body-purification energy-adaptation planar-apotheosis psychic-vampire metamorphosis crystal-body psionic-revivify psychofeedback mind-over-energy psionic-restoration eyes-of-basilisk oak-body true-metabolism assimilate touchsight hustle");
        Register(4, "burst energy-transfer deceleration dimension-swap time-hop time-hop-mass dimension-door-psionic dimensional-anchor-psionic dismissal-psionic freedom-of-movement-psionic dimension-twist baleful-teleport temporal-reiteration temporal-acceleration inconstant-location timeless-body disintegrate-psionic decerebrate");
        Register(5, "mind-thrust demoralize psionic-charm ego-whip inflict-pain mental-disruption brain-lock psionic-blast empathic-transfer-hostile mindwipe death-urge dominate-psionic psychic-crush psychotic-break cranial-deluge mind-blank-personal mind-blank-psionic ultrablast microcosm tower-of-iron-will empathic-feedback");
    }

    private static void Register(int discipline, string ids) {
        foreach (var id in ids.Split(' ')) Disciplines.Add(id, discipline);
    }

    private static string ChoiceId(int index) => Prefix + (index + 1).ToString("x");
    private static readonly BlueprintFeature[] Choices = new BlueprintFeature[Pairs.Length];
    private static BlueprintFeatureSelection selection;

    internal static void Configure() {
        if (selection != null) return;
        var icon = IconLoader.Load("psiotheurgist.png");
        for (int i = 0; i < Pairs.Length; i++) {
            var pair = Pairs[i];
            Choices[i] = FeatureConfigurator.New("Qqyx3R.Psiotheurgist.Pair" + i, ChoiceId(i))
                .SetDisplayName(PsionClass.L("Psiotheurgist." + i + ".Name", pair.En + " / " + pair.DisciplineEn, pair.Zh + "／" + pair.DisciplineZh))
                .SetDescription(PsionClass.L("Psiotheurgist." + i + ".Desc",
                    $"Add your manifester level to the caster level of spells from {pair.En}, and add your highest spellbook caster level to the manifester level of {pair.DisciplineEn} powers. This only applies to that cast and does not grant higher spell or power ranks, slots, or PP.",
                    $"施放{pair.Zh}法术时，施法者等级加上显能者等级；展现{pair.DisciplineZh}异能时，显能者等级加上你法术书中最高的施法者等级。只影响本次施展，不增加最高环阶、法术位或每日灵能点。"))
                .SetIcon(NewResourceArt.For(ChoiceId(i),icon)).SetRanks(1)
                .AddComponent(new PsiotheurgistPrerequisite { Choice = i })
                .Configure();
        }
        selection = FeatureSelectionConfigurator.New("Qqyx3R.Psiotheurgist", SelectionId).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("Psiotheurgist.Name", "Psiotheurgist", "灵能秘术"))
            .SetDescription(PsionClass.L("Psiotheurgist.Desc",
                "Link a spell school with a psionic discipline. When casting a spell or manifesting a power of the selected school or discipline, add the other base level to the level of this cast. Each time you take this feat, choose a new spell school for which you have Spell Focus.",
                "选择一个你已获得法术专攻的学派，将它与指定灵系联结。施展对应法术或异能时，将另一侧的等级加到本次施展的施法者等级或显能者等级上。多次选取此专长时，每次必须选取不同的法术学派。"))
            .SetIcon(icon).SetGroups(FeatureGroup.Feat).SetRanks(Pairs.Select(p => p.School).Distinct().Count())
            .SetAllFeatures(Choices.Select(c => c.ToReference<BlueprintFeatureReference>()).Select(r => (Blueprint<BlueprintFeatureReference>)r).ToArray())
            .AddComponent(new PsiotheurgistPrerequisite { Choice = -1 })
            .Configure();
        FeatPools.AddToBasicFeats(selection.ToReference<BlueprintFeatureReference>());
    }

    private static bool IsTrueBook(Spellbook book) => book?.Blueprint is { IsAlchemist: false } && !book.IsStandaloneMythic
        && book.MaxSpellLevel >= 1 && book.CasterLevel > 0 && book.Blueprint.CastingAttribute != Kingmaker.EntitySystem.Stats.StatType.Unknown;
    private static bool HasBoth(UnitDescriptor unit) => unit?.Unit != null && PsionClass.MaximumLevel(PsionClass.EffectiveManifestingLevel(unit.Unit)) >= 1
        && unit.Spellbooks.Any(IsTrueBook);
    internal static bool CanSelect(UnitDescriptor unit, int index) {
        if (!HasBoth(unit)) return false;
        if (index < 0) return Enumerable.Range(0, Pairs.Length).Any(i => CanSelect(unit, i));
        return Choices[index] != null && !Enumerable.Range(0, Pairs.Length).Any(i => Pairs[i].School == Pairs[index].School
            && Choices[i] != null && unit.HasFact(Choices[i])) && HasFocus(unit, index);
    }
    private static bool HasFocus(UnitDescriptor unit, int index) =>
        unit.Progression.Features.Enumerable.Any(f => f.Blueprint == ParametrizedFeatureRefs.SpellFocus.Reference.Get() && f.Param.SpellSchool == Pairs[index].School);

    // No call to ability-parameter calculation here: this path is shared by spell calculations
    // and power planning and must never pick up the resulting cross-level bonus again.
    internal static int PowerML(UnitEntityData unit, string id) => PsionClass.ManifestingLevel(unit) + BonusForPower(unit, id);

    internal static int BonusForPower(UnitEntityData unit, string id) {
        if (unit == null || string.IsNullOrWhiteSpace(id) || !Choices.Any(ch => ch != null && unit.HasFact(ch))) return 0;
        int discipline = Disciplines.TryGetValue(id, out var value) ? value
            : PsionLearning.Catalog.FirstOrDefault(p => p.Id == id)?.Discipline ?? -1;
        if (discipline < 0) return 0;
        for (int i = 0; i < Pairs.Length; i++) {
            if (Pairs[i].Discipline != discipline || Choices[i] == null || !unit.HasFact(Choices[i])) continue;
            return Math.Max(0, unit.Descriptor.Spellbooks.Where(IsTrueBook).Select(b => b.EffectiveCasterLevel).DefaultIfEmpty(0).Max());
        }
        return 0;
    }

    private static bool Matches(BlueprintAbility spell, Pair pair) {
        if (spell.School != pair.School && spell.Parent?.School != pair.School) return false;
        bool Has<T>() where T : BlueprintComponent => spell.GetComponent<T>() != null || spell.Parent?.GetComponent<T>() != null;
        bool healing = (spell.SpellDescriptor & (SpellDescriptor.Cure | SpellDescriptor.RestoreHP)) != 0;
        bool teleportation = Has<AbilityCustomDimensionDoor>() || Has<AbilityCustomDimensionDoorTargets>()
            || Has<AbilityCustomDimensionDoorSwap>() || Has<AbilityCustomTeleportation>();
        bool shadow = Has<AbilityShadowSpell>();
        return pair.Classification switch {
            Part.Healing => healing,
            Part.Teleportation => teleportation,
            Part.OtherConjuration => !healing && !teleportation,
            Part.Shadow => shadow,
            Part.OtherIllusion => !shadow,
            Part.Creatures => !spell.CanTargetPoint && (spell.CanTargetSelf || spell.CanTargetFriends || spell.CanTargetEnemies),
            _ => true,
        };
    }

    [HarmonyPatch(typeof(RuleCalculateAbilityParams), nameof(RuleCalculateAbilityParams.OnTrigger))]
    private static class AddSpellCasterLevel {
        private static void Prefix(RuleCalculateAbilityParams __instance) {
            var unit = __instance.Initiator;
            var spell = __instance.Spell;
            if (unit == null || spell?.IsSpell != true || spell.GetComponent<PsionicAbilityComponent>() != null
                || __instance.AbilityData?.SourceItem != null || !IsTrueBook(__instance.Spellbook)
                || !Choices.Any(ch => ch != null && unit.HasFact(ch))) return;
            for (int i = 0; i < Pairs.Length; i++) {
                if (Choices[i] == null || !unit.HasFact(Choices[i]) || !Matches(spell, Pairs[i])) continue;
                __instance.AddBonusCasterLevel(Math.Max(0, PsionClass.ManifestingLevel(unit)));
                break;
            }
        }
    }
}

[TypeId("b9df652dd909477a8b1f08f1ad9ba630")]
public sealed class PsiotheurgistPrerequisite : Prerequisite {
    public int Choice;
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        Psiotheurgist.CanSelect(unit, Choice);
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("1st-level spells, 1st-level powers and Spell Focus in a linked school", "能施展一环法术和一环异能，并且取得对应学派的法术专攻");
}
