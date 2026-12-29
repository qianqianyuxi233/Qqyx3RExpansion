using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.DLC;
using Kingmaker.UI.MVVM._VM.ServiceWindows.Inventory;
using Kingmaker.UI.MVVM._VM.ServiceWindows.Spellbook;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace Qqyx3RExpansion;

/// <summary>Extension for public divine sources that do not have a registered playable class/book.
/// Call on Unity's game thread. Keys must be unique to the provider, e.g. "my.mod:book".
/// Registration takes effect on the next safe boundary, never mid-character-creation.</summary>
public static class ArchivistDivineSources {
    public enum Kind { Divine, Domain, Mythic }
    internal sealed class Entry {
        internal Kind Category; internal BlueprintSpellList List;
        internal BlueprintAbilityReference Spell; internal int Level; internal Func<bool> Available;
    }
    internal static readonly Dictionary<string,Entry> Entries=new(StringComparer.Ordinal);
    private static void Set(string key, Entry entry) {
        if(string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Use a namespaced source key.",nameof(key));
        if(!Enum.IsDefined(typeof(Kind),entry.Category))throw new ArgumentOutOfRangeException(nameof(entry.Category));
        Entries[key]=entry;
    }
    public static void RegisterList(string key, BlueprintSpellList list, Kind kind=Kind.Divine, Func<bool> available=null) {
        if(list==null) throw new ArgumentNullException(nameof(list));
        Set(key,new Entry{List=list,Category=kind,Available=available});
    }
    public static void RegisterSpell(string key,BlueprintAbility spell,int spellLevel,Kind kind=Kind.Divine,Func<bool> available=null) {
        if(spell==null)throw new ArgumentNullException(nameof(spell));
        if(spellLevel<0||spellLevel>9)throw new ArgumentOutOfRangeException(nameof(spellLevel));
        Set(key,new Entry{Spell=spell.ToReference<BlueprintAbilityReference>(),Level=spellLevel,Category=kind,Available=available});
    }
    public static bool Unregister(string key)=>key!=null && Entries.Remove(key);
    /// <summary>Explicit ranges/registrations are still subject to the relevant settings. Safe from load/GUI callbacks:
    /// only marks dirty; this will not mutate an active selection or an inventory/filter callback.</summary>
    public static void NotifyChanged()=>ArchivistDivineCatalog.MarkDirty();
    /// <summary>Diagnostic for one GUID; source and its authored ring, not character-known spells.</summary>
    public static string[] DescribeSources(BlueprintGuid spell)=>ArchivistDivineCatalog.Describe(spell);
}

internal static class ArchivistDivineCatalog {
    internal static readonly BlueprintGuid OwnList=BlueprintGuid.Parse(Archivist.SpellListGuid);
    internal static readonly BlueprintGuid OwnBook=BlueprintGuid.Parse(Archivist.SpellbookGuid);
    internal static readonly BlueprintGuid OwnClass=BlueprintGuid.Parse(Archivist.ClassGuid);
    private static readonly BlueprintGuid[] Domains=Archivist.DomainSpellListGuids.Select(BlueprintGuid.Parse).ToArray();
    private static readonly BlueprintGuid[] Mythics=Archivist.MythicDivineSpellListGuids.Select(BlueprintGuid.Parse).ToArray();
    private static readonly HashSet<BlueprintGuid> DomainIds=new(Domains), MythicIds=new(Mythics);
    private static readonly FieldInfo MaxCache=AccessTools.Field(typeof(BlueprintSpellList),"m_MaxLevel") ??
        throw new MissingFieldException(typeof(BlueprintSpellList).FullName,"m_MaxLevel");
    // A null replacement reference inherits the class book. An explicitly assigned but unresolved
    // reference must NOT inherit it, particularly on a changed-caster-type archetype.
    private static readonly AccessTools.FieldRef<BlueprintArchetype,BlueprintSpellbookReference> Replacement=
        AccessTools.FieldRefAccess<BlueprintArchetype,BlueprintSpellbookReference>("m_ReplaceSpellbook");
    private static readonly Action<BlueprintReferenceBase,SimpleBlueprint> PrimeReference=
        AccessTools.MethodDelegate<Action<BlueprintReferenceBase,SimpleBlueprint>>(AccessTools.PropertySetter(typeof(BlueprintReferenceBase),"Cached"));
    private static BlueprintAbilityReference StableRef(BlueprintAbility spell) {
        var r=spell.ToReference<BlueprintAbilityReference>();PrimeReference(r,spell);return r;
    }
    private static readonly HashSet<string> Warnings=new(StringComparer.Ordinal);
    internal static void Warn(string key,string message) { if(Warnings.Add(key))Main.Log?.Warning("[卷宗学者] "+message); }
    private static bool busy, dirty=true;
    private static BlueprintSpellList target;
    private static readonly Snapshot State=new();
    internal static void Bind(BlueprintSpellList list) {
        target=list; State.Reset(); dirty=true; list.SpellsByLevel=Rows();
    }
    internal static void MarkDirty()=>dirty=true;
    internal static string[] Describe(BlueprintGuid spell)=>State.Describe(spell);
    internal static SpellLevelList[] Rows() {
        var result=new SpellLevelList[10];for(int i=0;i<10;++i)result[i]=new SpellLevelList(i);return result;
    }
    internal static void Boundary(string label) {
        if(target==null||busy)return;
        try {
            if(Game.Instance?.LevelUpController!=null)return; // freeze a live selection
            var root=BlueprintRoot.Instance?.Progression;
            if(root==null||root.CharacterClasses.Length==0)return;
            busy=true;
            bool domains=Main.ModSettings?.AllowDomainSpells??true,mythic=Main.ModSettings?.AllowMythicDivineSpells??false;
            var watch=Stopwatch.StartNew();
            bool changed=State.Refresh(target,root,domains,mythic,id=>ResourcesLibrary.TryGetBlueprint<BlueprintSpellList>(id),
#if QQYX_3R_112
                Anyspell.OrdinarySpell,Anyspell.GreaterSpell,
#else
                null,null,
#endif
                dirty);
            if(changed) Main.Log?.Log($"[卷宗学者] {label}: {State.SourceCount} 张来源表，{State.SpellCount} 种可学法术，{watch.Elapsed.TotalMilliseconds:F1} ms；未改动角色祈祷书");
            if(State.Ready)dirty=false;
        } catch(Exception e) { Warn(e.GetType().FullName+e.Message,"法表保留上一份快照，下次交互重试："+e.Message); }
        finally {busy=false;}
    }
    // No Tick/Update, CanCopy, GetLevel, spell-button, or per-tooltip scans.
    [HarmonyPatch(typeof(StartGameLoader),nameof(StartGameLoader.LoadPackTOC))]
    private static class AfterCache { [HarmonyPostfix,HarmonyPriority(Priority.Last)] static void Postfix()=>Boundary("加载收尾"); }
    [HarmonyPatch(typeof(LevelUpController),nameof(LevelUpController.Start))]
    private static class BeforeLevel { [HarmonyPrefix] static void Prefix()=>Boundary("进入建卡/升级"); }
    [HarmonyPatch(typeof(InventoryVM),MethodType.Constructor,typeof(InventoryType))]
    private static class BeforeInventory { [HarmonyPrefix] static void Prefix()=>Boundary("打开背包"); }
    [HarmonyPatch(typeof(SpellbookVM),"Create")]
    private static class BeforeBook { [HarmonyPrefix] static void Prefix()=>Boundary("打开法术书"); }

    // Exact stamps, not a hash of counts: same-size entry replacements are visible, including
    // changes caused by a different available source or when a previously unresolved ability resolves.
    private readonly struct Atom {
        internal readonly BlueprintGuid Source,Id; internal readonly int Level; internal readonly BlueprintAbility Spell;
        internal Atom(BlueprintGuid source,int level,BlueprintAbilityReference r,BlueprintAbility spell) {
            Source=source;Id=r.Guid;Level=level;Spell=spell;
        }
        internal bool Same(in Atom other)=>Source==other.Source && Id==other.Id && Level==other.Level && ReferenceEquals(Spell,other.Spell);
    }
    internal sealed class Snapshot {
        private List<Atom> old=new(), next=new();
        private readonly Dictionary<BlueprintGuid,BlueprintSpellList> lists=new();
        private readonly Dictionary<BlueprintGuid,bool> allowed=new();
        private readonly HashSet<BlueprintGuid> pets=new();
        private readonly HashSet<BlueprintGuid> validBooks=new();
        private readonly Dictionary<BlueprintGuid,Atom> minimum=new();
        private readonly List<BlueprintGuid> sorted=new();
        private readonly List<KeyValuePair<string,ArchivistDivineSources.Entry>> singles=new();
        private Dictionary<BlueprintGuid,List<BlueprintGuid>> provenance=new(), lastProvenance=new();
        internal int SourceCount{get;private set;} internal int SpellCount{get;private set;}
        internal bool Ready{get;private set;}
        internal void Reset(){old.Clear();next.Clear();lastProvenance.Clear();Ready=false;SpellCount=0;SourceCount=0;}
        internal string[] Describe(BlueprintGuid spell) {
            var result=new List<string>();
            foreach(var a in old) if(a.Id==spell)
                result.Add($"{a.Source}: {a.Level}环"+(lastProvenance.TryGetValue(a.Source,out var bs)?" / 法术书 "+string.Join(",",bs):" / 开关或显式来源"));
            return result.Distinct().ToArray();
        }
        internal bool Refresh(BlueprintSpellList dest,ProgressionRoot root,bool domain,bool mythic,
            Func<BlueprintGuid,BlueprintSpellList> resolve,BlueprintAbility any,BlueprintAbility greater,bool force=false) {
            if(root==null||root.CharacterClasses.Length==0)return false;
            next.Clear();lists.Clear();sorted.Clear();validBooks.Clear();allowed.Clear();pets.Clear();singles.Clear();
            foreach(var kv in provenance)kv.Value.Clear(); // reuse small per-list book arrays
            var pet=root.PetClasses;
            for(int i=0;i<pet.Length;i++)if(pet[i] is {} p)pets.Add(p.AssetGuid);
            void AddList(BlueprintSpellList list,bool explicitMythic=false) {
                if(list==null || list.AssetGuid==OwnList || ReferenceEquals(list,dest) || list.SpellsByLevel==null ||
                    list.IsMythic && !explicitMythic || list.IsDlcRestricted() ||
                    (!domain && DomainIds.Contains(list.AssetGuid)) || (!mythic && MythicIds.Contains(list.AssetGuid)))return;
                // Never unfold filtered lists into their unfiltered superset; reject ours as an ancestor.
                if(list.FilteredList is {} upstream) {
                    var scanned=new HashSet<BlueprintGuid>{list.AssetGuid};
                    for(;upstream!=null;upstream=upstream.FilteredList)
                        if(upstream.AssetGuid==OwnList || !scanned.Add(upstream.AssetGuid))return;
                }
                lists[list.AssetGuid]=list;
            }
            void Route(bool div,bool arc,BlueprintSpellbook book) {
                if(!div||arc||book==null||book.IsArcane||book.IsMythic||book.AssetGuid==OwnBook ||
                    !validBooks.Add(book.AssetGuid) || book.IsDlcRestricted() ||
                    book.GetComponent<IsAlchemistSpellbook>()!=null)return;
                var list=book.SpellList;
                // Explicit mythic tables are never implicit ordinary routes, regardless of IsMythic.
                if(list==null||MythicIds.Contains(list.AssetGuid))return;
                AddList(list);
                if(!lists.ContainsKey(list.AssetGuid))return;
                if(!provenance.TryGetValue(list.AssetGuid,out var books))provenance[list.AssetGuid]=books=new();
                books.Add(book.AssetGuid);
            }
            var classes=root.CharacterClasses;
            for(int ci=0;ci<classes.Length;ci++) {
                var c=classes[ci];
                if(c==null||c.IsMythic||c.HideInUI||c.AssetGuid==OwnClass||pets.Contains(c.AssetGuid)||c.IsDlcRestricted())continue;
                var b=c.Spellbook; Route(c.IsDivineCaster,c.IsArcaneCaster,b);
                var ars=c.Archetypes;
                for(int ai=0;ai<ars.Length;ai++) {
                    var ar=ars[ai]; if(ar==null||ar.RemoveSpellbook||ar.IsDlcRestricted())continue;
                    var rr=Replacement(ar);
                    Route(ar.ChangeCasterType?ar.IsDivineCaster:c.IsDivineCaster,
                        ar.ChangeCasterType?ar.IsArcaneCaster:c.IsArcaneCaster,
                        rr==null||rr.Guid==BlueprintGuid.Empty?b:rr.Get());
                }
            }
            if(lists.Count==0)return false; // never publish a partial startup with no ordinary source
            if(domain) foreach(var id in Domains) AddList(resolve(id));
            if(mythic) foreach(var id in Mythics) AddList(resolve(id),true);
            foreach(var e in ArchivistDivineSources.Entries) {
                var value=e.Value;
                if(value.Category==ArchivistDivineSources.Kind.Domain&&!domain||value.Category==ArchivistDivineSources.Kind.Mythic&&!mythic)continue;
                try {
                    if(value.Available!=null&&!value.Available())continue;
                    if(value.List!=null)AddList(value.List,value.Category==ArchivistDivineSources.Kind.Mythic);
                    else if(value.Spell!=null)singles.Add(e);
                } catch(Exception ex){Warn(e.Key,"忽略不可用的登记来源 "+e.Key+": "+ex.Message);}
            }
            void AddRef(BlueprintGuid source,int rank,BlueprintAbilityReference r) {
                if(r==null||r.Guid==BlueprintGuid.Empty)return;
                BlueprintAbility ability;
                try {ability=r.Get();} catch(Exception e){Warn(r.Guid.ToString(),"忽略未能解析的法术引用 "+r.Guid+": "+e.Message);return;}
                if(ability==null || ability.AssetGuid!=r.Guid || ability.Type!=AbilityType.Spell)return;
                if(!allowed.TryGetValue(r.Guid,out bool owned))allowed[r.Guid]=owned=!ability.IsDlcRestricted();
                if(owned)next.Add(new Atom(source,rank,r,ability));
            }
            sorted.AddRange(lists.Keys);sorted.Sort();
            foreach(var id in sorted) {
                foreach(var row in lists[id].SpellsByLevel) {
                    if(row==null||row.SpellLevel<0||row.SpellLevel>9||row.SpellsRefs==null)continue;
                    var refs=row.SpellsRefs;
                    for(int i=0;i<refs.Count;i++)AddRef(id,row.SpellLevel,refs[i]);
                }
            }
            // An explicit source can carry an ability not otherwise present. Never expand parent or variants.
            foreach(var kv in singles.OrderBy(x=>x.Key,StringComparer.Ordinal))
                AddRef(BlueprintGuid.Empty,kv.Value.Level,kv.Value.Spell);
            if(domain) {
                if(any!=null)AddRef(BlueprintGuid.Empty,3,StableRef(any));
                if(greater!=null)AddRef(BlueprintGuid.Empty,6,StableRef(greater));
            }
            if(next.Count==0)return false;
            bool changed=force || !Ready || next.Count!=old.Count;
            if(!changed)for(int i=0;i<next.Count;i++)if(!next[i].Same(old[i])){changed=true;break;}
            if(changed) {
                minimum.Clear();
                foreach(var a in next)if(!minimum.TryGetValue(a.Id,out var cur)||cur.Level>a.Level)minimum[a.Id]=a;
                var fresh=Rows();sorted.Clear();sorted.AddRange(minimum.Keys);sorted.Sort();
                foreach(var id in sorted){var a=minimum[id];fresh[a.Level].SpellsRefs.Add(StableRef(a.Spell));}
                // All potentially throwing inputs above are evaluated before replacing the live rows.
                MaxCache.SetValue(dest,0);dest.SpellsByLevel=fresh;
                (old,next)=(next,old);SpellCount=minimum.Count;
            }
            (lastProvenance,provenance)=(provenance,lastProvenance);
            SourceCount=lists.Count;Ready=true;return changed;
        }
    }
}

