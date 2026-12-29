using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Qqyx3RExpansion.Reactions;
using QqyxCore.Reactions;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Spellthief;

/// <summary>Content-owned level-20 reactions through the public Core 1.1.0 external trigger.
/// Only a real, live borrowed fact may be offered. No blueprint profile is registered.
/// The original natural enemy command remains queued and is released normally.</summary>
internal static class SpellthiefImmediateBridge {
    private const float ChoiceSeconds=32f, ExecutionSeconds=25f;
    private sealed class Window {
        internal readonly UnitCommand Original;
        internal readonly TurnController Turn;
        internal float Deadline;
        internal IDisposable Prompt;
        internal UnitUseAbility Inserted;
        internal UnitEntityData Reactor;
        internal TargetWrapper Target;
        internal string EntryId,FactId;
        internal bool DebtCommitted;
        internal Window(UnitCommand original,TurnController turn) {
            Original=original;Turn=turn;Deadline=Time.unscaledTime+ChoiceSeconds;
        }
    }
    private static Window window;
    private static ReactionTriggerSource<UnitCommand> trigger;
    private static readonly ConditionalWeakTable<UnitCommand,object> Offered=new();
    private static readonly object Mark=new();
    internal static bool Busy => window!=null;

    internal static void Configure() => trigger ??= ReactionApi.RegisterTrigger<UnitCommand>(
        "qqyx3r.spellthief.borrowed-immediate",SpellthiefPanel.L("Stolen ability · immediate casting","直觉释法"));
    internal static void Dispose() {
        var w=window;
        if(w!=null)Finish(w,true,"disposed");
        trigger?.Dispose();trigger=null;
    }

    private static TurnController Turn => Game.Instance?.TurnBasedCombatController?.CurrentTurn;
    private static bool Combat => SpellthiefRuntime.Ready && Game.Instance?.Player?.IsInCombat==true &&
        !Game.Instance.IsLoadingSave && CombatController.IsInTurnBasedCombat() &&
        (Game.Instance.CurrentMode==Kingmaker.GameModes.GameModeType.Default || Game.Instance.CurrentMode==Kingmaker.GameModes.GameModeType.Pause);
    private static bool OriginalAlive(Window w) {
        try {
            return w!=null && Combat && ReferenceEquals(Turn,w.Turn) &&
                w.Turn.IsActing && !w.Original.IsStarted && !w.Original.IsFinished &&
                w.Original.Executor is { IsInGame:true } enemy && !enemy.State.IsDead &&
                enemy.Commands.Contains(w.Original) && w.Turn.Rider==enemy;
        } catch { return false; } // scene teardown or a vanished original fail open
    }

    private static bool ActorReady(UnitEntityData actor,Window w,bool empty) =>
        actor?.IsInGame==true && actor.IsDirectlyControllable && actor.IsPlayerFaction && actor.IsInCombat &&
        !actor.State.IsDead && actor.State.CanAct && actor.State.CanCast && actor.View!=null &&
        actor.View.AgentOverride==null && actor.GetSaddledUnit()==null &&
        !actor.State.HasCondition(UnitCondition.Nauseated) && SpellthiefClass.Level(actor)>=20 &&
        (!empty || actor.Commands.Empty) && w.Original.Executor.IsEnemy(actor) &&
        !Game.Instance.TurnBasedCombatController.IsSurprised(actor) &&
        ImmediateActionDebt.CanUse(actor) && !ReactionApi.HasSwiftDebt(actor);

    private static bool Relevant(UnitCommand command, UnitEntityData reactor) {
        if(command is UnitAttack) {
            var defender=command.TargetUnit;
            return defender!=null && (defender==reactor || reactor.IsAlly(defender)&&!reactor.IsEnemy(defender));
        }
        return command is UnitUseAbility cast && cast.Ability?.Blueprint?.Type is
            AbilityType.Spell or AbilityType.SpellLike or AbilityType.Supernatural &&
            cast.Ability.SourceItem==null && cast.Ability.SourceItemForTouch==null;
    }
    // This precise ledger lookup distinguishes an independent normal spell of the
    // same blueprint. Never manufacture new AbilityData or rely on ability GUID.
    internal static bool IsExactLiveLoan(UnitEntityData owner,string entryId,string factId,AbilityData ability) {
        if(owner==null||string.IsNullOrEmpty(entryId)||string.IsNullOrEmpty(factId)||
            ability?.Fact?.UniqueId!=factId||!ReferenceEquals(ability.Caster?.Unit,owner))
            return false;
        return SpellthiefCasting.Entries(owner).Any(e=>e.Id==entryId&&e.FactId==factId&&e.Active) &&
               ReferenceEquals(SpellthiefCasting.TryGetAbility(owner,entryId),ability) &&
               SpellthiefCasting.IsLiveLoan(ability);
    }
    private static AbilityData Loan(UnitEntityData actor,string id,string fact) {
        var a=SpellthiefCasting.TryGetAbility(actor,id);
        if(!IsExactLiveLoan(actor,id,fact,a) ||
            a.Blueprint.Type!=AbilityType.Spell ||
            a.Blueprint.ActionType!=UnitCommand.CommandType.Standard ||
            a.Blueprint.IsFullRoundAction||a.RequireFullRoundAction||a.Blueprint.HasVariants||
            a.Blueprint.StickyTouch!=null||a.SourceItem!=null||a.SourceItemForTouch!=null||
            !a.IsAvailable)
            return null;
        return a;
    }

    private static bool LegalTarget(AbilityData a,TargetWrapper target) {
        if(a==null||target==null||a.Caster?.Unit is not {} u)return false;
        if(target.IsUnit && (target.Unit?.IsInGame!=true||target.Unit.State.IsDead||target.Unit.View==null))return false;
        if(!target.IsUnit && (!a.Blueprint.CanTargetPoint||float.IsNaN(target.Point.sqrMagnitude)||float.IsInfinity(target.Point.sqrMagnitude)))return false;
        if(!a.CanTarget(target))return false;
        // Cheap candidate reach check. On selection and immediately before the true
        // command starts, its own IsUnitCloseEnough also runs with native blockers.
        var position=target.Unit?.EyePosition??target.Point;
        return target.Unit==u || UnitCommand.IsUnitCloseEnough(position,u.Position,u.EyePosition,
            a.GetApproachDistance(target.Unit),true,0f);
    }

    private static TargetWrapper[] Targets(Window w,UnitEntityData actor,AbilityData a) {
        if(a.Range==AbilityRange.Personal)
            return new[]{new TargetWrapper(actor)}.Where(t=>LegalTarget(a,t)).ToArray();
        var candidates=new[]{actor,w.Original.Executor,w.Original.TargetUnit}
            .Concat(Game.Instance.State.Units.Where(x=>x?.IsInGame==true&&x.IsInCombat)
                .OrderBy(x=>(x.Position-actor.Position).sqrMagnitude))
            .Where(x=>x!=null).Distinct().Take(32);
        var targets=candidates.Select(x=>new TargetWrapper(x)).Where(t=>LegalTarget(a,t)).ToList();
        // Preserve a native original ground point only; never fabricate cursor aim.
        if(w.Original.Target!=null&&!w.Original.Target.IsUnit) {
            var t=new TargetWrapper(w.Original.Target.Point,w.Original.Target.Orientation);
            if(LegalTarget(a,t))targets.Add(t);
        }
        return targets.ToArray();
    }

    private static bool Available(Window w,UnitEntityData actor,string id,string fact,TargetWrapper target) {
        if(window!=w||w.Inserted!=null||!OriginalAlive(w)||!ActorReady(actor,w,true)||
            SpellthiefInterceptionBridge.IsCommitted(w.Original)||!Relevant(w.Original,actor))return false;
        return LegalTarget(Loan(actor,id,fact),target);
    }
    private static bool Apply(Window w,UnitEntityData actor,string id,string fact,TargetWrapper target) {
        if(!Available(w,actor,id,fact,target))return false;
        var a=Loan(actor,id,fact);
        var command=new UnitUseAbility(a,target,UnitCommand.CommandType.Swift);
        try {
            command.Init(actor);
            if(!command.IsUnitCloseEnough()||command.IsFinished||
                !IsExactLiveLoan(actor,id,fact,command.Ability))return false;
            command.ReactionAction=true;
            command.IgnoreCooldown(null);
            w.Reactor=actor;w.EntryId=id;w.FactId=fact;w.Inserted=command;w.Target=target;
            w.Deadline=Time.unscaledTime+ExecutionSeconds;
            actor.Commands.Run(command);
            if(!actor.Commands.ContainsOrQueued(command)) {
                Finish(w,true,"native command not accepted");
                return false;
            }
            Main.Log?.Log("[Spellthief] level20 native reaction queued: "+a.Name+" fact="+fact);
            return true;
        } catch(Exception ex) {
            Main.Log?.Error("[Spellthief] level20 native reaction: "+ex);
            Finish(w,true,"native queue failed");return false;
        }
    }

    private static ReactionPromptChoice[] Choices(Window w) {
        var lists=new List<ReactionPromptChoice[]>();
        foreach(var actor in Game.Instance.Player.AllCharacters.Where(u=>ActorReady(u,w,true)&&Relevant(w.Original,u))) {
            foreach(var entry in SpellthiefCasting.Entries(actor)) {
                var id=entry.Id;var fact=entry.FactId;var a=Loan(actor,id,fact);
                if(a==null)continue;
                // Each choice carries exact native owner/fact and target identity.
                var choices=Targets(w,actor,a).Select((target,i)=>new ReactionPromptChoice(
                    actor.UniqueId+":"+fact+":"+i,
                    a.Name+" → "+(target.Unit?.CharacterName??SpellthiefPanel.L("Target location","目标地点")),
                    ()=>Apply(w,actor,id,fact,target),
                    actor.CharacterName+" · "+(entry.Rank<0?SpellthiefPanel.L("Ability","能力"):SpellthiefPanel.L($"Level {entry.Rank}",$"{entry.Rank}环"))+" · "+SpellthiefPanel.L("Immediate action","直觉动作"),
                    ()=>Available(w,actor,id,fact,target))).ToArray();
                if(choices.Length>0)lists.Add(choices);
            }
        }
        // Core intentionally limits an external window to 64 choices. Give every
        // credential its primary real target first, then extra legal targets.
        return Enumerable.Range(0,lists.Count==0?0:lists.Max(x=>x.Length))
            .SelectMany(i=>lists.Where(x=>i<x.Length).Select(x=>x[i])).Take(64).ToArray();
    }

    private static bool Open(UnitCommand command) {
        var w=new Window(command,Turn);
        window=w;
        try {
            var choices=Choices(w);
            if(choices.Length==0){window=null;return false;}
            var lease=trigger.TryPrompt(command,SpellthiefPanel.L(command.Executor.CharacterName+" is acting",command.Executor.CharacterName+"正在行动"),
                ()=>window==w&&OriginalAlive(w)&&!SpellthiefInterceptionBridge.IsCommitted(command),
                result=>{
                    if(window!=w)return;
                    w.Prompt=null;
                    if(result.Outcome!=ReactionPromptOutcome.Accepted||w.Inserted==null)
                        Finish(w,true,"choice "+result.Outcome);
                },choices);
            if(lease==null){window=null;return false;}
            w.Prompt=lease;Offered.GetValue(command,_=>Mark);
            Main.Log?.Log("[Spellthief] level20 external reaction held native "+command.GetType().Name);
            return true;
        } catch(Exception e) {
            Main.Log?.Error("[Spellthief] level20 prompt: "+e);Finish(w,true,"prompt failed");return false;
        }
    }
    private static void Finish(Window w,bool cancel,string reason) {
        if(window!=w)return;window=null;
        var lease=w.Prompt;w.Prompt=null;
        try{lease?.Dispose();}catch(Exception ex){Main.Log?.Error("[Spellthief] level20 prompt dispose: "+ex);}
        if(cancel&&w.Inserted?.IsFinished==false)
            try{w.Inserted.Interrupt(true);}catch(Exception ex){Main.Log?.Error("[Spellthief] level20 command interrupt: "+ex);}
        Main.Log?.Log("[Spellthief] level20 original released: "+reason+"; debt="+w.DebtCommitted+
            "; result="+w.Inserted?.Result);
    }

    internal static void Tick() {
        if(window is not {} w)return;
        if(!OriginalAlive(w)) {Finish(w,w.Inserted?.IsStarted!=true,"original no longer pending");return;}
        if(Time.unscaledTime>w.Deadline) {Finish(w,true,"timeout");return;}
        if(w.Inserted==null)return;
        if(w.Reactor?.IsInGame!=true||w.Reactor.State.IsDead) {Finish(w,true,"reactor invalid");return;}
        if((w.Inserted.IsFinished||!w.Reactor.Commands.ContainsOrQueued(w.Inserted))&&
           !Game.Instance.ProjectileController.HasLaunchedProjectile(w.Reactor,null))
            Finish(w,false,"native complete");
    }

    [HarmonyPatch(typeof(UnitCommandController),"ShouldStartCommand")]
    private static class NativeGate {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(UnitCommand command,ref bool __result) {
            if(window is not {} active||command==null||command==active.Inserted||
                command.IsStarted||command.Cutscene||command is UnitAttackOfOpportunity)return true;
            if(!OriginalAlive(active)){Finish(active,active.Inserted?.IsStarted!=true,"original invalid");return true;}
            // Prevent another Core window from being opened by the native gate
            // while the accepted borrowed invocation is completing.
            __result=false;return false;
        }
        // Give normal Core reactions precedence, then offer our instance-specific
        // choices only when native readiness actually permits the original.
        [HarmonyPriority(Priority.Last),HarmonyAfter("QqyxCore")]
        private static void Postfix(UnitCommand command,ref bool __result) {
            if(window is {} active) {
                if(!OriginalAlive(active)){Finish(active,active.Inserted?.IsStarted!=true,"original invalid");return;}
                if(command==active.Inserted||command==null||command.Cutscene||command.IsStarted||
                    command is UnitAttackOfOpportunity)return;
                __result=false;return;
            }
            if(!__result||trigger==null||!Combat||command==null||command.IsStarted||command.IsFinished||
                command.ReactionAction||command.Cutscene||command.Executor?.IsPlayerFaction!=false||
                command.Executor.State.IsDead||Turn?.Rider!=command.Executor||!Turn.IsActing||Turn.Mount!=null||
                ReactionApi.InProgress||Qqyx3RExpansion.Reactions.ReactionRuntime.Current!=null||
                Offered.TryGetValue(command,out _)||SpellthiefInterceptionBridge.IsCommitted(command))return;
            if(command is not UnitAttack && command is not UnitUseAbility)return;
            if(Open(command))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommandController),"TickCommand")]
    private static class HoldOriginal {
        private static bool Prefix(UnitCommand command) {
            if(window is not {} w || !OriginalAlive(w))return true;
            return command!=w.Original;
        }
    }
    [HarmonyPatch(typeof(TurnController),"Tick")]
    private static class HoldOuterTurn {
        private static bool Prefix(TurnController __instance)=>
            window is not {} w || !ReferenceEquals(w.Turn,__instance)||!OriginalAlive(w);
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.CanEndTurn))]
    private static class HoldEnd {
        private static void Postfix(TurnController __instance,ref bool __result) {
            if(window is {} w && ReferenceEquals(w.Turn,__instance)&&OriginalAlive(w))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommand),nameof(UnitCommand.Start))]
    private static class NativeDebt {
        private static bool Prefix(UnitCommand __instance) {
            if(window is not {} w||!ReferenceEquals(w.Inserted,__instance))return true;
            try {
                var currentTarget=w.Inserted.Target;
                bool sameTarget=w.Target!=null && currentTarget!=null &&
                    (w.Target.IsUnit ? ReferenceEquals(w.Target.Unit,currentTarget.Unit) && currentTarget.IsUnit :
                     !currentTarget.IsUnit && (w.Target.Point-currentTarget.Point).sqrMagnitude<.0001f);
                if(OriginalAlive(w)&&ActorReady(w.Reactor,w,false)&&sameTarget&&
                    IsExactLiveLoan(w.Reactor,w.EntryId,w.FactId,w.Inserted.Ability)&&
                    LegalTarget(w.Inserted.Ability,currentTarget)&&w.Inserted.IsUnitCloseEnough())return true;
            } catch(Exception ex) { Main.Log?.Error("[Spellthief] level20 native Start guard: "+ex); }
            Finish(w,true,"native start no longer valid");return false;
        }
        private static void Postfix(UnitCommand __instance) {
            if(window is not {} w||!ReferenceEquals(w.Inserted,__instance)||w.DebtCommitted||
                !__instance.IsStarted||__instance.IsFinished)return;
            try {w.DebtCommitted=ImmediateActionDebt.Commit(w.Reactor);}
            catch(Exception ex){Main.Log?.Error("[Spellthief] level20 native debt guard: "+ex);}
            if(!w.DebtCommitted)Finish(w,true,"swift debt unavailable");
            else Main.Log?.Log("[Spellthief] level20 borrowed next swift after native Start");
        }
    }
}
