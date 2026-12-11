#if QQYX_3R_112
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Qqyx3RExpansion.Counterspells;
using Qqyx3RExpansion.Psionics;
using UnityEngine;

namespace Qqyx3RExpansion.Reactions;

public sealed class QqyxCounterspellOnly : BlueprintComponent,IAbilityRestriction,IAbilityTargetRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>ReactionRuntime.CanUseCounterVariant(ability);
    public string GetAbilityRestrictionUIText()=>ReactionSpells.L(
        "Only against the spellcaster in an active counterspell reaction.","只能在法术反制窗口中，对正在施法的敌人使用。");
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>
        ReactionRuntime.IsCounterTarget(caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        ReactionRuntime.CounterTargetError(caster,target?.Unit);
}

// The prompt only observes eligible, not-yet-started spells. Actual reach uses
// this power's native AbilityData during discovery and when the offer is accepted.
public sealed class QqyxIndependentCounterTrigger : BlueprintComponent,IReactionTriggerFilter {
    public bool MatchesReactionTrigger(UnitCommand command,UnitEntityData reactor,ReactionTrigger observed)=>
        observed==ReactionTrigger.EnemySpell && ReactionRuntime.IsIndependentCounterEvent(command,reactor);
}

internal static partial class ReactionRuntime {
    // Keys are the real command objects, not a blueprint, caster, target, or frame.
    // Two consecutive casts by the same enemy never share a counter attempt.
    private sealed record CounterAttempt(UnitEntityData Reactor,int Bonus,string Name);
    private sealed class CastScope {
        internal readonly UnitUseAbility Command;
        internal readonly CastScope Parent;
        internal CounterAttempt Resolved;
        internal CastScope(UnitUseAbility command,CastScope parent) {Command=command; Parent=parent;}
    }
    private static readonly ConditionalWeakTable<UnitUseAbility,CounterAttempt> Countered=new();
    [ThreadStatic] private static CastScope castScope;

    private static string C(string en,string zh)=>ReactionSpells.L(en,zh);
    private static bool IsCounterable(UnitUseAbility cast) =>
        cast?.Ability?.Blueprint?.Type is AbilityType.Spell or AbilityType.SpellLike &&
        !cast.Cutscene && cast.Executor?.Blueprint?.IsCheater==false &&
        cast.Ability.SourceItem==null && cast.Ability.SourceItemForTouch==null &&
        !cast.IsStarted && !cast.IsFinished;

    internal static bool IsIndependentCounterEvent(UnitCommand command,UnitEntityData reactor)=>
        reactor!=null && command is UnitUseAbility cast && IsCounterable(cast) && cast.Executor.IsEnemy(reactor);

    internal static bool CanUseCounterVariant(AbilityData a) {
        if(IsCheckingSource(a) || IsExecutingSource(a))return true;
        if(PsionL10LegendaryDispel.IsCounter(a))return false; // only its own immediate reaction window
        var w=Current;
        if(w==null || w.Inner==null || w.Selected?.Source.Budget!=ReactionActionBudget.Standard ||
            w.Selected.Reactor!=a?.Caster?.Unit || !Holds(w) || w.Original is not UnitUseAbility cast || !IsCounterable(cast))return false;
        return w.Stage==Stage.Control || w.Stage==Stage.Running &&
            w.Inserted is UnitUseAbility inserted && ReferenceEquals(inserted.Ability,a);
    }

    internal static bool IsCounterTarget(UnitEntityData caster,UnitEntityData target) =>
        Current is {Selected:not null, Original:UnitUseAbility original} w &&
        (w.Stage is Stage.Control or Stage.Aim or Stage.Running) &&
        ReferenceEquals(caster,w.Selected.Reactor) && ExactCounterTarget(original.Executor,target) &&
        IsCounterable(original) && Holds(w);

    internal static bool ExactCounterTarget(object expected,object actual)=>expected!=null && ReferenceEquals(expected,actual);

    // The battlefield pointer is allowed to snap to a rider, an overtip or the
    // ground. The reaction already knows the exact caster and command, so this
    // button never re-resolves that caster from a click and cannot hit bystanders.
    private static bool TryCelerityCounterContext(Window w,out UnitUseAbility enemy) {
        enemy=w?.Original as UnitUseAbility;
        return w!=null && ReferenceEquals(w,Current) && w.Stage==Stage.Control &&
            w.Inner!=null && w.Selected is { Source:{ Armed:false, Budget:ReactionActionBudget.Standard } } &&
            w.Selected.Source.Ability?.Blueprint?.AssetGuid.ToString()==ReactionSpells.CelerityGuid &&
            IsCounterable(enemy) && IsCounterTarget(w.Selected.Reactor,enemy.Executor);
    }

    internal static AbilityData[] CelerityCounters(Window w) {
        if(!TryCelerityCounterContext(w,out var enemy) || !CanCast(w.Selected.Reactor) || !CanCommitControl(w))
            return Array.Empty<AbilityData>();
        var target=new TargetWrapper(enemy.Executor);
        return CounterChoices(w.Selected.Reactor,enemy.Executor)
            .Where(a=>NativeStandard(a) && HasJointSpellBudget(w,a) && a.CanTarget(target)).ToArray();
    }

    internal static void QueueCelerityCounter(Window w,AbilityData choice) {
        if(choice==null || !TryCelerityCounterContext(w,out var enemy))return;
        // Re-read real slots/PP and reach after UI drawing; do not trust a stale button.
        var a=CelerityCounters(w).FirstOrDefault(candidate=>candidate.Equals(choice));
        if(a==null) {
            w.Error=C("That counter is no longer available or the caster is out of reach.",
                "这个反制已不可用，或施法者超出距离／视线。");
            return;
        }
        var u=w.Selected.Reactor;
        var cmd=new UnitUseAbility(a,new TargetWrapper(enemy.Executor));
        w.Error=null;
        // Run the SAME normal gate as the action bar. It spends Celerity, assigns Swift
        // debt, registers the command, and leaves the dispel slot/PP to the game's cast.
        u.Commands.Run(cmd);
        if(ReferenceEquals(w.Inserted,cmd))
            Game.Instance.ClickEventsController.ClearPointerMode();
        else if(w.Error==null)
            w.Error=C("The game did not accept the counterspell command.","游戏未接受这次反制指令。");
    }

    private static bool IsLockedCounterCommand(UnitUseAbility cmd) =>
        cmd?.Ability?.Caster?.Unit is { } caster &&
        CounterspellContent.IsDispelCounterVariant(cmd.Ability.Blueprint) && IsCounterTarget(caster,cmd.TargetUnit);

    [HarmonyPatch(typeof(UnitCommands),"FixTargetIfTargetOnMount")]
    private static class PreserveCounterCaster {
        private static bool Prefix(UnitCommand cmd) =>
            cmd is not UnitUseAbility cast || !IsLockedCounterCommand(cast);
    }


    internal static string CounterTargetError(UnitEntityData caster,UnitEntityData target) {
        var w=Current;
        if(w?.Selected?.Reactor!=caster || !Holds(w) || w.Original is not UnitUseAbility cast || !IsCounterable(cast))
            return C("No counterable spell is currently pending.","当前没有可反制的敌方法术。");
        return C("Counterspell target: ","反制只能指向当前施法者：")+cast.Executor.CharacterName;
    }


    private static bool CanReachCounter(AbilityData a,UnitEntityData enemy) {
        if(a?.Caster?.Unit is not { } u || enemy?.IsInGame!=true || enemy.State.IsDead)return false;
        return UnitCommand.IsUnitCloseEnough(enemy.EyePosition,u.Position,u.EyePosition,
            a.GetApproachDistance(enemy),true,0f);
    }

    private static IEnumerable<AbilityData> CounterChoices(UnitEntityData unit,UnitEntityData against=null) {
        var seen=new HashSet<(string,Spellbook,Metamagic)>();
        foreach(var source in ReactionCatalog.OwnAbilities(unit)) {
            var choices=source.AbilityVariants;
            if(choices==null)continue;
            foreach(var child in choices.Variants) {
                if(!CounterspellContent.IsDispelCounterVariant(child))continue;
                var ability=new AbilityData(source,child);
                if(!ReactionCatalog.HasResources(ability) || (against!=null && !CanReachCounter(ability,against)) ||
                    ability.ActionType!=UnitCommand.CommandType.Standard)continue;
                if(seen.Add((child.AssetGuid.ToString(),source.Spellbook,
                    source.MetamagicData?.MetamagicMask??default)))yield return ability;
            }
        }
    }

    private static Kingmaker.UnitLogic.Buffs.Buff Perception(UnitEntityData unit) =>
        CounterspellContent.BattlemagicPerceptionBuff is { } bp ? unit?.Buffs.GetBuff(bp) : null;

    private static void AddPerceptionOffers(List<Offer> list,UnitEntityData unit,UnitCommand command) {
        if(command is not UnitUseAbility cast || !IsCounterable(cast) || !Within(unit.Position,cast.Executor.Position,100)
            || !For(unit).IsFixedPromptEnabled(CounterspellContent.BattlemagicPerceptionGuid))return;
        foreach(var option in PerceptionOptions(unit,cast.Executor))
            list.Add(new(unit,option,null,FreeCounter:true));
    }

    // Its reaction comes from an active buff rather than a blueprint profile on the dispel.
    // Use the same group here and in the settings roster, independent of the chosen dispel.
    private static IEnumerable<ReactionOption> PerceptionOptions(UnitEntityData unit,UnitEntityData enemy=null,bool configuring=false) {
        var perception=Perception(unit);
        if(perception==null)yield break;
        var rules=new ReactionAbilityProfile { FixedTriggers=true,UsesSwiftDebt=false,
            SupportedTriggers=ReactionTrigger.EnemySpell,Budget=ReactionActionBudget.Invoke,
            FixedTriggerText=PsionClass.L("BattlemagicPerception.ReactionTrigger",
                "An enemy within 100 ft. casts a spell or spell-like ability.",
                "100 尺内的敌人即将施展法术或类法术能力。") };
        foreach(var a in CounterChoices(unit,enemy)) {
            var option=new ReactionOption(a,rules,PromptGroup:CounterspellContent.BattlemagicPerceptionGuid,
                PromptTitle:C("Battlemagic Perception","洞察战法"));
            if(CanActivate(option,configuring))yield return option;
        }
    }

    private static bool CanUsePerception(Offer offer,Window w) =>
        offer.FreeCounter && w.Original is UnitUseAbility cast && IsCounterable(cast) &&
        Perception(offer.Reactor)!=null && Within(offer.Reactor.Position,cast.Executor.Position,100) &&
        CanReachCounter(offer.Source.Ability,cast.Executor);

    private static bool Within(Vector3 a,Vector3 b,int feet) {
        var r=feet.Feet().Meters;
        return (a-b).sqrMagnitude<=r*r;
    }

    internal static string CounterOfferName(Offer offer) {
        if(PsionL10LegendaryDispel.IsCounter(offer.Source.Ability) &&
            PsionicAbilityAdapter.TryPlan(offer.Source.Ability,out var plan))
            return offer.Source.Title+$" ({plan.TotalCost} PP)";
        if(offer.FreeCounter) {
            var source=offer.Source.Ability.ConvertedFrom;
            return C("Battlemagic Perception: ","洞察战法：")+(source?.Name??offer.Source.Title);
        }
        return ReactionSpellBattleRing.IsCounter(offer.Source.Ability)
            ? C("Ring of Spell-Battle: Counterspell","战法戒指：反制法术") : offer.Source.Title;
    }

    private static void ReportCounter(string message) {
        Main.Log?.Log("[Counterspell] "+message);
        try { EventBus.RaiseEvent<ILogMessageUIHandler>(h=>h.HandleLogMessage(message)); }
        catch(Exception ex) { Main.Log?.Log("[Counterspell] battle log: "+ex.Message); }
    }

    private static void NotifyObservers(UnitUseAbility cmd,RuleCastSpell evt) {
        if(!Combat || cmd.Cutscene || cmd.ReactionAction || !evt.Success ||
           evt.Spell?.Blueprint?.Type is not (AbilityType.Spell or AbilityType.SpellLike))return;
        foreach(var unit in Game.Instance.Player.Party) {
            if(unit==cmd.Executor || unit?.IsInGame!=true || unit.State.IsDead)continue;
            var spell=evt.Spell;
            bool ring=spell.Blueprint.Type==AbilityType.Spell &&
                Within(unit.Position,cmd.Executor.Position,ReactionSpellBattleRing.TriggerRangeFeet) &&
                unit.Body?.CurrentEquipmentSlots?.Any(s=>s?.MaybeItem?.Blueprint?.AssetGuid.ToString()==ReactionSpellBattleRing.ItemGuid)==true;
            bool perception=Perception(unit)!=null && Within(unit.Position,cmd.Executor.Position,100);
            if(ring || perception)
                ReportCounter(unit.CharacterName+(ring?C(" · Ring of Spell-Battle: "," · 战法戒指察觉："):
                    C(" · Battlemagic Perception: "," · 洞察战法察觉："))+
                    cmd.Executor.CharacterName+" / "+spell.Name);
        }
    }

    private static void CompleteRing(Window w) {
        var offer=w.Selected;
        var reaction=offer.Source.Ability;
        if(!Holds(w) || !CanCast(offer.Reactor) || !CanActivate(offer.Source) || !MatchesOfferedContext(w,offer)
            || w.Original is not UnitUseAbility pending || !IsCounterable(pending)
            || !ReactionSpellBattleRing.TrySpend(reaction)) {
            w.Error=C("The ring reaction is no longer available.","战法戒指反应已不可用。");
            return;
        }
        if(!ImmediateActionDebt.Commit(offer.Reactor))
            Main.Log?.Error("[Counterspell] ring payment succeeded without reserving next Swift");
        int bonus=DispelBonus(ReactionSpellBattleRing.CasterLevel,10,0);
        Countered.GetValue(pending,_=>new CounterAttempt(offer.Reactor,bonus,C("Ring of Spell-Battle","战法戒指")));
        End(false,false);
    }

    internal static int DispelBonus(int level,int cap,int extra)=>Math.Min(Math.Max(level,0),cap)+2*Math.Max(extra,0);
    internal static int DispelDc(int enemyLevel)=>11+enemyLevel;
    internal static bool CounterSucceeds(int roll,int bonus,int dc)=>roll+bonus>=dc;

    private static bool IsNativeCounter(Window w,UnitUseAbility cmd) =>
        w?.Stage==Stage.Running && ReferenceEquals(w.Inserted,cmd) &&
        w.Original is UnitUseAbility pending && IsCounterable(pending) &&
        IsCounterTarget(cmd.Executor,cmd.TargetUnit) &&
        CounterspellContent.IsDispelCounterVariant(cmd.Ability.Blueprint);

    [HarmonyPatch(typeof(UnitCommand),nameof(UnitCommand.Start))]
    private static class FreeCounterStarted {
        private static void Postfix(UnitCommand __instance) {
            var w=Current;
            if(w?.Selected?.FreeCounter!=true || __instance is not UnitUseAbility cast ||
               !__instance.IsStarted || __instance.IsFinished || !IsNativeCounter(w,cast))return;
            Perception(w.Selected.Reactor)?.Remove();
        }
    }

    [HarmonyPatch(typeof(UnitUseAbility),"OnAction")]
    private static class TrackCounterCast {
        private static void Prefix(UnitUseAbility __instance,out CastScope __state) {
            __state=new CastScope(__instance,castScope);
            castScope=__state;
        }
        private static void Postfix(UnitCommand.ResultType __result,CastScope __state) {
            var w=Current;
            if(__result==UnitCommand.ResultType.Success && __state?.Resolved is { } attempt &&
                IsNativeCounter(w,__state.Command) && w.Original is UnitUseAbility pending)
                Countered.GetValue(pending,_=>attempt);
        }
        private static Exception Finalizer(Exception __exception,CastScope __state) {
            if(__state!=null)castScope=__state.Parent;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class ResolveCounterAtNativeCast {
        private static void Prefix(RuleCastSpell __instance) {
            var cmd=castScope?.Command;
            if(cmd==null || !ReferenceEquals(cmd.Ability,__instance.Spell) ||
                !ReferenceEquals(cmd.Target,__instance.SpellTarget) ||
                !Countered.TryGetValue(cmd,out var attempt))return;
            Countered.Remove(cmd);
            if(__instance.ForceFail || __instance.IsCutscene)return;
            int dc=DispelDc(__instance.Context.Params.CasterLevel);
            int roll=Rulebook.Trigger(new RuleRollDice(attempt.Reactor,new DiceFormula(1,DiceType.D20))).Result;
            bool win=CounterSucceeds(roll,attempt.Bonus,dc);
            if(win) {
                // Unlike ForceFail, the normal spell failure route still pays the
                // enemy's spell slot, command action budget and native interruption FX.
                __instance.SpellFailureChance=101;
                PsionicHarmonyPatches.SettleCountered(cmd,__instance.Context);
            }
            ReportCounter(attempt.Reactor.CharacterName+" · "+attempt.Name+" · "+__instance.Spell.Name+
                $": {roll}+{attempt.Bonus} vs DC {dc} · "+(win?C("countered","反制成功"):C("failed","反制失败")));
        }

        private static void Postfix(RuleCastSpell __instance) {
            var scope=castScope;
            if(scope==null || !ReferenceEquals(scope.Command.Ability,__instance.Spell) ||
                !ReferenceEquals(scope.Command.Target,__instance.SpellTarget))return;
            try { NotifyObservers(scope.Command,__instance); }
            catch(Exception ex) { Main.Log?.Log("[Counterspell] observer notification: "+ex.Message); }
            if(__instance.Success && __instance.Result!=null && IsNativeCounter(Current,scope.Command) &&
                CounterspellContent.TryGetDispelCap(__instance.Spell.Blueprint,out var cap)) {
                int level=__instance.Context.Params.CasterLevel;
                int extra=PsionicHarmonyPatches.TryGetPlan(__instance.Context,out var plan)
                    ? plan.Cost-plan.Power.BaseCost : 0;
                var selected=Current.Selected;
                var name=__instance.Spell.ConvertedFrom?.Name??__instance.Spell.Name;
                scope.Resolved=new CounterAttempt(selected.Reactor,DispelBonus(level,cap,extra),
                    selected.FreeCounter?C("Battlemagic Perception / ","洞察战法 / ")+name:name);
            }
        }
    }
}
#endif
