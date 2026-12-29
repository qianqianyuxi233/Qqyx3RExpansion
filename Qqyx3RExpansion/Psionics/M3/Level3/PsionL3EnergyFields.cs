using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Controllers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3EnergyFields {
    internal const string Wall = "energy-wall", Retort = "energy-retort";
    internal const string WallBlueprint = "ff97b4eec2994e26adbc11bf1505d4e2",
        RetortBlueprint = "24e352fa8ac3416bae51ba3952540182";
    private const string RayWeapon = "f6ef95b1f7bb52b408a5b345a330ffe8";
    internal const int LengthFt = 20;
    private static readonly (PsionEnergy Kind, string Name, string Zh, SpellDescriptor Descriptor, string Area, string Buff, string Retaliation, string NativeFx)[] Energies = {
        (PsionEnergy.Cold, "Cold", "寒冷", SpellDescriptor.Cold, "91e37dbc41ce441394b87089f6c80a08", "e2e258dcc4f24e9190e0f7bea16068e5", "5d64d0e3e18848cca3590e67faf2ddc4", AbilityAreaEffectRefs.WallColdBlastArea.ToString()),
        (PsionEnergy.Electricity, "Electricity", "电击", SpellDescriptor.Electricity, "1b009b581afa425eb13a72d58b699261", "c2f3f70dadcf408aa0011e2edb687665", "4eeb9bbdf7b64bf8b1f1ffd0ed57c833", AbilityAreaEffectRefs.WallElectricBlastArea.ToString()),
        (PsionEnergy.Fire, "Fire", "火焰", SpellDescriptor.Fire, "747ce23039214e7ea94fad86be3e5942", "7afe0c5a56954c35a756ec704904efce", "65f39d57f06d46d6846806528c136ec0", AbilityAreaEffectRefs.WallFireBlastArea.ToString()),
        (PsionEnergy.Sonic, "Sonic", "音波", SpellDescriptor.Sonic, "8243fb05d7764449a8529518591c8f6d", "83637f910c424ebf8faab46dcdd35e82", "4f99657a778048029d50313556ef8fd9", AbilityAreaEffectRefs.WallAirBlastArea.ToString()),
    };

    internal static void Configure() {
        var wallIcon = PsionPowers.RequireIcon("icon_energy_wall.png");
        var retortIcon = PsionPowers.RequireIcon("icon_energy_retort.png");
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Wall, 5, false, true,
            (int extra, out PsionicEffect effect) => { effect = new PsionicEffect(2, 0, 0, 0, Wall); return extra == 0; }));
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Retort, 5, true, true,
            (int extra, out PsionicEffect effect) => { effect = new PsionicEffect(4, 1, 0, 0, Retort); return extra >= 0; }));
        foreach (var energy in Energies) {
            var key = "." + energy.Name;
            var nativeArea = BlueprintTool.Get<BlueprintAbilityAreaEffect>(energy.NativeFx);
            AbilityAreaEffectConfigurator.New("QqyxL3EnergyWall." + energy.Name, energy.Area)
                .OnConfigure(bp => {
                    bp.Shape = AreaEffectShape.Wall;
                    bp.Size = LengthFt.Feet();
                    bp.AffectEnemies = true;
                    bp.AffectDead = false;
                    bp.SpellResistance = false;
                    bp.Fx = nativeArea.Fx;
                })
                .AddComponent(new PsionEnergyWallLogic { Energy = energy.Kind }).Configure();
            BuffConfigurator.New("QqyxL3EnergyRetort.Buff." + energy.Name, energy.Buff)
                .SetDisplayName(PsionClass.L(Retort + key + ".Buff.Name", "Energy Retort: " + energy.Name, "能量反击：" + energy.Zh))
                .SetDescription(PsionClass.L(Retort + key + ".Buff.Desc", "Retaliate against the first eligible successful attack each round.", "每轮对第一次符合条件的成功攻击反击。"))
                .SetIcon(retortIcon)
                .OnConfigure(bp => bp.Stacking = StackingType.Replace)
                .AddComponent(new PsionEnergyRetortLogic { Energy = energy.Kind }).Configure();
            AbilityConfigurator.New("QqyxL3EnergyRetort.Hit." + energy.Name, energy.Retaliation)
                .SetDisplayName(PsionClass.L(Retort + key + ".Hit.Name", "Energy Retort: " + energy.Name, "能量反击：" + energy.Zh))
                .SetIcon(retortIcon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Close)
                .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetSpellDescriptor(energy.Descriptor)
                .OnConfigure(bp => {
                    bp.SpellResistance = true;
                    bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                    bp.m_AutoUseIsForbidden = true;
                }).Configure();
        }
        Ability(Wall, WallBlueprint, "Energy Wall", "能量墙",
            "Choose cold, electricity, fire, or sonic and a ground point. A 20-ft by 5-ft strip faces across your line of aim for 1 round per ML. Entry or initial coverage deals 2d6 + ML (maximum +20); staying deals 2d6 each round. One hit per creature per wall per round. Allies are affected. Fortitude halves cold, Reflex halves the other energies. The wall does not block sight or deal damage beyond the strip.",
            "选择寒冷、电击、火焰或音波并指定地面。沿瞄准方向横向铺开 20×5 英尺伤害带，每显能等级持续 1 轮。入场或生成时覆盖造成 2d6＋ML（固定加值最高＋20）；停留每轮造成 2d6。同一面墙同轮对同一生物只伤一次，且会伤到队友。寒冷强韧减半，其余反射减半。能量墙不遮挡视线，伤害不越出这条区域。",
            AbilityRange.Medium, wallIcon, false)
            .SetCanTargetPoint(true).SetSpellDescriptor(SpellDescriptor.Ground)
            .OnConfigure(bp => bp.LocalizedDuration = PsionClass.L(Wall + ".Duration", "1 round per ML", "每显能等级 1 轮"))
            .AddComponent(new PsionEnergyWallTarget()).Configure();
        Ability(Retort, RetortBlueprint, "Energy Retort", "能量反击",
            "Choose cold, electricity, fire, or sonic. For 1 minute per ML plus 1 minute per extra PP, retaliate against the first eligible creature to land a successful attack each round. A visible, unobstructed source within close range receives a ranged touch attack (BAB + key ability) for 4d6, with normal energy modifiers and a save for half. This reaction does not spend additional PP.",
            "选择寒冷、电击、火焰或音波。每显能等级持续 1 分钟，每额外投入 1 PP 延长 1 分钟。每轮对首个符合条件的成功攻击来源反击：来源须可察觉、无遮挡并处于近距内。以 BAB＋关键属性进行远程接触攻击，命中造成 4d6 及通常的能量修正，豁免减半。反击不额外消耗 PP。",
            AbilityRange.Personal, retortIcon, true)
            .SetCanTargetSelf(true)
            .OnConfigure(bp => bp.LocalizedDuration = PsionClass.L(Retort + ".Duration", "1 minute per ML + 1 minute per extra PP", "每显能等级 1 分钟，每额外 1 PP 再加 1 分钟"))
            .Configure();
    }

    private static AbilityConfigurator Ability(string id, string guid, string en, string zh, string enDesc, string zhDesc,
        AbilityRange range, Sprite icon, bool pr) =>
        AbilityConfigurator.New("QqyxL3." + id, guid)
            .SetDisplayName(PsionClass.L(id + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(id, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range)
            .SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => {
                bp.SpellResistance = pr;
                bp.EffectOnEnemy = id == Wall ? AbilityEffectOnUnit.Harmful : AbilityEffectOnUnit.None;
                bp.m_AutoUseIsForbidden = true;
                bp.LocalizedSavingThrow = PsionClass.L(id + ".Save", "Fortitude (cold) or Reflex (other) half", "寒冷强韧、其余反射减半");
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] { new PsionEnergyFieldCast() } }
            });

    internal static void CreateArea(MechanicsContext context, UnitEntityData caster, Vector3 point, ManifestPlan plan) {
        var choice = Energies.FirstOrDefault(x => (int)x.Kind == plan.MenuOption);
        if (choice.Kind == PsionEnergy.None) return;
        var direction = point - caster.Position;
        direction.y = 0;
        float orientation = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction).eulerAngles.y : caster.Orientation;
        PsionM4Bolster.Stamp(context,plan.Bolstered);
        AreaEffectsController.Spawn(context, BlueprintTool.Get<BlueprintAbilityAreaEffect>(choice.Area),
            new TargetWrapper(point, orientation), TimeSpan.FromSeconds(plan.Source.ManifesterLevel * 6));
    }

    internal static void ApplyRetort(UnitEntityData unit, ManifestPlan plan, MechanicsContext context) {
        var choice = Energies.FirstOrDefault(x => (int)x.Kind == plan.MenuOption);
        if (choice.Kind == PsionEnergy.None) return;
        if (unit == null) return;
        foreach (var other in Energies) {
            if (other.Kind == choice.Kind) continue;
            var bp = BlueprintTool.Get<BlueprintBuff>(other.Buff);
            unit.Buffs.GetBuff(bp)?.Remove();
        }
        PsionM4Bolster.Stamp(context,plan.Bolstered);
        new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(choice.Buff), IsFromSpell = true,
            UseDurationSeconds = true, DurationSeconds = 60 * (plan.Source.ManifesterLevel + plan.Cost - plan.Power.BaseCost)
        }.RunAction();
    }

    internal static bool ValidWallTarget(UnitEntityData caster, TargetWrapper target, int ml) {
        if (caster == null || target == null || ml < 1) return false;
        Vector3 p = target.Point;
        if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z))
            return false;
        var delta = p - caster.Position;
        delta.y = 0;
        float range = (100 + 10 * ml).Feet().Meters;
        return delta.sqrMagnitude <= range * range && ObstacleAnalyzer.IsPointInsideNavMesh(p)
            && !FogOfWarController.IsInFogOfWar(p) && caster.HasLOS(p + Vector3.up * .1f);
    }

    internal static long RoundSlot() =>
        CombatController.IsInTurnBasedCombat()
            ? (Game.Instance.TurnBasedCombatController.RoundStartTime.Ticks << 1) | 1
            : (Game.Instance.TimeController.GameTime.Ticks / TimeSpan.FromSeconds(6).Ticks) << 1;

    internal static void Deal(PsionEnergy energy, int dice, int bonus, int dc, bool area, bool bolster=false) {
        var type = energy switch { PsionEnergy.Cold => DamageEnergyType.Cold, PsionEnergy.Electricity => DamageEnergyType.Electricity, PsionEnergy.Fire => DamageEnergyType.Fire, PsionEnergy.Sonic => DamageEnergyType.Sonic, _ => (DamageEnergyType?)null };
        if (type == null) return;
        int mod = energy switch { PsionEnergy.Cold or PsionEnergy.Fire => 1, PsionEnergy.Sonic => -1, _ => 0 };
        new ContextActionSavingThrow {
            Type = energy == PsionEnergy.Cold ? SavingThrowType.Fortitude : SavingThrowType.Reflex,
            HasCustomDC = true,
            CustomDC = dc + (energy == PsionEnergy.Electricity ? 2 : 0),
            Actions = new ActionList { Actions = new GameAction[] { new ContextActionDealDamage {
                DamageType = new DamageTypeDescription { Type = DamageType.Energy, Energy = type.Value },
                Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = dice, BonusValue = bonus + dice * mod + (bolster? 2*dice:0) },
                IsAoE = area, HalfIfSaved = true, DisableSneakDamage = true,
            } } }
        }.RunAction();
    }

    private sealed record AttackTotal(int Value);
    private static readonly ConditionalWeakTable<RuleAttackRoll, AttackTotal> Totals = new();
    [ThreadStatic] internal static bool ResolvingRetort;

    internal static void Strike(UnitEntityData defender, UnitEntityData source, MechanicsContext buff, PsionEnergy energy) {
        var selected = Energies.FirstOrDefault(x => x.Kind == energy);
        if (selected.Kind == PsionEnergy.None || ResolvingRetort) return;
        var hit = BlueprintTool.Get<BlueprintAbility>(selected.Retaliation);
        var target = new TargetWrapper(source);
        var context = new AbilityExecutionContext(new AbilityData(hit, defender.Descriptor), buff.Params, target);
        context.AddSpellDescriptor(selected.Descriptor);
        ResolvingRetort = true;
        try {
            using (context.GetDataScope(target)) {
                var roll = new RuleAttackRoll(defender, source,
                    new ItemEntityWeapon(BlueprintTool.Get<BlueprintItemWeapon>(RayWeapon), null), 0) {
                    AttackType = AttackType.RangedTouch, DoNotProvokeAttacksOfOpportunity = true
                };
                // This power has base DC 13 + key ability, and no DC augment. The stored buff DC
                // captures the casting ability score without reading a different spec at reaction time.
                Totals.Add(roll, new AttackTotal(defender.Stats.BaseAttackBonus.ModifiedValue + buff.Params.DC - 13));
                try { context.TriggerRule(roll); }
                finally { Totals.Remove(roll); }
                roll.ConsumeMirrorImageIfNecessary();
                if (!roll.IsHit || source.State.IsDead) return;
                var resistance = new RuleSpellResistanceCheck(context, source);
                if (energy == PsionEnergy.Electricity) resistance.AddSpellPenetration(2);
                if (context.TriggerRule(resistance).IsSpellResisted) return;
                Deal(energy, 4, 0, buff.Params.DC, false,PsionM4Bolster.Saved(buff));
            }
        } finally { ResolvingRetort = false; }
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonus), nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class RetortAttackBonus {
        private static bool Prefix(RuleCalculateAttackBonus __instance) {
            if (Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll roll || !Totals.TryGetValue(roll, out var total))
                return true;
            __instance.Result = total.Value;
            return false;
        }
    }
}

public sealed class PsionEnergyWallTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        PsionL3EnergyFields.ValidWallTarget(caster, target, Psiotheurgist.PowerML(caster,"energy-wall"));
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose visible, walkable ground within medium range.", "请选择中距内可见且可行走的地面。");
}

public sealed class PsionEnergyFieldCast : ContextAction {
    public override string GetCaption() => "Create an energy wall or apply energy retort";
    public override void RunAction() {
        var ability = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        if (ability == null || caster == null || !PsionicHarmonyPatches.TryGetPlan(ability, out var plan)) return;
        if (plan.Power.Id == PsionL3EnergyFields.Wall
            && PsionL3EnergyFields.ValidWallTarget(caster, Target, plan.Source.ManifesterLevel))
            PsionL3EnergyFields.CreateArea(Context, caster, Target.Point, plan);
        else if (plan.Power.Id == PsionL3EnergyFields.Retort && Target?.Unit == caster)
            PsionL3EnergyFields.ApplyRetort(caster, plan, Context);
    }
}

public sealed class PsionEnergyWallLogic : AbilityAreaEffectLogic {
    public PsionEnergy Energy;
    // Native wall boxes are 20 ft tall. Ground damage must stay on the plane selected for this wall.
    private const float GroundToleranceMeters = 1.25f;

    public override void OnUnitEnter(MechanicsContext context, AreaEffectEntityData area, UnitEntityData unit) =>
        Resolve(context, area, unit, true);

    public override void OnRound(MechanicsContext context, AreaEffectEntityData area) {
        foreach (var unit in area.InGameUnitsInside.ToArray()) Resolve(context, area, unit, false);
    }

    private void Resolve(MechanicsContext context, AreaEffectEntityData area, UnitEntityData unit, bool entry) {
        if (context.MaybeCaster == null || unit == null || unit.State.IsDead
            || Mathf.Abs(unit.Position.y - area.Position.y) > GroundToleranceMeters)
            return;
        if (!unit.Ensure<PsionEnergyWallGate>().TryMark(area.UniqueId, PsionL3EnergyFields.RoundSlot())) return;
        using (context.GetDataScope(new TargetWrapper(unit)))
            PsionL3EnergyFields.Deal(Energy, 2, entry ? Math.Min(20, context.Params.CasterLevel) : 0, context.Params.DC, true,PsionM4Bolster.Saved(context));
    }
}

// A wall can only hit this unit once in one round even if the game is saved and reloaded.
public sealed class PsionEnergyWallGate : OldStyleUnitPart {
    [JsonProperty] private long round = long.MinValue;
    [JsonProperty] private HashSet<string> walls = new();

    internal bool TryMark(string wallId, long slot) {
        if (round != slot) {
            round = slot;
            walls.Clear();
        }
        return walls.Add(wallId);
    }
}

// This one paid reaction is retained across replacing the buff or reloading a save.
public sealed class PsionEnergyRetortGate : OldStyleUnitPart {
    [JsonProperty] public long LastSlot = long.MinValue;
}

public sealed class PsionEnergyRetortLogic : UnitFactComponentDelegate,
    ITargetRulebookHandler<RuleAttackWithWeaponResolve>, ITargetRulebookHandler<RuleAttackRoll>,
    ITargetRulebookHandler<RuleDealDamage>, IInitiatorRulebookHandler<RuleSavingThrow>,
    IApplyAbilityEffectHandler, IUnitBuffHandler {
    public PsionEnergy Energy;
    private sealed class Outcome {
        internal bool PassedSave, FailedSave, Damage;
    }
    private static readonly ConditionalWeakTable<AbilityExecutionContext, Dictionary<string, Outcome>> Casts = new();

    private static Outcome Evidence(AbilityExecutionContext context, UnitEntityData target) {
        var targets = Casts.GetOrCreateValue(context);
        if (!targets.TryGetValue(target.UniqueId, out var outcome)) targets[target.UniqueId] = outcome = new Outcome();
        return outcome;
    }

    public void OnEventAboutToTrigger(RuleAttackWithWeaponResolve evt) { }
    public void OnEventDidTrigger(RuleAttackWithWeaponResolve evt) {
        if (evt.AttackRoll is { IsHit: true, IsFake: false } roll && roll.Target == Owner)
            Retaliate(roll.Initiator);
    }

    public void OnEventAboutToTrigger(RuleAttackRoll evt) { }
    public void OnEventDidTrigger(RuleAttackRoll evt) {
        if (!evt.IsHit || evt.IsFake || evt.Target != Owner || Rulebook.CurrentContext?.PreviousEvent is RuleAttackWithWeapon)
            return;
        // Spell touch rolls are finalized by the spell application/damage route.
        if (!IsHarmfulCast(evt.Reason.Context?.SourceAbilityContext)) Retaliate(evt.Initiator);
    }

    public void OnEventAboutToTrigger(RuleDealDamage evt) { }
    public void OnEventDidTrigger(RuleDealDamage evt) {
        if (evt.IsFake || evt.Target != Owner || PsionL3EnergyFields.ResolvingRetort) return;
        var source = evt.Reason.Context?.SourceAbilityContext;
        if (!IsHarmfulCast(source)) return;
        Evidence(source, Owner).Damage = true;
        if (evt.Result > 0) Retaliate(source.MaybeCaster);
    }

    public void OnEventAboutToTrigger(RuleSavingThrow evt) { }
    public void OnEventDidTrigger(RuleSavingThrow evt) {
        if (evt.Initiator != Owner || PsionL3EnergyFields.ResolvingRetort) return;
        var source = evt.Reason.Context?.SourceAbilityContext;
        if (!IsHarmfulCast(source)) return;
        var evidence = Evidence(source, Owner);
        if (evt.IsPassed) evidence.PassedSave = true;
        else evidence.FailedSave = true;
    }

    public void HandleBuffDidAdded(Buff buff) {
        if (buff.Owner.Unit == Owner && IsHarmfulCast(buff.Context?.SourceAbilityContext))
            Retaliate(buff.Context.MaybeCaster);
    }

    public void HandleBuffDidRemoved(Buff buff) { }
    public void OnAbilityEffectApplied(AbilityExecutionContext context) { }
    public void OnTryToApplyAbilityEffect(AbilityExecutionContext context, TargetWrapper target) { }
    public void OnAbilityEffectAppliedToTarget(AbilityExecutionContext context, TargetWrapper target) {
        if (target?.Unit != Owner || !IsHarmfulCast(context) || context.AttackRoll is { IsHit: false }) return;
        var result = Evidence(context, Owner);
        if (result.Damage) return; // Damage rule already saw actual damage (or resistance/immunity reduced it to zero).
        if (!result.PassedSave || result.FailedSave) Retaliate(context.MaybeCaster);
    }

    private static bool IsHarmfulCast(AbilityExecutionContext c) =>
        c?.MaybeCaster != null && (c.AbilityBlueprint.Type is AbilityType.Spell or AbilityType.SpellLike)
        && (c.AbilityBlueprint.EffectOnEnemy == AbilityEffectOnUnit.Harmful || c.AbilityBlueprint.CanTargetEnemies)
        && PsionicAbilityAdapter.Mark(c.Ability)?.PowerId != PsionL3EnergyFields.Retort;

    private void Retaliate(UnitEntityData source) {
        var defender = Owner;
        var context = (Fact as Buff)?.Context;
        if (PsionL3EnergyFields.ResolvingRetort || context == null || defender == null || defender.State.IsDead
            || source is not { IsInGame: true } || source == defender || source.State.IsDead
            || !defender.IsEnemy(source))
            return;
        if (defender.IsPlayerFaction && !source.IsVisibleForPlayer) return;
        float distance = (25 + 5 * (context.Params.CasterLevel / 2)).Feet().Meters + defender.Corpulence + source.Corpulence;
        if (defender.DistanceTo(source) > distance || !defender.HasLOS(source)) return;
        var gate = defender.Ensure<PsionEnergyRetortGate>();
        long round = PsionL3EnergyFields.RoundSlot();
        if (gate.LastSlot == round) return;
        gate.LastSlot = round;
        PsionL3EnergyFields.Strike(defender, source, context, Energy);
    }
}




