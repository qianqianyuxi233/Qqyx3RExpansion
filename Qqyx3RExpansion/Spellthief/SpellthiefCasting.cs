using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.UI.UnitSettings;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Spellthief;

[JsonObject(MemberSerialization.OptIn)]
internal sealed class SpellthiefCastEntry {
    [JsonProperty] public string Id { get; internal set; }
    [JsonProperty] public string BlueprintId { get; internal set; }
    [JsonProperty] public string FactId { get; internal set; }
    [JsonProperty] public string Source { get; internal set; }
    [JsonProperty] public string SourceUnitId { get; internal set; }
    [JsonProperty] public int Rank { get; internal set; }
    [JsonProperty] public int Uses { get; internal set; } = 1;
    [JsonProperty] public AbilityParams Parameters { get; internal set; }
    [JsonProperty] public long EndTicks { get; internal set; }
    [JsonProperty] public long AcquiredRound { get; internal set; }
    [JsonProperty] public bool PreferSwift { get; internal set; } = true;
    [JsonProperty] public bool Retired { get; internal set; }
    [JsonIgnore] internal string AuthorizedBorrowId;
    [JsonIgnore] internal AbilityParams BorrowParams;
    [JsonIgnore] public BlueprintAbility Blueprint {
        get { try { return BlueprintTool.Get<BlueprintAbility>(BlueprintId); } catch { return null; } }
    }
    [JsonIgnore] public string Name => Blueprint?.Name ?? SpellthiefPanel.L("Unknown ability","未知能力");
    [JsonIgnore] public Sprite Icon => Blueprint?.Icon;
    [JsonIgnore] public int CL => Parameters?.CasterLevel ?? 0;
    [JsonIgnore] public int DC => Parameters?.DC ?? 0;
    [JsonIgnore] public int RemainingSeconds => (int)Math.Min(int.MaxValue, Math.Max(0,
        Math.Ceiling((EndTicks - SpellthiefCasting.Now) / (double)TimeSpan.TicksPerSecond)));
    [JsonIgnore] public bool Active => !Retired && Uses > 0 && EndTicks > SpellthiefCasting.Now;
    [JsonIgnore] public bool Supernatural => Blueprint?.Type == AbilityType.Supernatural;
}
internal sealed class SpellthiefCastCandidate {
    internal SpellthiefCastCandidate(AbilityData native, int rank, AbilityParams parameters) {
        Ability = native; Rank = rank; Parameters = parameters;
    }
    public AbilityData Ability { get; }
    public BlueprintAbility Blueprint => Ability.Blueprint;
    public AbilityParams Parameters { get; }
    public int Rank { get; }
    public int CL => Parameters.CasterLevel;
    public int DC => Parameters.DC;
    public string Name => Ability.Name;
    public string Source => Ability.Caster.Unit.CharacterName;
    public bool Supernatural => Blueprint.Type == AbilityType.Supernatural;
    // Direct native unit-blueprint grant, not just a missing SourceFact link.
    public bool IsInnate => (Blueprint.Type is AbilityType.SpellLike or AbilityType.Supernatural) &&
        Ability.Fact?.Active==true && Ability.Fact.Blueprint==Blueprint &&
        Ability.Fact.SourceItem==null && Ability.SourceItem==null && Ability.Spellbook==null &&
        Ability.Caster?.Unit?.Blueprint?.AddFacts.Any(f=>f==Blueprint)==true;
    public string Id => Ability.UniqueId;
}
[TypeId("54cc75d6990c4de0bf26e083c0bf2a42")]
public sealed class SpellthiefCastingPart : UnitPart, IUnitRestHandler {
    [JsonProperty] internal List<SpellthiefCastEntry> Ledger = new();
    [JsonProperty] internal Dictionary<string,long> LockedUntil = new(StringComparer.Ordinal);
    // WotR may optimize ordinary scene units to a blueprint-only placeholder
    // during save. Keep only donors with a recently committed native payment
    // or a still-live spell/ability lock fully serialized.
    [JsonProperty] internal long DonorUntil;
    [JsonProperty] internal HashSet<string> BorrowedFactIds = new(StringComparer.Ordinal);
    internal SpellthiefCastEntry Find(string factId) => factId == null ? null :
        Ledger.LastOrDefault(e => e.FactId == factId);
    internal bool Blocked(BlueprintAbility bp) => bp != null &&
        (LockedUntil.TryGetValue(bp.AssetGuid.ToString(), out long t) && t > SpellthiefCasting.Now ||
         bp.Parent!=null && LockedUntil.TryGetValue(bp.Parent.AssetGuid.ToString(),out t) && t>SpellthiefCasting.Now);
    internal void Lock(BlueprintAbility bp, TimeSpan duration) {
        LockedUntil[bp.AssetGuid.ToString()] = SpellthiefCasting.Now + duration.Ticks;
    }
    public void HandleUnitRest(UnitEntityData unit) {
        if (unit == Owner) SpellthiefCasting.Cleanup(unit);
    }
}
internal static class SpellthiefCasting {
    private static string L(string en,string zh)=>SpellthiefPanel.L(en,zh);

    // Public Core 1.1.0 only: the instance-specific immediate reaction bridge
    // owns an external trigger. No global blueprint GUID registration.
    internal static void Configure() => SpellthiefImmediateBridge.Configure();
    internal static void Dispose() => SpellthiefImmediateBridge.Dispose();
    internal static void Tick() {
        var g=Game.Instance;
        if(g?.Player==null || g.IsLoadingSave)return;
        SpellthiefImmediateBridge.Tick();
        foreach(var u in g.Player.AllCharacters.ToArray()) {
            if(u?.Get<SpellthiefCastingPart>()==null)continue;
            var pending=u.Commands?.Raw?.OfType<UnitUseAbility>().Any(c=>!c.IsFinished)==true;
            if(!pending && !g.AbilityExecutor.m_Abilities.Any(a=>!a.IsEnded&&a.Context.MaybeCaster==u))
                Cleanup(u);
        }
    }

    internal static long Now => Game.Instance?.Player?.GameTime.Ticks ?? 0;
    internal static bool HasActiveDonorState(UnitEntityData unit) =>
        unit?.Get<SpellthiefCastingPart>() is {} donor &&
        (donor.DonorUntil>Now || donor.LockedUntil.Any(k=>k.Value>Now));
    internal static void MarkDonorState(UnitEntityData unit,TimeSpan remaining) {
        if(unit==null || remaining<=TimeSpan.Zero)return;
        var part=unit.Ensure<SpellthiefCastingPart>();
        part.DonorUntil=Math.Max(part.DonorUntil,Now+remaining.Ticks);
    }
    internal static int MaxSpellLevel(int level) => level < 1 ? -1 : Math.Min(9, Math.Max(1, level / 2));
    internal static int CapacityHalfUnits(UnitEntityData unit) => SpellthiefClass.Level(unit) * 2;
    internal static int CostHalfUnits(int rank) => rank < 0 ? 0 : Math.Max(1, rank * 2);
    internal static int UsedHalfUnits(UnitEntityData unit) => Entries(unit).Sum(e => CostHalfUnits(e.Rank));
    internal static IReadOnlyList<SpellthiefCastEntry> Entries(UnitEntityData unit) =>
        unit?.Get<SpellthiefCastingPart>()?.Ledger.Where(e => e.Active && SpellthiefClass.Level(unit) > 0
            && e.Blueprint != null && FindFact(unit, e.FactId)?.Active == true).ToArray()
        ?? Array.Empty<SpellthiefCastEntry>();
    internal static AbilityData TryGetAbility(UnitEntityData unit, string entryId) =>
        Entries(unit).FirstOrDefault(e => e.Id == entryId) is {} entry ?
            FindFact(unit, entry.FactId)?.Data : null;
    private static Ability FindFact(UnitEntityData unit, string factId) =>
        unit?.Abilities?.Enumerable.FirstOrDefault(a => a.UniqueId == factId);
    private static bool LoanFact(AbilityData ability, out SpellthiefCastEntry entry) {
        entry = null;
        var part = ability?.Caster?.Unit?.Get<SpellthiefCastingPart>();
        if (part == null) return false;
        for (var a = ability; a != null; a = a.ConvertedFrom) {
            string id = a.Fact?.UniqueId;
            if (id != null && part.BorrowedFactIds.Contains(id)) {
                entry = part.Find(id);
                return true;
            }
        }
        return false;
    }
    internal static bool IsLiveLoan(AbilityData ability) => LoanFact(ability, out var e) && Usable(ability,e);
    private static bool IsOrdinary(BlueprintAbility bp) {
        if (bp == null || bp.Type != AbilityType.Spell || bp.Hidden) return false;
        // Sticky touch charge handoff and variant menus require independent verification.
        if(bp.StickyTouch!=null)return false;
        if(bp.HasVariants)return bp.AbilityVariants.Variants.Any(child=>child!=bp && IsOrdinary(child));
        if (bp.ComponentsArray.Any(c => c != null && (
            c.GetType().Name.Contains("Kineticist") || c.GetType().Name.Contains("Psionic") ||
            c.GetType().Name.Contains("Psion") || c.GetType().Name.Contains("ReactionAbilityProfile") ||
            c.GetType().Name.Contains("CounterspellOnly") ||
            c.GetType().Name == "AbilityConvertSpellLevelToResource" ||
            c is Kingmaker.UnitLogic.Abilities.Components.Base.IAbilityResourceLogic))) return false;
        return true;
    }
    // First explicitly inspected native paths, not a claim that live QA passed all 68.
    // SLA requires a true equivalent ring; do not use AbilityData.SpellLevel's fallback.
    private static readonly Dictionary<string,int> SpRanks = new(StringComparer.Ordinal) {
        ["f98c9fd94b1be6947bd9637816226c1b"] = 2,
        ["34283d686f5f5a847b4d0d6470b52a65"] = 3,
    };
    // Only the isolated end-to-end native QA passes are enabled. Remaining direct
    // candidates intentionally NOT admitted without an end-to-end UnitUseAbility/effect PASS:
    // DeskariBreathWeapon d2a4cebe77131b8459d6b8e396a863ee
    // PowerOfAnnihilationAbility 844b65c6468245979deccc54506d96c6
    // LinnormBreathWeaponAbility ef81643d0f386784ab0ddde5c9b70382
    // UffrandirLinnormBreathWeapon 17b53ff9469e49528542ec8ab41cb34a
    // VescavorGuardSpitAcid 77fdc27130bfef64abc0128c6c2de45b
    // Halaseliax fire/weakening cef56b3867604e7394e61fcbeb51dae5 /
    // bdda0ed390834c8294d6eed795ef2ea5 have only neutral source units.
    private static readonly HashSet<string> DirectSu = new(StringComparer.Ordinal) {
        "55d4e184b76c111429c4a4493e60a97c", // Vavakia native breath: actual damage + one-use PASS
        "160ee70acc6ef074faa88bfdb1634d1b", // Black-dragon adult breath: 26 actual damage + one-use PASS
    };
    internal static bool IsSupportedActive(BlueprintAbility bp,out int rank) {
        rank = -1;
        if (bp == null || bp.Hidden || bp.HasVariants || bp.StickyTouch != null) return false;
        string id=bp.AssetGuid.ToString();
        if (bp.Type == AbilityType.SpellLike) return SpRanks.TryGetValue(id,out rank);
        return bp.Type == AbilityType.Supernatural && DirectSu.Contains(id);
    }
    internal static bool TryGetEffectRank(BlueprintAbility bp,out int rank) {
        rank=-1;
        if(bp==null)return false;
        if(bp.Type==AbilityType.SpellLike)return IsSupportedActive(bp,out rank);
        if(bp.Type!=AbilityType.Spell)return false;
        var ranks=bp.ComponentsArray.OfType<SpellListComponent>().Where(c=>c.SpellList!=null)
            .Select(c=>c.SpellLevel).Where(r=>r>=0&&r<=9).Distinct().ToArray();
        if(ranks.Length==0&&bp.Parent!=null)
            return TryGetEffectRank(bp.Parent,out rank);
        if(ranks.Length!=1)return false; // multiple original lists require real cast context
        rank=ranks[0];return true;
    }
    internal static bool CanGrant(UnitEntityData thief, BlueprintAbility spell, AbilityParams parameters, int rank, out string reason) {
        reason = null;
        if (thief?.Descriptor == null || parameters == null || spell == null || !thief.IsPlayerFaction) {
            reason = L("No ability can be stolen from this target.","目标没有可盗取的能力。"); return false;
        }
        int level = SpellthiefClass.Level(thief);
        if (spell.Type == AbilityType.Spell) {
            if (!IsOrdinary(spell) || parameters.Metamagic != 0 || rank < 0 || rank > MaxSpellLevel(level)) {
                reason = L("This spell cannot be stolen, or its level is too high.","此法术无法盗取，或超过可盗取环阶。"); return false;
            }
        } else if (!IsSupportedActive(spell, out int nativeRank) || nativeRank != rank ||
            (spell.Type == AbilityType.SpellLike && (level < 5 || rank > level / 3)) ||
            (spell.Type == AbilityType.Supernatural && level < 12)) {
            reason = L("This ability cannot be stolen, or exceeds your class limits.","此能力无法盗取，或超过职业限制。"); return false;
        }
        if (level < 1 || UsedHalfUnits(thief) + CostHalfUnits(rank) > CapacityHalfUnits(thief)) {
            reason = L("Stolen spell capacity is full.","储法容量已满。"); return false;
        }
        // Never replace a native innate ability or item ability already possessed.
        var casting=thief.Get<SpellthiefCastingPart>();
        if (thief.Abilities.Enumerable.Any(a=>a.Blueprint==spell &&
                (a.Active || casting?.BorrowedFactIds.Contains(a.UniqueId)!=true))) {
            reason = L("You already possess this ability.","你已经拥有此能力。"); return false;
        }
        return true;
    }
    internal static bool TryGrant(UnitEntityData thief, UnitEntityData source, BlueprintAbility spell,
        AbilityParams parameters, int rank, TimeSpan duration, out SpellthiefCastEntry entry, out string reason) {
        entry = null;
        if (duration <= TimeSpan.Zero) { reason = L("The stolen ability has expired.","盗得的能力已到期。"); return false; }
        if (!CanGrant(thief,spell,parameters,rank,out reason)) return false;
        try {
            var part = thief.Ensure<SpellthiefCastingPart>();
            var before = thief.Abilities.Enumerable.Where(a => a.Blueprint == spell && a.Active)
                .Select(a => a.UniqueId).ToHashSet();
            var fact = thief.Descriptor.AddFact(spell) as Ability;
            if (fact == null || fact.Blueprint != spell || before.Contains(fact.UniqueId))
            { reason = L("You cannot acquire another use of this ability.","无法再获得一次此能力的施展次数。"); return false; }
            foreach (var old in part.Ledger.Where(e=>e.FactId==fact.UniqueId)) old.Retired=true;
            entry = new SpellthiefCastEntry {
                Id=Guid.NewGuid().ToString("N"), BlueprintId=spell.AssetGuid.ToString(),
                FactId=fact.UniqueId, Source=source?.CharacterName, SourceUnitId=source?.UniqueId,
                Parameters=parameters.Clone(), Rank=rank, EndTicks=Now+duration.Ticks,
                AcquiredRound=SpellthiefRuntime.RoundStamp(thief),
            };
            if(rank>=0)entry.Parameters.SpellLevel=rank;
            part.BorrowedFactIds.Add(fact.UniqueId);
            part.Ledger.Add(entry);
            fact.OverrideParams=entry.Parameters.Clone();
            Main.Log?.Log("[Spellthief] acquired " + spell.name + " " + entry.Id + " CL=" + entry.CL + " DC=" + entry.DC);
            return true;
        } catch(Exception ex) {
            if(entry != null) RollbackGrant(thief,entry);
            Main.Log?.Error("[Spellthief] grant rollback: "+ex); entry=null; reason=L("Unable to acquire the ability.","未能获得该能力。"); return false;
        }
    }
    internal static bool RollbackGrant(UnitEntityData thief, SpellthiefCastEntry entry) {
        var ledger=thief?.Get<SpellthiefCastingPart>()?.Ledger;
        if(entry==null || ledger?.Contains(entry)!=true || entry.Uses!=1 || entry.Retired) return false;
        Retire(thief,entry);
        return true;
    }
    private static void Retire(UnitEntityData unit,SpellthiefCastEntry e) {
        e.Retired=true; e.Uses=0; e.AuthorizedBorrowId=null; e.BorrowParams=null;
        var fact=FindFact(unit,e.FactId);
        if(fact?.Active==true) {
            try {
                // Clear only the exact borrowed fact's shortcut before native detach.
                // A disabled retained fact could otherwise be revived by a later native grant.
                var ui=unit.Descriptor.UISettings;
                if(ui?.m_Slots!=null)foreach(var slot in ui.m_Slots.ToArray()) {
                    AbilityData linked=slot switch {
                        MechanicActionBarSlotAbility a=>a.Ability,
                        MechanicActionBarSlotSpell a=>a.Spell,
                        MechanicActionBarSlotSpontaneusConvertedSpell a=>a.Spell,
                        _=>null,
                    };
                    if(linked?.Fact?.UniqueId==e.FactId)ui.RemoveSlot(linked);
                }
                ui?.RemoveSlot(fact.Data);
                if(unit.Brain?.AutoUseAbility?.Fact?.UniqueId==e.FactId)unit.Brain.AutoUseAbility=null;
                var target=Game.Instance?.SelectedAbilityHandler;
                if(target?.SelectedAbility?.Fact?.UniqueId==e.FactId) {
                    target.DropAbility();Game.Instance.ClickEventsController.ClearPointerMode();
                }
                fact.OverrideParams=null;
                unit.Abilities.RemoveFact(fact);
            }
            catch(Exception ex) { Main.Log?.Log("[Spellthief] retirement: "+ex.Message); }
        }
    }
    internal static void Cleanup(UnitEntityData unit) {
        if(unit?.Get<SpellthiefCastingPart>() is not {} part)return;
        foreach(var e in part.Ledger.ToArray()) {
            if(part.Find(e.FactId)!=e)continue;
            if(!e.Active || SpellthiefClass.Level(unit)<1 || e.Blueprint==null)Retire(unit,e);
        }
        foreach(var id in part.LockedUntil.Where(k=>k.Value<=Now).Select(k=>k.Key).ToArray())
            part.LockedUntil.Remove(id);
    }
    internal static IReadOnlyList<SpellthiefCastCandidate> GetSpellCandidates(UnitEntityData thief,UnitEntityData victim) {
        var result=new List<SpellthiefCastCandidate>();
        if(thief==null||victim?.Descriptor==null || SpellthiefClass.Level(thief)<1)return result;
        foreach(var book in victim.Descriptor.Spellbooks) {
            IEnumerable<AbilityData> spells=book.Blueprint.Spontaneous
                ? book.GetAllKnownSpells()
                : book.GetAllMemorizedSpells().Where(s=>s.Available && s.IsMainSlot).Select(s=>s.SpellShell);
            foreach(var a in spells) {
                if(a==null || a.Spellbook != book || !IsOrdinary(a.Blueprint) ||
                    a.MetamagicData?.NotEmpty==true || !book.CanSpend(a) ||
                    victim.Get<SpellthiefCastingPart>()?.Blocked(a.Blueprint)==true)continue;
                try {
                    int rank=book.GetSpellLevel(a);
                    var p=a.CalculateParams();
                    if(CanGrant(thief,a.Blueprint,p,rank,out _))
                        result.Add(new SpellthiefCastCandidate(a,rank,p));
                }catch(Exception ex){ Main.Log?.Log("[Spellthief] ignored unsupported spell: "+ex.Message); }
            }
        }
        return result.OrderByDescending(c=>c.Rank).ThenByDescending(c=>c.CL)
            .ThenBy(c=>c.Blueprint.AssetGuid.ToString()).ThenBy(c=>c.Id).ToArray();
    }
    internal static IReadOnlyList<SpellthiefCastCandidate> GetActiveCandidates(UnitEntityData thief,UnitEntityData victim,bool supernatural) {
        var result=new List<SpellthiefCastCandidate>();
        if(thief==null||victim?.Descriptor==null)return result;
        foreach(var fact in victim.Abilities.Enumerable) {
            if(fact?.Active!=true || fact.SourceItem!=null || fact.Data is not {} a ||
                a.Spellbook!=null || !IsSupportedActive(a.Blueprint,out int rank) ||
                (a.Blueprint.Type==AbilityType.Supernatural)!=supernatural ||
                victim.Get<SpellthiefCastingPart>()?.Blocked(a.Blueprint)==true ||
                LoanFact(a,out _) || a.GetAvailableForCastCount()==0) continue;
            try {
                var par=a.CalculateParams();
                if(CanGrant(thief,a.Blueprint,par,rank,out _))
                    result.Add(new SpellthiefCastCandidate(a,rank,par));
            }catch(Exception ex){ Main.Log?.Log("[Spellthief] ignored unsupported ability: "+ex.Message); }
        }
        return result.OrderByDescending(c=>c.CL).ThenBy(c=>c.Blueprint.AssetGuid.ToString()).ThenBy(c=>c.Id).ToArray();
    }
    internal static bool TrySteal(UnitEntityData thief,UnitEntityData victim,SpellthiefCastCandidate candidate,out string reason) {
        reason=L("The target can no longer cast this ability.","目标已无法施展该能力。");
        if(thief==null||victim==null||candidate?.Ability?.Caster?.Unit!=victim || (!thief.IsEnemy(victim) && (!victim.IsDirectlyControllable || !victim.IsAlly(thief))))return false;
        bool spell=candidate.Ability.Spellbook!=null;
        var candidates=spell?GetSpellCandidates(thief,victim):GetActiveCandidates(thief,victim,candidate.Supernatural);
        var valid=candidates.FirstOrDefault(c=>c.Id==candidate.Id && c.Blueprint==candidate.Blueprint);
        if(valid==null)return false;
        var duration=spell?TimeSpan.FromHours(1):TimeSpan.FromMinutes(1);
        if(!TryGrant(thief,victim,valid.Blueprint,valid.Parameters,valid.Rank,duration,out var entry,out reason))return false;
        try {
            if(spell && valid.Rank>0) {
                if(!valid.Ability.Spellbook.Spend(valid.Ability)) {
                    RollbackGrant(thief,entry);
                    reason=L("The target has no available spell slot.","目标没有可用的法术位。"); return false;
                }
                if(valid.Ability.Spellbook.Blueprint.Spontaneous)
                    victim.Ensure<SpellthiefCastingPart>().Lock(valid.Blueprint,TimeSpan.FromMinutes(1));
            } else if(spell) {
                // Native at-will cantrip, suppress the donor, not a fabricated slot.
                victim.Ensure<SpellthiefCastingPart>().Lock(valid.Blueprint,TimeSpan.FromMinutes(1));
            } else {
                var a=valid.Ability;
                if(a.GetAvailableForCastCount()==0) {
                    RollbackGrant(thief,entry); reason=L("The target has no remaining uses of this ability.","目标没有剩余的能力使用次数。"); return false;
                }
                if(a.GetAvailableForCastCount()>0)AbilityCastRateUtils.SpendResources(a);
                victim.Ensure<SpellthiefCastingPart>().Lock(valid.Blueprint,duration);
            }
            MarkDonorState(victim,duration);
            reason=null; return true;
        }catch(Exception ex) {
            RollbackGrant(thief,entry); Main.Log?.Error("[Spellthief] payment rollback: "+ex); reason=L("Unable to steal a use of the ability.","未能夺得该能力的施展次数。"); return false;
        }
    }
    private static bool Usable(AbilityData a,SpellthiefCastEntry e) {
        if(e?.Active!=true || a?.Caster?.Unit is not {} unit || SpellthiefClass.Level(unit)<1 ||
            a.Fact?.Active!=true) return false;
        if(a.Blueprint.AssetGuid.ToString()==e.BlueprintId)return !a.Blueprint.HasVariants;
        if(a.ConvertedFrom?.Fact?.UniqueId!=e.FactId)return false;
        if(e.Blueprint?.HasVariant(a.Blueprint)==true && IsOrdinary(a.Blueprint) && !a.Blueprint.HasVariants)return true;
        return BorrowSource(a,e)!=null;
    }
    internal static bool CanSwift(UnitEntityData unit,SpellthiefCastEntry entry) =>
        unit?.IsInCombat==true && SpellthiefClass.Level(unit)>=9 &&
        entry?.Active==true && entry.AcquiredRound==SpellthiefRuntime.RoundStamp(unit) &&
        !QqyxCore.Reactions.ReactionApi.HasSwiftDebt(unit) && unit.HasSwiftAction() &&
        entry.Blueprint?.ActionType==UnitCommand.CommandType.Standard && entry.Blueprint?.IsFullRoundAction==false;
    internal static IEnumerable<AbilityData> BorrowChoices(UnitEntityData thief,SpellthiefCastEntry entry) {
        if(thief==null||entry?.Active!=true||entry.Rank<0||entry.Blueprint?.Type!=AbilityType.Spell||
            SpellthiefClass.Level(thief)<4)yield break;
        foreach(var book in thief.Descriptor.Spellbooks) {
            if (!IsOwnBook(book))continue;
            foreach(var a in book.GetAllKnownSpells()) {
                if(a?.Blueprint!=null && IsOrdinary(a.Blueprint) && a.MetamagicData?.NotEmpty!=true &&
                    book.GetSpellLevel(a)>=0 && book.GetSpellLevel(a)<=entry.Rank)
                    yield return a;
            }
        }
    }
    private static bool IsOwnBook(Spellbook book) =>
        book?.Blueprint==SpellthiefClass.Spellbook;
    internal static bool TryBorrowEnergy(UnitEntityData thief,string entryId,AbilityData ownKnown,
        out AbilityData nativeLoan,out string reason) {
        nativeLoan=null; reason=L("Choose a known Spellthief spell of the same or a lower level.","请选择同环或较低环的本职业已知法术。");
        var e=Entries(thief).FirstOrDefault(x=>x.Id==entryId);
        if(e==null || ownKnown==null || !BorrowChoices(thief,e).Any(a=>ReferenceEquals(a,ownKnown)))return false;
        var original=TryGetAbility(thief,entryId);
        if(original==null)return false;
        nativeLoan=new AbilityData(original,ownKnown.Blueprint);
        reason=null;return true;
    }
    private static AbilityData BorrowSource(AbilityData a,SpellthiefCastEntry e) =>
        a?.Caster?.Unit is {} u && a.ConvertedFrom?.Fact?.UniqueId==e.FactId &&
        e.Blueprint!=a.Blueprint && e.Blueprint?.HasVariant(a.Blueprint)!=true
            ?BorrowChoices(u,e).FirstOrDefault(k=>k.Blueprint==a.Blueprint && !k.Blueprint.HasVariants):null;

    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetConversions))]
    private static class NativeConversions {
        private static void Postfix(AbilityData __instance,ref IEnumerable<AbilityData> __result) {
            if(!LoanFact(__instance,out var e)||e?.Active!=true ||
                __instance.Blueprint.AssetGuid.ToString()!=e.BlueprintId)return;
            var native=(__result??Enumerable.Empty<AbilityData>()).Where(a=>Usable(a,e));
            var own=BorrowChoices(__instance.Caster.Unit,e).Where(k=>!k.Blueprint.HasVariants && k.Blueprint!=__instance.Blueprint)
                .Select(k=>new AbilityData(__instance,k.Blueprint));
            __result=native.Concat(own).GroupBy(a=>a.Blueprint.AssetGuid).Select(g=>g.First()).ToList();
        }
    }
    internal static bool CanInvoke(UnitEntityData thief,SpellthiefCastEntry entry,bool swift) {
        if(thief==null || entry?.Active!=true || (swift&&!CanSwift(thief,entry)))return false;
        var data=TryGetAbility(thief,entry.Id);
        if(data==null || data.Blueprint.HasVariants || !thief.State.CanAct)return false;
        bool old=entry.PreferSwift;
        try {
            entry.PreferSwift=swift;
            return data.IsAvailable && new MechanicActionBarSlotAbility{Ability=data,Unit=thief}.IsPossibleActive(null);
        } finally { entry.PreferSwift=old; }
    }
    internal static bool TryInvoke(UnitEntityData thief,string entryId,bool swift,out string reason) {
        reason=L("The stolen ability is unavailable.","盗得的能力当前无法施展。");
        var e=Entries(thief).FirstOrDefault(x=>x.Id==entryId);
        if(e==null || !CanInvoke(thief,e,swift))return false;
        var a=TryGetAbility(thief,entryId);
        if(a==null)return false;
        e.PreferSwift=swift;
        new MechanicActionBarSlotAbility{Ability=a,Unit=thief}.OnClick();
        reason=null;return true;
    }
    private static void Consume(AbilityData a,SpellthiefCastEntry e) {
        if(!Usable(a,e))return;
        e.Uses=0; e.AuthorizedBorrowId=null; e.BorrowParams=null;
        Main.Log?.Log("[Spellthief] spent one stolen cast " + e.Id);
    }
    [HarmonyPatch(typeof(AbilityCastRateUtils),nameof(AbilityCastRateUtils.GetAvailableForCastCount))]
    private static class AvailableCount {
        private static bool Prefix(AbilityData ability,ref int __result) {
            if(LoanFact(ability,out var e)){__result=Usable(ability,e) || (e?.Active==true && ability.Blueprint.AssetGuid.ToString()==e.BlueprintId && ability.Blueprint.HasVariants && ability.Fact?.Active==true) ?1:0;return false;}
            if(ability?.Caster?.Unit?.Get<SpellthiefCastingPart>()?.Blocked(ability.Blueprint)==true)
            {__result=0;return false;}
            return true;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.SpellLevel),MethodType.Getter)]
    private static class DisplayRealRing {
        private static bool Prefix(AbilityData __instance,ref int __result) {
            if(!LoanFact(__instance,out var e)||e==null||e.Rank<0)return true;
            __result=BorrowSource(__instance,e)?.SpellLevel??e.Rank;
            return false;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.CalculateParams))]
    private static class PreserveParams {
        private static bool Prefix(AbilityData __instance,ref AbilityParams __result) {
            if(!LoanFact(__instance,out var e)||e?.Parameters==null)return true;
            __result=(BorrowSource(__instance,e)?.CalculateParams()??e.Parameters).Clone();
            return false;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.ActionType),MethodType.Getter)]
    private static class SwiftAction {
        private static void Postfix(AbilityData __instance,ref UnitCommand.CommandType __result) {
            if(__result!=UnitCommand.CommandType.Standard || !LoanFact(__instance,out var e) ||
                e?.PreferSwift!=true || __instance.Blueprint.IsFullRoundAction || !Usable(__instance,e))return;
            if(CanSwift(__instance.Caster.Unit,e))__result=UnitCommand.CommandType.Swift;
        }
    }
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class NativeCast {
        private static void Prefix(RuleCastSpell __instance) {
            if(LoanFact(__instance.Spell,out var e)) {
                if(!Usable(__instance.Spell,e))__instance.ForceFail=true;
            } else if(__instance.Initiator.Get<SpellthiefCastingPart>()?.Blocked(__instance.Spell.Blueprint)==true)
                __instance.ForceFail=true;
        }
        private static void Postfix(RuleCastSpell __instance) {
            // A rejected target/counter (ForceFail) does not spend; ordinary failed
            // casting checks still spend by the same native ShouldSpendResource rule.
            if(__instance.ShouldSpendResource && LoanFact(__instance.Spell,out var e))Consume(__instance.Spell,e);
        }
    }
    [HarmonyPatch(typeof(AbilityCastRateUtils),nameof(AbilityCastRateUtils.SpendResources))]
    private static class NativeSpend {
        private static bool Prefix(AbilityData ability) {
            if(!LoanFact(ability,out var e))return true;
            Consume(ability,e);return false;
        }
    }
}



