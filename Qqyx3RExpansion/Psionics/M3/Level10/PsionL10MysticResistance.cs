using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

// The stock SR engine has untyped numeric additive entries, unlike the normal
// ModifiableValue descriptor system. Represent all Mystic SR enhancements as one
// native bonus, equal to the strongest active Mystic source (never their sum).
// The original published PsionL10AdditiveResistance remains unchanged.
[TypeId("b6d57dd567874fe4b177b4d0ba142794")]
public sealed class PsionL10MysticResistance : UnitFactComponentDelegate {
    public override void OnTurnOn() => Attach();
    public override void OnPostLoad() {
        if(Fact is Buff { Active:true,IsSuppressed:false }) Attach();
        else Owner.Get<QqyxMysticSpellResistancePart>()?.Withdraw(Fact.UniqueId);
    }
    private void Attach() {
        int value=Fact.MaybeContext?[AbilitySharedValue.StatBonus]??0;
        if(value>0)Owner.Ensure<QqyxMysticSpellResistancePart>().Contribute(Fact.UniqueId,value);
    }
    public override void OnTurnOff() => Owner.Get<QqyxMysticSpellResistancePart>()?.Withdraw(Fact.UniqueId);
}

// Source ids are buff Fact ids, so replacing/recasting one instance cannot clear a
// different source. The native 0-SR sentinel keeps its part alive if other SR expires.
[TypeId("56d5df143ff14326b5139462fdf670db")]
public sealed class QqyxMysticSpellResistancePart : UnitPart {
    [JsonProperty] private Dictionary<string,int> sources=new(StringComparer.Ordinal);
    [JsonProperty] private int? holder, bonus;
    [JsonProperty] private string holderFact;
    internal int Highest => sources.Count==0?0:sources.Values.Max();
    internal void Contribute(string factId,int value) {
        if(string.IsNullOrEmpty(factId)||value<=0)return;
        sources[factId]=value;
        Refresh();
    }
    internal void Withdraw(string factId) {
        if(sources.Remove(factId))Refresh();
    }
    public override void OnPostLoad() {
        sources??=new Dictionary<string,int>(StringComparer.Ordinal);
        // Only real buff facts can survive a load as a Mystic SR source. The buff's
        // own post-load lifecycle then reattaches an active source idempotently.
        foreach(var key in sources.Keys.Where(id=>!Owner.Buffs.RawFacts.Any(b=>b.UniqueId==id)).ToArray())
            sources.Remove(key);
        Refresh();
    }
    private bool OwnsHolder(UnitPartSpellResistance sr) =>
        sr!=null && holder is { } id && sr.SRs.Any(v=>v.Id==id && v.FactId==holderFact && v.Value==0);
    private void Refresh() {
        var sr=Owner.Get<UnitPartSpellResistance>();
        bool own=OwnsHolder(sr);
        if(Highest<=0) {
            // Verify the sentinel before touching a numeric id. A native part can have
            // been removed/recreated, in which case its old ids may belong to others.
            if(own) {
                if(bonus is { } b)sr.RemoveBonus(b);
                sr.Remove(holder.Value);
            }
            holder=bonus=null;holderFact=null;
            return;
        }
        sr??=Owner.Ensure<UnitPartSpellResistance>();
        string anchor=sources.Keys.OrderBy(x=>x,StringComparer.Ordinal).First();
        if(!own || anchor!=holderFact) {
            int newHolder=sr.AddResistance(0,anchor,null,null,null);
            if(own && holder is { } h)sr.Remove(h);
            else bonus=null;
            holder=newHolder;holderFact=anchor;
        }
        if(bonus is { } current && sr.Bonuses.TryGetValue(current,out int value) && value==Highest)return;
        if(bonus is { } old)sr.RemoveBonus(old);
        bonus=sr.SetBonus(Highest);
    }
}
