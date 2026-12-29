using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Rest;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Illumian;
[TypeId("9367db9dcc12480693ac0e05c0192dd8")]
public sealed class IllumianSlots : UnitPart,IUnitPartSurviveRespec {
    [JsonProperty] public int Used;
    [JsonProperty] public Dictionary<string,long> Epoch=new();
    [JsonProperty] public HashSet<string> Open=new();
    [JsonProperty] public Dictionary<string,int> Plan=new(), Locks=new();
    public bool ShouldSurviveRespec=>true;
    public void CopyAfterRespec(UnitEntityData toUnit){var d=toUnit.Ensure<IllumianSlots>();d.Used=Math.Max(d.Used,Used);
        // No proof that the rebuilt book still has the original slots: keep daily use only.
        d.Plan.Clear();d.Locks.Clear();d.Epoch.Clear();d.Open.Clear();}
    internal void ForgetBook(string id,bool plan){
        string pre=id+"/";Open.RemoveWhere(k=>k.StartsWith(pre,StringComparison.Ordinal));
        foreach(var k in Locks.Keys.Where(k=>k.StartsWith(pre,StringComparison.Ordinal)).ToArray())Locks.Remove(k);
        if(plan)foreach(var k in Plan.Keys.Where(k=>k.StartsWith(pre,StringComparison.Ordinal)).ToArray())Plan.Remove(k);
    }
}
internal static partial class IllumianRace {
    static partial void ConfigureSlotWords(){
        IllumianCombat.ReservedSlot=IllumianSlotLedger.IsLocked;
        IllumianCombat.EligibleRestedSlot=IllumianSlotLedger.IsEligible;
    }
}
internal static class IllumianSlotLedger {
    internal static int Mode(UnitEntityData u)=>IllumianRace.HasWord(u,Rune.Naen,Rune.Aesh)?6:
        IllumianRace.HasWord(u,Rune.Naen,Rune.Krau)?8:IllumianRace.HasWord(u,Rune.Uur,Rune.Naen)?11:
        IllumianRace.HasWord(u,Rune.Vaul,Rune.Naen)?14:0;
    internal static bool Real(Spellbook b)=>b?.Owner?.Unit!=null&&b.Blueprint!=null&&!b.Blueprint.IsAlchemist&&
        b.Blueprint.GetComponent<MagicHackSpellbookComponent>()==null&&b.Owner.Get<Kingmaker.UnitLogic.Parts.UnitPartForbiddenSpellbooks>()?.IsForbidden(b.Blueprint)!=true&&b.Blueprint.SpellsPerDay!=null&&
        b.Owner.Spellbooks.Any(x=>ReferenceEquals(x,b))&&ReferenceEquals(b.Owner.GetSpellbook(b.Blueprint),b);
    internal static bool ValidLevel(Spellbook b,int l)=>Real(b)&&l>=1&&l<=10&&l<=b.MaxSpellLevel&&
        (!b.m_MaxSpellLevel.HasValue||l<b.m_MaxSpellLevel.Value)&&(b.IsStandaloneMythic||b.HasEnoughCastingStat(l));
    internal static string Book(Spellbook b)=>b.Blueprint.AssetGuid.ToString();
    internal static string Key(Spellbook b,SpellSlot s)=>Book(b)+"/"+s.SpellLevel+"/"+(int)s.Type+"/"+s.Index;
    internal static bool Grid(Spellbook b)=>Real(b)&&b.Blueprint.MemorizeSpells&&!b.Blueprint.Spontaneous&&!b.Blueprint.IsArcanist;
    internal static bool Blank(Spellbook b,SpellSlot s)=>s!=null&&Grid(b)&&ValidLevel(b,s.SpellLevel)&&s.Type==SpellSlotType.Common&&
        s.SpellShell==null&&!s.IsOpposition&&(s.LinkedSlots==null||s.LinkedSlots.Length==0)&&s.Index>=0&&s.Index<b.CalcSlotsLimit(s.SpellLevel,s.Type)&&
        b.GetMemorizedSpellSlots(s.SpellLevel).Where(x=>x.Type==s.Type&&x.Index==s.Index).SequenceEqual(new[]{s});
    internal static bool IsEligible(Spellbook b,SpellSlot s)=>Blank(b,s)&&s.Available&&b.Owner.Unit.Get<IllumianSlots>()?.Open.Contains(Key(b,s))==true;
    internal static bool IsLocked(Spellbook b,SpellSlot s)=>b?.Owner?.Unit?.Get<IllumianSlots>() is {} d&&s!=null&&d.Locks.ContainsKey(Key(b,s));
    internal static int Lock(Spellbook b,SpellSlot s)=>IsLocked(b,s)?b.Owner.Unit.Get<IllumianSlots>().Locks[Key(b,s)]:0;
    internal static long Epoch(Spellbook b)=>b?.Owner?.Unit?.Get<IllumianSlots>() is {} d&&d.Epoch.TryGetValue(Book(b),out var e)?e:-1;
    internal static bool CanPlan(Spellbook b,SpellSlot s,int m){
        if(!Blank(b,s)||!(m==6||m==8||m==11)||Mode(b.Owner.Unit)!=m||b.Owner.Unit.IsInCombat)return false;
        var p=b.Owner.Unit.Get<IllumianSlots>()?.Plan;if(p==null)return m!=11||s.SpellLevel<=2;
        if(p.ContainsKey(Key(b,s)))return true;
        return m==11?s.SpellLevel<=2&&!p.Values.Contains(11):
            p.Values.Count(v=>v==m)<2&&(m!=8||!p.Any(k=>k.Value==8&&k.Key.Split('/')[1]==s.SpellLevel.ToString()));
    }
    internal static bool Toggle(Spellbook b,SpellSlot s){
        int m=Mode(b.Owner.Unit);if(!CanPlan(b,s,m))return false;
        var p=b.Owner.Unit.Ensure<IllumianSlots>().Plan;var k=Key(b,s);if(!p.Remove(k))p[k]=m;return true;
    }
    [ThreadStatic]static UnitDescriptor resting;
    internal static bool Restoring(Spellbook b)=>resting!=null&&ReferenceEquals(resting,b.Owner);
    [HarmonyPatch(typeof(RestController),nameof(RestController.ApplyRest),new[]{typeof(UnitDescriptor)})]
    static class Recovery {
        static void Prefix(UnitDescriptor unit,out UnitDescriptor __state){__state=resting;resting=unit;}
        static void Postfix(UnitDescriptor unit){if(unit.CanRestoreResourcesOnRest()&&unit.Unit.Get<IllumianSlots>() is {} d)d.Used=0;}
        static Exception Finalizer(Exception __exception,UnitDescriptor __state){resting=__state;return __exception;}
    }
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.Rest))]
    static class RecoverBook {
        static void Postfix(Spellbook __instance){var b=__instance;var u=b.Owner?.Unit;
            if(!Restoring(b)||!Real(b)||IllumianRace.Race==null||u.Descriptor.Progression.Race!=IllumianRace.Race)return;
            var d=u.Ensure<IllumianSlots>();string id=Book(b);d.Epoch.TryGetValue(id,out var e);d.Epoch[id]=e+1;d.ForgetBook(id,false);
            if(!Grid(b))return;int m=Mode(u);
            for(int l=1;l<=Math.Min(10,b.MaxSpellLevel);l++)foreach(var s in b.GetMemorizedSpellSlots(l)){
                if(!Blank(b,s)||!s.Available)continue;string k=Key(b,s);d.Open.Add(k);
                if(d.Plan.TryGetValue(k,out var planned)&&planned==m)d.Locks[k]=m;
            }
            foreach(var k in d.Plan.Keys.Where(k=>k.StartsWith(id+"/",StringComparison.Ordinal)).ToArray())d.Plan.Remove(k);
        }
    }
    [HarmonyPatch(typeof(UnitDescriptor),nameof(UnitDescriptor.DeleteSpellbook))]
    static class DropBook {static void Prefix(UnitDescriptor __instance,BlueprintSpellbook spellbook){if(spellbook==null)return;
        var d=__instance.Unit.Get<IllumianSlots>();var id=spellbook.AssetGuid.ToString();d?.ForgetBook(id,true);if(d!=null)d.Epoch.Remove(id);}}
    [HarmonyPatch(typeof(SpellSlot),nameof(SpellSlot.SpellShell),MethodType.Setter)]
    static class MarkFilled {static void Prefix(SpellSlot __instance,AbilityData value){var b=__instance.m_Spellbook;
        if(value==null||b?.Owner?.Unit?.Get<IllumianSlots>() is not {} d)return;
        var key=Key(b,__instance);d.Open.Remove(key);d.Plan.Remove(key);d.Locks.Remove(key);}}
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.GetMemorizeSlots))]
    static class Guard {static bool Prefix(Spellbook __instance,ref List<SpellSlot> spells,SpellSlot slot,ref SpellSlot[] __result){
        if(__instance.Owner?.Unit?.Get<IllumianSlots>()?.Locks.Count is not >0)return true;
        if(slot!=null&&(IsLocked(__instance,slot)||slot.LinkedSlots?.Any(s=>IsLocked(__instance,s))==true)){__result=null;return false;}
        spells=spells.Where(s=>!IsLocked(__instance,s)).ToList();return true;}}
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.SwapSlots))]
    static class GuardSwap {static bool Prefix(Spellbook __instance,SpellSlot s1,SpellSlot s2)=>!IsLocked(__instance,s1)&&!IsLocked(__instance,s2);
        static void Postfix(Spellbook __instance,SpellSlot s1,SpellSlot s2){var d=__instance.Owner?.Unit?.Get<IllumianSlots>();if(d==null)return;foreach(var s in new[]{s1,s2})if(s?.SpellShell!=null){var k=Key(__instance,s);d.Open.Remove(k);d.Plan.Remove(k);}}}
    internal static IEnumerable<int> Effective(UnitEntityData u,int mode){
        if(Mode(u)!=mode||u.Get<IllumianSlots>() is not {} d||d.Locks.Count==0)yield break;
        // Only lock records, not an all-spells scan on each attack. Require actual current visible slot.
        foreach(var b in u.Descriptor.Spellbooks.Where(Grid))foreach(var kv in d.Locks){
            if(kv.Value!=mode||!kv.Key.StartsWith(Book(b)+"/",StringComparison.Ordinal))continue;
            var a=kv.Key.Split('/');if(a.Length!=4||!int.TryParse(a[1],out int l)||!ValidLevel(b,l))continue;
            if(b.GetMemorizedSpellSlots(l).Any(s=>Key(b,s)==kv.Key&&IsEligible(b,s)))yield return l;
        }
    }
}