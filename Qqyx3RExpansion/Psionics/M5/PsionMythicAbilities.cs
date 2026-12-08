using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.Utility;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionMythicAbilities {
    internal const string Abundant = "d9a0e0724a034058a7f480459d3dbe4d";
    private const string MythicAbilitySelection = "ba0e5a900b775be4a99702f1ed08914d";
    private const string NativeAbundantCasting = "cf594fa8871332a4ba861c6002480ec2";
    private const string NativeEnduring = "2f206e6d292bdfb4d981e99dcf08153f";
    private const string NativeGreaterEnduring = "13f9269b3b48ae94c896f0371ce5e23c";
    private const string NativeArchmageArmor = "c3ef5076c0feb3c4f90c229714e62cd0";
    internal const string Enduring = "db01dbc199544632a6ff58bb42d87191";
    internal const string GreaterEnduring = "db01dbc199544632a6ff58bb42d87192";
    internal const string GreaterInertialArmor = "db01dbc199544632a6ff58bb42d87193";
    internal const int PointsPerRank = 3;
    internal static BlueprintFeature AbundantFeature { get; private set; }
    internal static BlueprintFeature EnduringFeature { get; private set; }
    internal static BlueprintFeature GreaterEnduringFeature { get; private set; }
    internal static BlueprintFeature GreaterInertialArmorFeature { get; private set; }

    internal static int ArmorBonus(UnitEntityData caster, UnitEntityData target, bool item) =>
        !item && caster != null && caster == target && GreaterInertialArmorFeature != null &&
        caster.HasFact(GreaterInertialArmorFeature) ? Math.Max(0, caster.Progression.MythicLevel) : 0;

    internal static bool QualifiesDuration(TimeSpan duration, bool greater) =>
        duration >= TimeSpan.FromMinutes(greater ? 5 : 60) && duration <= TimeSpan.FromHours(24);

    internal static bool IsManifester(UnitEntityData unit) => unit != null && PsionClass.Level(unit) > 0;

    internal static int AbundantBonus(UnitEntityData unit) {
        if (AbundantFeature == null || !IsManifester(unit) || !unit.HasFact(AbundantFeature)) return 0;
        return PointsPerRank * Math.Max(0, unit.Progression.MythicLevel);
    }

    internal static void Configure() {
        if (AbundantFeature != null) return;
        var selection = BlueprintTool.Get<BlueprintFeatureSelection>(MythicAbilitySelection);
        if (selection == null || selection.Group != FeatureGroup.MythicAbility)
            throw new InvalidOperationException("Native mythic ability selection is unavailable");
        var icon = BlueprintTool.Get<BlueprintFeature>(NativeAbundantCasting).Icon;
        AbundantFeature = FeatureConfigurator.New("QqyxPsionM5.AbundantPsionics", Abundant)
            .SetDisplayName(PsionClass.L("M5.AbundantPsionics.Name", "Abundant Psionics", "充裕灵能"))
            .SetDescription(PsionClass.L("M5.AbundantPsionics.Desc",
                "Each of your current mythic ranks adds 3 points to your maximum PP. Newly added capacity fills on rest, not when you gain this ability or a rank. It does not change ML, SML, maximum PP spent on one manifestation, or which powers you may learn.",
                "每有1阶当前神话等级，灵能点上限增加3 PP。获得此能力或提升神话阶位不会立即补点；休息后填充新增容量。不改变 ML、SML、单次显能可投入的 PP 上限或可学习的异能。"))
            .SetIcon(icon).SetRanks(1).SetGroups(FeatureGroup.MythicAbility).SetIsClassFeature()
            .AddComponent(new PsionAbundantPrerequisite()).Configure();
        EnduringFeature = Feature("EnduringPsionics", Enduring, NativeEnduring,
            "Enduring Psionics", "持久灵能",
            "Buffs from your manifestations that would last at least 1 hour and no more than 24 hours last 24 hours instead.",
            "你显能施加的持续效果，若本应持续至少 1 小时且不超过 24 小时，则改为持续 24 小时。")
            .AddComponent(new QqyxEnduringPsionics()).Configure();
        GreaterEnduringFeature = Feature("GreaterEnduringPsionics", GreaterEnduring, NativeGreaterEnduring,
            "Greater Enduring Psionics", "高等持久灵能",
            "Enduring Psionics also works on buffs lasting at least 5 minutes.",
            "持久灵能也适用于本应持续至少 5 分钟的效果。")
            .AddComponent(new PrerequisiteFeature { m_Feature = EnduringFeature.ToReference<BlueprintFeatureReference>() }).Configure();
        GreaterInertialArmorFeature = Feature("GreaterInertialArmor", GreaterInertialArmor, NativeArchmageArmor,
            "Greater Inertial Armor", "大惰性护甲",
            "When you manifest Inertial Armor on yourself, its armor bonus to AC increases by your mythic rank.",
            "你对自己显现惰性护甲时，其提供的 AC 盔甲加值额外提高你的神话阶层。").Configure();
        foreach (var feat in new[] { AbundantFeature, EnduringFeature, GreaterEnduringFeature, GreaterInertialArmorFeature })
            if (!selection.AllFeatures.Contains(feat))
                selection.m_AllFeatures = selection.m_AllFeatures.Append(feat.ToReference<BlueprintFeatureReference>()).ToArray();
        PsionicAbilityAdapter.RegisterAdditionalPoints(AbundantBonus);
        PsionAzataPowers.Configure();
    }

    private static FeatureConfigurator Feature(string key, string guid, string nativeIcon, string en, string zh,
        string enDescription, string zhDescription) =>
        FeatureConfigurator.New("QqyxPsionM5." + key, guid)
            .SetDisplayName(PsionClass.L("M5." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("M5." + key + ".Desc", enDescription, zhDescription))
            .SetIcon(BlueprintTool.Get<BlueprintFeature>(nativeIcon).Icon)
            .SetRanks(1).SetGroups(FeatureGroup.MythicAbility).SetIsClassFeature()
            .AddComponent(new PsionAbundantPrerequisite());
}

public sealed class QqyxEnduringPsionics : UnitFactComponentDelegate, IUnitBuffHandler, IGlobalSubscriber, ISubscriber {
    public void HandleBuffDidAdded(Buff buff) {
        var context = buff?.MaybeContext;
        var ability = context?.SourceAbilityContext?.Ability;
        if (context?.MaybeCaster != Owner || PsionicAbilityAdapter.Mark(ability) == null || ability.SourceItem != null
            || !PsionMythicAbilities.QualifiesDuration(buff.TimeLeft,
                PsionMythicAbilities.GreaterEnduringFeature != null && Owner.HasFact(PsionMythicAbilities.GreaterEnduringFeature))) return;
        buff.SetEndTime(TimeSpan.FromHours(24) + buff.AttachTime);
    }
    public void HandleBuffDidRemoved(Buff buff) { }
}

public sealed class PsionAbundantPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        PsionMythicAbilities.IsManifester(unit?.Unit);
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("At least 1 Psion class level", "至少1级心灵术士职业等级");
}

