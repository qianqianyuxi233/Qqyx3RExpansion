using QqyxCore.Reactions;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Clicks;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View;
using Pathfinding;
using Qqyx3RExpansion.Reactions;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal static class WhiteRavenResponse {
    private sealed class Batch {
        internal UnitEntityData Source, Target;
        internal TurnController Outer;
        internal Queue<UnitEntityData> Queue;
        internal WhiteRavenChargeHooks.Charge Lead, Charge;
        internal UnitEntityData Actor;
        internal UnitCommand Command;
        internal IDisposable Prompt;
        internal bool Aim, PathPending, Stun, Tactical;
        internal float Deadline, MoveSeconds;
        internal int Accuracy;
        internal string Error;
    }
    private static Batch batch;
    private static ReactionTriggerSource<WhiteRavenReactionOffer> chargeTrigger, advanceTrigger, tacticalTrigger;
    internal static void RegisterTriggers() {
        chargeTrigger = ReactionApi.RegisterTrigger<WhiteRavenReactionOffer>("Qqyx3R.WhiteRaven.WarMastersCharge","军神冲锋");
        advanceTrigger = ReactionApi.RegisterTrigger<WhiteRavenReactionOffer>("Qqyx3R.WhiteRaven.OrderForgedFromChaos","乱中求治");
        tacticalTrigger = ReactionApi.RegisterTrigger<WhiteRavenReactionOffer>("Qqyx3R.WhiteRaven.TacticalStrike","战术打击");
        Main.Log?.Log("[NineSwords] White Raven registered three custom Core trigger sources.");
    }
    internal static bool Active => batch!=null;
    internal static void Abort() {
        var b=batch;batch=null;
        if(b!=null)Stop(b);
    }
    internal static bool Lost => batch is { } b && (!WhiteRaven.IsTb || b.Source?.IsInCombat!=true || b.Source.State.IsDead ||
        Game.Instance?.TurnBasedCombatController?.CurrentTurn!=b.Outer || b.Target?.State.IsDead==true);
    private static Batch New(UnitEntityData u,UnitEntityData target,IEnumerable<UnitEntityData> units) => new() {
        Source=u,Target=target,Queue=new Queue<UnitEntityData>(Order(units)),Outer=Game.Instance.TurnBasedCombatController.CurrentTurn
    };
    internal static UnitEntityData[] Order(IEnumerable<UnitEntityData> list) {
        var sorted=Game.Instance?.TurnBasedCombatController?.SortedUnits?.ToArray() ?? Array.Empty<UnitEntityData>();
        return list.Distinct().OrderBy(x=>{ int i=Array.IndexOf(sorted,x);return i<0?int.MaxValue:i; })
            .ThenBy(x=>x.UniqueId,StringComparer.Ordinal).ToArray();
    }
    private static bool CanRespond(UnitEntityData unit,UnitEntityData target) =>
        unit?.IsDirectlyControllable==true && unit.IsInCombat && unit.State.CanMove && unit.State.CanAct &&
        (target==null ? unit.GetSaddledUnit()==null :
         ImmediateActionDebt.CanUse(unit) && WhiteRaven.CanNativeCharge(unit,target));

    internal static WhiteRavenChargeHooks.Charge LeadCharge(UnitEntityData unit,UnitEntityData target) {
        var allies=WhiteRavenRules.Friends(unit,30).Where(x=>x!=unit).Distinct().ToArray();
        var candidates=WhiteRavenPolicy.ChargeBonusCandidates(allies,x=>WhiteRaven.CanNativeCharge(x,target));
        int bonus=WhiteRavenPolicy.ChargeAttackBonus(candidates.Length);
        batch=New(unit,target,candidates);batch.Accuracy=bonus;batch.Deadline=Time.unscaledTime+35f;
        return batch.Lead=new(unit,unit,target,50,bonus,false);
    }
    internal static WhiteRavenChargeHooks.Charge MemberCharge(UnitEntityData actor,UnitEntityData target) =>
        batch?.Actor==actor && batch.Target==target ? batch.Charge : null;
    internal static void ChargeHit(WhiteRavenChargeHooks.Charge c) {
        if(batch is not {} b || b.Charge!=c || c.Cancelled || !WhiteRavenPolicy.ShouldStun(b.Lead?.Hit==true,c.Hit,b.Stun))return;
        b.Stun=true;
        WhiteRavenRules.Buff(c.Target,WhiteRaven.Stun,b.Source,1);
    }
    internal static void StartMovement(UnitEntityData unit) {
        if(!WhiteRaven.IsTb || batch!=null || ReactionBusy())return;
        batch=New(unit,null,WhiteRavenRules.Friends(unit,30).Where(x=>x!=unit && CanRespond(x,null)));
    }

    internal static void StartTactical(UnitEntityData unit,UnitEntityData target) {
        if(!WhiteRaven.IsTb || batch!=null || ReactionBusy() || target?.View==null)return;
        batch=New(unit,null,WhiteRavenRules.Friends(unit,120).Where(x=>x!=unit && CanRespond(x,null) &&
            x.DistanceTo(target)<=x.Corpulence+target.Corpulence+WhiteRavenRules.Ft(5)));
        batch.Tactical=true;
    }

    private static bool Finished(UnitEntityData actor,UnitCommand cmd) => cmd==null ||
        cmd.IsFinished || !actor.Commands.ContainsOrQueued(cmd);
    private static bool FinishedCharge(WhiteRavenChargeHooks.Charge c) =>
        WhiteRavenPolicy.AttackSequenceFinished(c.DeliveryComplete,c.Command!=null,Finished(c.Actor,c.Command),
            c.Command!=null && Game.Instance.ProjectileController.HasLaunchedProjectile(c.Actor,null));
    private static bool ReactionBusy() {
        return ReactionRuntime.Current!=null || ReactionApi.InProgress;
    }
    internal static void Tick() {
        if(batch is not {} b)return;
        if(Lost){Stop(b);return;}
        if(b.Lead!=null && !FinishedCharge(b.Lead)) { if(b.Actor==null && Time.unscaledTime>b.Deadline)Stop(b);return; }
        if (b.Command!=null) {
            if(Time.unscaledTime>b.Deadline || b.Actor?.IsInCombat!=true || b.Actor.State.IsDead) { CancelWork(b);Advance(b); }
            else if(Finished(b.Actor,b.Command) && (b.Charge==null ||
                FinishedCharge(b.Charge) || !b.Command.IsActed && b.Charge.Command==null)) Advance(b);
            return;
        }
        if(b.Actor!=null) {
            if(!CanRespond(b.Actor,b.Target) || Time.unscaledTime>b.Deadline)Advance(b);
            return;
        }
        if(ReactionBusy())return;
        while(b.Queue.TryDequeueCompat(out var a)) {
            if(!CanRespond(a,b.Target))continue;
            b.Actor=a;b.Deadline=Time.unscaledTime+45f;
            if(OpenPrompt(b,a))return;
            Advance(b);
        }
        Stop(b);
    }
    private static bool OpenPrompt(Batch b,UnitEntityData actor) {
        var trigger=b.Target!=null?chargeTrigger:b.Tactical?tacticalTrigger:advanceTrigger;
        if(trigger==null)return false;
        bool valid()=>batch==b && b.Actor==actor && !Lost && CanRespond(actor,b.Target);
        bool Apply() {
            if(!valid())return false;
            if(b.Target==null){b.Aim=true;return true;}
            b.Charge=new(b.Source,actor,b.Target,25,b.Accuracy,true);
            var cmd=new UnitUseAbility(new AbilityData(WhiteRaven.AllyCharge,actor.Descriptor),
                new TargetWrapper(b.Target),UnitCommand.CommandType.Free);
            Submit(b,cmd);
            return b.Command==cmd;
        }
        var payload=new WhiteRavenReactionOffer(b.Source,actor,b.Target,b.Target!=null?0:b.Tactical?5:actor.CurrentSpeedMps*3/.3048f);
        var option=new ReactionPromptChoice("respond",b.Target!=null?"冲锋":"选择移动地点",Apply,actor.CharacterName,valid);
        b.Prompt=trigger.TryPrompt(payload,actor.CharacterName,valid,r=>{
            if(batch!=b || b.Actor!=actor)return;
            b.Prompt=null;
            if(r.Outcome!=ReactionPromptOutcome.Accepted || b.Command==null && !b.Aim){CancelWork(b);Advance(b);}
        },new[]{option});
        return b.Prompt!=null;
    }
    private static bool TryDequeueCompat<T>(this Queue<T> q,out T value) {
        if(q.Count==0){value=default;return false;}value=q.Dequeue();return true;
    }
    private static void Advance(Batch b) {
        if(b.Tactical && b.Command!=null)WhiteRavenRules.Remove(b.Actor,WhiteRaven.ChargeProtection);
        b.Actor=null;b.Command=null;b.Charge=null;b.Aim=false;b.PathPending=false;b.Error=null;
        var prompt=b.Prompt;b.Prompt=null;prompt?.Dispose();
    }
    private static void CancelWork(Batch b,bool includeLead=false) {
        // Invalidate the iterator/queued strike before interrupting; cleanup must never enqueue a late hit.
        WhiteRavenPolicy.AbortSequence(()=>b.Charge?.Cancel(),includeLead?()=>b.Lead?.Cancel():null,
            ()=>{if(b.Command?.IsFinished==false)b.Command.Interrupt(true);});
    }
    private static void Stop(Batch b) {
        batch=null;
        var prompt=b.Prompt;b.Prompt=null;prompt?.Dispose();
        CancelWork(b,includeLead:true);

        if(b.Tactical && b.Command!=null)WhiteRavenRules.Remove(b.Actor,WhiteRaven.ChargeProtection);
        if(b.Actor!=null && b.Target==null)b.Actor.View?.StopMoving();
        batch=null;
    }

    internal static void Draw() {
        if(batch is not { Actor:not null,Command:null,Aim:true } b || ReactionBusy())return;
        GUILayout.BeginArea(new Rect((Screen.width-440)/2f,90,440,150),GUI.skin.box);
        GUILayout.Label((b.Target==null?(b.Tactical?"战术打击":"乱中求治"):"军神冲锋")+" · "+b.Actor.CharacterName);
        if(!string.IsNullOrEmpty(b.Error))GUILayout.Label(b.Error);
        if(b.Aim) {
            GUILayout.Label("点地图上的可达地点。只获得一次移动。");
            if(GUILayout.Button("取消选点"))Advance(b);
        } else if(GUILayout.Button(b.Target==null?"选择移动地点":"向 "+b.Target.CharacterName+" 冲锋")) {
            if(b.Target==null)b.Aim=true;
            else if(CanRespond(b.Actor,b.Target)) {
                b.Charge=new(b.Source,b.Actor,b.Target,25,b.Accuracy,true);
                Submit(b,new UnitUseAbility(new AbilityData(WhiteRaven.AllyCharge,b.Actor.Descriptor),
                    new TargetWrapper(b.Target),UnitCommand.CommandType.Free));
            }
        }
        if(GUILayout.Button("不反应"))Advance(b);
        GUILayout.EndArea();
    }

    private static void Ground(Batch b) {
        if(b.PathPending || !Input.GetMouseButtonDown(0) || AstarPath.active==null)return;
        var screen=Input.mousePosition;
        if(new Rect((Screen.width-440)/2f,90,440,150).Contains(new Vector2(screen.x,Screen.height-screen.y)))return;
        Game.Instance.DefaultPointerController.SelectClickObject(screen,out var hit,out var point,out _);
        if(hit==null || !PointerController.IsGround(hit))return;
        var actor=b.Actor;
        var speed=actor.CurrentSpeedMps;
        float distance=b.Tactical?WhiteRavenRules.Ft(5):speed*3f; if(speed<=0 || Vector3.Distance(actor.Position,point)>.05f+distance){b.Error="地点超出一次移动的距离。";return;}
        b.PathPending=true;
        var path=ABPath.Construct(actor.Position,point,p=>{
            if(batch!=b || !b.Aim || b.Actor!=actor || b.Command!=null)return;
            b.PathPending=false;
            float traveled=0;var points=p.vectorPath;
            if(p.error || points==null || points.Count<2){b.Error="没有可用路线。";return;}
            for(int i=1;i<points.Count;i++)traveled+=Vector3.Distance(points[i-1],points[i]);
            if(traveled>distance+.05f){b.Error="这条路线超出一次移动的距离。";return;}
            b.MoveSeconds=distance/speed;b.Aim=false;
            Submit(b,new UnitMoveTo(point){PreventInterrupt=true});
        });
        AstarPath.StartPath(path);
    }
    private static void Submit(Batch b,UnitCommand cmd) {
        if(!CanRespond(b.Actor,b.Target)){Advance(b);return;}
        b.Command=cmd;b.Deadline=Time.unscaledTime+30f;
        cmd.ReactionAction=true;cmd.IgnoreCooldown(null);
        if(b.Tactical)WhiteRavenRules.Buff(b.Actor,WhiteRaven.ChargeProtection,b.Source,-1); b.Actor.Commands.Run(cmd);
        if(!b.Actor.Commands.ContainsOrQueued(cmd)){CancelWork(b);Advance(b);}
    }

    [HarmonyPatch(typeof(UnitCommand),nameof(UnitCommand.Start))]
    private static class Debt {
        static void Postfix(UnitCommand __instance) {
            if(batch is {Charge:not null} b && b.Command==__instance && __instance.IsStarted && !__instance.IsFinished)
                ImmediateActionDebt.Commit(b.Actor);
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.CanEndTurn))]
    private static class TurnGate {
        static void Postfix(TurnController __instance,ref bool __result) {
            if(batch?.Outer==__instance && !Lost)__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommandController),"ShouldStartCommand")]
    private static class CommandGate {
        static void Postfix(UnitCommand command,ref bool __result) {
            if(batch is not {} b || b.Actor==null || Lost)return;
            if(command==b.Command || WhiteRavenChargeHooks.IsBorrowed(command,b.Charge) || command is UnitAttackOfOpportunity ||
                command.IsStarted || command.Cutscene)return;
            __result=false;
        }
    }
    [HarmonyPatch(typeof(PointerController),nameof(PointerController.Tick))]
    private static class Pick {
        static bool Prefix(PointerController __instance) {
            if(batch is not {Aim:true,Command:null} b || Lost || Game.Instance.DefaultPointerController!=__instance)return true;
            Ground(b);return false;
        }
    }
    [HarmonyPatch(typeof(UnitMovementAgent),"CanMoveInTurnBased")]
    private static class Movement {
        static bool Prefix(UnitMovementAgent __instance,ref float deltaTime,ref bool __result) {
            if(batch is not {Command:not null,Actor:not null} b || Lost ||
                (__instance.Unit?.Data!=b.Actor && __instance.Unit?.Data!=b.Actor.GetSaddledUnit()))return true;
            if(!__instance.IsReallyMoving || __instance.Unit.IsCommandsPreventMovement || !b.Actor.State.CanMove) {
                __result=false;return false;
            }
            if(b.Target==null) {
                deltaTime=Mathf.Min(deltaTime,b.MoveSeconds);b.MoveSeconds-=deltaTime;
                if(deltaTime<=0f) { b.Actor.View?.StopMoving();b.Command.Interrupt(true); }
            }
            __result=deltaTime>0;return false;
        }
    }
}
