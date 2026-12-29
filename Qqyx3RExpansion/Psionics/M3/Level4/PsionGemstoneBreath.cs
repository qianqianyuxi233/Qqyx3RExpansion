using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionGemstoneBreath {
    internal const string Blind = "47da9c04f9674b67b469f7007de0a396",
        Shaken = "b32398d6ae0d423aa1dd7460c8423fd5", Deaf = "6e30689131c44e7d904cd5cb88329618";
    private static readonly (string Buff, string Release, string Key, string En, string Zh, SpellDescriptor Descriptor)[] Tiers = {
        ("5a3d1e5a61634e569b3b3bf78048c799", "c3006c931c034d30b8968cd36148b1be", "crystal", "Crystal: Blinding Light", "水晶：致盲光芒", SpellDescriptor.None),
        ("afa45beafb5e4065ae8e330c419c6647", "a5665b431240425b90224d439c753386", "sapphire", "Sapphire: Shaking Sound", "蓝宝石：战栗音波", SpellDescriptor.Sonic),
        ("388fa643730244d2b1fa7d2f556f0439", "65d5935cf3694d1d8c7be47cdd05c5be", "amethyst", "Amethyst: Force Line", "紫晶：力场直线", SpellDescriptor.Force),
        ("d492f98a227d4d58a61ba4839559a4de", "23aef72d72c844dda5d8978a294b8b05", "emerald", "Emerald: Deafening Sound", "翡翠：耳聋音波", SpellDescriptor.Sonic),
        ("899da0a746294cd48802427e7a82f8c1", "bb9838862d064bcbb9a77871bebb177a", "topaz", "Topaz: Desiccation", "黄玉：活物脱水", SpellDescriptor.None),
    };
    internal static readonly ConditionalWeakTable<AbilityExecutionContext, Shot> Shots = new();
    internal sealed record Shot(int Tier,bool Bolstered);

    internal static void Configure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(PsionL4Attack.Breath, 7, true, true,
            (int extra, out PsionicEffect result) => {
                int tier = extra / 2;
                result = new PsionicEffect(2 + extra, 0, 0, tier, PsionL4Attack.Breath);
                return extra >= 0 && extra <= 8 && extra % 2 == 0;
            }));
        var icon = PsionPowers.RequireIcon("icon_gemstone_breath.png");
        PsionL4Attack.Condition("gemstone-breath.blind", Blind, "Gemstone Breath: Blinded", "宝石吐息：目盲", icon, UnitCondition.Blindness);
        PsionL4Attack.Condition("gemstone-breath.shaken", Shaken, "Gemstone Breath: Shaken", "宝石吐息：战栗", icon, UnitCondition.Shaken);
        BuffConfigurator.New("QqyxPsionL4Attack.gemstone-breath.deaf", Deaf)
            .SetDisplayName(PsionClass.L("gemstone-breath.deaf.Name", "Gemstone Breath: Deafened", "宝石吐息：耳聋")).SetIcon(icon)
            .SetDescription(PsionClass.L("gemstone-breath.deaf.Description",
                "−4 initiative and Perception; 20% failure when casting ordinary non-item spells.",
                "先攻和察觉 −4；非道具施放的普通法术有 20% 失败率。"))
            .OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddStatBonus { Stat = StatType.Initiative, Value = -4, Descriptor = ModifierDescriptor.Penalty })
            .AddComponent(new AddStatBonus { Stat = StatType.SkillPerception, Value = -4, Descriptor = ModifierDescriptor.Penalty })
            .AddComponent(new PsionGemstoneDeafCasting())
            .Configure();
        var en = new[] {
            "30-foot cone: 2d6 light damage and blindness for 1 round; Reflex halves damage and negates blindness.",
            "30-foot cone: 4d6 sonic damage (Reflex half) and shaken for 1 round (separate Will negates).",
            "60-foot line: 6d6 force damage; Reflex half.",
            "30-foot cone: 8d6 sonic damage (Reflex half) and deafness for 1 minute (separate Fortitude negates).",
            "30-foot cone: 10d6 desiccation damage to living creatures only; Reflex half.",
        };
        var zh = new[] {
            "30 英尺锥：2d6 光芒伤害，目盲 1 轮；反射成功伤害减半并免目盲。",
            "30 英尺锥：4d6 音波伤害（反射减半）并战栗 1 轮（独立意志豁免）。",
            "60 英尺直线：6d6 力场伤害；反射减半。",
            "30 英尺锥：8d6 音波伤害（反射减半）并耳聋 1 分钟（独立强韧豁免）。",
            "30 英尺锥：仅活物受到 10d6 脱水伤害；反射减半。",
        };
        for (int tier = 0; tier < Tiers.Length; tier++) {
            var v = Tiers[tier];
            string key = "gemstone-breath.release." + v.Key;
            bool line = tier == 2;
            string saveEn = tier == 1 ? "Reflex half; Will negates shaken" : tier == 3 ? "Reflex half; Fortitude negates deafness"
                : tier == 0 ? "Reflex half and negates blindness" : "Reflex half";
            string saveZh = tier == 1 ? "反射减半；意志免战栗" : tier == 3 ? "反射减半；强韧免耳聋"
                : tier == 0 ? "反射减半并免目盲" : "反射减半";
            PsionL4Attack.Ability(key, v.Release, "Release Gemstone Breath · " + v.En, "释放宝石吐息·" + v.Zh,
                    en[tier] + " Uses one stored breath; 0 PP.", zh[tier] + "消耗一次储存的吐息，不再消耗 PP。",
                    icon, AbilityRange.Projectile, true)
                .SetDescription(PsionClass.L(key + ".FollowupDescription", "Follow-up · 0 PP\n\n" + en[tier], "后续动作 · 0 PP\n\n" + zh[tier]))
                .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true)
                .SetSpellDescriptor(v.Descriptor)
                .OnConfigure(bp => bp.LocalizedSavingThrow = PsionClass.L(key + ".Save", saveEn, saveZh))
                .AddComponent(new PsionGemstoneRestriction { Tier = tier })
                .AddComponent(new PsionGemstoneDelivery {
                    Tier = tier, Type = line ? AbilityProjectileType.Line : AbilityProjectileType.Cone,
                    m_Length = (line ? 60 : 30).Feet(), m_LineWidth = 5.Feet(), NeedAttackRoll = false,
                    m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(
                        line ? "c7734162c01abdc478418bfb286ed7a5" : "72b45860bdfb81f4284aa005c04594dd") },
                }).AddComponent(PsionL4Attack.Run(new PsionGemstoneEffect(), SavingThrowType.Reflex)).Configure();
            BuffConfigurator.New("QqyxPsionL4Attack.gemstone-breath.charge." + v.Key, v.Buff)
                .SetDisplayName(PsionClass.L("gemstone-breath.charge." + v.Key + ".Name", "Gemstone Breath · " + v.En, "宝石吐息·" + v.Zh))
                .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
                .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(v.Release) } })
                .AddComponent(new PsionGemstoneChargeExpired()).Configure();
        }
        PsionL4Attack.Ability(PsionL4Attack.Breath, PsionL4Attack.BreathBp, "Gemstone Breath", "宝石吐息",
                "As a swift action, store a breath weapon for 1 round per ML, with at most half ML uses. Release it as a standard action without spending more PP. Do not use it in consecutive rounds. 7/9/11/13/15 PP select light, shaking sonic, force, deafening sonic, or desiccation. Each higher tier adds +1 DC.",
                "迅捷显能储存吐息，持续每 ML 1 轮，次数上限为 ML 的一半（向下取整）。用标准动作释放，无需再付 PP，不能连续两轮释放。7／9／11／13／15 PP 依次选择光芒、战栗音波、力场、耳聋音波、脱水；每升一档豁免 DC 增加 1。",
                icon, AbilityRange.Personal, true, UnitCommand.CommandType.Swift)
            .SetCanTargetSelf(true).AddComponent(PsionL4Attack.Mark(PsionL4Attack.Breath))
            .AddComponent(PsionL4Attack.Run(new PsionGemstoneBegin())).Configure();
    }

    internal static BlueprintBuff BuffFor(int tier) => tier >= 0 && tier < Tiers.Length
        ? BlueprintTool.Get<BlueprintBuff>(Tiers[tier].Buff) : null;
    internal static bool TurnBased(UnitEntityData unit) => unit?.IsInCombat == true
        && global::TurnBased.Controllers.CombatController.IsInTurnBasedCombat();
}

public sealed class PsionGemstoneState : UnitPart, ITurnBasedUnitTurnEndedHandler {
    [JsonProperty] private string factId;
    [JsonProperty] private int tier;
    [JsonProperty] private int charges;
    [JsonProperty] private int ml;
    [JsonProperty] private int dc;
    [JsonProperty] private int concentration;
    [JsonProperty] internal bool Bolstered;
    [JsonProperty] private int blockedTurns;
    [JsonProperty] private TimeSpan until;
    private Buff Find() => factId != null
        ? Owner.Buffs.Enumerable.FirstOrDefault(b => b.UniqueId == factId) : null;
    internal Buff Active(int requested) => requested == tier && Find() is { IsSuppressed: false } buff ? buff : null;
    internal void Manifest(ManifestPlan plan, MechanicsContext context) {
        var previous = Find();
        if (previous != null) previous.Remove();
        int next = (plan.Cost - 7) / 2;
        var buff = Owner.Descriptor.AddBuff(PsionGemstoneBreath.BuffFor(next), context,
            TimeSpan.FromSeconds(6 * plan.Source.ManifesterLevel));
        if (buff == null) return;
        buff.IsFromSpell = true;
        tier = next;
        Bolstered = plan.Bolstered;
        factId = buff.UniqueId;
        ml = plan.Source.ManifesterLevel;
        charges = ml / 2;
        dc = plan.DifficultyClass;
        concentration = PsionicAbilityAdapter.Parameters(plan, Owner).Concentration;
    }
    internal bool CanRelease(int requested) => charges > 0 && Active(requested) != null
        && (PsionGemstoneBreath.TurnBased(Owner) && blockedTurns > 0
            ? false : Game.Instance.TimeController.GameTime >= until || PsionGemstoneBreath.TurnBased(Owner) && blockedTurns == -1);
    internal bool CanLoadParameters(int requested) => Active(requested) != null;
    internal void SetParameters(RuleCalculateAbilityParams rule) {
        rule.ReplaceDC = dc;
        rule.ReplaceCasterLevel = ml;
        rule.ReplaceSpellLevel = 4;
        rule.ReplaceConcentration = concentration;
        rule.IgnoreDCBonuses = true;
    }
    internal Buff Spend(int requested) {
        if (!CanRelease(requested)) return null;
        var active = Active(requested);
        if (active == null) return null;
        --charges;
        until = Game.Instance.TimeController.GameTime + TimeSpan.FromSeconds(12);
        blockedTurns = PsionGemstoneBreath.TurnBased(Owner) ? 2 : 0;
        return active;
    }
    internal bool Expended(Buff buff) => factId == buff?.UniqueId && charges <= 0;
    internal void Expire(string id) {
        if (factId != id) return;
        factId = null;
        charges = 0;
    }
    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if (!ReferenceEquals(unit, Owner) || blockedTurns <= 0) return;
        if (--blockedTurns == 0) blockedTurns = -1;
    }
}

public sealed class PsionGemstoneChargeExpired : UnitFactComponentDelegate {
    public override void OnDeactivate() => Owner.Get<PsionGemstoneState>()?.Expire(Fact.UniqueId);
}
public sealed class PsionGemstoneBegin : ContextAction {
    public override string GetCaption() => "Store charges for a gemstone breath";
    public override void RunAction() {
        var source = Context?.SourceAbilityContext;
        if (source?.MaybeCaster is { } caster && PsionicHarmonyPatches.TryGetPlan(source, out var plan))
            caster.Ensure<PsionGemstoneState>().Manifest(plan, Context);
    }
}

public sealed class PsionGemstoneRestriction : BlueprintComponent, IAbilityRestriction, IAbilityTargetRestriction {
    public int Tier;
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ability?.Caster?.Unit.Get<PsionGemstoneState>()?.CanRelease(Tier) == true;
    public string GetAbilityRestrictionUIText() =>
        PsionClass.Text("No stored breath available, or recovering from the previous release.", "没有可用吐息，或仍处于上次释放的恢复期。");
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        if (caster == null || target == null) return false;
        var v = target.Point - caster.Position;
        float d = v.x * v.x + v.z * v.z;
        return !float.IsInfinity(d) && d > .0001f;
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a direction away from the caster.", "请选择离开施者的方向。");
}

public sealed class PsionGemstoneDelivery : AbilityDeliverProjectile {
    public int Tier;
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper target) {
        var state = context.MaybeCaster?.Get<PsionGemstoneState>();
        var buff = state?.Spend(Tier);
        if (buff == null) yield break;
        PsionGemstoneBreath.Shots.Add(context, new PsionGemstoneBreath.Shot(Tier,state.Bolstered));
        try {
            using var native = base.Deliver(context, target);
            while (native.MoveNext()) {
                var delivery = native.Current;
                if (delivery == null || Tier != 4 || PsionL4Attack.Living(delivery.Target.Unit)) yield return delivery;
            }
        } finally {
            if (state.Expended(buff)) buff.Remove();
        }
    }
    public override bool WouldTargetUnit(AbilityData ability, Vector3 targetPos, UnitEntityData unit, AbilityParams cachedParams = null)
        => (Tier != 4 || PsionL4Attack.Living(unit)) && unit != ability.Caster.Unit
        && base.WouldTargetUnit(ability, targetPos, unit, cachedParams);
}

[HarmonyPatch(typeof(RuleCalculateAbilityParams), nameof(RuleCalculateAbilityParams.OnTrigger))]
internal static class PsionGemstoneParameters {
    private static void Prefix(RuleCalculateAbilityParams __instance) {
        var restriction = __instance.AbilityData?.Blueprint.GetComponent<PsionGemstoneRestriction>();
        if (restriction == null) return;
        var state = __instance.Initiator.Get<PsionGemstoneState>();
        if (state?.CanLoadParameters(restriction.Tier) == true) state.SetParameters(__instance);
    }
}

public sealed class PsionGemstoneEffect : ContextAction {
    public override string GetCaption() => "Resolve the stored gemstone breath on this target";
    public override void RunAction() {
        var source = Context?.SourceAbilityContext;
        var victim = Target?.Unit;
        if (source == null || victim == null || victim.State.IsDead
            || !PsionGemstoneBreath.Shots.TryGetValue(source, out var shot)
            || Context.SavingThrow is not { } reflex) return;
        var type = shot.Tier switch {
            1 or 3 => PsionL4Attack.EnergyType(PsionEnergy.Sonic),
            2 => new DamageTypeDescription { Type = DamageType.Force },
            _ => new DamageTypeDescription { Type = DamageType.Direct },
        };
        PsionL4Attack.Deal(type, 2 + shot.Tier * 2, DiceType.D6, PsionM4Bolster.Flat(Context,shot.Bolstered,2+shot.Tier*2), true, true, Context);
        if (victim.State.IsDead) return;
        if (shot.Tier == 0 && !reflex.IsPassed)
            PsionL4Attack.ApplyTimed(PsionGemstoneBreath.Blind, 6);
        if (shot.Tier == 1 && !Context.TriggerRule(
                new RuleSavingThrow(victim, SavingThrowType.Will, source.Params.DC) { Reason = Context }).IsPassed)
            PsionL4Attack.ApplyTimed(PsionGemstoneBreath.Shaken, 6);
        if (shot.Tier == 3 && !Context.TriggerRule(
                new RuleSavingThrow(victim, SavingThrowType.Fortitude, source.Params.DC) { Reason = Context }).IsPassed)
            PsionL4Attack.ApplyTimed(PsionGemstoneBreath.Deaf, 60);
    }
}

public sealed class PsionGemstoneDeafCasting : UnitFactComponentDelegate,
    IInitiatorRulebookHandler<RuleCastSpell>, IRulebookHandler<RuleCastSpell>, ISubscriber, IInitiatorRulebookSubscriber {
    public void OnEventAboutToTrigger(RuleCastSpell evt) {
        if (ReferenceEquals(evt.Initiator, Owner) && evt.Spell?.Blueprint.Type == AbilityType.Spell
            && evt.Spell.SourceItem == null)
            evt.SpellFailureChance = Math.Max(20, evt.SpellFailureChance);
    }
    public void OnEventDidTrigger(RuleCastSpell evt) { }
}
