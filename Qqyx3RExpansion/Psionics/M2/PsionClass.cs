using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Localization;
using Kingmaker.Localization.Shared;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionClass {
    internal const string Source = PsionicLevelAdvancement.PsionSource;
    private const string ClassId = "5c8af601ccc6493dadc917d40c9c9f6d";
    private const string ProgressionId = "ea0c2d1f36ee4bcf9b06737bcc5cdd35";
    private const string DisciplineId = "13034606a2d74d29a3b82d182abb1f24";
    private const string FirstPowersId = "8979507b23524e66b994eff00faade62";
    private const string BonusFeatId = "dece30735f2642e4a3c8222f7dc3e63e";
    private const string MissileFeatureId = "eb8e868721734f55825b105992673555";
    private const string LowSave = "dc0c7c1aba755c54f96c089cdf7d14a3";
    private static readonly int[] Points = { 0, 2, 6, 11, 17, 25, 35, 46, 58, 72, 88, 106, 126, 147, 170, 195, 221, 250, 280, 311, 343 };
    private static readonly int[] KnownSlots = { 0, 3, 5, 7, 9, 11, 13, 15, 17, 19, 21, 22, 24, 25, 27, 28, 30, 31, 33, 34, 36 };
    private static readonly (string Id, string En, string Zh)[] Disciplines = {
        ("e851968adde64c698e6f469cf5db8057", "Clairsentience — Seer", "心灵预言系 · 洞察者"),
        ("f96862750b7540d796f4c09fa74c6e02", "Metacreativity — Shaper", "心灵创造系 · 创形者"),
        ("e645bae7529f4c97af91133e35d7c112", "Psychokinesis — Kineticist", "心灵转化系 · 操能者"),
        ("b8a48b901ce343c894f0906d57874e31", "Psychometabolism — Egoist", "心灵自塑系 · 百变者"),
        ("c9da0d77463f40848097dc43a8d6a084", "Psychoportation — Nomad", "心灵传送系 · 灵旅者"),
        ("dd90960f58f349519965ab0ae65b0712", "Telepathy — Telepath", "心灵附魔系 · 传心者"),
    };
    internal const string ManifestingGuideEn =
        "After leveling up, return to the game, select your Psion, and click the PP display to open the Psionic Ledger. Use Learn to choose newly available powers and Augment to set a known power's extra PP and other options before selecting a target. Power choices and augmentation are made here, not on the level-up screen.";
    internal const string ManifestingGuideZh =
        "升级后回到游戏，选中心灵术士并点击 PP 显示，打开独立的「灵能典籍」。在「学习异能」中选择新异能；施展前先在「异能增幅」中设置额外 PP 和其他选项，再选择目标。学习异能和设置增幅都不在升级界面进行。";

    private static BlueprintCharacterClass blueprint;
    internal static bool Ready => blueprint != null;
    internal static BlueprintProgression NativeProgression=>blueprint?.Progression;
    internal static bool HasLegacyBonus(UnitEntityData unit)=>unit?.HasFact(BlueprintTool.Get<BlueprintFeature>(BonusFeatId))==true;
    internal static int Level(UnitEntityData unit) => blueprint == null || unit == null ? 0 : unit.Progression.GetClassLevel(blueprint);
    internal static bool IsPsion(BlueprintCharacterClass type) => blueprint != null && type == blueprint;
    internal static bool HasDiscipline(UnitEntityData unit, int index) => unit != null && unit.HasFact(BlueprintTool.Get<BlueprintFeature>(Disciplines[index].Id));
    internal static int KnownCapacity(int level) => KnownSlots[Math.Min(20, Math.Max(0, level))];
    internal static int EffectiveManifestingLevel(UnitEntityData unit) =>
        PsionicLevelAdvancement.StandardLevel(unit, Source, Level(unit));
    internal static int ManifestingLevel(UnitEntityData unit, int sml) =>
        PsionicLevelAdvancement.ManifestingLevel(unit, Source, sml);
    internal static int ManifestingLevel(UnitEntityData unit) =>
        ManifestingLevel(unit, EffectiveManifestingLevel(unit));
    internal const int TenthRankSml = 28;
    internal static bool GrantsTenthRank(int sml) => sml >= TenthRankSml;
    internal static int MaximumLevel(int effectiveLevel) => GrantsTenthRank(effectiveLevel)
        ? 10 : Math.Min(9, (Math.Max(0, Math.Min(20, effectiveLevel)) + 1) / 2);

    internal static LocalizedString L(string key, string en, string zh)
        => LocalizationTool.CreateString("Qqyx.Psion." + key, Text(en, zh));
    internal static string Text(string en, string zh) => LocalizationManager.CurrentLocale == Locale.zhCN ? zh : en;

    public static void Configure() {
        if (!PsionPowers.Ready) throw new InvalidOperationException("Psion powers must register first.");
        FeatureConfigurator.New("QqyxPsionMissileGrant", MissileFeatureId)
            .SetDisplayName(L("MissileKnown", "Energy Missile", "能量飞弹"))
            .SetDescription(L("MissileKnown.Description", "Kineticist 2 power.", "操能者二级异能。"))
            .SetIsClassFeature()
            .Configure();
        for (int i = 0; i < Disciplines.Length; i++) {
            var entry = Disciplines[i];
            var option = FeatureConfigurator.New("QqyxPsionDiscipline" + i, entry.Id)
                .SetDisplayName(L("Discipline." + i, entry.En, entry.Zh))
                .SetDescription(L("Discipline.Description." + i,  "Lets you choose powers restricted to this discipline.", "可以选择本灵系的专属异能。"))
                .SetIsClassFeature();
            option.AddComponent(new PsionM3DisciplineGrant());
            option.Configure();
        }
        FeatureSelectionConfigurator.New("QqyxPsionDiscipline", DisciplineId)
            .SetDisplayName(L("Discipline", "Psionic Discipline", "基本能系"))
            .SetDescription(L("Discipline.Description", "Choose one discipline. All Psions may learn general powers.", "选择一个基本能系。所有能系均可学习通用异能。"))
            .SetIsClassFeature()
            .SetAllFeatures(Disciplines.Select(entry => (Blueprint<BlueprintFeatureReference>)entry.Id).ToArray())
            .Configure();
        FeatureConfigurator.New("QqyxPsionFirstPowers", FirstPowersId)
            .SetDisplayName(L("Manifesting", "Psionic Manifesting", "显能"))
            .SetDescription(L("Manifesting.Description.v3", ManifestingGuideEn, ManifestingGuideZh))
            .SetIsClassFeature()
            .AddComponent(new PsionPoolInitialization())
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> {
                FeatureRefs.SimpleWeaponProficiency.ToString(),
            })
            .Configure();
        FeatureConfigurator.New("QqyxPsionBonusFeatPending", BonusFeatId)
            .SetDisplayName(L("BonusFeat", "Psionic Bonus Feat", "灵能奖励专长"))
            .SetDescription(L("BonusFeat.Description", "At the listed class levels, choose an eligible psionic feat or metapsionic feat.", "在指定职业等级选择一项符合前置条件的灵能或超能专长。"))
            .SetIsClassFeature()
            .SetHideInUI()
            .SetHideInCharacterSheetAndLevelUp()
            .SetRanks(5)
            .Configure();
        string BonusAt(int level)=>PsionM4Feats.SelectionAt(level)??BonusFeatId;
        var progression = ProgressionConfigurator.New("QqyxPsionProgression", ProgressionId)
            .SetClasses(ClassId)
            .AddToLevelEntry(1, FirstPowersId, DisciplineId, BonusAt(1));
        foreach (int level in new[] { 5, 10, 15, 20 }) progression.AddToLevelEntry(level, BonusAt(level));
        var description = L("Description.v2",
            "Psions turn thought into action. They can attack the mind, shape ectoplasm, or control the battlefield. Intelligence is their key ability: it helps determine how many power points (PP) they have and how hard their powers are to resist.\n\n" +
            "At 1st level, choose a psionic discipline. You can learn general powers and the powers exclusive to that discipline. Your progression level (SML) determines how many powers you can learn and which ranks are available. Your manifester level (ML) usually limits the PP you can spend on one power and can affect its range or duration. Rest to replenish PP.\n\n" +
            ManifestingGuideEn,
            "心灵术士能将意念化为现实，攻击敌人的心智、塑造星质，或控制战场。智力是关键属性，影响灵能点（PP）储备和异能的豁免难度。\n\n" +
            "1 级时选择一个灵能能系，可以学习通用异能和本系专有异能。SML 决定可学习的异能环级和已知数量；显能者等级（ML）通常限制一次显能可投入的 PP，也会影响异能的距离或持续时间。休息可恢复 PP。\n\n" +
            ManifestingGuideZh);
        blueprint = CharacterClassConfigurator.New("QqyxPsion", ClassId)
            .SetLocalizedName(L("Name", "Psion", "心灵术士"))
            // Leaving the native short description empty selects the full class page,
            // the same route the game uses to show archetype skills and progression.
            .SetLocalizedDescription(description).SetLocalizedDescriptionShort(new LocalizedString())
            .SetSkillPoints(2).SetHitDie(DiceType.D4).SetPrestigeClass(false)
            .SetBaseAttackBonus("0538081888b2d8c41893d25d098dee99")
            .SetFortitudeSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(LowSave))
            .SetReflexSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(LowSave))
            .SetWillSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>("ff4662bde9e75f145853417313842751"))
            .SetProgression(progression.Configure())
            .SetClassSkills(new[] { StatType.SkillKnowledgeArcana, StatType.SkillKnowledgeWorld, StatType.SkillLoreNature,
                StatType.SkillLoreReligion, StatType.SkillPerception, StatType.SkillPersuasion, StatType.SkillUseMagicDevice })
            .SetRecommendedAttributes(StatType.Intelligence).SetStartingGold(0)
            .OnConfigure(bp => {
                var wizard = BlueprintTool.Get<BlueprintCharacterClass>("ba34257984f4c41408ce1dc2004e342e");
                bp.MaleEquipmentEntities = wizard.MaleEquipmentEntities;
                bp.FemaleEquipmentEntities = wizard.FemaleEquipmentEntities;
                bp.PrimaryColor = wizard.PrimaryColor;
                bp.SecondaryColor = wizard.SecondaryColor;
            }).Configure();
        PsionAstralArchetype.ConfigureArchetype(blueprint, BonusAt(5));
        PsionicAbilityAdapter.RegisterSource(Source, GetSource);
        var reference = blueprint.ToReference<BlueprintCharacterClassReference>();
        RootConfigurator.For(RootRefs.BlueprintRoot)
            .ModifyProgression(root => root.m_CharacterClasses = root.m_CharacterClasses.Append(reference).ToArray())
            .Configure();
        PsionHud.Install();
    }

    internal static PsionicSource GetSource(UnitEntityData unit) {
        int level = Level(unit);
        if (level <= 0) return null;
        int effectiveLevel = EffectiveManifestingLevel(unit);
        int ml = ManifestingLevel(unit, effectiveLevel);
        return PsionL4Mindwipe.Suppress(unit,new PsionicSource(Source, level, ml, unit.Stats.Intelligence.ModifiedValue,
            Points[Math.Min(20, effectiveLevel)], Math.Min(20, effectiveLevel), MaximumLevel(effectiveLevel),
            unit.Get<UnitPartPsionicPool>()?.KnownFor(unit) ?? PsionLearning.Empty));
    }
}

public sealed class PsionPoolInitialization : UnitFactComponentDelegate, IOwnerGainLevelHandler, IUnitCompleteLevelUpHandler, IUnitCalculateSkillPointsOnLevelupHandler {
    public override void OnActivate() => Initialize();
    public override void OnDeactivate() => PsionLearning.RemoveFacts(Owner);
    public void HandleUnitGainLevel() => Initialize();
    public void HandleUnitCompleteLevelup(UnitEntityData unit) {
        // Read the committed advancement, including new mythic ranks and path transitions.
        if (ReferenceEquals(unit, Owner)) Initialize();
    }
    private void Initialize() {
        if (PsionClass.Level(Owner) > 0) {
            Owner.Parts.Ensure<UnitPartPsionicPool>().Initialize();
            PsionLearning.RefreshFacts(Owner);
        }
    }

    public void HandleUnitCalculateSkillPointsOnLevelup(LevelUpState state, ref int extraSkillPoints) {
        int intelligence = (Owner.Stats.Intelligence.CalculatePermanentValueWithoutEnhancement() - 10) >> 1;
        int level = 0;
        foreach (var characterClass in Owner.Progression.ClassesOrder) {
            if (characterClass.IsMythic) continue;
            level++;
            if (!PsionClass.IsPsion(characterClass)) continue;
            int nativeInt = (Math.Abs(intelligence) + (level % 2)) / 2 * Math.Sign(intelligence);
            int tabletop = Math.Max(1, 2 + intelligence);
            extraSkillPoints += tabletop - (2 + nativeInt);
        }
    }
}





