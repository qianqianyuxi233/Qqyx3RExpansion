#if QQYX_3R_112
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Combat;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;
using TurnBased.Controllers;
using UnityEngine;
using Kingmaker.View;

namespace Qqyx3RExpansion.Reactions;

internal sealed class ReactionSettings {
    internal ReactionTrigger Triggers;
    internal AbilityData Planned;
    internal bool PlanAttack;
}

internal sealed class ReactionPreferences {
    private readonly Dictionary<string,ReactionSettings> settings=new(StringComparer.Ordinal);
    private readonly HashSet<string> mutedFixed=new(StringComparer.Ordinal);
    internal bool IsFixedPromptEnabled(string settingsKey)=>!mutedFixed.Contains(settingsKey);
    internal void SetFixedPrompt(string settingsKey,bool enabled) {
        if(enabled)mutedFixed.Remove(settingsKey);
        else mutedFixed.Add(settingsKey);
    }
    internal bool PromptsFor(ReactionOption option)=>
        !option.Rules.FixedTriggers || IsFixedPromptEnabled(option.SettingsKey);
    internal ReactionTrigger TriggersFor(string id)=>settings.TryGetValue(id,out var s)?s.Triggers:ReactionTrigger.None;
    internal ReactionSettings For(string id) {
        if(!settings.TryGetValue(id,out var result))settings[id]=result=new();
        return result;
    }
}

internal static partial class ReactionRuntime {
    private sealed record Prepared(TurnController Turn,ReactionOption Source,AbilityData Choice,bool Attack,ReactionTrigger Triggers);
    internal sealed record Offer(UnitEntityData Reactor,ReactionOption Source,AbilityData Choice,bool Attack=false,bool FreeCounter=false,bool LegendaryFree=false);
    internal enum Stage { Prompt, Pick, Aim, Control, Running }
    internal sealed class Window {
        internal readonly TurnController Turn;
        internal readonly UnitCommand Original;
        internal readonly List<Offer> Offers;
        internal Offer Selected;
        internal AbilityData Action;
        internal bool Attack;
        internal UnitCommand Inserted;
        internal TurnController Inner;
        internal CombatController Controller;
        internal bool OuterDetached;
        internal UnitEntityData BeforeSelection;
        internal (float Standard,float Move,float Swift) BeforeActions;
        internal bool LoggedStarted;
        internal bool DirectDebtCommitted;
        internal Stage Stage;
        internal float Deadline;
        internal float MoveSeconds;
        internal string Error;
        internal Window(TurnController turn,UnitCommand original,List<Offer> offers) {
            Turn=turn; Original=original; Offers=offers;
            Deadline=Time.unscaledTime+120f;
        }
    }
    private static readonly ConditionalWeakTable<UnitEntityData,ReactionPreferences> Config=new();
    private static readonly Dictionary<UnitEntityData,Prepared> Readied=new();
    private static readonly ConditionalWeakTable<UnitCommand,object> Offered=new();
    private static readonly object WasOffered=new();
    internal static Window Current {get;private set;}
    [ThreadStatic] private static AbilityData checkingSource;
    internal static bool IsCheckingSource(AbilityData ability)=>ability!=null && ReferenceEquals(checkingSource,ability);
    internal static bool IsExecutingSource(AbilityData ability)=>Current?.Stage==Stage.Running &&
        Current.Inserted is UnitUseAbility command && ReferenceEquals(command.Ability,ability) &&
        Current.Selected?.Source.Budget==ReactionActionBudget.Invoke;
    internal static bool CanUseNormalSwift(AbilityData ability) {
        if(ability?.Caster?.Unit is not { } unit || Current!=null)return false;
        if(!unit.IsInCombat || !CombatController.IsInTurnBasedCombat())return true;
        var turn=Turn;
        return turn?.IsActing==true && (turn.Rider==unit || turn.Mount==unit);
    }
    internal static AbilityData Activating=>checkingSource;
    internal static ReactionPreferences For(UnitEntityData unit)=>Config.GetValue(unit,_=>new());
    internal static TurnController Turn=>Game.Instance?.TurnBasedCombatController?.CurrentTurn;
    private static bool Combat=>ReactionSpells.Ready && Game.Instance?.Player?.IsInCombat==true && CombatController.IsInTurnBasedCombat();
    private static bool Usable(UnitEntityData u)=>u?.IsInGame==true && u.IsInCombat && u.IsDirectlyControllable &&
        u.IsPlayerFaction && !u.State.IsDead && u.State.CanAct && u.View!=null && u.View.AgentOverride==null;
    private static bool CanCast(UnitEntityData u)=>Usable(u) && u.State.CanCast && !Game.Instance.TurnBasedCombatController.IsSurprised(u) && u.Commands.Empty;
    private static bool OriginalStillThere(Window w)=>w.Original.Executor?.IsInGame==true && !w.Original.IsFinished &&
        w.Original.Executor.Commands.Contains(w.Original);
    private static bool Holds(Window w)=>w!=null && Combat && (Turn==w.Turn || (w.Inner!=null && Turn==w.Inner)) && OriginalStillThere(w);

    internal static bool CanActivate(ReactionOption option,bool configuring=false) {
        var a=option?.Ability;
        var unit=a?.Caster?.Unit;
        if(unit?.State.CanAct!=true || !unit.State.CanCast || !ReactionCatalog.HasResources(a))return false;
        var rule=option.Rules;
        if(rule.RequiresSpellbook && a.Spellbook==null)return false;
        if(rule.UsesSwiftDebt && (configuring
            ? unit.Get<QqyxImmediateDebtPart>()?.Reserved==true
            : !ImmediateActionDebt.CanUse(unit)))return false;
        // A direct psionic activation must run through the native command so that
        // the psionic transaction can reserve and settle PP. A readied effect has
        // already paid its preparation cost, and never spends it again at release.
        if(!rule.RequiresPreparation && rule.Budget!=ReactionActionBudget.Invoke &&
            PsionicAbilityAdapter.Mark(a)!=null)return false;
        if(rule.Budget==ReactionActionBudget.Move && unit.CurrentSpeedMps<=0f)return false;
        var prior=checkingSource;
        try { checkingSource=a; return a.IsAvailableForCast; }
        finally { checkingSource=prior; }
    }

    internal static ReactionOption[] Available(UnitEntityData unit) {
        if(unit?.IsDirectlyControllable!=true || !unit.IsInGame || !unit.State.CanAct || !unit.State.CanCast)
            return Array.Empty<ReactionOption>();
        var options=ReactionCatalog.Options(unit,configuring:true)
            .Concat(PerceptionOptions(unit,configuring:true).Take(1));
        if(Readied.TryGetValue(unit,out var ready) && PreparedActionAvailable(unit,ready))
            options=new[]{ready.Source}.Concat(options);
        return options.GroupBy(o=>o.SettingsKey,StringComparer.Ordinal).Select(g=>g.First())
            .OrderBy(o=>o.SettingsTitle,StringComparer.CurrentCulture).ToArray();
    }
    private static bool PreparedActionAvailable(UnitEntityData u,Prepared ready)=>
        ready.Attack?MayAttack(u):ready.Choice!=null?NativeStandard(ready.Choice):
            MayAttack(u) || Standard(u).Length>0;

    internal static bool MayAttack(UnitEntityData unit)=>unit?.State.CanAct==true &&
        !unit.State.HasCondition(UnitCondition.CantUseStandardActions) && !unit.State.HasCondition(UnitCondition.CanNotAttack);
    private static bool NativeStandard(AbilityData a)=>a?.Blueprint!=null && ReactionCatalog.Profile(a)==null &&
        a.Blueprint.ActionType==UnitCommand.CommandType.Standard && !a.Blueprint.IsFullRoundAction &&
        a.ActionType==UnitCommand.CommandType.Standard && !a.RequireFullRoundAction && !a.Blueprint.HasVariants &&
        ReactionCatalog.HasResources(a) && a.IsAvailableForCast;
    internal static AbilityData[] Standard(UnitEntityData unit)=>ReactionCatalog.OwnAbilities(unit).Where(NativeStandard)
        .GroupBy(a=>a.Name).Select(g=>g.First()).OrderBy(a=>a.Name).ToArray();
    internal static bool CanPrepare(AbilityData ability) {
        var unit=ability?.Caster?.Unit;
        var rule=ReactionCatalog.Profile(ability);
        if(!Combat || !Usable(unit) || rule?.RequiresPreparation!=true || Turn?.Rider!=unit ||
            Turn.Mount!=null || Readied.ContainsKey(unit) || !ReactionCatalog.HasResources(ability))return false;
        var p=For(unit).For(ability.Blueprint.AssetGuid.ToString());
        return rule.EffectiveTriggers(p.Triggers)!=ReactionTrigger.None &&
            (PsionicAbilityAdapter.SelectedChoice(ability).Extra>=2 || (p.PlanAttack?MayAttack(unit):NativeStandard(p.Planned)));
    }
    internal static void Prepare(AbilityData ability,bool chooseAtRelease) {
        var unit=ability?.Caster?.Unit;
        var rules=ReactionCatalog.Profile(ability);
        if(unit==null || rules?.RequiresPreparation!=true || Turn?.Rider!=unit || Readied.ContainsKey(unit))return;
        var source=new ReactionOption(ability,rules,true);
        var p=For(unit).For(source.Key);
        Readied[unit]=new(Turn,source,chooseAtRelease?null:p.Planned,!chooseAtRelease && p.PlanAttack,
            rules.EffectiveTriggers(p.Triggers));
    }
    private static List<Offer> Candidates(UnitCommand command,bool attack) {
        var list=new List<Offer>();
        var enemy=command.Executor;
        var victim=attack?command.TargetUnit:null;
        if(attack && (victim?.IsInGame!=true || victim.State.IsDead))return list;
        foreach(var unit in Game.Instance.Player.Party) {
            if(!CanCast(unit) || !enemy.IsEnemy(unit))continue;
            // Use the command's actual defender and the game's ally classification;
            // an allied summon can be defended but isn't added as a reaction caster.
            var trigger=attack?ReactionTriggerRules.AttackFor(victim==unit,victim!=unit &&
                !unit.IsEnemy(victim) && unit.IsAlly(victim)):ReactionTrigger.EnemySpell;
            if(trigger==ReactionTrigger.None)continue;
            var p=For(unit);
            if(Readied.TryGetValue(unit,out var ready) && p.PromptsFor(ready.Source) && (ready.Triggers&trigger)!=0 &&
                ReactionCatalog.MatchesContext(ready.Source,command,unit,trigger) && PreparedActionAvailable(unit,ready))
                list.Add(new(unit,ready.Source,ready.Choice,ready.Attack));
            if(!attack)AddPerceptionOffers(list,unit,command);
            foreach(var o in ReactionCatalog.Options(unit,include:o=>!o.Rules.RequiresPreparation && p.PromptsFor(o) &&
                    (o.Rules.EffectiveTriggers(p.TriggersFor(o.Key))&trigger)!=0 &&
                    ReactionCatalog.MatchesContext(o,command,unit,trigger))
                .GroupBy(o=>o.Key,StringComparer.Ordinal).Select(g=>g.First())) {
                if(PsionL10LegendaryDispel.IsCounter(o.Ability) && !CanReachCounter(o.Ability,enemy))continue;
                if(o.Budget!=ReactionActionBudget.Standard || MayAttack(unit) || Standard(unit).Length>0 ||
                    (command is UnitUseAbility spell && IsCounterable(spell) && CounterChoices(unit,enemy).Any()))
                    list.Add(new(unit,o,null,LegendaryFree:PsionL10LegendaryDispel.IsFreeCounter(o.Ability)));
            }
        }
        return list;
    }

    internal static void Accept(Offer offer) {
        var w=Current;
        if(w==null || w.Stage!=Stage.Prompt || !w.Offers.Contains(offer) || !CanCast(offer.Reactor))return;
        if(!For(offer.Reactor).PromptsFor(offer.Source) ||
            (!offer.Source.Armed && (!CanActivate(offer.Source) || !MatchesOfferedContext(w,offer)))) {
            w.Error=ReactionSpells.L("That reaction is no longer available.","这个反应已不可用。");return;
        }
        w.Selected=offer;
        if(ReactionSpellBattleRing.IsCounter(offer.Source.Ability)) {
            w.Error=null;
            CompleteRing(w);
            return;
        }
        if(offer.FreeCounter || PsionL10LegendaryDispel.IsCounter(offer.Source.Ability)) {
            w.Error=null;
            w.Action=offer.Source.Ability;
            w.Stage=Stage.Aim;
            var caster=w.Original.Executor;
            SelectTarget(caster,caster.Position);
            return;
        }
        if(offer.Source.Budget is ReactionActionBudget.Move or ReactionActionBudget.Standard) {
            if(!EnterControl(w) && Current==w) {
                w.Selected=null;
                w.Error=ReactionSpells.L("Cannot give control to that character.","无法交接该角色的控制权。");
            }
            return;
        }
        if(offer.Source.Budget==ReactionActionBudget.Invoke) {
            w.Action=offer.Source.Ability; w.Stage=Stage.Aim; w.Error=null;
            if(w.Action.Range==AbilityRange.Personal)SelectTarget(offer.Reactor,offer.Reactor.Position);
            return;
        }

    }
    private static bool MatchesOfferedContext(Window w,Offer offer) {
        if(offer.FreeCounter)return CanUsePerception(offer,w);
        if(PsionL10LegendaryDispel.IsCounter(offer.Source.Ability) && !CanReachCounter(offer.Source.Ability,w.Original.Executor))
            return false;
        if(!offer.Source.Rules.FixedTriggers)return true;
        var defender=w.Original.TargetUnit;
        var observed=w.Original is UnitAttack
            ? ReactionTriggerRules.AttackFor(defender==offer.Reactor,defender!=null && defender!=offer.Reactor &&
                !offer.Reactor.IsEnemy(defender) && offer.Reactor.IsAlly(defender))
            : ReactionTrigger.EnemySpell;
        return (observed&offer.Source.Rules.SupportedTriggers)!=0 &&
            ReactionCatalog.MatchesContext(offer.Source,w.Original,offer.Reactor,observed);
    }

    internal static void Aim(AbilityData ability) {
        var w=Current;
        if(w?.Selected==null || !NativeStandard(ability) || ability.Caster.Unit!=w.Selected.Reactor)return;
        w.Attack=false;
        w.Action=ability;
        w.Stage=Stage.Aim;
        w.Error=null;
        if(ability.Range==AbilityRange.Personal) SelectTarget(w.Selected.Reactor,w.Selected.Reactor.Position);
    }
    internal static void AimAttack() {
        if(Current?.Selected is not { } item || !MayAttack(item.Reactor))return;
        Current.Action=null;
        Current.Attack=true;
        Current.Stage=Stage.Aim;
        Current.Error=null;
    }
    internal static void Skip()=>End(Current?.Stage==Stage.Running,true);
    internal static void SelectTarget(UnitEntityData target,Vector3 point) {
        var w=Current;
        if(w?.Stage!=Stage.Aim || w.Selected==null)return;
        var offer=w.Selected;
        var u=offer.Reactor;
        if(!Holds(w) || !CanCast(u)){ End(false,true);return; }
        if(offer.LegendaryFree && !LegendaryCounterCredit.FreeEligible(offer.Source.Ability)) {
            w.Error=ReactionSpells.L("The free counter is no longer available.","本轮免费反制已不可用。");
            w.Selected=null; w.Stage=Stage.Prompt; return;
        }
        if(offer.FreeCounter && !CanUsePerception(offer,w)) {
            w.Error=C("Battlemagic Perception is no longer available.","洞察战法已不可用。");
            w.Selected=null; w.Stage=Stage.Prompt; return;
        }
        if(offer.Source.Rules.GroundTargetOnly && (target!=null || float.IsNaN(point.sqrMagnitude) ||
            float.IsInfinity(point.sqrMagnitude))) {
            w.Error=ReactionSpells.L("Choose a valid ground point.","请选择有效地面。");
            return;
        }
        UnitCommand command;
        if(offer.Source.Budget==ReactionActionBudget.Move) {
            float distance=Vector3.Distance(u.Position,point);
            if(target!=null || distance<0.1f || distance>u.CurrentSpeedMps*3f || u.CurrentSpeedMps<=0f) {
                w.Error=ReactionSpells.L("Choose nearby ground within one move.","请选择一次移动范围内的地面。"); return;
            }
            command=new UnitMoveTo(point){PreventInterrupt=true};
            w.MoveSeconds=3f;
        } else if(w.Attack) {
            if(!MayAttack(u) || target?.IsInGame!=true || target.State.IsDead || !u.IsEnemy(target)) {
                w.Error=ReactionSpells.L("Choose an enemy within weapon reach.","请选择武器射程内的敌人。");return;
            }
            command=new UnitAttack(target){IsSingleAttack=true};
        } else {
            var a=w.Action;
            var t=target!=null?new TargetWrapper(target):new TargetWrapper(point);
            bool allowed=offer.Source.Budget==ReactionActionBudget.Invoke?CanActivate(offer.Source):NativeStandard(a);
            if(!allowed || a==null || !a.CanTarget(t)) {
                w.Error=ReactionSpells.L("That target is unavailable or requires movement.","这个目标不合法，或需要先移动。");return;
            }
            command=offer.FreeCounter || offer.LegendaryFree?new UnitUseAbility(a,t,UnitCommand.CommandType.Free):new UnitUseAbility(a,t);
        }
        if(command is not UnitMoveTo) {
            try { command.Init(u); }
            catch(Exception ex) { Main.Log?.Log("[Reaction] could not build action: "+ex.Message);return; }
            if(!command.IsUnitCloseEnough()) {
                w.Error=ReactionSpells.L("That target is out of reach or line of sight.","这个目标超出范围或被阻挡。");return;
            }
        }

        if(offer.Source.Armed) {
            if(!Readied.TryGetValue(u,out var ready) || ready.Source!=offer.Source || !Readied.Remove(u)) {
                End(false,true);return;
            }
        } else {
            var source=offer.Source;
            if(!CanActivate(source) || !SpendGrant(source)) {
                w.Error=ReactionSpells.L("That reaction is no longer available.","这个反应或所需资源已不可用。");return;
            }
            // Direct invocation settles its debt only after native submission succeeds.
        }
        command.ReactionAction=true;
        command.IgnoreCooldown(null);
        w.Inserted=command;
        w.Stage=Stage.Running;
        w.Deadline=Time.unscaledTime+25f;
        try {
            u.Commands.Run(command);
            if(!u.Commands.Contains(command)) {End(false,false);return;}
            Main.Log?.Log("[Reaction] direct ability queued " + offer.Source.Title);
        } catch(Exception ex) { Main.Log?.Error("Reaction command: "+ex);End(true,true); }
    }
    // Native OnRun registers ReactionAction with the interrupted turn before its first tick.
    // Keep native spell/PP payment, and only borrow the next Swift once casting has really started.
    [HarmonyPatch(typeof(UnitCommand),nameof(UnitCommand.Start))]
    private static class DirectInvokeStarted {
        private static void Postfix(UnitCommand __instance) {
            var w=Current;
            if(w?.Stage!=Stage.Running || w.DirectDebtCommitted || w.Inserted!=__instance ||
                w.Selected.Source.Budget!=ReactionActionBudget.Invoke ||
                w.Selected.Source.Armed || w.Selected.LegendaryFree || !w.Selected.Source.Rules.UsesSwiftDebt ||
                !__instance.IsStarted || __instance.IsFinished)return;
            w.DirectDebtCommitted=ImmediateActionDebt.Commit(w.Selected.Reactor);
        }
    }

    private static bool SpendGrant(ReactionOption source) {
        // Native invocation settles charges/PP through its own command.
        if(source.Budget==ReactionActionBudget.Invoke)return true;
        var a=source.Ability;
        if(a.Spellbook!=null)return a.Spellbook.Spend(a);
        a.Spend();
        return true;
    }
    private static void End(bool chargePenalty,bool stop) {
        var w=Current;
        if(w==null)return;
        Current=null;
        if(stop && w.Inserted?.IsFinished==false) {
            if(w.Inserted is UnitMoveTo)w.Selected.Reactor.View?.StopMoving();
            w.Inserted.Interrupt(true);
        }
        try { CloseControl(w); }
        catch(Exception e) { Main.Log?.Error("[Reaction] restoring original controls: "+e); }
        Main.Log?.Log("[Reaction] release original "+w.Original.GetType().Name+"; spent="+chargePenalty+"; result="+w.Inserted?.Result);
        if(chargePenalty && w.Selected?.Source.Rules.DazeAfterUse==true && !w.Selected.Reactor.State.IsDead) {
            var u=w.Selected.Reactor;
            u.Descriptor.AddBuff(ReactionSpells.Dazed,null,TimeSpan.FromSeconds(18));
            u.Ensure<QqyxCelerityAftermath>().Active=true;
        }
    }
    internal static void Tick() {
        if(!Combat)Readied.Clear();
        else {
            // The temporary controller gives input, not the readied unit's real next turn.
            var turn=Current?.Inner!=null ? Current.Turn : Turn;
            foreach(var kv in Readied.ToArray())
                if(!Usable(kv.Key) || (turn?.Rider==kv.Key && turn!=kv.Value.Turn))
                    Readied.Remove(kv.Key);
        }
        var w=Current;
        if(w==null)return;
        bool spent=w.Stage==Stage.Running;
        if(!ReactionHud.CanContinue || !Holds(w) || Time.unscaledTime>w.Deadline || (w.Selected!=null && !Usable(w.Selected.Reactor)))End(spent,true);
        else if(spent && (w.Inserted.IsFinished || !w.Selected.Reactor.Commands.ContainsOrQueued(w.Inserted)) &&
            !Game.Instance.ProjectileController.HasLaunchedProjectile(w.Selected.Reactor,null))End(true,false);
        else if(spent && !w.LoggedStarted && w.Inserted.IsStarted) {
            w.LoggedStarted=true;
            Main.Log?.Log("[Reaction] started "+w.Inserted.GetType().Name);
        }
    }

    // Do not replace the enemy command; defer only after the game's own readiness checks.
    [HarmonyPatch(typeof(UnitCommandController),"ShouldStartCommand")]
    private static class BeforeStart {
        private static void Postfix(UnitCommand command,ref bool __result) {
            if(!__result || !Combat || !ReactionHud.CanPrompt || Current!=null || command.IsStarted || command.ReactionAction ||
                command.Cutscene || command.Executor.IsPlayerFaction || Turn?.Rider!=command.Executor ||
                !Turn.IsActing || Turn.Mount!=null || Offered.TryGetValue(command,out _))return;
            bool attack=command is UnitAttack;
            if(!attack && !(command is UnitUseAbility use && use.Ability?.Blueprint is { } magic &&
                ReactionTriggerRules.IsEnemyMagic(magic.Type,use.Ability.SourceItem!=null || use.Ability.SourceItemForTouch!=null)))return;
            var offers=Candidates(command,attack);
            if(offers.Count==0)return;
            Offered.Add(command,WasOffered);
            Current=new(Turn,command,offers);
            __result=false;
            Main.Log?.Log("[Reaction] held "+command.GetType().Name+
                (command is UnitUseAbility cast ? $" {cast.Ability.Name} ({cast.Ability.Blueprint.Type}); counterable={IsCounterable(cast)}" : ""));
        }
    }
    [HarmonyPatch(typeof(UnitCommandController),"TickCommand")]
    private static class HoldCommand {
        private static bool Prefix(UnitCommand command) {
            var w=Current;
            if(!Holds(w))return true;
            // Do not let the recorded actor begin a second command while its first is held.
            if(command.Executor==w.Original.Executor)return false;
            if(command!=w.Inserted)return true;
            if(command is UnitMoveTo || command.IsStarted || command.IsUnitCloseEnough())return true;
            w.Error=ReactionSpells.L("The target ended outside reach.","目标已超出范围。");
            End(true,true);
            return false;
        }
    }
    [HarmonyPatch(typeof(TurnController),"Tick")]
    private static class HoldTurn {
        private static bool Prefix(TurnController __instance)=>Current?.Turn!=__instance || !Holds(Current);
    }
    [HarmonyPatch(typeof(UnitMovementAgent),"CanMoveInTurnBased")]
    private static class ReactionMovementBudget {
        private static bool Prefix(UnitMovementAgent __instance,ref float deltaTime,ref bool __result) {
            var w=Current;
            if(w?.Inner!=null || w?.Inserted is not UnitMoveTo || __instance.Unit?.Data!=w.Selected.Reactor || !Holds(w))return true;
            __result=false;
            if(!__instance.IsReallyMoving || __instance.Unit.IsCommandsPreventMovement ||
                __instance.Unit.AnimationManager?.IsPreventingMovement==true)return false;
            deltaTime=Mathf.Min(deltaTime,w.MoveSeconds);
            w.MoveSeconds-=deltaTime;
            if(deltaTime<=0f) { __instance.Unit.StopMoving(); End(true,true); }
            else __result=true;
            // This narrowly admits the reaction unit's normal path traversal; do not debit the held enemy's move.
            return false;
        }
    }
}
public sealed class QqyxCelerityAftermath : UnitPart,Kingmaker.PubSubSystem.ITurnBasedUnitTurnEndedHandler,Kingmaker.PubSubSystem.IGlobalSubscriber {
    [Newtonsoft.Json.JsonProperty] internal bool Active;
    internal void Release()=>HandleUnitTurnEnded(Owner);
    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if(unit!=Owner || !Active)return;
        Owner.Buffs.GetBuff(ReactionSpells.Dazed)?.Remove();
        Active=false;
    }
}
#endif

