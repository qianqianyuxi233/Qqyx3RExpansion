using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.Localization;
using Kingmaker.UnitLogic.FactLogic;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Illumian;

internal enum Rune { Aesh, Hoon, Krau, Naen, Uur, Vaul }

internal static partial class IllumianRace {
    internal static readonly Dictionary<Rune, BlueprintFeature> Runes = new();
    static readonly Dictionary<int, BlueprintFeature> Words = new();
    internal static BlueprintRace Race { get; private set; }
    internal static BlueprintFeatureSelection First {get; private set;}
    internal static readonly Dictionary<Rune, BlueprintFeatureSelection> Branches=new();
    internal static readonly Dictionary<(Rune,Rune), BlueprintFeature> Leaves=new();
    internal static readonly Rune[] All = (Rune[])Enum.GetValues(typeof(Rune));
    internal static string Id(string key){
        using var sha=SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("Qqyx.3R.Illumian.v1/"+key)),0,16).Replace("-","").ToLowerInvariant();
    }
    internal static LocalizedString L(string key,string en,string zh)=> PsionClass.L("Illumian."+key,en,zh);
    internal static int Key(Rune a,Rune b)=> 6*Math.Min((int)a,(int)b)+Math.Max((int)a,(int)b);
    internal static BlueprintFeature GetWord(Rune a,Rune b)=>Words.TryGetValue(Key(a,b),out var word)?word:null;
    internal static bool Active(UnitEntityData u)=> Race!=null && u?.Descriptor?.Progression?.Race==Race && (Hidden==null || !u.Descriptor.HasFact(Hidden));
    internal static bool HasWord(UnitEntityData u,Rune a,Rune b)=>Active(u)&&GetWord(a,b) is {} f && u.Descriptor.HasFact(f);
    internal static bool HasRune(UnitEntityData u,Rune r)=>Active(u)&&Runes.TryGetValue(r,out var f)&&u.Descriptor.HasFact(f);
    internal static AddFacts Grant(params BlueprintUnitFact[] fs)=>new(){m_Facts=fs.Select(f=>f.ToReference<BlueprintUnitFactReference>()).ToArray()};
    static readonly Dictionary<string,UnityEngine.Sprite> IconCache=new();
    internal static UnityEngine.Sprite Icon(string name){if(!IconCache.TryGetValue(name,out var sprite))IconCache[name]=sprite=IconLoader.Load(System.IO.Path.Combine("Illumian",name+".png"));return sprite;}
    static FeatureConfigurator Feature(string id,string en,string zh,string ed,string zd,string icon)=>FeatureConfigurator.New("QqyxIllumian."+id,Id(id)).SkipAddToSelections()
        .SetDisplayName(L(id+".Name",en,zh)).SetDescription(L(id+".Desc",ed,zd))
        .SetIcon(Icon(icon)).SetIsClassFeature();
    static FeatureSelectionConfigurator Selection(string id,string en,string zh,string ed,string zd,string icon)=>FeatureSelectionConfigurator.New("QqyxIllumian."+id,Id(id))
        .SetDisplayName(L(id+".Name",en,zh)).SetDescription(L(id+".Desc",ed,zd))
        .SetIcon(Icon(icon)).SetIsClassFeature();
    static void Options(BlueprintFeatureSelection f,IEnumerable<BlueprintFeature> options){
        var refs=options.Select(x=>x.ToReference<BlueprintFeatureReference>()).ToArray();
        f.m_AllFeatures=refs; f.m_Features=refs.ToArray(); f.Group=FeatureGroup.Racial; f.Groups=new[]{FeatureGroup.Racial}; f.Obligatory=true;
    }
    static partial void ConfigureSlotWords(); static partial void ConfigureBonusAndMetaWords();
    static partial void ConfigureCombatWords();
    internal static void Configure(){
        if(Race!=null)return;
        var human=BlueprintTool.Get<BlueprintRace>("0a5d473ead98b0646b94495af250fdc4");
        foreach(var r in All){
            var d=IllumianText.Sigils[(int)r];
            Runes[r]=Feature("Power."+r,r.ToString(),d.name,d.en,d.zh,r.ToString()).Configure();
        }
        foreach(var a in All)foreach(var b in All.Where(b=>b>a)){
            var d=IllumianText.Word(a,b);
            Words[Key(a,b)]=Feature("Word."+a+b,d.nameEN,d.nameZH,d.en,d.zh,a+"-"+b).Configure();
        }
        ConfigureSlotWords(); ConfigureBonusAndMetaWords();
        ConfigureCombatWords();
        foreach(var a in All){
            foreach(var b in All.Where(x=>x!=a)){
                var s=IllumianText.Sigils[(int)b];var w=IllumianText.Word(a,b);
                Leaves[(a,b)]=Feature("Second."+a+"."+b,b+" — "+w.nameEN,s.name+" · "+w.nameZH,
                    s.en+"\n\nIllumian word: "+w.nameEN+"\n"+w.en,
                    s.zh+"\n\n符文之语："+w.nameZH+"\n"+w.zh,
                    ((Rune)Math.Min((int)a,(int)b))+"-"+((Rune)Math.Max((int)a,(int)b)))
                    .AddComponent(Grant(Runes[b],GetWord(a,b))).Configure();
            }
            var sd=IllumianText.Sigils[(int)a];
            Branches[a]=Selection("First."+a,a.ToString(),sd.name,sd.en+"\nNext choose a different sigil. Its entry shows the granted word.",
                sd.zh+"\n接下来再选一枚不同的符文。第二枚的详情会列出这组符文之语的完整效果。",a.ToString())
                .AddComponent(Grant(Runes[a])).OnConfigure(f=>Options(f,All.Where(b=>b!=a).Select(b=>Leaves[(a,b)]))).Configure();
        }
        First=Selection("Choose","Power Sigils","能量符文","Choose two different sigils, one at a time. The pair grants one illumian word, in either order.",
            "创建时依次选择两枚不同的符文。每枚立即生效；两者组成一种符文之语，顺序不影响效果。","Race")
            .OnConfigure(f=>Options(f,All.Select(r=>Branches[r]))).Configure();
        var luminous=BuildLuminous();
        var affinity=Feature("Shadow","Shadow resistance","阴影抗性","Gain a +2 racial bonus on saves against shadow spells.",
            "对抗阴影法术的豁免检定获得 +2 种族加值。","Shadow").AddComponent(new IllumianShadowSave()).Configure();
        var features=new List<BlueprintFeatureBase>{First,luminous,affinity};
        ConfigureResonance(features);
        Race=RaceConfigurator.New("QqyxIllumian.Race",Id("Race")).SetDisplayName(L("Race.Name","Illumian","安徽人（徽民）"))
            .SetDescription(L("Race.Desc","Illumians are humans transformed by living words. Golden sigils orbit their heads. At first level choose two different power sigils; together they grant an illumian word. Medium; 30 ft. speed.",
                "安徽人（徽民）是经真言铸体仪式转化的人类，发光的字符环绕在他们头顶。1级依次选择两枚不同的能量符文，由此掌握一种符文之语。中型，基本移速30尺。"))
            .AddComponent(new QqyxKalashtarRacialSpeed()).OnConfigure(f=>{
                f.RaceId=human.RaceId;f.SoundKey=human.SoundKey;f.SelectableRaceStat=false;f.Size=Size.Medium;f.IsClassFeature=true;
                f.m_Presets=human.m_Presets.ToArray();f.MaleOptions=human.MaleOptions;f.FemaleOptions=human.FemaleOptions;
                f.MaleSpeedSettings=human.MaleSpeedSettings;f.FemaleSpeedSettings=human.FemaleSpeedSettings;f.LinkHairAndSkinColorsCondition=human.LinkHairAndSkinColorsCondition;
                f.m_Features=features.Select(x=>x.ToReference<BlueprintFeatureBaseReference>()).ToArray();}).Configure();
        RootConfigurator.For(RootRefs.BlueprintRoot).ModifyProgression(root=>{root.m_HumanRaceCached=human;if(!root.m_CharacterRaces.Any(x=>x.Get()==Race))root.m_CharacterRaces=root.m_CharacterRaces.Append(Race.ToReference<BlueprintRaceReference>()).ToArray();}).Configure();
    }
    static partial void ConfigureResonance(List<BlueprintFeatureBase> features);
}