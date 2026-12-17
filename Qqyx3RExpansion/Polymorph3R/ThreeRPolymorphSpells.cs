#if QQYX_3R_112
using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Localization;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;
using UnityEngine;

namespace Qqyx3RExpansion.Polymorph3R;

internal static class ThreeRPolymorphSpells {
    internal const string AlterGuid = "02c06fb177b041fe88d2a77816952101";
    internal const string PolymorphGuid = "02c06fb177b041fe88d2a77816952102";
    internal const string DraconicGuid = "02c06fb177b041fe88d2a77816952103";
    internal const string DismissGuid = "02c06fb177b041fe88d2a77816952104";
    internal const string DismissGrantGuid = "02c06fb177b041fe88d2a77816952105";
    private const string NativePolymorphGuid = "93d9d74dac46b9b458d4d2ea7f4b1911";
    private const string NativeDraconicIconGuid = "1879c6d863758c54085d3e5bcafa26f4";
    internal static BlueprintBuff DismissGrant { get; private set; }
    internal static bool Ready { get; private set; }

    internal static void Configure() {
        if (Ready) return;
        ThreeRShapeRuntime.Configure();
        var alterIcon = IconLoader.Load("Art2026/alter_self.png");
        var polymorphIcon = IconLoader.Load("Art2026/polymorph.png");
        var draconicIcon = IconLoader.Load("Art2026/draconic_polymorph.png");
        ConfigureDismiss(alterIcon);
        ConfigureTier(ThreeRShapeTier.Alter, AlterGuid, "Alter Self", "变身术", 2, alterIcon, ThreeRAlterForms.All);
        ConfigureTier(ThreeRShapeTier.Polymorph, PolymorphGuid, "Polymorph (3R)", "变形术（3R）", 4, polymorphIcon, ThreeRHighForms.All);
        ConfigureTier(ThreeRShapeTier.Draconic, DraconicGuid, "Draconic Polymorph", "龙类变形术", 5, draconicIcon, ThreeRHighForms.All);
        Ready = true;
    }

    internal static string VariantGuid(string parent, string formId) {
        // Stable even when a later update inserts new forms or reorders the catalog.
        using var hash = SHA256.Create();
        var digest = hash.ComputeHash(Encoding.UTF8.GetBytes("Qqyx3R.Polymorph.Variant/" + parent + "/" + formId));
        return BitConverter.ToString(digest, 0, 16).Replace("-", "").ToLowerInvariant();
    }

    private static void ConfigureTier(ThreeRShapeTier tier, string guid, string en, string zh, int rank,
        Sprite icon, IReadOnlyList<ThreeRFormSpec> forms) {
        var key = tier.ToString();
        bool ally = tier == ThreeRShapeTier.Polymorph;
        var range = ally ? AbilityRange.Touch : AbilityRange.Personal;
        var (enText, zhText) = TierText(tier);
        var duration = PsionClass.L("Polymorph3R." + key + ".Duration",
            tier == ThreeRShapeTier.Alter ? "10 minutes per caster level (dismissible)" : "1 minute per caster level (dismissible)",
            tier == ThreeRShapeTier.Alter ? "每施法者等级 10 分钟（可解除）" : "每施法者等级 1 分钟（可解除）");
        var variants = new List<BlueprintAbilityReference>();
        foreach (var form in forms.OrderBy(f=>f.HD)) {
            var variantGuid = VariantGuid(guid, form.Id);
            string formKey = key + "." + form.Id;
            var formText = ThreeRShapeRuntime.Describe(form, tier);
            Spell(formKey, variantGuid, form.En + $" ({form.HD} HD)", form.Zh + $"（{form.HD} HD）", icon, range, ally, duration)
                .SetDescription(PsionClass.L("Polymorph3R." + formKey + ".Description",
                    formText.en + "\n\n" + enText, formText.zh + "\n\n" + zhText))
                .OnConfigure(bp => bp.m_Parent = Ref(guid))
                .AddComponent(new ThreeRShapeSpellRestriction { Tier = tier, FormId = form.Id })
                .AddComponent(Run(new ThreeRApplyShape { Tier = tier, FormId = form.Id }))
                .Configure();
            variants.Add(Ref(variantGuid));
        }
        var parent = Spell(key, guid, en + " — Choose Form", zh + "（选择形态）", icon, range, ally, duration)
            .SetDescription(PsionClass.L("Polymorph3R." + key + ".Description",
                "Click this spell in the action bar to open the forms. Choose any eligible form; higher caster level never replaces your choice.\n\n" + enText,
                "点击动作栏中的法术打开形态列表，再任选一种符合条件的形态。升级不改变你选取低阶形态的资格。\n\n" + zhText))
            .AddComponent(new AbilityVariants { m_Variants = variants.ToArray() })
            .AddToSpellList(rank, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()));
        // Vanilla sorcerers use the wizard spell list.
        if (tier == ThreeRShapeTier.Alter)
            parent.AddToSpellList(rank, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.BardSpellList.ToString()));
        parent.Configure();
    }

    private static AbilityConfigurator Spell(string key, string guid, string en, string zh, Sprite icon,
        AbilityRange range, bool ally, LocalizedString duration) =>
        AbilityConfigurator.New("QqyxPolymorph3R." + key, guid)
            .SetDisplayName(PsionClass.L("Polymorph3R." + key + ".Name", en, zh)).SetIcon(icon)
            .SetType(AbilityType.Spell).SetActionType(UnitCommand.CommandType.Standard)
            .SetRange(range).SetCanTargetSelf(true).SetCanTargetFriends(ally)
            .SetSpellDescriptor(SpellDescriptor.Polymorph)
            .OnConfigure(bp => {
                bp.SpellResistance = false;
                bp.LocalizedDuration = duration;
                bp.m_AutoUseIsForbidden = true;
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Heighten | Metamagic.CompletelyNormal;
            })
            .AddComponent(new SpellComponent { School = SpellSchool.Transmutation });

    private static (string En, string Zh) TierText(ThreeRShapeTier tier) => tier switch {
        ThreeRShapeTier.Alter => (
            "Take a form of the same creature type as your normal form and within one size category. The form's HD cannot exceed your caster level, your own HD, or 5. Your ability scores are unchanged. Lasts 10 minutes per caster level.",
            "变为与你原始生物类型相同、体型最多相差一级的形态。新形态的 HD 不得超过你的施法者等级、自身 HD 或 5。你的属性值不变。持续每施法者等级 10 分钟。"),
        ThreeRShapeTier.Polymorph => (
            "Touch yourself or a willing living ally to assume a new form. The form's HD cannot exceed your caster level, the subject's HD, or 15. The subject gains the form's Strength, Dexterity, Constitution and extraordinary attacks, and recovers as many hit points as from one night's rest. Lasts 1 minute per caster level.",
            "接触自己或自愿的活体盟友，使其变形。形态的 HD 不得超过你的施法者等级、受术者 HD 或 15。受术者获得新形态的力量、敏捷、体质和特异攻击，并恢复相当于一整晚自然休息的生命值。持续每施法者等级 1 分钟。"),
        _ => (
            "Assume a form whose HD do not exceed your own HD or 20. You gain the form's physical scores and extraordinary attacks, with an additional +8 Strength and +2 Constitution. Recover as many hit points as from one night's rest. Lasts 1 minute per caster level.",
            "变为 HD 不超过你自身 HD 且至多 20 的形态。获得新形态的物理属性与特异攻击，新形态的力量再加 8、体质再加 2；恢复相当于一整晚自然休息的生命值。持续每施法者等级 1 分钟。")
    };

    internal static bool OpensFormMenu(AbilityData ability) =>
        ability?.Blueprint?.AssetGuid.ToString() is AlterGuid or PolymorphGuid or DraconicGuid;

    // Native variants retain the exact prepared/known parent through ConvertedFrom.
    // Read that specific instance, not the highest book or the caster's character HD.
    internal static AbilityData SelectedParent(AbilityData ability) {
        var parent = ability?.ConvertedFrom;
        if (parent == null || !OpensFormMenu(parent) ||
            ability.Blueprint.Parent != parent.Blueprint || ability.Caster != parent.Caster)
            return null;
        return parent;
    }

    internal static bool HasCastingSource(AbilityData ability) {
        var source = SelectedParent(ability) ?? ability;
        return source?.SourceItem != null || source?.OverrideCasterLevel is > 0 ||
            source?.OverrideSpellbook != null || source?.Spellbook != null;
    }

    private static BlueprintAbilityReference Ref(string id) => BlueprintTool.GetRef<BlueprintAbilityReference>(id);
    private static AbilityEffectRunAction Run(GameAction action) => new() { Actions = new ActionList { Actions = new[] { action } } };

    private static void ConfigureDismiss(Sprite icon) {
        var title = PsionClass.L("Polymorph3R.Dismiss.Name", "Dismiss Transformation", "解除变形");
        var desc = PsionClass.L("Polymorph3R.Dismiss.Description",
            "Choose yourself or an ally and end a transformation you cast on them.",
            "选择自己或一名盟友，结束你施加在该目标身上的变形。");
        AbilityConfigurator.New("QqyxPolymorph3R.Dismiss", DismissGuid)
            .SetDisplayName(title).SetDescription(desc).SetIcon(icon)
            .SetType(AbilityType.Special).SetRange(AbilityRange.Touch).SetCanTargetSelf(true).SetCanTargetFriends(true)
            .SetActionType(UnitCommand.CommandType.Standard).OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(new ThreeRDismissShapeRestriction()).AddComponent(Run(new ThreeRDismissShape())).Configure();
        DismissGrant = BuffConfigurator.New("QqyxPolymorph3R.DismissGrant", DismissGrantGuid)
            .SetDisplayName(title).SetDescription(desc).SetIcon(icon)
            .OnConfigure(bp => { bp.Stacking = StackingType.Prolong; bp.m_Flags |= BlueprintBuff.Flags.HiddenInUi; })
            .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(DismissGuid) } })
            .Configure();
    }

    internal static void GrantDismiss(AbilityExecutionContext cast, TimeSpan duration) {
        var owner = cast.MaybeCaster;
        var existing = owner?.Buffs.GetBuff(DismissGrant);
        if (existing == null) {
            var fact = owner?.Buffs.AddBuff(DismissGrant, cast, duration);
            if (fact != null) fact.IsNotDispelable = true;
        } else if (existing.TimeLeft < duration) {
            existing.EndTime = Game.Instance.TimeController.GameTime + duration;
        }
    }
}

[TypeId("02c06fb177b041fe88d2a77816952201")]
public sealed class ThreeRShapeSpellRestriction : BlueprintComponent, IAbilityRestriction {
    // The persisted component stores only a simple key; authoritative specs live in the catalog.
    public int TierCode;
    internal ThreeRShapeTier Tier { get => (ThreeRShapeTier)TierCode; set => TierCode = (int)value; }
    public string FormId;

    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        if (ability?.Caster?.Unit is not { } caster || ThreeRShapeRuntime.Find(Tier, FormId) is not { } form)
            return false;
        if (!ThreeRPolymorphSpells.HasCastingSource(ability)) return false;
        int casterLevel = ability.CalculateParams().CasterLevel;
        return Tier == ThreeRShapeTier.Polymorph ? casterLevel >= form.HD
            : ThreeRShapeRuntime.MayUse(Tier, form, caster, caster, casterLevel);
    }

    internal bool Allows(AbilityData ability, UnitEntityData target) =>
        target != null && ability?.Caster?.Unit is { } caster && ThreeRShapeRuntime.Find(Tier, FormId) is { } form
        && ThreeRPolymorphSpells.HasCastingSource(ability)
        && ThreeRShapeRuntime.MayUse(Tier, form, caster, target,
            ability.CalculateParams().CasterLevel);

    public string GetAbilityRestrictionUIText() => PsionClass.Text(
        "The chosen shape does not meet the creature type, size or Hit Dice limits.",
        "所选形态不符合生物类型、体型或 HD 限制。");
}

[HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CalculateParams))]
internal static class ThreeRShapeVariantParams {
    private static void Postfix(AbilityData __instance, ref AbilityParams __result) {
        if (__instance?.Blueprint?.GetComponent<ThreeRShapeSpellRestriction>() == null ||
            ThreeRPolymorphSpells.SelectedParent(__instance) is not { } parent ||
            !ThreeRPolymorphSpells.HasCastingSource(parent)) return;
        // Shape HD and duration both use the parameters of the selected parent cast,
        // including scroll-copy spellbooks, merged levels, and temporary CL bonuses.
        // A direct item cast or an explicit child override remains native.
        if (__instance.OverrideCasterLevel.HasValue || __instance.SourceItem != null) return;
        var parentParams = parent.CalculateParams();
        __result = __result.Clone();
        __result.CasterLevel = parentParams.CasterLevel;
        __result.RankBonus = parentParams.RankBonus;
    }
}

// Native target restrictions receive a unit, not the selected book/cast. Consult the actual
// spell instance only for our variants, so multiclass or temporary caster levels stay accurate.
[HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CanTarget))]
internal static class ThreeRShapeCanTarget {
    private static void Postfix(AbilityData __instance, TargetWrapper target, ref bool __result) {
        if (__result && ThreeRPolymorphSpells.OpensFormMenu(__instance)) { __result = false; return; }
        if (__result && __instance.Blueprint?.GetComponent<ThreeRShapeSpellRestriction>() is { } restriction)
            __result = restriction.Allows(__instance, target?.Unit);
    }
}

[HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CantTargetReason))]
internal static class ThreeRShapeCannotTargetReason {
    private static void Postfix(AbilityData __instance, TargetWrapper target, ref string __result) {
        if (ThreeRPolymorphSpells.OpensFormMenu(__instance)) {
            __result = PsionClass.Text("Open the spell's form menu and choose a form first.", "请先打开法术的形态列表并选取一种形态。");
            return;
        }
        if (string.IsNullOrEmpty(__result) && __instance.Blueprint?.GetComponent<ThreeRShapeSpellRestriction>() is { } restriction
            && !restriction.Allows(__instance, target?.Unit))
            __result = restriction.GetAbilityRestrictionUIText();
    }
}

[HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.CanStart), MethodType.Getter)]
internal static class ThreeRShapeMenuOnly {
    private static void Postfix(UnitUseAbility __instance, ref bool __result) {
        if (__result && ThreeRPolymorphSpells.OpensFormMenu(__instance.Ability)) __result=false;
    }
}

[HarmonyPatch(typeof(AbilityData), nameof(AbilityData.IsAffectedByArcaneSpellFailure), MethodType.Getter)]
internal static class ThreeRDraconicVerbalOnly {
    private static void Postfix(AbilityData __instance, ref bool __result) {
        // Draconic Polymorph has no somatic component. Apply only to this new spell
        // and its native variants; the original form-of-the-dragon spells are untouched.
        if (__result && (__instance.Blueprint?.AssetGuid.ToString() == ThreeRPolymorphSpells.DraconicGuid
            || __instance.Blueprint?.GetComponent<ThreeRShapeSpellRestriction>()?.Tier == ThreeRShapeTier.Draconic))
            __result = false;
    }
}
[TypeId("02c06fb177b041fe88d2a77816952202")]
public sealed class ThreeRApplyShape : ContextAction {
    public int TierCode;
    internal ThreeRShapeTier Tier { get => (ThreeRShapeTier)TierCode; set => TierCode = (int)value; }
    public string FormId;

    public override string GetCaption() => "Apply the selected 3R transformation";
    public override void RunAction() {
        if (Context is not AbilityExecutionContext cast || cast.MaybeCaster is not { } caster
            || Target?.Unit is not { } target || ThreeRShapeRuntime.Find(Tier, FormId) is not { } form)
            return;
        int level = cast.Params.CasterLevel;
        if (level <= 0 || !ThreeRPolymorphSpells.HasCastingSource(cast.Ability)
            || !ThreeRShapeRuntime.MayUse(Tier, form, caster, target, level)) return;
        double minutes = (Tier == ThreeRShapeTier.Alter ? 10d : 1d) * level;
        if (cast.HasMetamagic(Metamagic.Extend)) minutes *= 2;
        var duration = TimeSpan.FromMinutes(minutes);
        if (ThreeRShapeRuntime.Apply(Tier, form, cast, target, duration))
            ThreeRPolymorphSpells.GrantDismiss(cast, duration);
    }
}

[TypeId("02c06fb177b041fe88d2a77816952203")]
public sealed class ThreeRDismissShape : ContextAction {
    public override string GetCaption() => "Dismiss transformations cast by the user";
    public override void RunAction() {
        if (Context?.MaybeCaster is not { } caster || Target?.Unit is not { } target
            || !ThreeRShapeRuntime.DismissBy(caster, target)) return;
        if (!ThreeRShapeRuntime.HasDismissibleBy(caster))
            caster.Buffs.GetBuff(ThreeRPolymorphSpells.DismissGrant)?.Remove();
    }
}

[TypeId("02c06fb177b041fe88d2a77816952204")]
public sealed class ThreeRDismissShapeRestriction : BlueprintComponent, IAbilityRestriction, IAbilityTargetRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ability?.Caster?.Unit is { } caster && ThreeRShapeRuntime.HasDismissibleBy(caster);
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        target?.Unit is { } unit && ThreeRShapeRuntime.HasDismissibleBy(caster, unit);
    public string GetAbilityRestrictionUIText() =>
        PsionClass.Text("No active transformation to dismiss.", "没有可以解除的变形。");
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a creature bearing a transformation you cast.", "请选择身上有你施放的变形的生物。");
}
#endif
