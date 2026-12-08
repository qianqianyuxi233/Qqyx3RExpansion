using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionKalashtarRace {
    internal const string RaceId = "8ab0c77a7cd34d23b55e14a041aa1c8c";
    internal const string NaturalPsionicId = "b815b6d4fcc145d998bd8835d6d717c3";
    internal const string DualMindId = "3c431e9c355842b4a4e9c001ffeeb87b";
    internal const string DreamlessId = "5234cea6a4f843ccab1f0fa581dbe744";
    internal const string SocialInsightId = "7511769f545e4b7ab196ea3a967d2708";
    private const string HumanId = "0a5d473ead98b0646b94495af250fdc4";
    private static readonly Dictionary<BlueprintGuid, KalashtarEffectKind> EffectKinds = new();
    private static BlueprintRace human;
    internal static BlueprintRace Blueprint { get; private set; }
    internal static BlueprintFeature NaturalPsionic { get; private set; }

    internal static bool IsKalashtar(UnitEntityData unit) =>
        Blueprint != null && unit?.Descriptor?.Progression?.Race == Blueprint;

    internal static void Configure() {
        if (Blueprint != null) return;
        human = BlueprintTool.Get<BlueprintRace>(HumanId) ?? throw new InvalidOperationException("Human visual template not found.");
        NaturalPsionic = Trait("NaturalPsionic", NaturalPsionicId, "Naturally Psionic", "天生灵能",
                "You gain 1 power point per total character level, regardless of class. This reserve does not grant a manifester level or any powers.",
                "角色每级获得 1 PP，不论职业。这些灵能点不授予显能者等级，也不授予异能。",
                "icon_psionic_talent.png")
            .AddComponent(new PsionKalashtarPoolGrant()).Configure();
        var dualMind = Trait("DualMind", DualMindId, "Dual Mind", "双重心智",
                "Gain a +2 racial bonus on saves against mind-affecting effects or possession. The bonus applies only once to an effect.",
                "抵抗影响心灵或附身效果时，豁免检定获得 +2 种族加值。对同一效果只加一次。",
                "icon_defensive_precognition.png")
            .AddComponent(new QqyxKalashtarDualMind()).Configure();
        var dreamless = Trait("Dreamless", DreamlessId, "Severed from Dreams", "隔绝梦境",
                "Immune to effects that depend on dreaming. This does not grant immunity to sleep or to mind-affecting effects that do not depend on dreams.",
                "免疫依赖梦境生效的效果，但仍会受到睡眠及不依赖梦境的心灵效果影响。",
                "icon_mind_over_energy.png").Configure();
        var social = Trait("SocialInsight", SocialInsightId, "Social Insight", "社交洞察",
                "Gain a +2 racial bonus on Persuasion checks.",
                "说服检定获得 +2 种族加值。",
                "icon_psionic_body.png")
            .AddComponent(new AddStatBonus { Stat = StatType.SkillPersuasion, Value = 2, Descriptor = ModifierDescriptor.Racial })
            .Configure();

        Blueprint = RaceConfigurator.New("QqyxKalashtarRace", RaceId)
            .SetDisplayName(PsionClass.L("Kalashtar.Race.Name", "Kalashtar", "半梦灵"))
            .SetDescription(PsionClass.L("Kalashtar.Race.Description",
                "Kalashtar are a people bound to spirits from the plane of dreams. They are Medium, have a base speed of 30 feet, and use human appearances. They gain +2 Intelligence. They do not gain human racial feats or adjustable ability bonuses.",
                "半梦灵的祖先与梦境位面的灵体结为一体。他们体型中型，基础移动速度 30 英尺，使用人类外观，但不获得人类的额外专长或可选属性加值。智力获得 +2 种族调整。"))
            .AddComponent(new QqyxKalashtarRacialSpeed())
            .AddComponent(new QqyxKalashtarRacialIntelligence())
            .OnConfigure(bp => {
                // RaceId selects visual/equipment families. Progression.Race remains a distinct
                // blueprint for mechanics, prerequisites and save serialization.
                bp.RaceId = human.RaceId;
                bp.SoundKey = human.SoundKey;
                bp.SelectableRaceStat = false;
                bp.Size = Size.Medium;
                bp.IsClassFeature = true;
                bp.m_Presets = human.m_Presets.ToArray();
                bp.MaleOptions = human.MaleOptions;
                bp.FemaleOptions = human.FemaleOptions;
                bp.MaleSpeedSettings = human.MaleSpeedSettings;
                bp.FemaleSpeedSettings = human.FemaleSpeedSettings;
                bp.LinkHairAndSkinColorsCondition = human.LinkHairAndSkinColorsCondition;
                bp.m_Features = new[] { NaturalPsionic, dualMind, dreamless, social }
                    .Select(f => f.ToReference<BlueprintFeatureBaseReference>()).ToArray();
            }).Configure();
        var reference = Blueprint.ToReference<BlueprintRaceReference>();
        RootConfigurator.For(RootRefs.BlueprintRoot).ModifyProgression(root => {
            // Vanilla's lazy lookup is Single(RaceId.Human); cache the original before extending
            // the selectable race list as well as guarding that public getter below.
            root.m_HumanRaceCached = human;
            if (!root.m_CharacterRaces.Any(r => r.Get() == Blueprint))
                root.m_CharacterRaces = root.m_CharacterRaces.Append(reference).ToArray();
        }).Configure();
    }

    private static FeatureConfigurator Trait(string key, string guid, string en, string zh, string enDesc, string zhDesc, string icon) =>
        FeatureConfigurator.New("QqyxKalashtar." + key, guid).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("Kalashtar." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("Kalashtar." + key + ".Description", enDesc, zhDesc))
            .SetIcon(IconLoader.Load(System.IO.Path.Combine("Psionics", icon)))
            .SetIsClassFeature();

    // Map only mechanics known to REQUIRE dreaming or actually possess another creature.
    // Do not infer the tag from localized names, generic sleep/fear, or narrative scenes.
    internal static void RegisterEffect(BlueprintUnitFact effect, KalashtarEffectKind kind) {
        if (effect == null || kind == KalashtarEffectKind.None) return;
        EffectKinds.TryGetValue(effect.AssetGuid, out var existing);
        EffectKinds[effect.AssetGuid] = existing | kind;
    }
    internal static KalashtarEffectKind Kind(BlueprintScriptableObject effect) {
        if (effect == null) return KalashtarEffectKind.None;
        EffectKinds.TryGetValue(effect.AssetGuid, out var registered);
        return registered | (effect.GetComponent<QqyxKalashtarEffectTag>()?.Kind ?? KalashtarEffectKind.None);
    }

    internal static KalashtarEffectKind Kind(MechanicsContext context) =>
        Kind(context?.AssociatedBlueprint) | Kind(context?.SourceAbility);

    [HarmonyPatch(typeof(ProgressionRoot), nameof(ProgressionRoot.HumanRace), MethodType.Getter)]
    private static class HumanVisualCompatibility {
        private static bool Prefix(ProgressionRoot __instance, ref BlueprintRace __result) {
            if (human == null || Blueprint == null || !__instance.CharacterRaces.Any(r => r == Blueprint)) return true;
            __result = human;
            return false;
        }
    }

    [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.IsSpellResisted), MethodType.Getter)]
    private static class DreamAbilityImmunity {
        private static void Postfix(RuleSpellResistanceCheck __instance, ref bool __result) {
            if (!__result && IsKalashtar(__instance.Target)
                && (Kind(__instance.Context) & KalashtarEffectKind.DreamDependent) != 0)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(RuleCanApplyBuff), nameof(RuleCanApplyBuff.OnTrigger))]
    private static class DreamBuffImmunity {
        private static void Prefix(RuleCanApplyBuff __instance) {
            if (!IsKalashtar(__instance.Initiator) ||
                ((Kind(__instance.Blueprint) | Kind(__instance.Context)) & KalashtarEffectKind.DreamDependent) == 0) return;
            __instance.Immunity = true;
            __instance.CanApply = false;
        }
    }
}

[Flags]
public enum KalashtarEffectKind { None = 0, DreamDependent = 1, Possession = 2 }

[TypeId("004011b1926f4442876b3e459591c91d")]
public sealed class QqyxKalashtarEffectTag : BlueprintComponent {
    public KalashtarEffectKind Kind;
}

[TypeId("3c0bd2c6bcb8423cbbb8af8227be565f")]
public sealed class QqyxKalashtarDualMind : UnitFactComponentDelegate, IInitiatorRulebookHandler<RuleSavingThrow> {
    public void OnEventAboutToTrigger(RuleSavingThrow evt) {
        if (evt.Initiator != Owner || !PsionKalashtarRace.IsKalashtar(Owner)) return;
        var context = evt.Reason.Context;
        var reasonAbility = evt.Reason.Ability?.Blueprint;
        var buff = evt.Buff;
        var descriptor = context?.SpellDescriptor ?? SpellDescriptor.None;
        if (reasonAbility?.GetComponent<SpellDescriptorComponent>() is { } spell) descriptor |= spell.Descriptor;
        if (buff?.GetComponent<SpellDescriptorComponent>() is { } buffSpell) descriptor |= buffSpell.Descriptor;
        var kinds = PsionKalashtarRace.Kind(context) | PsionKalashtarRace.Kind(reasonAbility)
            | PsionKalashtarRace.Kind(buff) | PsionKalashtarRace.Kind(evt.Reason.Fact?.Blueprint as BlueprintScriptableObject);
        if ((descriptor & SpellDescriptor.MindAffecting) != 0 || (kinds & KalashtarEffectKind.Possession) != 0)
            evt.AddModifier(2, Fact, ModifierDescriptor.Racial);
    }
    public void OnEventDidTrigger(RuleSavingThrow evt) { }
}

[TypeId("945d3a625f52422086a4f29bff0df123")]
public sealed class QqyxKalashtarRacialSpeed : UnitFactComponentDelegate {
    public override void OnTurnOn() => Reconcile();
    public override void OnApplyPostLoadFixes() { if (Fact.IsActive) Reconcile(); }
    public override void OnTurnOff() => Owner?.Stats.Speed.RemoveModifiersFrom(Runtime);
    private void Reconcile() {
        var speed = Owner?.Stats.Speed;
        if (speed == null) return;
        int difference = 30 - speed.BaseValue;
        var existing = speed.Modifiers.FirstOrDefault(m => ReferenceEquals(m.Source, Fact)
            && m.SourceComponent == Runtime.SourceBlueprintComponentName);
        if (difference == 0) {
            if (existing != null) speed.RemoveModifiersFrom(Runtime);
        } else if (existing == null) speed.AddModifierUnique(difference, Runtime, ModifierDescriptor.Racial);
        else if (existing.ModValue != difference) {
            existing.ModValue = difference;
            speed.UpdateValue();
        }
    }
}

[TypeId("06087f02ca6b401b91fd2e3cf5c7b4d7")]
public sealed class QqyxKalashtarRacialIntelligence : UnitFactComponentDelegate {
    public override void OnTurnOn() => Apply(Fact, Runtime, Owner);
    public override void OnTurnOff() => Owner?.Stats.Intelligence.RemoveModifiersFrom(Runtime);

    private static void Apply(EntityFact fact, EntityFactComponent runtime, UnitEntityData owner) {
        if (!PsionKalashtarRace.IsKalashtar(owner) || owner.Stats.Intelligence is not { } intelligence) return;
        if (!intelligence.Modifiers.Any(m => ReferenceEquals(m.Source, fact)
            && m.SourceComponent == runtime.SourceBlueprintComponentName))
            intelligence.AddModifierUnique(2, runtime, ModifierDescriptor.Racial);
    }

    // In pre-update saves the new component is attached during EntityFact.Setup,
    // after that method's loop over components which were already in the save.
    [HarmonyPatch(typeof(EntityFact), nameof(EntityFact.ApplyPostLoadFixes))]
    private static class ExistingRaceFact {
        private static void Postfix(EntityFact __instance) {
            if (PsionKalashtarRace.Blueprint == null || __instance.Blueprint != PsionKalashtarRace.Blueprint
                || !__instance.IsActive || __instance.Owner is not UnitEntityData owner) return;
            var runtime = __instance.Components.FirstOrDefault(c => c.SourceBlueprintComponent is QqyxKalashtarRacialIntelligence);
            if (runtime != null) Apply(__instance, runtime, owner);
        }
    }
}