using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Utils;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Blueprints.References;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Root;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Class.LevelUp.Actions;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion;

internal static class Cerebremancer {
    internal const string ClassGuid = "b4b87e054e7c4ff08b9117f90df72772";
    private const string ProgressionGuid = "b85dfb899c4b48e3b7a617c561f9c4fe";
    internal static BlueprintCharacterClass Class { get; private set; }
    private static readonly HashSet<BlueprintFeatureSelection> Choices = new();
    private static readonly Dictionary<int,List<(BlueprintFeature Fact, BlueprintSpellbook Book)>> Options = new();

    private static string Id(string key) {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("Qqyx3R.Cerebremancer.v1."+key)),0,16)
            .Replace("-", "").ToLowerInvariant();
    }
    internal static bool IsArcaneBook(BlueprintSpellbook book) =>
        book is {IsArcane:true, IsMythic:false, IsAlchemist:false};

    private static IEnumerable<BlueprintSpellbook> DiscoverBooks() {
        var seen = new HashSet<BlueprintSpellbook>();
        foreach (var career in BlueprintRoot.Instance.Progression.CharacterClasses) {
            if(career==null || career.IsMythic) continue;
            if(IsArcaneBook(career.Spellbook) && seen.Add(career.Spellbook)) yield return career.Spellbook;
            foreach(var type in career.Archetypes)
                if(type?.RemoveSpellbook==false && IsArcaneBook(type.ReplaceSpellbook) && seen.Add(type.ReplaceSpellbook))
                    yield return type.ReplaceSpellbook;
        }
    }

    internal static bool Eligible(UnitDescriptor unit, BlueprintSpellbook book) =>
        unit!=null && IsArcaneBook(book) &&
        unit.Spellbooks.Any(b=>b.Blueprint==book && b.MaxSpellLevel>=2) && HasBookOwner(unit,book);

    internal static bool HasBookOwner(UnitDescriptor unit,BlueprintSpellbook book) =>
        unit.Progression.Classes.Any(c=>c.Spellbook==book && c.CharacterClass!=null &&
            !c.CharacterClass.IsMythic && c.CharacterClass!=Class);

    private static UnityEngine.Sprite IconForBook(BlueprintSpellbook book) => book?.CharacterClass?.Icon;

    private static BlueprintFeature CreateOption(int level, BlueprintSpellbook book) {
        var optKey="Cerebremancer.Arcane."+level+"."+book.AssetGuid;
        return FeatureConfigurator.New("Qqyx"+optKey,Id(optKey))
            .SetDisplayName(book.Name)
            .SetDescription(PsionClass.L("Cerebremancer.ArcaneChoice.Desc",
                "Advance this arcane spellbook by one level.", "此奥术法术书的施法进度提升一级。"))
            .SetIcon(NewResourceArt.ArcaneProgression(IconForBook(book))).SetIsClassFeature().SetHideNotAvailibleInUI()
            .AddComponent(new CerebremancerBookPrerequisite { Book=book.ToReference<BlueprintSpellbookReference>() })
            .Configure();
    }
    private static readonly Dictionary<int,BlueprintFeatureSelection> LevelChoices=new();
    private static bool refreshing;
    internal static bool HasEligibleBook(UnitDescriptor unit) {
        RefreshBooks();
        return Options.Count==10 && Options.Values.All(rows=>rows.Any(r=>Eligible(unit,r.Book)));
    }
    internal static void RefreshBooks() {
        if(Class==null || refreshing) return;
        refreshing=true;
        try {
            var books=DiscoverBooks().ToArray();
            foreach(var level in Options.Keys.ToArray()) {
                var rows=Options[level]; var selection=LevelChoices[level];
                foreach(var book in books) {
                    if(rows.Any(r=>r.Book.AssetGuid==book.AssetGuid)) continue;
                    try {
                        var fact=CreateOption(level,book);
                        selection.m_AllFeatures=selection.m_AllFeatures.Append(fact.ToReference<BlueprintFeatureReference>()).ToArray();
                        rows.Add((fact,book));
                    } catch(Exception e) { Main.Log?.Error("[Cerebremancer] Late book option unavailable: "+book.Name+" "+e); }
                }
            }
        } finally { refreshing=false; }
    }
    [HarmonyPatch(typeof(StartGameLoader),"LoadPackTOC")]
    private static class LateBooks {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix() => RefreshBooks();
    }

    internal static void Configure() {
        if(!PsionClass.Ready) throw new InvalidOperationException("Cerebremancer requires Psion.");
        var name = PsionClass.L("Cerebremancer.Name","Cerebremancer","灵奥法师");
        var desc = PsionClass.L("Cerebremancer.Description",
            "A 10-level prestige class that advances both disciplines. Each level advances one existing arcane spellbook and your Psion manifesting by one level. It does not grant the other class features of either class.",
            "灵奥法师是兼修奥术与灵能的十级进阶职业。每升一级，任选已有的一本至少可施展二环法术的奥术法术书，使其施法进度提升一级；心灵术士的显能进度也提升一级。此进阶不授予两个原职业的其他职业能力。");
        var progress = ProgressionConfigurator.New("QqyxCerebremancerProgression",ProgressionGuid)
            .SetClasses(ClassGuid).SetDisplayName(name).SetDescription(desc).SetIcon(NewResourceArt.For(ClassGuid)).SetIsClassFeature();
        var books = DiscoverBooks().ToArray();
        if(books.Length==0) throw new InvalidOperationException("No eligible ordinary arcane spellbooks.");
        for(int level=1; level<=10; level++) {
            var key="Cerebremancer.Arcane."+level;
            var options = new List<(BlueprintFeature,BlueprintSpellbook)>();
            foreach(var book in books) {
                var fact=CreateOption(level,book);
                options.Add((fact,book));
            }
            var selection=FeatureSelectionConfigurator.New("Qqyx"+key,Id(key))
                .SetDisplayName(PsionClass.L("Cerebremancer.Arcane.Name","Arcane Spellcasting","提升奥术施法"))
                .SetDescription(desc).SetIcon(NewResourceArt.For(Id(key))).SetIsClassFeature()
                .AddToAllFeatures(options.Select(x=>(Blueprint<BlueprintFeatureReference>)x.Item1).ToArray())
                .Configure();
            Choices.Add(selection); LevelChoices[level]=selection;
            Options[level]=options;
            progress.AddToLevelEntry(level,selection);
        }
        Class = CharacterClassConfigurator.New("QqyxCerebremancer",ClassGuid)
            .SetLocalizedName(name).SetLocalizedDescription(desc).SetLocalizedDescriptionShort(desc)
            .SetSkillPoints(2).SetHitDie(DiceType.D4).SetPrestigeClass(true)
            .SetBaseAttackBonus("0538081888b2d8c41893d25d098dee99")
            .SetFortitudeSave("dc5257e1100ad0d48b8f3b9798421c72")
            .SetReflexSave("dc5257e1100ad0d48b8f3b9798421c72")
            .SetWillSave("1f309006cd2855e4e91a6c3707f3f700")
            .SetClassSkills(new[]{StatType.SkillKnowledgeArcana})
            .AddPrerequisiteStatValue(StatType.SkillKnowledgeArcana,3)
            .AddComponent(new CerebremancerHasBookPrerequisite())
            .AddComponent(new CerebremancerPsionPrerequisite())
            .SetIcon(NewResourceArt.For(ClassGuid)).SetProgression(progress.Configure()).Configure();
        RootConfigurator.For(RootRefs.BlueprintRoot).ModifyProgression(root => {
            var reference=Class.ToReference<BlueprintCharacterClassReference>();
            if(!root.m_CharacterClasses.Contains(reference))
                root.m_CharacterClasses=root.m_CharacterClasses.Append(reference).ToArray();
        }).Configure();
        PsionicLevelAdvancement.RegisterStandardProgression(PsionClass.Source,"cerebremancer",
            unit=>Class!=null && unit!=null ? Math.Min(10,unit.Progression.GetClassLevel(Class)) : 0);
        Main.Log?.Log($"[Cerebremancer] Registered class and {books.Length} arcane books.");
    }

    [HarmonyPatch(typeof(SelectFeature),"CalculatePriority")]
    private static class ChooseBeforeApplyingSpells {
        private static void Postfix(object __0, ref LevelUpActionPriority __result) {
            if(__0 is BlueprintFeatureSelection selection && Choices.Contains(selection)) __result=LevelUpActionPriority.ReplaceSpellbook;
        }
    }

    [HarmonyPatch(typeof(ApplySpellbook),nameof(ApplySpellbook.Apply))]
    private static class ApplyChosenBook {
        private static bool Prefix(LevelUpState state,UnitDescriptor unit) {
            if(Class==null || state?.SelectedClass!=Class) return true;
            var data=unit?.Progression.GetClassData(Class);
            if(data==null || !Options.TryGetValue(state.NextClassLevel,out var options)) return false;
            var book=options.FirstOrDefault(x=>unit.Unit.HasFact(x.Fact)).Book;
            if(book==null) return false;
            // On the same original book, run the ordinary ApplySpellbook action for slots,
            // spell learning and preview/replay. The prestige blueprint has no own book.
            data.Spellbook=book;
            return true;
        }
    }
}

[TypeId("5bba1779549f4a308c8b839a5018aeed")]
public sealed class CerebremancerBookPrerequisite : Prerequisite {
    public BlueprintSpellbookReference Book;
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state) {
        var book=Book?.Get();
        return Cerebremancer.Eligible(unit,book);
    }
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("2nd-level spells in this arcane spellbook","可施展此奥术法术书的二环法术");
}

[TypeId("7bb24129ccf44117a7d53d2e74ac2a51")]
public sealed class CerebremancerPsionPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state) =>
        unit?.Unit!=null && PsionClass.Level(unit.Unit)>0 &&
        PsionClass.MaximumLevel(PsionClass.EffectiveManifestingLevel(unit.Unit))>=2;
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("2nd-level Psion powers","可显现二环心灵术士异能");
}

[TypeId("5c1d230bc7ae4bc587f0a81dfe5275ae")]
public sealed class CerebremancerHasBookPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state) =>
        Cerebremancer.HasEligibleBook(unit);
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("Existing eligible second-level arcane spellbook", "拥有可推进的二环奥术法术书");
}