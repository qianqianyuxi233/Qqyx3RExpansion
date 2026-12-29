using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL4Control {
    private static void ConfigureConcentration(Sprite icon) {
        Ability("concentration.live", MaintainBp, "Maintain Power", "维持异能",
            "Spend a standard action to maintain the current power. This does not cost PP.",
            "用一个标准动作维持当前异能，不消耗 PP。", icon, AbilityRange.Personal, false)
            .SetCanTargetSelf(true).AddComponent(new PsionL4ConcentrationRestriction())
            .AddComponent(Action(new PsionL4ConcentrationAction())).Configure();
        Ability("concentration.end", StopBp, "Stop Maintaining Power", "停止维持异能",
            "End the current power's concentration. Psionic Dominate lingers for one round.",
            "停止维持当前异能；灵能支配术会额外持续1轮。", icon, AbilityRange.Personal, false)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Free)
            .AddComponent(new PsionL4ConcentrationRestriction { Stop = true })
            .AddComponent(Action(new PsionL4ConcentrationAction { Stop = true })).Configure();
        Concentrating = Buff(ConcentratingBp, "concentration", "Maintaining a Power", "正在维持异能", icon,
            new AddFacts { m_Facts = new[] { FactRef(MaintainBp), FactRef(StopBp) } },
            new PsionL4ConcentrationDamage());
        Heated = Buff(HeatedBp, Agitation, "Heated by Matter Agitation", "物质激化", icon);
        Power(Agitation, AgitationBp, "Matter Agitation", "物质激化",
            "Heat an enemy within close range. Deals 1 fire damage on manifestation, 1d4 on the next paid round, and 1d6 on subsequent paid rounds. Spend a standard action per round to maintain; 1 minute per ML maximum. No saving throw. Affects creatures only.",
            "加热近距敌人。显能时造成1点火焰伤害，下一轮维持时造成1d4，之后每轮维持造成1d6。每轮消耗标准动作维持，最长每 ML 1分钟。无豁免。只以生物为目标。", icon, AbilityRange.Close, true)
            .SetCanTargetEnemies(true).AddComponent(new PsionL4TargetRestriction { Power = Agitation })
            .AddComponent(Action(new PsionL4HeatApply())).Configure();
    }
}

public sealed class PsionL4HeatApply : ContextAction {
    public override string GetCaption() => "Begin concentrating on Matter Agitation";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        if (cast?.MaybeCaster == null || Target?.Unit is not { } unit
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)) return;
        var buff = PsionL4Control.ApplyBuff(unit, PsionL4Control.Heated, Context, TimeSpan.FromSeconds(6), true);
        if (buff is { IsSuppressed: false })
            cast.MaybeCaster.Parts.Ensure<PsionL4Concentration>().Track(cast, unit, buff, true, plan.Source.ManifesterLevel * 10);
    }
}

public sealed class PsionL4Concentration : UnitPart, ITurnBasedUnitTurnEndedHandler, IUnitLifeStateChanged, IUnitConditionsChanged {
    public sealed class Link {
        [JsonProperty] public UnitReference Unit;
        [JsonProperty] public string Id;
        internal Buff Find() => Unit.Value?.Buffs.Enumerable.FirstOrDefault(b => b.UniqueId == Id);
    }
    [JsonProperty] private List<Link> links = new();
    [JsonProperty] private bool heat, paid, bolstered;
    [JsonProperty] private string area, sourceBlueprint;
    [JsonProperty] private int round, maximum;
    [JsonProperty] private TimeSpan due, stopAt;
    [JsonIgnore] private WeakReference<AbilityExecutionContext> initial;
    private bool stopping;
    internal bool Active => !stopping && links.Count > 0;
    private bool CanAct => Owner?.IsInGame == true && Owner.State.CanAct && !PsionL2BrainLock.Locked(Owner);
    private static TimeSpan Now => Game.Instance.TimeController.GameTime;
    private static TimeSpan OneRound => TimeSpan.FromSeconds(6);
    private TimeSpan Grace => due + TimeSpan.FromSeconds(2);
    private bool InFlight => Owner.Commands.UnitUseAbility?.Ability?.Blueprint.AssetGuid.ToString() == PsionL4Control.MaintainBp
        || Owner.Commands.Queue.Any(c => c is UnitUseAbility u && u.Ability?.Blueprint.AssetGuid.ToString() == PsionL4Control.MaintainBp);
    internal bool CanPay => Active && CanAct && PsionL2BrainLock.Area == area
        && (PsionL2BrainLock.TurnBased(Owner) ? !paid : Now <= Grace && (Now <= due || InFlight))
        && links.Any(l => l.Find() is { IsSuppressed: false });
    internal AbilityData Source => Owner.Abilities.Enumerable.FirstOrDefault(a =>
        a.Blueprint.AssetGuid.ToString() == sourceBlueprint)?.Data;

    internal void Track(AbilityExecutionContext cast, UnitEntityData recipient, Buff buff, bool isHeat, int rounds) {
        bool same = initial != null && initial.TryGetTarget(out var old) && ReferenceEquals(old, cast);
        if (!same) {
            End();
            initial = new WeakReference<AbilityExecutionContext>(cast);
            area = PsionL2BrainLock.Area;
            sourceBlueprint = cast.Ability.Blueprint.AssetGuid.ToString();
            heat = isHeat;
            bolstered = isHeat && PsionM4Bolster.Enabled(cast);
            round = 1; maximum = rounds; paid = true;
            due = Now + OneRound;
            stopAt = heat ? Now + TimeSpan.FromSeconds(rounds * 6) : TimeSpan.MaxValue;
        }
        if (!links.Any(l => l.Id == buff.UniqueId)) links.Add(new Link { Unit = new UnitReference(recipient), Id = buff.UniqueId });
        if (!same && PsionL4Control.ApplyBuff(Owner, PsionL4Control.Concentrating, cast, null, false) == null) {
            End(); return;
        }
        if (heat && !same) Pulse();
    }
    internal void Pay() {
        if (!CanPay) return;
        if (heat && (round >= maximum || Now >= stopAt)) { End(); return; }
        paid = true; due = Now + OneRound;
        round++;
        if (heat) Pulse();
    }
    private void Pulse() {
        foreach (var link in links.ToArray()) {
            var buff = link.Find(); var recipient = link.Unit.Value;
            if (buff == null || buff.IsSuppressed || recipient?.State.IsDead != false) continue;
            var dice = round switch { 1 => DiceFormula.Zero, 2 => new DiceFormula(1, DiceType.D4), _ => new DiceFormula(1, DiceType.D6) };
            var damage = new EnergyDamage(dice, (round == 1 ? 1 : 0) + PsionM4Bolster.Flat(buff.Context,bolstered,dice.Rolls), DamageEnergyType.Fire);
            buff.Context.TriggerRule(new RuleDealDamage(Owner, recipient, damage) { SourceAbility = buff.Context.SourceAbility });
        }
    }
    internal void Tick() {
        if (!Active || Game.Instance.IsLoadingSave || PsionL2BrainLock.Area == null) return;
        links.RemoveAll(l => l.Unit.Value?.State.IsDead != false || l.Find() is not { IsSuppressed: false });
        if (!Active || !CanAct || PsionL2BrainLock.Area != area || Now >= stopAt
            || Owner.Buffs.GetBuff(PsionL4Control.Concentrating) is not { IsSuppressed: false }) { End(); return; }
        if (!PsionL2BrainLock.TurnBased(Owner) && Now >= due && (!InFlight || Now >= Grace)) { End(); return; }
        foreach (var link in links)
            if (link.Find() is { } buff && buff.TimeLeft <= TimeSpan.FromSeconds(5)) buff.SetDuration(OneRound);
    }
    internal void End(bool fromBuff = false) {
        if (stopping || Owner == null) return;
        stopping = true;
        try {
            foreach (var link in links.ToArray()) {
                var buff = link.Find();
                if (heat) buff?.Remove();
                else buff?.SetDuration(OneRound);
            }
            links.Clear(); initial = null; paid = false;
            if (!fromBuff && PsionL4Control.Concentrating != null)
                Owner.Buffs.GetBuff(PsionL4Control.Concentrating)?.Remove();
        }
        finally { stopping = false; }
    }
    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if (unit != Owner || !Active || !PsionL2BrainLock.TurnBased(Owner)) return;
        if (!paid) End(); else paid = false;
    }
    public void HandleUnitLifeStateChanged(UnitEntityData unit, UnitLifeState _) { if (unit == Owner && Active && !CanAct) End(); }
    public void HandleUnitConditionsChanged(UnitEntityData unit, UnitCondition _) { if (unit == Owner && Active && !CanAct) End(); }
}

public sealed class PsionL4ConcentrationRestriction : Kingmaker.Blueprints.BlueprintComponent, IAbilityRestriction {
    public bool Stop;
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var part = ability?.Caster?.Unit?.Get<PsionL4Concentration>();
        return Stop ? part?.Active == true : part?.CanPay == true;
    }
    public string GetAbilityRestrictionUIText() => PsionClass.Text("You have no power to maintain.", "当前没有需要维持的异能。");
}
public sealed class PsionL4ConcentrationAction : ContextAction {
    public bool Stop;
    public override string GetCaption() => Stop ? "End psionic concentration" : "Maintain psionic concentration";
    public override void RunAction() {
        var part = Context?.MaybeCaster?.Get<PsionL4Concentration>();
        if (Stop) part?.End(); else part?.Pay();
    }
}
public sealed class PsionL4ConcentrationDamage : UnitBuffComponentDelegate,
    ITargetRulebookHandler<RuleDealDamage>, IRulebookHandler<RuleDealDamage>, ISubscriber, ITargetRulebookSubscriber {
    public void OnEventAboutToTrigger(RuleDealDamage evt) { }
    public void OnEventDidTrigger(RuleDealDamage evt) {
        var part = Owner?.Get<PsionL4Concentration>();
        if (evt.Result <= 0 || evt.Target != Owner || part?.Active != true) return;
        if (part.Source is not { } source || !Rulebook.Trigger(new RuleCheckConcentration(Owner, source, evt) {
            CustomDC = 10 + (source.Blueprint.AssetGuid.ToString() == PsionL4Control.DominateBp ? 4 : 1) + evt.Result,
        }).Success) part.End();
    }
    public override void OnDeactivate() => Owner?.Get<PsionL4Concentration>()?.End(true);
}

[HarmonyPatch(typeof(UnitBuffsController), nameof(UnitBuffsController.TickOnUnit))]
internal static class PsionL4ConcentrationHeartbeat {
    private static void Postfix(UnitEntityData unit) => unit?.Get<PsionL4Concentration>()?.Tick();
}
[HarmonyPatch(typeof(UnitUseAbility), "OnStart")]
internal static class PsionL4RepeatedConcentration {
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(UnitUseAbility __instance, bool __runOriginal) {
        var ability = __instance.Ability;
        if (!__runOriginal || __instance.Cutscene || __instance.IsFinished || ability == null) return;
        if (ability.Blueprint.Type is AbilityType.Spell or AbilityType.SpellLike || PsionicAbilityAdapter.Mark(ability) != null)
            __instance.Executor?.Get<PsionL4Concentration>()?.End();
    }
}

