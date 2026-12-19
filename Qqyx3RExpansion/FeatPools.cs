using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Selection;

namespace Qqyx3RExpansion;

/// <summary>
/// Keep FeatureGroup for categorization, but never combine BlueprintCore automatic
/// inclusion and these explicit registrations. Authors must call SkipAddToSelections
/// on each new feat/selection sent here (including through a saved roster).
/// </summary>
internal static class FeatPools {
    private const string Basic = "247a4068296e8be42890143f451b4b45";
    private const string Wizard = "8c3102c2ff3b69444b139a98521a4899";
    private const string Fighter = "41c8486641f7d6d4283ca9dae4147a9f";
    private const string Mythic = "9ee0f6745f555484299b0a1563b99d81";
    private const string MythicAbility = "ba0e5a900b775be4a99702f1ed08914d";
    private static readonly Dictionary<string, HashSet<BlueprintGuid>> Registered = new(StringComparer.Ordinal);

    internal static void AddToBasicFeats(params Blueprint<BlueprintFeatureReference>[] feats)=>Add(Basic,feats);
    internal static void AddToWizardFeats(params Blueprint<BlueprintFeatureReference>[] feats)=>Add(Wizard,feats);
    internal static void AddToFighterFeats(params Blueprint<BlueprintFeatureReference>[] feats)=>Add(Fighter,feats);
    internal static void AddToMythicFeats(params Blueprint<BlueprintFeatureReference>[] feats)=>Add(Mythic,feats);

    internal static void AddToMythicAbilities(params Blueprint<BlueprintFeatureReference>[] feats)=>Add(MythicAbility,feats);

    private static void Add(string id,Blueprint<BlueprintFeatureReference>[] feats) {
        if(feats==null || feats.Length==0) return;
        if(!Registered.TryGetValue(id,out var owned)) Registered.Add(id,owned=new());
        var selection=BlueprintTool.Get<BlueprintFeatureSelection>(id);
        var existing=new HashSet<BlueprintGuid>((selection.m_AllFeatures??Array.Empty<BlueprintFeatureReference>())
            .Where(r=>r!=null).Select(r=>r.deserializedGuid));
        var fresh=feats.Where(f=>f?.Reference!=null && !owned.Contains(f.Reference.deserializedGuid) &&
            existing.Add(f.Reference.deserializedGuid)).ToArray();
        if(fresh.Length>0) FeatureSelectionConfigurator.For(BlueprintTool.GetRef<BlueprintFeatureSelectionReference>(id))
            .AddToAllFeatures(fresh).Configure();
        foreach(var feat in feats) if(feat?.Reference is { } reference) owned.Add(reference.deserializedGuid);
    }

    // Run after delayed BlueprintCore work and before taking the drawback-pool snapshot.
    // Only guard our explicit members, and preserve the first slot and all other mods' entries.
    internal static void Audit() {
        foreach(var pair in Registered) {
            var pool=BlueprintTool.Get<BlueprintFeatureSelection>(pair.Key);
            var old=pool?.m_AllFeatures;
            if(old==null) continue;
            var seen=new HashSet<BlueprintGuid>();
            var filtered=old.Where(r=>r==null || !pair.Value.Contains(r.deserializedGuid) || seen.Add(r.deserializedGuid)).ToArray();
            int duplicates=old.Length-filtered.Length;
            if(duplicates>0) pool.m_AllFeatures=filtered;
            Main.Log?.Log($"[FeatPools] {pool.name}: {seen.Count}/{pair.Value.Count} explicit feats, removed {duplicates} duplicate entries.");
        }
    }
}
