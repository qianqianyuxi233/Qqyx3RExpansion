using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>One original ink drawing per stable move key, shared by every career and equipment variant.</summary>
internal static class NineSwordsArt {
    private static readonly Dictionary<string,Sprite> Art = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string,Sprite> Badges = new(StringComparer.OrdinalIgnoreCase);

    internal static Sprite Get(string key)=>Load("NineSwordsInk",key,Art);
    internal static Sprite Badge(string key)=>Load("NineSwordsBadges",key,Badges);

    private static Sprite Load(string folder,string key,Dictionary<string,Sprite> cache) {
        if(string.IsNullOrEmpty(key))return null;
        if(cache.TryGetValue(key,out var icon))return icon;
        icon=IconLoader.Load(folder+"/"+key.ToLowerInvariant()+".png");
        if(icon!=null) {
            icon.name=folder+"/"+key;
            icon.texture.name=icon.name;
            icon.texture.wrapMode=TextureWrapMode.Clamp;
        }
        cache.Add(key,icon);
        return icon;
    }
}