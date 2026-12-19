using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.FactLogic;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialClasses {
    internal static BlueprintCharacterClass Swordsage, Crusader;
    internal static BlueprintFeature CrusaderProficiency;
    internal static BlueprintCharacterClass Get(MartialTrack track) => track switch {
        MartialTrack.Warblade => Warblade.Class,
        MartialTrack.Swordsage => Swordsage,
        MartialTrack.Crusader => Crusader,
        _ => null
    };
    internal static string Name(MartialTrack track) => track switch {
        MartialTrack.Swordsage => "\u8d24\u8005\u4e4b\u5251",
        MartialTrack.Crusader => "\u5929\u8bdb\u4e4b\u5251",
        _ => "\u519b\u9053\u4e4b\u5251"
    };

    internal static void Configure() {
        Swordsage = Make(MartialTrack.Swordsage);
        Crusader = Make(MartialTrack.Crusader);
        var refs = new[] {Swordsage.ToReference<BlueprintCharacterClassReference>(), Crusader.ToReference<BlueprintCharacterClassReference>()};
        RootConfigurator.For(RootRefs.BlueprintRoot).ModifyProgression(root => {
            root.m_CharacterClasses = root.m_CharacterClasses.Concat(refs.Where(x=>!root.m_CharacterClasses.Any(y=>y.Guid==x.Guid))).ToArray();
        }).Configure();
    }

    private static BlueprintCharacterClass Make(MartialTrack track) {
        bool ss=track==MartialTrack.Swordsage;
        string k=track.ToString(), guid=NineSwordsContent.Id("career."+k);
        var name=WhiteRaven.L("Career."+k,Name(track));
        string schools=string.Join("、",NineSwordsIndex.Flows.Where(f=>NineSwordsIndex.HasFlow(track,f.Id)).Select(f=>f.Title));
        var note=WhiteRaven.L("Career.Desc."+k,ss
            ? "贤者之剑可以研习六个流派："+schools+"。用整轮动作「回息武技」恢复一项本职业已消耗的招式；只有多个候选时才必需在贤者准备页选择。第 7 级获得一个战士奖励专长。\n\n贤者以感知防御和流派专精组织攻防，高阶可在一回合内连续发动两项强化。"
            : "天诛之剑可以研习三个流派："+schools+"。仅在回合制中发动招式：开战时从已准备招式中随机授予一部分；每个正常回合结束再授予一招，未授予的招式全部发完后，在下一次正常回合结束时重洗并重新授予。\n\n钢铁决意延后承受部分伤害，并为狂怒反击积累加值。热忱迸发暂未开放。");
        var summary=WhiteRaven.L("Career.Short."+k,ss?"六流派武道家。整轮恢复一项本职业的招式。":"三流派重甲武道家。回合制下随机授予已准备的招式。");
        var profNote=WhiteRaven.L("Career.Prof.Desc."+k,ss?"熟练简易与军用武器及轻甲。":"熟练简易与军用武器、轻中重甲及普通盾牌。");
        var prof = FeatureConfigurator.New("Qqyx"+k+"Proficiency",NineSwordsContent.Id("career.prof."+k))
            .SetDisplayName(WhiteRaven.L("Career.Prof."+k,"\u6b66\u5668\u4e0e\u62a4\u7532\u64c5\u957f"))
            .SetDescription(profNote).SetIcon(NineSwordsArt.Badge("class.proficiency")).SetIsClassFeature(true)
            .AddComponent(new AddProficiencies { WeaponProficiencies = Enum.GetValues(typeof(WeaponCategory)).Cast<WeaponCategory>()
                .Where(c => !c.HasSubCategory(WeaponSubCategory.Disabled) && (c.HasSubCategory(WeaponSubCategory.Simple) || c.HasSubCategory(WeaponSubCategory.Martial))).ToArray() });
        var facts=new List<Blueprint<BlueprintUnitFactReference>> { FeatureRefs.LightArmorProficiency.ToString() };
        if(!ss) facts.AddRange(new List<Blueprint<BlueprintUnitFactReference>> { FeatureRefs.MediumArmorProficiency.ToString(),FeatureRefs.HeavyArmorProficiency.ToString(),FeatureRefs.ShieldsProficiency.ToString(),FeatureRefs.BucklerProficiency.ToString() });
        var proficiency=prof.AddFacts(facts).Configure();
        if(!ss)CrusaderProficiency=proficiency;
        var progressionStart=ProgressionConfigurator.New("Qqyx"+k+"Progression",NineSwordsContent.Id("career.progression."+k))
            .SetClasses(guid).SetDisplayName(name).SetDescription(note).SetIcon(NineSwordsArt.Badge("career."+k)).SetIsClassFeature(true).SetRanks(1)
            .AddToLevelEntry(1,proficiency,MartialCareerRecovery.Configure(track));
        if(ss) {
            progressionStart.AddToLevelEntry(7,Warblade.BonusFeats);
            SwordsageClassFeatures.Configure(progressionStart,guid);
        } else {
            CrusaderCareerFeatures.Configure(guid);
            var resolve=FeatureConfigurator.New("QqyxSteelResolve",NineSwordsContent.Id("cr.career.steely"))
                .SetDisplayName(WhiteRaven.L("cr.career.steely","钢铁决意"))
                .SetDescription(WhiteRaven.L("cr.career.steely.desc","回合制战斗中，受到敌人造成的实际生命值伤害时，部分伤害延至下一个自己的正常回合末扣除。容量初始 5，天诛之剑 4／8／12／16／20 级分别达到 10／15／20／25／30。在九剑准备页可于战斗外选择治疗优先补生命或抵延伤。"))
                .SetIcon(NineSwordsArt.Badge("cr-steely")).SetIsClassFeature(true).SkipAddToSelections().Configure();
            var fury=FeatureConfigurator.New("QqyxFuriousCounterstrike",NineSwordsContent.Id("cr.career.furious"))
                .SetDisplayName(WhiteRaven.L("cr.career.furious","狂怒反击"))
                .SetDescription(WhiteRaven.L("cr.career.furious.desc","自己的正常回合内，延伤池非空时获得攻击和武器伤害加值。延伤 1–9／10–14／15–19／20–24／25–29／30 分别获得 +1／+2／+3／+4／+5／+6。"))
                .SetIcon(NineSwordsArt.Badge("cr-furious")).SetIsClassFeature(true).SkipAddToSelections()
                .AddComponent(new CrusaderFuriousCounterstrike()).Configure();
            progressionStart.AddToLevelEntry(1,resolve,fury).AddToLevelEntry(2,CrusaderCareerFeatures.Soul)
                .AddToLevelEntry(6,CrusaderCareerFeatures.Smite).AddToLevelEntry(10,CrusaderCareerFeatures.Diehard)
                .AddToLevelEntry(13,CrusaderCareerFeatures.Mettle).AddToLevelEntry(18,CrusaderCareerFeatures.SmiteGreater);
        }
        var progression=progressionStart.Configure();
        const string high="ff4662bde9e75f145853417313842751", low="dc0c7c1aba755c54f96c089cdf7d14a3";
        return CharacterClassConfigurator.New("Qqyx"+k,guid).SetIcon(NineSwordsArt.Badge("career."+k)).SetLocalizedName(name).SetLocalizedDescription(note).SetLocalizedDescriptionShort(summary)
            .SetHitDie(ss?DiceType.D8:DiceType.D10).SetSkillPoints(ss?6:4).SetPrestigeClass(false)
            .SetBaseAttackBonus(ss?"4c936de4249b61e419a3fb775b9f2581":"b3057560ffff3514299e8b93e7648a9d")
            .SetFortitudeSave(ss?low:high).SetReflexSave(ss?high:low).SetWillSave(ss?high:low)
            .SetClassSkills(StatType.SkillAthletics, StatType.SkillMobility, StatType.SkillPersuasion, StatType.SkillKnowledgeWorld)
            .SetRecommendedAttributes(StatType.Strength,ss?StatType.Wisdom:StatType.Charisma,StatType.Constitution)
            .SetProgression(progression).SetDifficulty(2).SetStartingGold(125)
            .OnConfigure(bp=> {
                var template=Warblade.Class;
                bp.MaleEquipmentEntities=template.MaleEquipmentEntities;
                bp.FemaleEquipmentEntities=template.FemaleEquipmentEntities;
                bp.PrimaryColor=template.PrimaryColor;
                bp.SecondaryColor=template.SecondaryColor;
            }).Configure();
    }
}
