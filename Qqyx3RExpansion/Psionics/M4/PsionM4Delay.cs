using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Controllers;
using Kingmaker.Enums;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Delay {
    internal const string Guid = "73a1504be6484fd7a608c339772b4201";
    private const string PersonalAnchor = "73a1504be6484fd7a608c339772b4202";
    private const string GroundAnchorSmall = "73a1504be6484fd7a608c339772b4203";
    private const string GroundAnchorLarge = "73a1504be6484fd7a608c339772b4204";
    internal static BlueprintFeature Feature { get; private set; }
    private static BlueprintBuff selfAnchor;
    private static BlueprintAbilityAreaEffect groundSmall, groundLarge;
    private static readonly ConditionalWeakTable<AbilityExecutionContext, DelayTicket> Resuming = new();

    // Explicit, audited routes. They do not retain chosen creatures, aim from the
    // caster's new location, launch attack rolls, or wait for more player input.
    private static readonly HashSet<string> Personal = new(StringComparer.Ordinal) {
        "vigor", "inertial-armor", "force-screen", "defensive-precognition", "offensive-precognition",
        "thicken-skin", "biofeedback", "concealing-amorpha", "concealing-amorpha-greater",
        "body-adjustment", "body-purification", "energy-retort", "empathic-feedback", "energy-adaptation",
        "specified-energy-adaptation", "freedom-of-movement-psionic", "true-seeing-psionic",
        "inertial-barrier", "energy-immunity", "crystal-body", "planar-apotheosis",
    };
    private static readonly Dictionary<string,int> FixedGround = new(StringComparer.Ordinal) {
        ["grease-psionic"]=5, ["amethyst-burst"]=20, ["hail-of-crystals"]=20,
    };

    internal static void Configure() {
        if(Feature!=null)return;
        var icon=PsionPowers.RequireIcon("icon_temporal_reiteration.png");
        Feature=FeatureConfigurator.New("QqyxPsionM4.DelayPower",Guid).SkipAddToSelections()
            .SetGroups(FeatureGroup.Feat).SetRanks(1).AddComponent(new QqyxM4PrerequisitePowerReserve())
            .SetDisplayName(PsionClass.L("M4.Delay.Name","Extend Power","延时异能"))
            .SetDescription(PsionClass.L("M4.Delay.Desc",
                "Spend 2 extra PP to double the duration of an eligible power. It takes effect immediately. Instantaneous, permanent, and concentration effects are unchanged. " + PsionM4Metapsionics.LimitEn,
                "额外支付 2 PP，使受支持的异能立即生效，持续时间翻倍。瞬时、永久和专注效果不受影响。" + " " + PsionM4Metapsionics.LimitZh + "。"))
            .SetIcon(icon).Configure();
        selfAnchor=BuffConfigurator.New("QqyxPsionM4.DelayPendingPersonal",PersonalAnchor)
            .SetDisplayName(PsionClass.L("M4.Delay.Pending","Delayed manifestation","待触发的延时异能"))
            .SetDescription(PsionClass.L("M4.Delay.Pending.Desc","This manifestation is paid for but has not yet triggered.",
                "此异能已经结算消耗，尚未触发。"))
            .SetIcon(icon).OnConfigure(bp=>bp.Stacking=StackingType.Stack).Configure();
        groundSmall=Ground("Small",GroundAnchorSmall,5);
        groundLarge=Ground("Large",GroundAnchorLarge,20);
    }

    private static BlueprintAbilityAreaEffect Ground(string name,string guid,int radius) =>
        AbilityAreaEffectConfigurator.New("QqyxPsionM4.DelayPendingGround."+name,guid)
            .OnConfigure(bp=>{
                bp.Shape=AreaEffectShape.Cylinder; bp.Size=radius.Feet(); bp.AffectDead=false;
                bp.SpellResistance=false; bp.AffectEnemies=false;
                bp.m_TickRoundAfterSpawn=false; bp.m_SkipTickRoundAfterSpawnRealtime=true;
            }).Configure();

    // Finite primary effects whose native duration paths are covered. Deliberately
    // exclude concentration, instantaneous, permanent, and custom turn windows.
    private static readonly HashSet<string> Extendable = new(StringComparer.Ordinal) {
        "vigor", "inertial-armor", "force-screen", "defensive-precognition", "offensive-precognition",
        "thicken-skin", "biofeedback", "concealing-amorpha", "concealing-amorpha-greater",
        "energy-retort", "empathic-feedback", "energy-adaptation", "energy-adaptation-specified",
        "freedom-of-movement-psionic", "true-seeing-psionic", "inertial-barrier", "mind-over-energy",
        "crystal-body", "planar-apotheosis", "mind-blank-personal", "mind-blank-psionic", "oak-body",
        "true-metabolism", "animal-affinity", "keen-edge-psionic", "mental-barrier", "touchsight",
        "power-resistance", "psionic-charm", "deceleration", "demoralize", "inflict-pain",
        "dimensional-anchor-psionic", "grease-psionic", "energy-wall", "astral-construct", PsionL10.Iron,
    };

    internal static bool Supports(string id) => id != null && (Extendable.Contains(id) || PsionAzataMythicBook.IsExclusive(id));

    private static bool IsExtended(MechanicsContext context) =>
        context is AbilityExecutionContext cast &&
        PsionicHarmonyPatches.TryGetPlan(cast, out var plan) && plan.Extended && Supports(plan.Power.Id);

    private static void Extend(ref TimeSpan? duration, MechanicsContext context) {
        if (duration is { } finite && IsExtended(context))
            duration = PsionicRules.ExtendDuration(finite);
    }

    [HarmonyPatch(typeof(BuffCollection), nameof(BuffCollection.AddBuff),
        typeof(BlueprintBuff), typeof(MechanicsContext), typeof(TimeSpan?))]
    private static class BuffDuration {
        private static void Prefix(MechanicsContext parentContext, ref TimeSpan? duration) =>
            Extend(ref duration, parentContext);
    }

    [HarmonyPatch(typeof(AreaEffectsController), "Spawn", typeof(MechanicsContext),
        typeof(BlueprintAbilityAreaEffect), typeof(TargetWrapper), typeof(TimeSpan?), typeof(bool))]
    private static class AreaDuration {
        private static void Prefix(MechanicsContext parentContext, ref TimeSpan? duration) =>
            Extend(ref duration, parentContext);
    }

    private static bool ValidateBlueprint(BlueprintAbility bp,string id,TargetWrapper target,UnitEntityData unit) {
        if(!(Personal.Contains(id) || FixedGround.ContainsKey(id)) || bp==null || target==null || unit==null || bp.HasVariants || bp.StickyTouch
            || bp.GetComponent<AbilityDeliverEffect>()!=null || bp.ComponentsArray.Any(c=>c is IAbilityOnCastLogic))
            return false;
        if(Personal.Contains(id)) return bp.Range==AbilityRange.Personal && target.Unit==unit
            && bp.GetComponent<AbilitySelectTarget>()==null;
        // A unit hover may carry a TargetWrapper; reject instead of moving a
        // supposedly delayed ground burst with that unit or adding its attack roll.
        return target.Unit==null && bp.CanTargetPoint && Finite(target.Point);
    }

    private static bool Finite(Vector3 p) => !float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)
        &&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);

    internal static bool MarkerExists(UnitEntityData unit,DelayTicket t,out bool canRelease) {
        canRelease=false;
        if(t.Personal) {
            var marker=unit.Buffs.Enumerable.FirstOrDefault(x=>x.UniqueId==t.AnchorId&&x.Blueprint==selfAnchor);
            canRelease=marker is { Active:true, IsSuppressed:false };
            return marker!=null;
        }
        var field=FindField(t.AnchorId);
        canRelease=field!=null&&!field.Suppressed;
        return field!=null;
    }

    private static AreaEffectEntityData FindField(string id) =>
        Game.Instance.State.AreaEffects.All.FirstOrDefault(a=>a!=null&&a.UniqueId==id&&!a.IsEnded&&!a.Destroyed
            && (a.Blueprint==groundSmall||a.Blueprint==groundLarge));

    internal static void RemoveMarker(UnitEntityData unit,DelayTicket t) {
        if(t.Personal) {
            unit?.Buffs.Enumerable.FirstOrDefault(x=>x.UniqueId==t.AnchorId&&x.Blueprint==selfAnchor)?.Remove();
        } else if(Game.Instance?.State!=null) {
            FindField(t.AnchorId)?.ForceEnd();
        }
    }

    internal static bool Release(UnitEntityData unit,DelayTicket ticket) {
        var bp=BlueprintTool.Get<BlueprintAbility>(ticket.Blueprint);
        var target=ticket.Personal?new TargetWrapper(unit):new TargetWrapper(ticket.Point);
        if(bp?.GetComponent<PsionicAbilityComponent>() is not { } mark || mark.PowerId!=ticket.PowerId
            || !ValidateBlueprint(bp,ticket.PowerId,target,unit) || ticket.Parameters==null) return false;
        var ability=new AbilityData(bp,unit.Descriptor);
        var ctx=new AbilityExecutionContext(ability,ticket.Parameters.Clone(),target,null,unit) {
            CommandType=ticket.Command, DisableLog=ticket.DisableLog,
        };
        ticket.SetNative(ctx);
        Resuming.Add(ctx,ticket);
        PsionicHarmonyPatches.ResumeDelayed(ctx,ticket.RestorePlan(),twice:ticket.Twinned);
        return true;
    }

    [HarmonyPatch(typeof(AbilityExecutionProcess),nameof(AbilityExecutionProcess.PrepareCast))]
    private static class UseOriginalContext {
        private static bool Prefix(AbilityExecutionContext context) {
            if(!Resuming.TryGetValue(context,out var ticket))return true;
            ticket.SetNative(context);
            Resuming.Remove(context);
            return false; // audited supports list excludes IAbilityOnCastLogic
        }
    }

    [HarmonyPatch(typeof(Game),nameof(Game.Tick))]
    private static class RunRealTime {
        private static void Prefix(Game __instance) {
            if(PsionM4DelayQueue.Active.Count==0 || __instance.IsLoadingSave
                || LoadingProcess.Instance.IsLoadingInProcess || __instance.CurrentlyLoadedArea==null)return;
            foreach(var queue in PsionM4DelayQueue.Active.ToArray())queue.Tick(__instance);
        }
    }
    [HarmonyPatch(typeof(CombatController),nameof(CombatController.StartTurn))]
    private static class RunCasterTurn {
        private static void Postfix(CombatController __instance,UnitEntityData unit) {
            var turn=__instance.CurrentTurn;
            if(turn?.Rider==unit)unit?.Get<PsionM4DelayQueue>()?.OnTurn(turn);
        }
    }
}

[JsonObject(MemberSerialization.OptIn)]
internal sealed class DelayTicket {
    [JsonProperty] public string Area, AnchorId, Blueprint, PowerId, SourceId, EffectKey;
    [JsonProperty] public bool Personal, AllowsResistance, Dispellable, Empowered, DisableLog, Maximized, Quickened, Twinned, Bolstered;
    [JsonProperty] public int Left, RequestedRounds, Cost, BaseCost, DC, PowerLevel, Menu, Overchannel, LinkShards;
    [JsonProperty] public int ML, SML, ActualClass, INT, BasePoints, MaxPower, DamageDice, Targets, Duration, DiffBonus;
    [JsonProperty] public Vector3 Point, Direction;
    [JsonProperty] public TimeSpan Due, LastWindow=TimeSpan.MinValue;
    [JsonProperty] public AbilityParams Parameters;
    [JsonProperty] public UnitCommand.CommandType Command;
    [JsonProperty] private Dictionary<string,int> known;
    [JsonProperty] private Dictionary<AbilityRankType,int> rank;
    [JsonProperty] private Dictionary<AbilitySharedValue,int> shared;

    internal ManifestPlan RestorePlan() {
        var source=new PsionicSource(SourceId,ActualClass,ML,INT,BasePoints,SML,MaxPower,known ?? new());
        var effect=new PsionicEffect(DamageDice,Targets,Duration,DiffBonus,EffectKey);
        var def=new PsionicPowerDefinition(PowerId,BaseCost,AllowsResistance,Dispellable,
            (int extra,out PsionicEffect m)=> {m=effect;return extra==Cost-BaseCost;});
        return new ManifestPlan(source,def,PowerLevel,Cost,DC,effect,Menu,Overchannel,Empowered,false,LinkShards,
            Maximized:Maximized,Quickened:Quickened,Twinned:Twinned,Bolstered:Bolstered);
    }

    internal void SetNative(AbilityExecutionContext ctx) {
        ctx.SetParams(Parameters.Clone());
        ctx.Direction=Direction;
        ctx.SpellLevel=Parameters.SpellLevel;
        if(rank!=null)foreach(var kv in rank)ctx[kv.Key]=kv.Value;
        if(shared!=null)foreach(var kv in shared)ctx[kv.Key]=kv.Value;
    }
}

public sealed class PsionM4DelayQueue : UnitPart {
    internal static readonly HashSet<PsionM4DelayQueue> Active=new();
    [JsonProperty] private List<DelayTicket> pending=new();
    private TurnController previous;
    public override void OnPostLoad() {
        if(pending?.Count>0)Active.Add(this);
    }
    internal void Add(DelayTicket ticket) {
        (pending??=new()).Add(ticket);
        Active.Add(this);
    }
    internal void Tick(Game g) {
        if(Owner==null || Owner.IsDisposed || Owner.Destroyed || pending==null) { Active.Remove(this); return; }
        bool turnBased=CombatController.IsInTurnBasedCombat() && Owner.IsInCombat && !Owner.State.IsDead;
        foreach(var ticket in pending.ToArray()) {
            if(!Check(g,ticket,out var canRelease))continue;
            if(!turnBased && g.Player.GameTime>=ticket.Due)Settle(ticket,canRelease);
        }
        if(pending.Count==0)Active.Remove(this);
    }
    internal void OnTurn(TurnController turn) {
        if(ReferenceEquals(previous,turn) || pending==null || Game.Instance?.CurrentlyLoadedArea==null)return;
        previous=turn;
        var now=Game.Instance.Player.GameTime;
        foreach(var ticket in pending.ToArray()) {
            if(!Check(Game.Instance,ticket,out var canRelease) || ticket.LastWindow==now)continue;
            ticket.LastWindow=now;
            if(--ticket.Left<=0 || now>=ticket.Due)Settle(ticket,canRelease);
        }
        if(pending.Count==0)Active.Remove(this);
    }
    private bool Check(Game game,DelayTicket ticket,out bool canRelease) {
        canRelease=false;
        if(ticket.Area!=game.CurrentlyLoadedArea.AssetGuid.ToString() || Owner.State.IsDead
            || !Owner.IsInGame || Owner.DestroyMark || !PsionM4Delay.MarkerExists(Owner,ticket,out canRelease)) {
            Settle(ticket,false);
            return false;
        }
        return true;
    }
    private void Settle(DelayTicket ticket,bool fire) {
        if(!pending.Remove(ticket))return; // claim once before native dispatch
        PsionM4Delay.RemoveMarker(Owner,ticket);
        if(!fire)return;
        try {
            if(!PsionM4Delay.Release(Owner,ticket))
                Main.Log?.Log("[Psionics] Delayed manifestation cancelled: frozen blueprint no longer valid.");
        } catch(Exception ex) {
            Main.Log?.Error("[Psionics] Delayed manifestation failed closed: "+ex);
        }
    }
}

