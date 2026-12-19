using System;
using System.Linq;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;

namespace Qqyx3RExpansion.NineSwords;

internal static class Warblade {
    internal const string ClassGuid = "19ef173b549e46baaadd6a7e733ec495";
    internal const string FighterGuid = "48ac8db94d5de7645906c7d0ad3bcfbd";
    internal const string FighterBonusFeatsGuid = "41c8486641f7d6d4283ca9dae4147a9f";
    internal const string AptitudeGuid = "19ef173b549e46baaadd6a7e733ec497";
    internal const string ArdorGuid = "19ef173b549e46baaadd6a7e733ec499";
    internal const string StanceMasteryGuid = "19ef173b549e46baaadd6a7e733ec49d";
    internal const string Description = "军道之剑以出色的武艺和对战机的洞察压制敌人。他们从钢魂、铁心、石龙、虎爪和白鸦流派中磨炼招式与步法；以收招接普通近战攻击或整备恢复自己的军道招式。";
    internal static BlueprintCharacterClass Class { get; private set; }
    internal static BlueprintFeature Aptitude { get; private set; }
    internal static BlueprintFeature Ardor { get; private set; }
    internal static BlueprintFeature StanceMastery { get; private set; }
    internal static BlueprintFeatureSelection BonusFeats { get; private set; }

    internal static int ClassLevel(UnitDescriptor unit) =>
        Class == null || unit == null ? 0 : unit.Progression.GetClassLevel(Class);
    internal static int CurrentInitiatorLevel(UnitDescriptor unit) =>
        Class == null || unit == null ? 0 : MartialMythicInitiator.Calculate(unit, Class);
    internal static int MaxRank(UnitDescriptor unit) =>
        InitiatorLevelRules.HighestManeuverRank(CurrentInitiatorLevel(unit));
    internal static int ActiveStanceLimit(UnitDescriptor unit) =>
        1 + (StanceMastery != null && unit?.HasFact(StanceMastery) == true ? 1 : 0)
          + (MartialMythicDualStance.Feature != null && unit?.HasFact(MartialMythicDualStance.Feature) == true ? 1 : 0);

    internal static void Configure() {
        var fighter = BlueprintTool.Get<BlueprintCharacterClass>(FighterGuid);
        BonusFeats = BlueprintTool.Get<BlueprintFeatureSelection>(FighterBonusFeatsGuid);
        var allowedWeapons = Enum.GetValues(typeof(WeaponCategory)).Cast<WeaponCategory>()
            .Where(c => !c.HasSubCategory(WeaponSubCategory.Disabled) &&
                ((c.HasSubCategory(WeaponSubCategory.Melee) && (c.HasSubCategory(WeaponSubCategory.Simple) ||
                    c.HasSubCategory(WeaponSubCategory.Martial))) ||
                    c == WeaponCategory.Javelin || c == WeaponCategory.ThrowingAxe))
            .ToArray();

        var proficiency = FeatureConfigurator.New("QqyxWarbladeProficiencies", "19ef173b549e46baaadd6a7e733ec496")
            .SetIcon(NineSwordsArt.Badge("class.proficiency")).SetDisplayName(L("Proficiencies", "武器与护甲熟练"))
            .SetDescription(L("Proficiencies.Desc", "军道之剑熟练简单和军用近战武器、标枪及投斧，也熟练轻型和中型防具及普通盾牌，但不熟练重型防具或塔盾。"))
            .SetIsClassFeature(true)
            .AddComponent(new AddProficiencies { WeaponProficiencies = allowedWeapons })
            .AddFacts(new System.Collections.Generic.List<Blueprint<BlueprintUnitFactReference>> { FeatureRefs.LightArmorProficiency.ToString(), FeatureRefs.MediumArmorProficiency.ToString(),
                FeatureRefs.ShieldsProficiency.ToString(), FeatureRefs.BucklerProficiency.ToString() })
            .Configure();

        Aptitude = Feature("Aptitude", AptitudeGuid, "适应武器",
            "判定你是否满足专长的最低战士等级要求时，将你的军道之剑等级与实际战士等级相加。你仍需满足该专长的其他先决条件。");
        var clarity = Feature("Clarity", "19ef173b549e46baaadd6a7e733ec498", "透析战斗",
            "不处于措手不及时，你的反射豁免获得等于智力加值的洞察加值，最高不超过军道之剑等级。",
            WarbladeCombatMode.Clarity);
        Ardor = Feature("Ardor", ArdorGuid, "战斗热情",
            "确认重击时，你获得等于智力加值的洞察加值。");
        var cunning = Feature("Cunning", "19ef173b549e46baaadd6a7e733ec49a", "狡猾战斗",
            "近战攻击处于措手不及或被夹击的敌人时，你的伤害掷骰获得等于智力加值的洞察加值。",
            WarbladeCombatMode.Cunning);
        var skill = Feature("Skill", "19ef173b549e46baaadd6a7e733ec49b", "战斗技巧",
            "抵抗冲撞、卸除武器、闯越、击破护甲或绊摔时，你的战技防御获得等于智力加值的洞察加值。",
            WarbladeCombatMode.Skill);
        var mastery = Feature("Mastery", "19ef173b549e46baaadd6a7e733ec49c", "战斗掌握",
            "进行近战借机攻击时，你的攻击掷骰和伤害掷骰获得等于智力加值的洞察加值。",
            WarbladeCombatMode.Mastery);
        StanceMastery = Feature("StanceMastery", StanceMasteryGuid, "步法掌控", "你可以同时使用两种不同的步法。");

        var progression = ProgressionConfigurator.New("QqyxWarbladeProgression", "19ef173b549e46baaadd6a7e733ec49e")
            .SetClasses(ClassGuid).SetIcon(NineSwordsArt.Badge("career.warblade"))
            .SetDisplayName(L("Name", "军道之剑")).SetDescription(L("Description", Description))
            .SetIsClassFeature(true).SetRanks(1)
            .AddToLevelEntry(1, proficiency, clarity, Aptitude, MartialCareerRecovery.Configure(MartialTrack.Warblade))
            .AddToLevelEntry(2, FeatureRefs.BarbarianUncannyDodge.ToString())
            .AddToLevelEntry(3, Ardor)
            .AddToLevelEntry(5, BonusFeats)
            .AddToLevelEntry(6, FeatureRefs.ImprovedUncannyDodge.ToString())
            .AddToLevelEntry(7, cunning)
            .AddToLevelEntry(9, BonusFeats)
            .AddToLevelEntry(11, skill)
            .AddToLevelEntry(13, BonusFeats)
            .AddToLevelEntry(15, mastery)
            .AddToLevelEntry(17, BonusFeats)
            .AddToLevelEntry(20, StanceMastery)
            .Configure();

        Class = CharacterClassConfigurator.New("QqyxWarblade", ClassGuid)
            .SetIcon(NineSwordsArt.Badge("career.warblade"))
            .SetLocalizedName(L("Name", "军道之剑"))
            .SetLocalizedDescription(L("Description", Description))
            .SetLocalizedDescriptionShort(L("ShortDescription", "精通近战武艺，以过人的判断捕捉战机。"))
            .SetHitDie(DiceType.D12).SetSkillPoints(4).SetPrestigeClass(false)
            .SetBaseAttackBonus("b3057560ffff3514299e8b93e7648a9d")
            .SetFortitudeSave("ff4662bde9e75f145853417313842751")
            .SetReflexSave("dc0c7c1aba755c54f96c089cdf7d14a3")
            .SetWillSave("dc0c7c1aba755c54f96c089cdf7d14a3")
            .SetClassSkills(StatType.SkillAthletics, StatType.SkillMobility, StatType.SkillPersuasion, StatType.SkillKnowledgeWorld)
            .SetRecommendedAttributes(StatType.Strength, StatType.Intelligence, StatType.Constitution)
            .SetProgression(progression).SetDifficulty(2).SetStartingGold(125)
            .OnConfigure(bp => {
                bp.IsDivineCaster = false;
                bp.IsArcaneCaster = false;
                bp.MaleEquipmentEntities = fighter.MaleEquipmentEntities;
                bp.FemaleEquipmentEntities = fighter.FemaleEquipmentEntities;
                bp.PrimaryColor = fighter.PrimaryColor;
                bp.SecondaryColor = fighter.SecondaryColor;
                bp.m_StartingItems = new[] {
                    BlueprintTool.GetRef<BlueprintItemReference>(ItemWeaponRefs.StandardLongsword.ToString()),
                    BlueprintTool.GetRef<BlueprintItemReference>(ItemArmorRefs.ScalemailStandard.ToString()),
                    BlueprintTool.GetRef<BlueprintItemReference>(ItemShieldRefs.LightShield.ToString()),
                };
            })
            .Configure();

        var reference = Class.ToReference<BlueprintCharacterClassReference>();
        RootConfigurator.For(RootRefs.BlueprintRoot).ModifyProgression(root => {
            if (!root.m_CharacterClasses.Any(x => x.Guid == reference.Guid))
                root.m_CharacterClasses = root.m_CharacterClasses.Concat(new[] { reference }).ToArray();
        }).Configure();
        Main.Log?.Log("[NineSwords] Warblade registered; native skill points 4; fighter bonus feat pool reused.");
    }

    private static BlueprintFeature Feature(string key, string guid, string name, string text,
        WarbladeCombatMode? mode = null) {
        var f = FeatureConfigurator.New("QqyxWarblade" + key, guid)
            .SetIcon(NineSwordsArt.Badge("class."+key.ToLowerInvariant())).SetDisplayName(L(key, name)).SetDescription(L(key + ".Desc", text)).SetIsClassFeature(true);
        if (mode.HasValue) f.AddComponent(new WarbladeCombatBonuses { Mode = mode.Value });
        return f.Configure();
    }

    private static Kingmaker.Localization.LocalizedString L(string key, string text) =>
        LocalizationTool.CreateString("NineSwords.Warblade." + key, text);
}
