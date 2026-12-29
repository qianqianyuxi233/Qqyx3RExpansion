using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Delayed {
    internal const string Id="cranial-deluge", Focus=PsionL5.Prefix+"5112";
    internal static BlueprintBuff FocusBuff {get;private set;}
    internal static void Configure() {
        var p=PsionL5.Powers.Single(x=>x.Id==Id);
        FocusBuff=PsionL5.Buff(Id,Focus).AddComponent(new QqyxL5DelayedFocus()).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,9,false,false,
            (int extra,out PsionicEffect effect)=>{
                effect=new PsionicEffect(18,0,0,extra/2,Id);return extra>=0&&extra%2==0;
            }));
        PsionL4Attack.Ability(Id,p.Guid,p.En,p.Zh,
            "Begin a full round of concentration. At the start of your next turn, a valid creature with INT 3+ takes 18d6 damage unless it succeeds on Fortitude. Every 2 extra PP adds 1 DC. Taking damage can interrupt the manifestation.",
            "开始整轮专注。下个自己的回合开始时，智力至少 3 的有效生物若强韧失败，受到 18d6 伤害。每额外投入 2 PP 增加 1 DC。受伤可能打断。",
            PsionL5.Icon(Id),AbilityRange.Close,true).SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .SetLocalizedSavingThrow(PsionClass.L(Id+".Save","Fortitude negates","强韧无效"))
            .OnConfigure(bp=>bp.SetIsFullRoundAction(true)).AddComponent(new QqyxL5DelayedTarget())
            .AddComponent(PsionL4Attack.Mark(Id)).AddComponent(PsionL4Attack.Run(new QqyxL5DelayedArm())).Configure();
    }

    internal static bool Valid(UnitEntityData caster,UnitEntityData target,int ml) =>
        caster!=null && target is {IsInGame:true,Suppressed:false} && !target.State.IsDead && caster!=target
        && target.Stats.Intelligence.ModifiedValue>=3 && caster.HoldingState==target.HoldingState
        && caster.DistanceTo(target)<=(25+5*(ml/2)).Feet().Meters+target.Corpulence
        && caster.HasLOS(target) && !GameHelper.IsAttackingGreenNPC(caster,target);

    // The projectile/spell pipeline checks resistance during immediate delivery.
    // Here delivery only records a casting in progress; roll it once at completion.
    [ThreadStatic] internal static bool Completion;
    [HarmonyPatch(typeof(RuleSpellResistanceCheck),nameof(RuleSpellResistanceCheck.OnTrigger))]
    private static class DeferResistance {
        private static void Prefix(RuleSpellResistanceCheck __instance) {
            if(!Completion && __instance.Ability?.AssetGuid.ToString()==PsionL5.Prefix+"5012")
                __instance.IgnoreSpellResistance=true;
        }
    }
    [HarmonyPatch(typeof(CombatController),nameof(CombatController.StartTurn))]
    private static class TurnCompletion {
        private static void Postfix(UnitEntityData unit)=>unit?.Get<QqyxL5DelayedState>()?.Finish(true);
    }
    [HarmonyPatch(typeof(UnitBuffsController),nameof(UnitBuffsController.TickOnUnit))]
    private static class RealTimeCompletion {
        private static void Postfix(UnitEntityData unit)=>unit?.Get<QqyxL5DelayedState>()?.Finish(false);
    }
    [HarmonyPatch(typeof(UnitUseAbility),"OnStart")]
    private static class NewSpellInterrupts {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(UnitUseAbility __instance,bool __runOriginal) {
            if(__runOriginal && !__instance.IsFinished && !__instance.Cutscene &&
                __instance.Ability?.Blueprint.Type is AbilityType.Spell or AbilityType.SpellLike)
                __instance.Executor.Get<QqyxL5DelayedState>()?.Clear();
        }
    }
}

public sealed class QqyxL5DelayedTarget:BlueprintComponent,IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target) =>
        PsionL5Delayed.Valid(caster,target?.Unit,Psiotheurgist.PowerML(caster,PsionL5Delayed.Id));
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target) =>
        PsionClass.Text("Choose a legal nearby creature with INT 3 or higher.","选择智力至少 3 的合法近距生物。");
}

public sealed class QqyxL5DelayedArm:ContextAction {
    public override string GetCaption()=> "Start the delayed fifth-rank manifestation";
    public override void RunAction() {
        var source=Context?.SourceAbilityContext;
        if(source?.MaybeCaster is not {} caster || !PsionicHarmonyPatches.TryGetPlan(source,out var plan)
            || Target?.Unit is not {} target || !PsionL5Delayed.Valid(caster,target,plan.Source.ManifesterLevel)) return;
        var part=caster.Ensure<QqyxL5DelayedState>();
        part.Clear();
        var buff=caster.Descriptor.AddBuff(PsionL5Delayed.FocusBuff,Context,TimeSpan.FromSeconds(18));
        if(buff!=null)part.Arm(target,buff,plan);
    }
}

public sealed class QqyxL5DelayedState:UnitPart {
    [JsonProperty] private UnitReference target;
    [JsonProperty] private string instance,area;
    [JsonProperty] private int ml,dc;
    [JsonProperty] private TimeSpan due;
    [JsonProperty] private bool turnBased,bolstered;
    internal Buff Focus=>Owner?.Buffs.Enumerable.FirstOrDefault(x=>x.UniqueId==instance && x.Blueprint==PsionL5Delayed.FocusBuff);
    internal void Arm(UnitEntityData victim,Buff buff,ManifestPlan p) {
        target=victim; instance=buff.UniqueId; area=PsionL2BrainLock.Area;
        ml=p.Source.ManifesterLevel;dc=p.DifficultyClass;bolstered=p.Bolstered;
        due=Game.Instance.TimeController.GameTime+TimeSpan.FromSeconds(6);
        turnBased=CombatController.IsInTurnBasedCombat();
    }
    internal void Clear() {
        var buff=Focus;
        instance=null;target=default;
        buff?.Remove();
    }
    internal void Finish(bool startTurn) {
        if(instance==null || Game.Instance.IsLoadingSave) return;
        var focus=Focus;
        if(focus?.Active!=true || focus.IsSuppressed || !Owner.State.CanAct || !Owner.State.CanCast ||
            area!=PsionL2BrainLock.Area || turnBased!=CombatController.IsInTurnBasedCombat()) {Clear();return;}
        if(turnBased!=startTurn || (!turnBased && Game.Instance.TimeController.GameTime<due))return;
        var victim=target.Value;
        var context=focus.Context;
        Clear();
        if(context==null || !PsionL5Delayed.Valid(Owner,victim,ml))return;
        bool resisted;
        PsionL5Delayed.Completion=true;
        try {resisted=context.TriggerRule(new RuleSpellResistanceCheck(context,victim)).IsSpellResisted;}
        finally {PsionL5Delayed.Completion=false;}
        if(resisted || context.TriggerRule(new RuleSavingThrow(victim,SavingThrowType.Fortitude,dc){Reason=context}).IsPassed)return;
        context.TriggerRule(new RuleDealDamage(Owner,victim,new DirectDamage(new DiceFormula(18,DiceType.D6),PsionM4Bolster.Flat(context,bolstered,18))) {SourceAbility=context.SourceAbility});
    }
}
public sealed class QqyxL5DelayedFocus:UnitBuffComponentDelegate,
    ITargetRulebookHandler<RuleDealDamage>,IRulebookHandler<RuleDealDamage>,ISubscriber,ITargetRulebookSubscriber {
    public void OnEventAboutToTrigger(RuleDealDamage evt){ }
    public void OnEventDidTrigger(RuleDealDamage evt) {
        if(evt.Result<=0 || evt.Target!=Owner || Owner.Get<QqyxL5DelayedState>() is not {} state || state.Focus!=Buff)return;
        var a=Buff.Context?.SourceAbilityContext?.Ability;
        if(a==null || !Rulebook.Trigger(new RuleCheckConcentration(Owner,a,evt){CustomDC=10+evt.Result}).Success)state.Clear();
    }
}
