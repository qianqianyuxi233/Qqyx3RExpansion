using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Class.LevelUp.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Feats {
    private const string BonusSelectionPrefix="96b3e6ea27b349b798f74372d077d40";
    private static readonly Dictionary<int,BlueprintFeatureSelection> BonusByLevel=new();
    internal static string SelectionAt(int level)=>BonusByLevel.TryGetValue(level,out var selection)?selection.AssetGuid.ToString():null;
    private static readonly int[] Milestones={1,5,10,15,20};
    private static readonly HashSet<BlueprintFeature> Psionic=new();
    private static bool ready;
    internal static bool IsPsionic(BlueprintFeature feature)=>feature!=null&&Psionic.Contains(feature);
    internal static void RegisterPsionicFeat(BlueprintFeature feature){if(feature!=null)Psionic.Add(feature);}
    internal static bool HasDelay(UnitEntityData unit)=>PsionM4Delay.Feature is { } feature && unit?.HasFact(feature)==true;
    internal static bool HasEmpower(UnitEntityData unit)=>PsionM4Empower.Feature is { } feature && unit?.HasFact(feature)==true;

    internal static void Configure() {
        if(ready)return;
        PsionM4Basic.Configure();
        PsionM4Expanded.Configure();
        PsionM4Overchannel.Configure();
        PsionM4Empower.Configure();
        PsionM4Delay.Configure();
        PsionM4Metapsionics.Configure();
        PsionAstralArchetype.ConfigureBoost();
        var features=PsionM4Basic.Features.Concat(new[]{PsionM4Expanded.Feature,PsionM4Overchannel.Feature,
            PsionM4Empower.Feature,PsionM4Delay.Feature,PsionAstralArchetype.BoostFeature})
            .Concat(PsionM4Metapsionics.Regular)
#if QQYX_3R_112
            .Concat(PsionL4Utility.MetamorphosisEnabled && Polymorph3R.ThreeRShapeRuntime.TransferReady &&
                Polymorph3R.ThreeRShapeTransfer.Feature is { } transfer
                ? new[]{transfer} : Array.Empty<BlueprintFeature>())
#endif
            .ToArray();
        if(features.Any(x=>x==null) || features.Distinct().Count()!=features.Length)
            throw new InvalidOperationException("M4 feat roster is missing a blueprint or has a duplicate.");
        foreach(var feature in features.Where(x=>x!=PsionM4Delay.Feature&&x!=PsionM4Empower.Feature
            && x!=PsionM4Bolster.Feature && x!=PsionM4Metapsionics.Maximize && x!=PsionM4Metapsionics.Quicken && x!=PsionM4Metapsionics.Twin))RegisterPsionicFeat(feature);
        var refs=features.Select(x=>(Blueprint<BlueprintFeatureReference>)x.AssetGuid.ToString()).ToArray();
        for(int i=0;i<Milestones.Length;i++) {
            int level=Milestones[i];
            BonusByLevel[level]=FeatureSelectionConfigurator.New("QqyxPsionBonusFeatM4.L"+level,BonusSelectionPrefix+(i+1))
            .SetDisplayName(PsionClass.L("M4.Bonus.Name","Psionic Bonus Feat","灵能奖励专长"))
            .SetDescription(PsionClass.L("M4.Bonus.Desc","Choose a psionic or metapsionic feat for which you qualify.",
                "选择一个满足前置要求的灵能或超能专长。"))
            .SetIsClassFeature().SetAllFeatures(refs)
            .OnConfigure(bp=>bp.Mode=SelectionMode.Default).Configure();
        }
        FeatPools.AddToBasicFeats(refs);
        ready=true;
        Main.Log?.Log($"[Psionics] M4: {features.Length} psionic feats registered; Psion bonus choices at 1/5/10/15/20.");
    }

    // Legacy placeholders remain valid serialized facts but don't count as choices.
    // Backfill only as actual, persisted native selections on a later normal level-up.
    [HarmonyPatch(typeof(ApplyClassMechanics),nameof(ApplyClassMechanics.Apply))]
    private static class LegacyCatchUp {
        private static void Postfix(LevelUpState state,UnitDescriptor unit) {
            if(!ready||unit?.Unit==null||!unit.IsPlayerFaction||state?.Mode!=LevelUpState.CharBuildMode.LevelUp)return;
            var level=PsionClass.Level(unit.Unit);
            var source=PsionClass.NativeProgression;
            if(level<=0||source==null||!PsionClass.HasLegacyBonus(unit.Unit))return;
            foreach(int m in Milestones) {
                if(m>level)break;
                if(m==5 && PsionAstralArchetype.IsConstructPsion(unit.Unit))continue;
                var selection=BonusByLevel[m];
                if((unit.Progression.Selections.TryGetValue(selection,out var existing)&&!existing.IsEmpty) ||
                    state.Selections.Any(q=>q.Selection==selection))continue;
                state.AddSelection(null,new FeatureSource(source),selection,level);
            }
        }
    }
}

internal static class PsionM4CastSettings {
    private sealed class Book {internal readonly Dictionary<string,PsionicCastOptions> Powers=new(StringComparer.Ordinal);}
    private static readonly ConditionalWeakTable<UnitEntityData,Book> Books=new();

    internal static PsionicCastOptions Read(UnitEntityData unit,string id) {
        if(unit==null||id==null||!Books.TryGetValue(unit,out var b)||!b.Powers.TryGetValue(id,out var c))return default;
        return c with {
            Overchannel=Math.Min(c.Overchannel,PsionM4Overchannel.Max(unit)),
            Empowered=c.Empowered&&PsionM4Feats.HasEmpower(unit),
            Extended=PsionM4Feats.HasDelay(unit)&&PsionM4Delay.Supports(id)&&c.Extended,
            Maximized=c.Maximized&&PsionM4Metapsionics.Has(unit,PsionM4Metapsionics.Maximize)&&PsionM4Metapsionics.MaximizeSupports(id),
            Quickened=c.Quickened&&PsionM4Metapsionics.Has(unit,PsionM4Metapsionics.Quicken)&&PsionM4Metapsionics.QuickenSupports(id),
            Twinned=c.Twinned&&PsionM4Metapsionics.Has(unit,PsionM4Metapsionics.Twin)&&PsionM4Metapsionics.TwinSupports(id),
            Bolstered=c.Bolstered&&PsionM4Metapsionics.Has(unit,PsionM4Bolster.Feature)&&PsionM4Bolster.Supports(id),
        };
    }
    internal static PsionicCastOptions Merge(UnitEntityData unit,string id,PsionicCastOptions choice) {
        var m=Read(unit,id);
        return choice with {Overchannel=m.Overchannel,Empowered=m.Empowered,Extended=m.Extended,
            Maximized=m.Maximized,Quickened=m.Quickened,Twinned=m.Twinned,Bolstered=m.Bolstered};
    }
    internal static void Set(UnitEntityData unit,string id,PsionicCastOptions c) {
        if(unit==null||id==null||c.MetaCount>PsionM4Metapsionics.Capacity(unit))return;
        Books.GetOrCreateValue(unit).Powers[id]=c with {Extra=0,MenuOption=0};
    }
    internal static int ExtraCost(UnitEntityData unit,string id)=>Read(unit,id).MetaCost;
    internal static int BonusMl(UnitEntityData unit,string id)=>Read(unit,id).Overchannel;
}
