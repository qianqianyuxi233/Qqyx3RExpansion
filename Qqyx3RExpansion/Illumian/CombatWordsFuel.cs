using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;
namespace Qqyx3RExpansion.Illumian;

// A quote owns one exact source. Menu enumeration never charges or reserves anything. Spend
// rechecks at commit and fails closed if the original resource, owner, slot or balance changed.
internal sealed class WordPayment {
    internal readonly string Label;
    readonly Func<bool> take;readonly Action restore;bool paid;
    internal WordPayment(string label,Func<bool> spend,Action refund){Label=label;take=spend;restore=refund;}
    internal bool Spend()=>!paid&&(paid=take());
    internal void Refund(){if(!paid)return;paid=false;restore();}
}
public sealed class IllumianBookPreference:UnitPart{[JsonProperty]public string SourceGuid;}
internal static partial class IllumianCombat {
    static readonly SpellDescriptor Positive=SpellDescriptor.ChannelPositiveHeal|SpellDescriptor.ChannelPositiveHarm;
    static readonly SpellDescriptor Negative=SpellDescriptor.ChannelNegativeHeal|SpellDescriptor.ChannelNegativeHarm;
    internal static IEnumerable<AbilityData> Channels(UnitEntityData u){
        var seen=new HashSet<BlueprintGuid>();
        IEnumerable<AbilityData> Visit(AbilityData a){
            if(a==null||!seen.Add(a.Blueprint.AssetGuid))yield break;
            if(!a.Blueprint.HasVariants){yield return a;yield break;}
            if(a.AbilityVariants==null)yield break;
            foreach(var child in a.AbilityVariants.Variants)if(child!=null)foreach(var d in Visit(new AbilityData(a,child)))yield return d;
        }
        foreach(var fact in u.Descriptor.Abilities.RawFacts)if(fact is {IsActive:true,SourceItem:null} &&
            fact.Data!=null&&!fact.Data.TemporarilyDisabled)foreach(var a in Visit(fact.Data))yield return a;
    }
    internal static WordPayment TryQuote(UnitEntityData u,CombatWord w,int level){
        if(u?.Descriptor==null)return null;
        if(!IsChannel(w))return SlotQuote(u,level);
        var mask=w==CombatWord.Cure?Positive:w==CombatWord.Inflict?Negative:Positive|Negative;
        foreach(var a in Channels(u).Where(a=>a.Blueprint.Type is AbilityType.Supernatural or AbilityType.Special &&
            (a.Blueprint.SpellDescriptor&mask)!=0 && a.ResourceLogic?.IsSpendResource==true && a.ResourceCost>0)
            .OrderBy(a=>a.ResourceCost).ThenBy(a=>a.Blueprint.AssetGuid.ToString(),StringComparer.Ordinal)){
            var r=a.RequiredResource as BlueprintAbilityResource;var n=a.ResourceCost;
            if(r==null||!u.Resources.ContainsResource(r)||u.Resources.GetResourceAmount(r)<n)continue;
            return new WordPayment(a.Name,()=>{
                if(!u.Resources.ContainsResource(r)||u.Resources.GetResourceAmount(r)<n)return false;
                u.Resources.Spend(r,n);return true;
            },()=>u.Resources.Restore(r,n));
        }
        return null;
    }
    static IEnumerable<Spellbook> Books(UnitEntityData u)=>u.Descriptor.Spellbooks.Where(b=>b?.Blueprint!=null&&
        !b.Blueprint.IsAlchemist&&b.Blueprint.GetComponent<MagicHackSpellbookComponent>()==null&&ReferenceEquals(u.Descriptor.GetSpellbook(b.Blueprint),b)&&b.Blueprint.SpellsPerDay!=null&&b.MaxSpellLevel>0)
        .OrderBy(b=>b.Blueprint.AssetGuid.ToString(),StringComparer.Ordinal);
    internal static string Preference(UnitEntityData u){
        var guid=u?.Get<IllumianBookPreference>()?.SourceGuid;
        return (guid==null?null:Books(u).FirstOrDefault(b=>b.Blueprint.AssetGuid.ToString()==guid)?.Blueprint.DisplayName)
            ??IllumianRace.L("Combat.Auto","Automatic","自动").ToString();
    }
    internal static void NextBook(UnitEntityData u){
        if(u==null)return;var part=u.Ensure<IllumianBookPreference>();var ids=Books(u).Select(b=>b.Blueprint.AssetGuid.ToString()).ToList();
        int i=part.SourceGuid==null?-1:ids.IndexOf(part.SourceGuid);
        part.SourceGuid=i+1<ids.Count?ids[i+1]:null;
    }
    // Blank slots after rest are Available=true even though SpellShell is null. Forgetting
    // a prepared spell flags it unavailable. ReservedSlot allows the shared reservation
    // ledger to veto; a unit has only one illumian word, so this is normally disjoint.
    internal static Func<Spellbook,SpellSlot,bool> ReservedSlot {get;set;}
    internal static Func<Spellbook,SpellSlot,bool> EligibleRestedSlot {get;set;}
    internal static bool EmptyCommon(SpellSlot s,int level)=>s!=null&&s.SpellLevel==level&&s.Type==SpellSlotType.Common&&
        s.Available&&s.SpellShell==null&&!s.IsOpposition&&(s.LinkedSlots==null||s.LinkedSlots.Length==0);
    internal static WordPayment SlotQuote(UnitEntityData u,int level){
        if(level<1||level>10)return null;
        var preferred=u.Get<IllumianBookPreference>()?.SourceGuid;
        foreach(var book in Books(u)){
            if(preferred!=null&&book.Blueprint.AssetGuid.ToString()!=preferred)continue;
            if(level>book.MaxSpellLevel || !book.IsStandaloneMythic && !book.HasEnoughCastingStat(level) ||
                book.m_MaxSpellLevel.HasValue&&level>=book.m_MaxSpellLevel.Value)continue;
            string label=book.Blueprint.DisplayName;
            if(book.Blueprint.Spontaneous){
                if(book.GetSpontaneousSlots(level)<=0)continue;
                // Hybrid Arcanist uses the native pooled expenditure, never its memorization grid.
                return new WordPayment(label,()=>{
                    if(book.GetSpontaneousSlots(level)<1||!u.Descriptor.Spellbooks.Contains(book))return false;
                    book.m_SpontaneousSlots[level]--;return true;
                },()=>book.RestoreSpontaneousSlots(level,1));
            }
            // Rest sets Available=true on actual empty slots. Newly forgotten slots and spent
            // empties are unavailable. Exclude specialist, domain, opposition and linked slots.
            if(!book.Blueprint.MemorizeSpells)continue;
            bool Eligible(SpellSlot s)=>EmptyCommon(s,level)&&

                (EligibleRestedSlot?.Invoke(book,s)??true)&&!(ReservedSlot?.Invoke(book,s)??false);
            var slot=book.GetMemorizedSpellSlots(level)?.FirstOrDefault(Eligible);
            if(slot!=null)return new WordPayment(label,()=>{
                if(!Eligible(slot)||!u.Descriptor.Spellbooks.Contains(book)||!book.GetMemorizedSpellSlots(level).Contains(slot))return false;
                slot.Spend();return true;
            },()=>slot.Available=true);
        }
        return null;
    }
    internal static readonly HashSet<BlueprintAbility> BookPickers=new();
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.Name),MethodType.Getter)]
    static class Caption {
        static void Postfix(AbilityData __instance,ref string __result){
            if(__instance?.Blueprint is not {} b||!BookPickers.Contains(b)||__instance.Caster?.Unit is not {} u)return;
            __result+=" · "+Preference(u);
        }
    }
}
[TypeId("565f121f37a34101b68ddc8cdcb0a22e")]
public sealed class IllumianSelectBook:ContextAction{
    public override string GetCaption()=>"Select preferred spellbook";
    public override void RunAction()=>IllumianCombat.NextBook(Context?.MaybeCaster);
}

