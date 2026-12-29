using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.EntitySystem.Persistence.JsonUtility;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Spellthief;

internal enum SpellthiefEffectKind { SpellEffect, SpellLikePassive, SupernaturalPassive }

internal sealed record SpellthiefEffectCandidate(SpellthiefEffectKind Kind,string Key,string TargetId,
    string SourceFactId,BlueprintAbility SourceBlueprint,BlueprintUnitFact SourceGrantBlueprint,BlueprintUnitFact EffectBlueprint,
    int? CasterLevel,int? DifficultyClass,int? SpellLevel,AbilityParams OriginalParams,double? RemainingSeconds,bool Permanent,bool IsInnate) {
    internal string Name=>EffectBlueprint.Name;
    internal string SourceName=>SpellthiefEffects.DisplaySource(SourceBlueprint,SourceGrantBlueprint);
    internal Sprite Icon=>EffectBlueprint.Icon;
}

public sealed class SpellthiefEffectTransfer {
    [JsonProperty] public string TransferId {get; internal set;}
    [JsonProperty] internal string Key;
    [JsonProperty] internal UnitReference Victim;
    [JsonProperty] internal string SourceFactId, RecipientFactId, EffectGuid, AbilityGuid, GrantGuid;
    [JsonProperty] internal string DonorName;
    [JsonProperty] internal long ExpiresTicks;
    [JsonProperty] internal int? Cl, Dc, Rank;
    [JsonProperty] internal AbilityParams Params;
    [JsonProperty] internal bool Infinite, Innate;
    [JsonProperty] internal SpellthiefEffectKind EffectKind;
    internal SpellthiefEffectKind Kind=>EffectKind;
    internal bool Permanent=>Infinite;
    internal bool IsInnate=>Innate;
    internal int? CasterLevel=>Cl;
    internal int? DifficultyClass=>Dc;
    internal int? SpellLevel=>Rank;
    internal AbilityParams OriginalParams=>Params?.Clone();
    internal double? RemainingSeconds=>Infinite?null:Math.Max(0,TimeSpan.FromTicks(ExpiresTicks-SpellthiefEffects.Now).TotalSeconds);
    internal BlueprintUnitFact EffectBlueprint=>SpellthiefEffects.Resolve<BlueprintUnitFact>(EffectGuid);
    internal BlueprintAbility SourceBlueprint=>SpellthiefEffects.Resolve<BlueprintAbility>(AbilityGuid);
    internal string Name=>EffectBlueprint?.Name??SpellthiefPanel.L("Unknown effect","未知效果");
    internal BlueprintUnitFact SourceGrantBlueprint=>SpellthiefEffects.Resolve<BlueprintUnitFact>(GrantGuid);
    internal string SourceName=>string.IsNullOrWhiteSpace(DonorName)?SpellthiefEffects.DisplaySource(SourceBlueprint,SourceGrantBlueprint):DonorName+" · "+SpellthiefEffects.DisplaySource(SourceBlueprint,SourceGrantBlueprint);
    internal Sprite Icon=>EffectBlueprint?.Icon;
}

public sealed class UnitPartSpellthiefEffects : UnitPart {
    [JsonProperty] internal List<SpellthiefEffectTransfer> Transfers=new();
    [JsonProperty] internal HashSet<string> Taken=new(StringComparer.Ordinal);
    public override void OnPostLoad()=>SpellthiefEffects.Track(Owner);
}

public sealed class UnitPartSpellthiefEffectSuppression : UnitPart {
    public sealed class Lease {
        [JsonProperty] public string TransferId, SourceFactId, EffectGuid, Key, RecipientFactId;
        [JsonProperty] public UnitReference Thief;
        [JsonProperty] public long ExpiresTicks;
        [JsonProperty] public bool Permanent;
    }
    [JsonProperty] internal List<Lease> Leases=new();
    internal bool Contains(EntityFact fact)=>fact!=null&&Leases.Any(l=>l.SourceFactId==fact.UniqueId);
    public override void OnPostLoad()=>SpellthiefEffects.Track(Owner);
}

internal static class SpellthiefEffects {
    private static readonly HashSet<UnitEntityData> Tracked=new();
    private static float nextTick;
    internal static long Now=>Game.Instance?.TimeController?.GameTime.Ticks??0L;
    internal static void Track(UnitEntityData u){if(u!=null)Tracked.Add(u);}
    internal static T Resolve<T>(string guid) where T:BlueprintScriptableObject {
        if(string.IsNullOrWhiteSpace(guid))return null;
        try{return ResourcesLibrary.TryGetBlueprint<T>(guid);}catch{return null;}
    }
    private static bool IsSuppressed(UnitFact f)=>f?.Owner?.Unit.Get<UnitPartSpellthiefEffectSuppression>()?.Contains(f)==true;
    private static IEnumerable<UnitFact> Facts(UnitEntityData u) =>
        u==null?Enumerable.Empty<UnitFact>():u.Buffs.RawFacts.Cast<UnitFact>().Concat(u.Progression.Features.Enumerable);
    internal static UnitFact Find(UnitEntityData u,string id)=>Facts(u).FirstOrDefault(f=>f.UniqueId==id);
    private static string GuidOf(BlueprintScriptableObject bp)=>bp?.AssetGuid.ToString();
    internal static string DisplaySource(BlueprintAbility ability,BlueprintUnitFact grant) { var source=(BlueprintUnitFact)ability??grant; return !string.IsNullOrWhiteSpace(source?.Name)?source.Name:grant!=null?SpellthiefPanel.L("Inherent magical effect","固有魔法效果"):SpellthiefPanel.L("Unknown source","未知来源"); }

    // Only exact native simple-stat components; no auras, actions, nested facts, resources,
    // conditions, polymorphs, immunity tags, target restrictions or arbitrary custom handlers.
    // Source must independently prove Spell/Sp/Su rather than inference from permanence.
    private static bool Portable(UnitFact fact) {
        var cs=fact.Blueprint.ComponentsArray;
        if(cs==null||cs.Length==0)return false;
        bool found=false;
        foreach(var c in cs) {
            if(c==null)return false;
            if(c.GetType()==typeof(AddStatBonus)) {
                var b=(AddStatBonus)c;
                if(b.Value<=0||b.ScaleByBasicAttackBonus||b.Stat==StatType.HitPoints)return false;
                found=true;
            } else if(c.GetType()==typeof(AddContextStatBonus)) {
                var b=(AddContextStatBonus)c;
                if(b.Value==null||b.Value.ValueType is not (ContextValueType.Simple or ContextValueType.Rank)||b.Stat==StatType.HitPoints)return false;
                if(b.Value.ValueType==ContextValueType.Rank&&!cs.OfType<ContextRankConfig>().Any(r=>r.m_Type==b.Value.ValueRank&&r.m_BaseValueType==ContextRankBaseValueType.CasterLevel))return false;
                found=true;
            } else if(c.GetType()==typeof(ContextRankConfig)) { if(((ContextRankConfig)c).m_BaseValueType!=ContextRankBaseValueType.CasterLevel)return false; } else if(c.GetType()!=typeof(SpellDescriptorComponent) && c.GetType()!=typeof(SpellComponent)) return false;
        }
        // Verify actual effect contributed to source, not just a component's presence.
        return found && StatSnapshot(fact).Length!=0;
    }
    private static bool SafeToTerminate(Buff buff,AbilityExecutionContext cast) {
        // Contact only terminates a real directly dispellable spell instance; it does
        // not copy the buff. Admit non-stat native mechanics, but reject scripted
        // removal/area/owner state that has not been validated for this operation.
        if(cast?.Ability?.Blueprint==null||!buff.IsFromSpell||buff.IsNotDispelable||cast.Params.CasterLevel<=0||cast.Params.SpellLevel<0)return false;
        foreach(var component in buff.Blueprint.ComponentsArray) {
            if(component==null||component.GetType().Assembly!=typeof(Buff).Assembly)return false;
            var n=component.GetType().Name;
            if(component is AddFacts||n.Contains("Area")||n.Contains("Polymorph")||n.Contains("CombatState")||
                n.Contains("AddFactContextActions")||n.Contains("Script")||n.Contains("Cutscene")||n.Contains("Etude")||n.Contains("Activatable"))return false;
        }
        return true;
    }    private static string[] StatSnapshot(UnitFact f) {
        var stats=f.Blueprint.ComponentsArray.Select(c=>c is AddStatBonus a?(StatType?)a.Stat:c is AddContextStatBonus b?b.Stat:null)
            .Where(s=>s.HasValue).Select(s=>s.Value).Distinct();
        return stats.SelectMany(s=>(f.Owner.Stats.GetStat(s)?.Modifiers??Enumerable.Empty<ModifiableValue.Modifier>())
            .Where(m=>ReferenceEquals(m.Source,f)).Select(m=>s+":"+m.ModDescriptor+":"+m.ModValue)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }
    private static bool ValidUnits(UnitEntityData thief,UnitEntityData target)=>thief!=null&&target!=null&&thief!=target &&
        thief.IsInGame&&target.IsInGame&&!thief.State.IsDead&&!target.State.IsDead&&!target.DestroyMark&&(thief.IsEnemy(target)||(target.IsDirectlyControllable&&target.IsAlly(thief)));

    private static (BlueprintUnitFact Blueprint,int Cl)? FindPrebuffGrant(UnitEntityData target,Buff buff) {
        // Native AddFacts used by actual boss prebuffs creates a permanent Buff without
        // SourceAbility, but its exact runtime AppliedFacts list proves which grant owns
        // this instance, and CasterLevel is the explicit authored value.
        if(!buff.IsPermanent||!buff.Blueprint.IsFromSpell||buff.Context==null||buff.Context.SourceAbility!=null)return null;
        var matches=Facts(target).Where(f=>f!=buff&&f.Active).SelectMany(f=>f.SelectComponentsWithRuntime<AddFacts>()
            .Where(c=>c.Component.CasterLevel>0&&c.GetData<AddFactsData>()?.AppliedFacts.Any(x=>ReferenceEquals(x,buff))==true)
            .Select(c=>(Blueprint:f.Blueprint,Cl:c.Component.CasterLevel))).Distinct().ToArray();
        return matches.Length==1&&buff.Context.Params.CasterLevel==matches[0].Cl?matches[0]:null;
    }
    internal static IReadOnlyList<SpellthiefEffectCandidate> Candidates(UnitEntityData thief,UnitEntityData target,int classLevel,bool forAbsorb=false) {
        if(!ValidUnits(thief,target)||classLevel<(forAbsorb?10:2)) return Array.Empty<SpellthiefEffectCandidate>();
        var state=thief.Get<UnitPartSpellthiefEffects>();
        var marked=target.Get<UnitPartSpellthiefEffectSuppression>();
        var result=new List<SpellthiefEffectCandidate>();
        foreach(var f in Facts(target).ToArray()) {
            if(f==null||!f.Active||!f.IsEnabled||f.Hidden||f.SourceItem!=null||marked?.Contains(f)==true)continue;
            var ctx=f.MaybeContext;var ability=ctx?.SourceAbility;
            var prebuff=ability==null&&f is Buff nativeBuff?FindPrebuffGrant(target,nativeBuff):null;
            if((ability==null||string.IsNullOrEmpty(ability.Name))&&prebuff==null)continue;
            // Actual casting execution is evidence for CL. No source execution context
            // means unknown, even if the engine returns default Params CL1/DC11.
            var cast=ctx?.SourceAbilityContext;
            int? cl=cast!=null&&cast.Params.CasterLevel>0?cast.Params.CasterLevel:prebuff?.Cl;
            int? dc=cast!=null&&cast.Params.DC>0?cast.Params.DC:null;
            int? rank=cast!=null&&cast.Params.SpellLevel>=0?cast.Params.SpellLevel:null;
            SpellthiefEffectKind kind;
            bool permanent=false;
            double? remaining=null;
            if(f is Buff buff) {
                if(buff.Blueprint.Harmful||buff.Blueprint.IsHiddenInUI||buff.IsSuppressed||buff.Rank!=1||
                    !string.IsNullOrEmpty(buff.SourceAreaEffectId)||buff.Blueprint.StayOnDeath||buff.Blueprint.RemoveOnRest||buff.Blueprint.RemoveOnResurrect||buff.IsFromSpell&&buff.IsNotDispelable)continue;
                permanent=buff.IsPermanent;
                if(!permanent) {
                    remaining=buff.TimeLeft.TotalSeconds;
                    if(remaining<=0||cl is null||(!forAbsorb&&cl>classLevel+thief.Stats.Charisma.Bonus)||ability.Type is not (AbilityType.Spell or AbilityType.SpellLike)||
                        !buff.IsFromSpell||buff.IsNotDispelable)continue;
                    kind=SpellthiefEffectKind.SpellEffect;
                } else {
                    if(prebuff!=null||ability.Type==AbilityType.Spell) {
                        if(cl==null||(!forAbsorb&&cl>classLevel+thief.Stats.Charisma.Bonus)||(!buff.IsFromSpell&&prebuff==null)||buff.IsNotDispelable||forAbsorb&&prebuff!=null)continue;
                        kind=SpellthiefEffectKind.SpellEffect;
                    } else {
                        if(forAbsorb||ability.Type is not (AbilityType.SpellLike or AbilityType.Supernatural))continue;
                        kind=ability.Type==AbilityType.SpellLike?SpellthiefEffectKind.SpellLikePassive:SpellthiefEffectKind.SupernaturalPassive;
                    }
                }
            } else continue; // No verified original Feature provenance/transfer path in this release.
            if(kind==SpellthiefEffectKind.SpellLikePassive&&classLevel<5||kind==SpellthiefEffectKind.SupernaturalPassive&&classLevel<12)continue;
            // Both buff and passive theft require conservative verified stat portability.
            // Absorb terminates a single independently verified source effect, not arbitrary scripts.
            if(forAbsorb) { if(f is not Buff terminal||!SafeToTerminate(terminal,cast))continue; } else if(!Portable(f))continue;
            string key=target.UniqueId+":"+(GuidOf(ability)??GuidOf(prebuff?.Blueprint))+":"+GuidOf(f.Blueprint);
            if(permanent&&state?.Taken.Contains(key)==true||marked?.Leases.Any(l=>l.Key==key)==true)continue;
            if(!forAbsorb&&thief.HasFact(f.Blueprint))continue;
            result.Add(new(kind,key,target.UniqueId,f.UniqueId,ability,prebuff?.Blueprint,f.Blueprint,cl,dc,rank,cast?.Params.Clone(),remaining,permanent,
                ability?.Type is AbilityType.SpellLike or AbilityType.Supernatural));
        }
        return result.GroupBy(c=>c.Key,StringComparer.Ordinal).Select(g=>g.OrderByDescending(c=>c.RemainingSeconds??double.PositiveInfinity)
            .ThenBy(c=>c.SourceFactId,StringComparer.Ordinal).First()).OrderByDescending(c=>c.CasterLevel??-1)
            .ThenByDescending(c=>c.RemainingSeconds??double.PositiveInfinity).ThenBy(c=>c.Key,StringComparer.Ordinal)
            .ThenBy(c=>c.SourceFactId,StringComparer.Ordinal).ToArray();
    }
    private static SpellthiefEffectCandidate Revalidate(UnitEntityData thief,UnitEntityData target,SpellthiefEffectCandidate expected,int level,bool absorb=false) =>
        expected==null?null:Candidates(thief,target,level,absorb).FirstOrDefault(x=>x.Key==expected.Key&&x.SourceFactId==expected.SourceFactId&&
            x.CasterLevel==expected.CasterLevel&&x.DifficultyClass==expected.DifficultyClass&&x.SpellLevel==expected.SpellLevel&&SameParams(x.OriginalParams,expected.OriginalParams));
    private static bool SameParams(AbilityParams a,AbilityParams b)=>a==null||b==null?a==b:a.SpellSource==b.SpellSource&&a.CasterLevel==b.CasterLevel&&a.DC==b.DC&&a.SpellLevel==b.SpellLevel&&a.Concentration==b.Concentration&&a.Metamagic==b.Metamagic&&a.RankBonus==b.RankBonus;

    internal static bool TrySteal(UnitEntityData thief,UnitEntityData target,SpellthiefEffectCandidate candidate,int classLevel,out string transferId) {
        transferId=null;
        var legal=Revalidate(thief,target,candidate,classLevel);
        if(legal==null)return false;
        var original=Find(target,legal.SourceFactId);
        if(original==null||thief.HasFact(original.Blueprint))return false;
        var stats=StatSnapshot(original);
        UnitFact acquired=null;
        var owner=thief.Ensure<UnitPartSpellthiefEffects>();
        var suppression=target.Ensure<UnitPartSpellthiefEffectSuppression>();
        string token=System.Guid.NewGuid().ToString("N");
        UnitPartSpellthiefEffectSuppression.Lease lease=null;
        try {
            TimeSpan? duration=legal.Permanent?null:TimeSpan.FromSeconds(Math.Min(classLevel*60d,legal.RemainingSeconds.Value));
            if(original is Buff old) {
                acquired=old.Context.SourceAbilityContext is { } sourceCast?thief.Buffs.AddBuff(old.Blueprint,sourceCast,duration):
                    thief.Buffs.AddBuff(old.Blueprint,old.Context.MaybeCaster??target,duration,old.Context.Params.Clone());
                if(acquired is Buff newBuff){newBuff.IsFromSpell=old.IsFromSpell;newBuff.IsNotDispelable=old.IsNotDispelable;}
            } else if(original is Feature feature) acquired=thief.AddFact(feature.Blueprint,feature.MaybeContext) as UnitFact;
            if(acquired==null||!acquired.Active||!stats.SequenceEqual(StatSnapshot(acquired))||
                Find(target,original.UniqueId)!=original||!original.Active||legal.Permanent&&owner.Taken.Contains(legal.Key))throw new InvalidOperationException("transfer changed or model refused");
            long expires=legal.Permanent?long.MaxValue:Math.Min(checked(Now+duration.Value.Ticks),
                Math.Min(((Buff)original).EndTime.Ticks,((Buff)acquired).EndTime.Ticks));
            if(!legal.Permanent&&expires<=Now)throw new InvalidOperationException("expired while transferring");
            lease=new(){TransferId=token,SourceFactId=original.UniqueId,EffectGuid=GuidOf(original.Blueprint),Key=legal.Key,
                Thief=new UnitReference(thief.UniqueId),RecipientFactId=acquired.UniqueId,ExpiresTicks=expires,Permanent=legal.Permanent};
            suppression.Leases.Add(lease);
            Suppress(original);
            if(original.Active || StatSnapshot(original).Length!=0)throw new InvalidOperationException("original fact remained mechanically active");
            owner.Transfers.Add(new(){TransferId=token,Key=legal.Key,Victim=new UnitReference(target.UniqueId),
                SourceFactId=original.UniqueId,RecipientFactId=acquired.UniqueId,EffectGuid=GuidOf(original.Blueprint),AbilityGuid=GuidOf(legal.SourceBlueprint),GrantGuid=GuidOf(legal.SourceGrantBlueprint),
                DonorName=target.CharacterName,ExpiresTicks=expires,Cl=legal.CasterLevel,Dc=legal.DifficultyClass,Rank=legal.SpellLevel,Params=legal.OriginalParams?.Clone(),Infinite=legal.Permanent,Innate=legal.IsInnate,EffectKind=legal.Kind});
            if(legal.Permanent)owner.Taken.Add(legal.Key);
            Track(thief);Track(target);transferId=token;return true;
        } catch(Exception error) {
            owner.Transfers.RemoveAll(x=>x.TransferId==token);
            if(lease!=null){suppression.Leases.Remove(lease);Restore(original);}
            if(acquired!=null&&ReferenceEquals(Find(thief,acquired.UniqueId),acquired))thief.RemoveFact(acquired);
            Main.Log?.Log("[Spellthief] Effect transfer aborted safely: "+error.Message);
            return false;
        }
    }
    // Call only after the caller has reserved capacity and passed the legal contact
    // dispel check. No restoration lease; source actual temporary effect is terminated.
    internal static bool TryTerminateForCredential(UnitEntityData thief,UnitEntityData target,SpellthiefEffectCandidate candidate,int classLevel,out BlueprintAbility source) {
        source=null;
        // Contact's actual class level is rechecked by the calling feature before this interface.
        // Do not silently accept an unqualified spell: the candidate already carries real CL.
        if(candidate?.CasterLevel is not int cl||cl<=0)return false;
        var legal=Revalidate(thief,target,candidate,classLevel,true);
        if(legal==null)return false;
        var buff=Find(target,legal.SourceFactId) as Buff;
        if(buff==null)return false;
        var owner=thief.Ensure<UnitPartSpellthiefEffects>();
        if(legal.Permanent&&owner.Taken.Contains(legal.Key))return false;
        buff.Remove();
        if(Find(target,legal.SourceFactId)!=null)return false;

        source=legal.SourceBlueprint;return true;
    }
    internal static IReadOnlyList<SpellthiefEffectTransfer> Owned(UnitEntityData thief)=>
        thief?.Get<UnitPartSpellthiefEffects>()?.Transfers.Where(t=>Find(thief,t.RecipientFactId) is {Active:true}).ToArray()??Array.Empty<SpellthiefEffectTransfer>();

    private static UnitPartSpellthiefEffectSuppression.Lease RepairDonorLease(UnitEntityData thief,SpellthiefEffectTransfer transfer,UnitFact recipient) {
        var donor=transfer.Victim.Value;
        if(donor==null||!donor.IsInGame||donor.UniqueId!=transfer.Victim.UniqueId)return null;
        if(!transfer.Infinite&&(recipient==null||Now>=transfer.ExpiresTicks))return null;
        var part=donor.Get<UnitPartSpellthiefEffectSuppression>();
        var existing=part?.Leases.FirstOrDefault(l=>l.TransferId==transfer.TransferId&&l.Key==transfer.Key);
        if(existing!=null){transfer.SourceFactId=existing.SourceFactId;return existing;}
        // Historical saves may contain only the recipient's exact ledger because the
        // engine converted its donor to a placeholder. For a finite lease require
        // the same original fact ID and blueprint; never use a new temporary buff.
        var candidate=Find(donor,transfer.SourceFactId);
        if(candidate!=null&&GuidOf(candidate.Blueprint)!=transfer.EffectGuid)candidate=null;
        if(!transfer.Infinite&&(candidate is not Buff b||b.IsPermanent||b.TimeLeft<=TimeSpan.Zero))return null;
        var record=new UnitPartSpellthiefEffectSuppression.Lease {
            TransferId=transfer.TransferId,SourceFactId=transfer.SourceFactId,EffectGuid=transfer.EffectGuid,Key=transfer.Key,
            Thief=new UnitReference(thief.UniqueId),RecipientFactId=transfer.RecipientFactId,
            ExpiresTicks=transfer.ExpiresTicks,Permanent=transfer.Infinite
        };
        if(transfer.Infinite) {
            // Only a source whose actual native source ability or actual AddFacts grant
            // matches the original exact donor key can be re-suppressed. If source is
            // absent, retain the donor tombstone but do not guess a replacement.
            candidate=FindRegrantedPermanent(donor,record);
            if(candidate!=null){record.SourceFactId=candidate.UniqueId;transfer.SourceFactId=candidate.UniqueId;}
        }
        part??=donor.Ensure<UnitPartSpellthiefEffectSuppression>();
        part.Leases.Add(record);
        if(candidate!=null)Suppress(candidate);
        Track(donor);
        Main.Log?.Log("[Spellthief] Repaired exact donor lease "+transfer.TransferId+" donor="+donor.UniqueId+
            " source="+record.SourceFactId+" permanent="+record.Permanent+" matched="+(candidate!=null));
        return record;
    }
    private static UnitFact FindRegrantedPermanent(UnitEntityData victim,UnitPartSpellthiefEffectSuppression.Lease lease) {
        // Exact identity of the original donor, effect blueprint and either the actual
        // source ability or the verified native AddFacts grant. Never scan other units
        // or suppress solely based on a same-named effect.
        if(victim==null||lease==null||!lease.Permanent)return null;
        foreach(var f in Facts(victim)) {
            if(GuidOf(f.Blueprint)!=lease.EffectGuid||f is Buff b&&!b.IsPermanent)continue;
            var ability=f.MaybeContext?.SourceAbility;
            var grant=ability==null&&f is Buff buff?FindPrebuffGrant(victim,buff):null;
            var source=GuidOf(ability)??GuidOf(grant?.Blueprint);
            if(source==null)continue;
            var key=victim.UniqueId+":"+source+":"+GuidOf(f.Blueprint);
            if(key==lease.Key)return f;
        }
        return null;
    }
    private static void Suppress(UnitFact fact) {
        if(fact.Active)fact.Deactivate();
        if(fact is Buff b)b.IsSuppressed=true;
    }
    private static void Restore(UnitFact fact) {
        if(fact==null||IsSuppressed(fact)||fact.Owner==null)return;
        if(fact is Buff b) {
            if(!b.IsPermanent&&b.TimeLeft<=TimeSpan.Zero) {b.Remove();return;}
            b.IsSuppressed=b.Owner.Get<UnitPartBuffSuppress>()?.IsSuppressed(b)==true;
        }
        if(!fact.Active&&fact.IsEnabled)fact.Activate();
    }
    internal static void Tick() {
        if(Game.Instance==null||Game.Instance.IsLoadingSave||Time.realtimeSinceStartup<nextTick)return;
        nextTick=Time.realtimeSinceStartup+0.25f;
        long now=Now;
        foreach(var u in Tracked.ToArray()) {
            if(u==null||u.DestroyMark||u.IsDisposingNow){Tracked.Remove(u);continue;}
            var live=new UnitReference(u.UniqueId).Value; if(live!=null&&!ReferenceEquals(live,u)){Tracked.Remove(u);continue;}
            var held=u.Get<UnitPartSpellthiefEffects>();
            var stolen=u.Get<UnitPartSpellthiefEffectSuppression>();
            if(held!=null)foreach(var t in held.Transfers.ToArray()) {
                var current=Find(u,t.RecipientFactId);
                bool expired=!t.Infinite&&now>=t.ExpiresTicks;
                // Permanent recipient records are durable donor tombstones even if the
                // gained effect was dispelled or removed. Owned() omits missing effects.
                if(t.Infinite){RepairDonorLease(u,t,current);continue;}
                if(current!=null&&!expired){RepairDonorLease(u,t,current);continue;}
                if(current!=null)u.RemoveFact(current);
                held.Transfers.Remove(t);
                var victim=t.Victim.Value;
                var part=victim?.Get<UnitPartSpellthiefEffectSuppression>();
                if(part!=null)foreach(var l in part.Leases.Where(x=>x.TransferId==t.TransferId).ToArray()) {
                    part.Leases.Remove(l);Restore(Find(victim,l.SourceFactId));
                }
                var original=Find(victim,t.SourceFactId);
                if(original!=null&&GuidOf(original.Blueprint)==t.EffectGuid)Restore(original);
            }
            if(stolen!=null)foreach(var l in stolen.Leases.ToArray()) {
                var original=Find(u,l.SourceFactId);
                // A missing recipient entity can be in another area; retain until proven expired.
                var thief=l.Thief.Value;
                bool expired=!l.Permanent&&now>=l.ExpiresTicks;
                bool lost=!l.Permanent&&thief!=null&&thief.IsInGame&&Find(thief,l.RecipientFactId)==null;
                if(expired||lost||!l.Permanent&&original==null) {
                    stolen.Leases.Remove(l);
                    Restore(original);
                    continue;
                }
                if(original==null&&l.Permanent) {
                    original=FindRegrantedPermanent(u,l);
                    if(original==null)continue; // persist the lease even when the original is temporarily absent
                    l.SourceFactId=original.UniqueId;
                    Main.Log?.Log("[Spellthief] Reattached exact permanent donor "+l.TransferId+" donor="+u.UniqueId+" source="+original.UniqueId);
                }
                if(original.Active||original is Buff b&&!b.IsSuppressed)Suppress(original);
            }
            if(held?.Transfers.Count is not >0&&stolen?.Leases.Count is not >0)Tracked.Remove(u);
        }
    }

    // The stock serializer replaces most hostile units with a lightweight placeholder,
    // dropping their facts and parts. Preserve only donors with actual theft leases;
    // normal units keep the original optimization unchanged.
    [HarmonyPatch(typeof(SceneEntitiesStateConverter),"CanBeOptimizedUnit")]
    private static class PersistLeasedDonor {
        static void Postfix(UnitEntityData u,ref bool __result) {
            if(__result&&u!=null&&(u.Get<UnitPartSpellthiefEffectSuppression>()?.Leases.Any(l=>l.Permanent||l.ExpiresTicks>Now)==true||
                SpellthiefStats.HasActiveDonorLoss(u)||SpellthiefCasting.HasActiveDonorState(u)))__result=false;
        }
    }
    // Scope engine activation/re-evaluation to exact source fact IDs, including save reload.
    [HarmonyPatch(typeof(Buff),nameof(Buff.IsEnabled),MethodType.Getter)]
    private static class BuffEnabled {
        static void Postfix(Buff __instance,ref bool __result){if(__result&&IsSuppressed(__instance))__result=false;}
    }
    [HarmonyPatch(typeof(Feature),nameof(Feature.IsEnabled),MethodType.Getter)]
    private static class FeatureEnabled {
        static void Postfix(Feature __instance,ref bool __result){if(__result&&IsSuppressed(__instance))__result=false;}
    }
    [HarmonyPatch(typeof(UnitPartBuffSuppress),nameof(UnitPartBuffSuppress.IsSuppressed))]
    private static class NativeSuppression {
        static void Postfix(Buff buff,ref bool __result){if(!__result&&IsSuppressed(buff))__result=true;}
    }
}