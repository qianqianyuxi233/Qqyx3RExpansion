using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Controllers;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Buffs;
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
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL9 {
    internal const string Assimilate = "assimilate", Microcosm = "microcosm", Tornado = "tornado-blast",
        Timeless = "timeless-body", Stygian = "stygian-conflagration";
    private const string Prefix = "a1b5d2c2defb47b98ce8214198d6";
    internal const string AssimilateTemp = Prefix + "9101", AssimilateStats = Prefix + "9102",
        MicrocosmBuff = Prefix + "9103", TimelessBuff = Prefix + "9104", StygianTemp = Prefix + "9105";
    private const string UndeadType = "734a29b693e9ec346ba2951b27987e33", ConstructType = "fd389783027d63343b4a5634bd81645f";
    private const string RayWeapon = "f6ef95b1f7bb52b408a5b345a330ffe8";
    internal static readonly PsionLearning.Power[] Powers = {
        new(Assimilate, Prefix+"9001", "Assimilate", "同化术", 9, 17, 0),
        new(Microcosm, Prefix+"9002", "Microcosm", "微观世界", 9, 17, 1),
        new(Tornado, Prefix+"9003", "Tornado Blast", "龙卷风暴", 9, 17, 1, 2),
        new(Timeless, Prefix+"9004", "Timeless Body", "永恒之躯", 9, 17, 0),
        new(Stygian, Prefix+"9005", "Stygian Conflagration", "晦暗之炎", 9, 17, 2),
    };

    private static Sprite Icon(string id) => PsionPowers.RequireIcon("icon_" + id.Replace('-', '_') + ".png");
    private static BuffConfigurator Buff(string id, string guid, string en, string zh) =>
        BuffConfigurator.New("QqyxPsionL9Buff." + guid, guid)
            .SetDisplayName(PsionClass.L(id + "." + guid + ".Name", en, zh)).SetIcon(Icon(id))
            .OnConfigure(bp => bp.Stacking = StackingType.Replace);
    private static AbilityConfigurator Ability(string id, string en, string zh, AbilityRange range,
        bool resistance, string saveEn = null, string saveZh = null) {
        var power = Powers.Single(p => p.Id == id);
        return PsionL4Attack.Ability(id, power.Guid, power.En, power.Zh, en, zh, Icon(id), range, resistance)
            .OnConfigure(bp => {
                if (id != Timeless) {
                    bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                    bp.EffectOnAlly = AbilityEffectOnUnit.Harmful;
                }
                if (saveEn != null) bp.LocalizedSavingThrow = PsionClass.L(id + ".Save", saveEn, saveZh);
                if (id == Tornado) bp.m_IsFullRoundAction = true;
            })
            .AddComponent(PsionL4Attack.Mark(id))
            .AddComponent(new PsionL9Target { Power = id });
    }

    internal static void Configure() {
        foreach (var power in Powers)
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(power.Id, 17,
                power.Id is Assimilate or Microcosm or Stygian, false, (int extra, out PsionicEffect effect) => {
                    effect = new PsionicEffect(power.Id == Tornado ? 17 + extra : power.Id == Assimilate ? 20 : 0,
                        1, 0, power.Id == Tornado ? extra / 2 : 0, power.Id);
                    return extra >= 0 && (power.Id switch {
                        Tornado => extra <= 7, Microcosm => true, Stygian => extra % 2 == 0, _ => extra == 0
                    });
                }));

        Buff(Assimilate, AssimilateTemp, "Assimilate: temporary hit points", "同化术：临时生命")
            .AddComponent(TemporaryHitPoints()).Configure();
        var scores = Buff(Assimilate, AssimilateStats, "Assimilate: full assimilation", "同化术：完全同化");
        foreach (var stat in new[] { StatType.Strength, StatType.Dexterity, StatType.Constitution, StatType.Intelligence, StatType.Wisdom, StatType.Charisma })
            scores.AddComponent(new AddStatBonus { Stat = stat, Value = 4, Descriptor = ModifierDescriptor.UntypedStackable });
        scores.Configure();
        Buff(Microcosm, MicrocosmBuff, "Microcosm", "微观世界")
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting | SpellDescriptor.Compulsion })
            .AddComponent(new AddCondition { Condition = UnitCondition.CantAct })
            .AddComponent(new AddCondition { Condition = UnitCondition.Helpless })
            .Configure();
        Buff(Timeless, TimelessBuff, "Timeless Body", "永恒之躯")
            .AddComponent(new CompleteDamageImmunity()).AddComponent(new PsionL9TimelessDuration()).Configure();
        Buff(Stygian, StygianTemp, "Stygian Conflagration: temporary hit points", "晦暗之炎：临时生命")
            .AddComponent(TemporaryHitPoints()).Configure();

        Ability(Assimilate, "Touch one living creature for 20d6 damage; Fortitude halves. A survivor grants half the damage dealt as temporary HP for 1 hour. Fully assimilating a creature reduced to 0 HP grants the full amount and +4 to all abilities for 1 hour; its equipment stays.",
                "接触一个活物，造成 20d6 伤害（强韧通过减半）。若目标仍有至少 1 HP，你获得实际伤害一半的临时生命，持续 1 小时。若本次伤害使目标降至 0 HP 或以下，则将其同化为灰烬，保留掉落装备；你获得等于实际伤害的临时生命，且六项属性各＋4，均持续 1 小时。",
                AbilityRange.Touch, true, "Fortitude half", "强韧通过减半")
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .AddComponent(PsionL4Attack.Run(new PsionL9Resolve(), SavingThrowType.Fortitude)).Configure();

        Ability(Microcosm, "Click a living creature with at most 100 current HP, or choose ground for a 15-ft radius affecting creatures with up to 30 HP each, total 300 HP, lowest first. Every extra PP raises all three thresholds by 10. Victims are catatonic until affected again. No save; mind-affecting compulsion.",
                "点击一个当前生命不超过 100 的活物，或点地覆盖半径 15 英尺的球形区域。区域内只影响当前生命不超过 30 的活物，从最低者起累计，最多影响总计 300 HP；负生命按 0 算。每额外投入 1 PP，这三项生命上限各提高 10。受影响者陷入木僵，直到再次受到本异能。无豁免；影响心灵、胁迫。",
                AbilityRange.Close, true)
            .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting | SpellDescriptor.Compulsion)
            .AddComponent(Area(Microcosm, 15)).AddComponent(PsionL4Attack.Run(new PsionL9Resolve())).Configure();

        Ability(Tornado, "Full-round action. Click the ground to choose the center, or click a creature to center the blast on it and attempt a ranged touch attack for an additional 8d6 damage (no save). The 40-ft-radius spread occurs even if the touch attack misses: creatures in the area, including allies, take 17d6 damage (Reflex half). Survivors are displaced 10–40 ft in a random direction, limited by walls and occupied spaces. No resistance check. Each extra PP adds 1d6 to the spread (maximum 24d6); every 2 extra PP add +1 DC.",
                "整轮动作。点地选择爆发中心；点生物则以它为中心，并额外进行一次远程接触攻击，命中造成 8d6 伤害（无豁免）。即使接触攻击未命中，仍会触发 40 英尺半径爆发，对范围内敌我造成 17d6 伤害（反射通过减半）。幸存者向随机方向位移 10～40 英尺，遇墙或占位会缩短距离。无视法术抗力。每额外投入 1 PP，范围伤害＋1d6（最高 24d6）；每额外投入 2 PP，豁免 DC＋1。",
                AbilityRange.Long, false, "Reflex half (spread)", "范围伤害反射减半")
            .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(Area(Tornado, 40)).AddComponent(new PsionL9TornadoEffect()).Configure();

        Ability(Timeless, "Ignore incoming harmful and beneficial combat effects until the end of your next turn in turn-based combat (6 seconds in real time). This power cannot be quickened.",
                "显能完成后，你不受攻击、伤害、治疗或其他有害与有益战斗效果影响，直至你的下一个回合结束；即时制持续 6 秒。不可瞬发。",
                AbilityRange.Personal, false)
            .SetCanTargetSelf(true).OnConfigure(bp => bp.AvailableMetamagic &= ~Metamagic.Quicken)
            .AddComponent(PsionL4Attack.Run(new PsionL9Resolve())).Configure();

        Ability(Stygian, "A 15-ft-radius, 40-ft-high cylinder applies 1d4 negative levels for 24 hours, with no saving throw. Undead instead gain 1d4×5 temporary HP for 1 hour. Every extra 2 PP adds one negative level or 5 temporary HP.",
                "在选定点升起一根半径 15 英尺、高 40 英尺的柱形暗焰。区域内生物获得 1d4 个负向等级，持续 24 小时；不死生物改为获得 1d4×5 点临时生命，持续 1 小时。每额外投入 2 PP，负向等级增加 1 个，不死生物获得的临时生命增加 5 点。无豁免。",
                AbilityRange.Medium, true)
            .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(Area(Stygian, 15)).AddComponent(PsionL4Attack.Run(new PsionL9Resolve())).Configure();
    }

    private static TemporaryHitPointsFromAbilityValue TemporaryHitPoints() => new() {
        Value = new ContextValue { ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus },
        Descriptor = ModifierDescriptor.UntypedStackable,
    };
    private static PsionL9Area Area(string id, int feet) => new() {
        Power = id, m_Radius = feet.Feet(), m_TargetType = TargetType.Any, m_IncludeDead = false,
        m_Condition = new ConditionsChecker { Conditions = Array.Empty<Condition>(), Operation = Operation.And },
        m_SpreadSpeed = 0.Feet(),
    };

    internal static bool Active(UnitEntityData unit, string buff) => unit?.Buffs.Enumerable.Any(b =>
        b.Active && !b.IsSuppressed && b.Blueprint.AssetGuid.ToString() == buff) == true;
    internal static bool Living(UnitEntityData unit) => unit is { IsInGame: true } && !unit.State.IsDead
        && !unit.HasFact(BlueprintTool.Get<BlueprintFeature>(UndeadType))
        && !unit.HasFact(BlueprintTool.Get<BlueprintFeature>(ConstructType));
    internal static bool IsUndead(UnitEntityData unit) => unit.HasFact(BlueprintTool.Get<BlueprintFeature>(UndeadType));

    internal static bool Eligible(string id, UnitEntityData caster, TargetWrapper target, int ml, int extra) {
        if (caster == null || target == null || ml <= 0) return false;
        var unit = target.Unit;
        return id switch {
            Assimilate => caster != unit && Living(unit),
            Timeless => unit == caster && !Active(unit, TimelessBuff),
            Microcosm => (unit == null ? Finite(target.Point) : Living(unit) && (unit.HPLeft <= 100 + 10 * extra || Active(unit, MicrocosmBuff)))
                && PointInRange(caster, target, 25 + 5 * (ml / 2)),
            Tornado => Finite(target.Point) && PointInRange(caster, target, 400 + 40 * ml),
            Stygian => Finite(target.Point) && PointInRange(caster, target, 100 + 10 * ml),
            _ => false
        };
    }
    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) =>
        plan != null && Eligible(plan.Power.Id, caster, target, plan.Source.ManifesterLevel, plan.Cost - plan.Power.BaseCost);
    private static bool PointInRange(UnitEntityData caster, TargetWrapper target, int feet) {
        var delta = target.Point - caster.Position;
        delta.y = 0;
        float range = feet.Feet().Meters + caster.Corpulence + (target.Unit?.Corpulence ?? 0f);
        return delta.sqrMagnitude <= range * range;
    }
    private static bool Finite(Vector3 p) => !(float.IsNaN(p.x+p.y+p.z) || float.IsInfinity(p.x+p.y+p.z));

    internal static void TempHp(MechanicsContext context, UnitEntityData unit, string buff, int value) {
        if (value <= 0 || unit == null || unit.State.IsDead) return;
        using (context.GetDataScope(unit)) {
            var previous = context[AbilitySharedValue.StatBonus];
            context[AbilitySharedValue.StatBonus] = value;
            try { Apply(buff, TimeSpan.FromHours(1)); }
            finally { context[AbilitySharedValue.StatBonus] = previous; }
        }
    }
    internal static void Apply(string buff, TimeSpan? duration) => new ContextActionApplyBuff {
        m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff), IsNotDispelable = true, IsFromSpell = true,
        Permanent = duration == null, UseDurationSeconds = duration != null, DurationSeconds = (float)(duration?.TotalSeconds ?? 0),
    }.RunAction();

    internal static int Damage(MechanicsContext context, UnitEntityData target, int dice, bool halve, bool area) {
        if (context.MaybeCaster is not { } caster || target is not { IsInGame: true } || target.State.IsDead) return 0;
        int previous = context[AbilitySharedValue.Damage];
        context[AbilitySharedValue.Damage] = 0;
        try {
            new ContextActionDealDamage {
                DamageType = new DamageTypeDescription { Type = DamageType.Direct },
                Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = dice, BonusValue = 0 },
                WriteResultToSharedValue = true, ResultSharedValue = AbilitySharedValue.Damage,
                HalfIfSaved = halve, IsAoE = area, DisableSneakDamage = true,
            }.RunAction();
            return context[AbilitySharedValue.Damage];
        } finally { context[AbilitySharedValue.Damage] = previous; }
    }

    internal static void TornadoContact(MechanicsContext context, UnitEntityData target) {
        if (context.MaybeCaster is not { } caster || target == caster || target.State.IsDead) return;
        var weapon = new ItemEntityWeapon(BlueprintTool.Get<BlueprintItemWeapon>(RayWeapon), null);
        var roll = context.TriggerRule(new RuleAttackRoll(caster, target, weapon, 0) {
            AttackType = AttackType.RangedTouch, DoNotProvokeAttacksOfOpportunity = true,
        });
        roll.ConsumeMirrorImageIfNecessary();
        if (roll.IsHit) context.TriggerRule(new RuleDealDamage(caster, target, new DirectDamage(new DiceFormula(8, DiceType.D6),PsionM4Bolster.Extra(context,8))) {
            DisableSneakDamage = true, DisablePrecisionDamage = true,
        });
    }

    internal static void Scatter(UnitEntityData unit, UnitEntityData caster) {
        if (!unit.IsInGame || unit.View == null || unit.State.IsDead || unit.HPLeft <= 0 || Active(unit, TimelessBuff)
            || unit.GetSaddledUnit() != null || unit.GetRider() != null) return;
        var from = unit.Position;
        float meters = (10 * RulebookEvent.Dice.D4).Feet().Meters;
        int direction = RulebookEvent.Dice.D8;
        float radians = direction * Mathf.PI / 4;
        var ray = new Vector3(Mathf.Cos(radians), 0, Mathf.Sin(radians));
        var nearest = ObstacleAnalyzer.GetNearestNode(from);
        if (nearest.node == null || !nearest.node.Walkable) return;
        float reach = Mathf.Max(.2f, unit.Corpulence);
        var trace = ObstacleAnalyzer.TraceAlongNavmesh(nearest.position, from + ray * meters);
        Vector3 horiz = trace - from;
        horiz.y = 0;
        float distance = Mathf.Min(horiz.magnitude, meters);
        if (distance < meters - .05f) distance -= reach;
        // Back off from walls or occupied endpoints without changing the rolled direction.
        for (; distance >= .4f; distance -= .25f) {
            Vector3 point = from + ray * distance;
            var node = ObstacleAnalyzer.GetNearestNode(point);
            if (node.node == null || !node.node.Walkable || Mathf.Abs(node.position.y - from.y) > 1.25f) continue;
            point = node.position;
            if (Game.Instance.State.Units.Any(o => o != unit && o.IsInGame && !o.State.IsDead && o.View != null
                && Mathf.Abs(o.Position.y - point.y) < 1.25f && Vector3.Distance(o.Position, point) < o.Corpulence + reach)) continue;
            unit.View.StopMoving();
            unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
            unit.Position = point;
            return;
        }
    }

    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.RuntimeActionType), MethodType.Getter)]
    private static class NeverQuicken {
        private static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result) {
            if (PsionicAbilityAdapter.Mark(__instance)?.PowerId == Timeless) __result = UnitCommand.CommandType.Standard;
        }
    }
}

public sealed class PsionL9Target : BlueprintComponent, IAbilityTargetRestriction {
    public string Power;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        if (caster == null) return false;
        var selected = PsionicHarmonyPatches.TryGetFrozenChoice(caster, Power, out var frozen)
            ? frozen : PsionAugmentMenu.Selection(caster, Power);
        return PsionL9.Eligible(Power, caster, target, Psiotheurgist.PowerML(caster,Power), selected.Extra);
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose an eligible target within range and the power's limits.", "请选择射程内且符合异能限制的目标。");
}

public sealed class PsionL9Area : AbilityTargetsAround {
    public string Power;
    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context, TargetWrapper anchor) {
        var clicked = context.ClickedTarget ?? anchor;
        if (Power == PsionL9.Microcosm && clicked.Unit != null) {
            yield return clicked;
            yield break;
        }
        var center = clicked.Point;
        var targets = Power == PsionL9.Stygian
            ? Game.Instance.State.Units.Where(u => u.IsInGame && !u.State.IsDead && !u.State.Features.IsUntargetable
                && InsideCylinder(center, u)).Select(u => new TargetWrapper(u)).ToArray()
            : base.Select(context, new TargetWrapper(center)).Where(t => t.Unit != null).ToArray();
        if (Power == PsionL9.Microcosm) {
            if (!PsionicHarmonyPatches.TryGetPlan(context, out var plan)) yield break;
            int step = 10 * (plan.Cost - plan.Power.BaseCost), total = 300 + step;
            foreach (var candidate in targets.Where(t => PsionL9.Living(t.Unit) && Vector3.Distance(center, t.Unit.Position) <= 15.Feet().Meters + t.Unit.Corpulence).OrderBy(t => Math.Max(0, t.Unit.HPLeft))
                .ThenBy(t => t.Unit.UniqueId, StringComparer.Ordinal)) {
                int hp = Math.Max(0, candidate.Unit.HPLeft);
                bool undo = PsionL9.Active(candidate.Unit, PsionL9.MicrocosmBuff);
                if (!undo && (hp > 30 + step || hp > total)) continue;
                if (!undo) total -= hp;
                yield return candidate;
            }
        } else if (Power == PsionL9.Stygian) {
            foreach (var candidate in targets) {
                float height = candidate.Unit.Position.y - center.y;
                if (height >= -.35f && height <= 40.Feet().Meters) yield return candidate;
            }
        } else {
            // Resolve the optional contact before its own spread damage without doubling the spread.
            if (clicked.Unit != null)
                foreach (var candidate in targets.Where(t => t.Unit == clicked.Unit)) yield return candidate;
            foreach (var candidate in targets.Where(t => t.Unit != clicked.Unit)) yield return candidate;
        }
    }

    private static bool InsideCylinder(Vector3 center, UnitEntityData unit) {
        var p = unit.Position - center;
        float height = p.y;
        p.y = 0;
        var radius = 15.Feet().Meters + unit.Corpulence;
        return height >= -.35f && height <= 40.Feet().Meters && p.sqrMagnitude <= radius * radius
            && GameHelper.CheckLOS(center, unit.Position);
    }
}

public sealed class PsionL9Resolve : ContextAction {
    public override string GetCaption() => "Resolve rank-nine psionic power";
    public override void RunAction() {
        if (Context?.SourceAbilityContext is not { } cast || Context.MaybeCaster is not { } caster || Target?.Unit is not { } unit
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)) return;
        int extra = plan.Cost - plan.Power.BaseCost;
        switch (plan.Power.Id) {
            case PsionL9.Assimilate:
                if (!PsionL9.Living(unit)) return;
                int before = unit.HPLeft;
                int dealt = PsionL9.Damage(Context, unit, 20, true, false);
                bool full = dealt > 0 && before > 0 && unit.HPLeft <= 0;
                if (full) PsionL9.Apply("f7a6a7d2cfeb36643915aece45349827", null); // Native Disintegrate ash, death, and loot path.
                PsionL9.TempHp(Context, caster, PsionL9.AssimilateTemp, full ? dealt : dealt / 2);
                if (full) using (Context.GetDataScope(caster)) PsionL9.Apply(PsionL9.AssimilateStats, TimeSpan.FromHours(1));
                return;
            case PsionL9.Microcosm:
                if (!PsionL9.Living(unit)) return;
                if (unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionL9.MicrocosmBuff)) is { } existing)
                    existing.Remove();
                else PsionL9.Apply(PsionL9.MicrocosmBuff, null);
                return;

            case PsionL9.Timeless:
                if (unit != caster) return;
                PsionL9.Apply(PsionL9.TimelessBuff, CombatController.IsInTurnBasedCombat() && unit.IsInCombat ? null : TimeSpan.FromSeconds(6));
                return;
            case PsionL9.Stygian:
                if (unit.State.IsDead) return;
                if (PsionL9.IsUndead(unit))
                    PsionL9.TempHp(Context, unit, PsionL9.StygianTemp, 5 * ((int)RulebookEvent.Dice.D4 + extra / 2));
                else Context.TriggerRule(new RuleDrainEnergy(caster, unit, EnergyDrainType.Temporary, TimeSpan.FromHours(24),
                    new DiceFormula(1, DiceType.D4), extra / 2) { ParentContext = Context });
                return;
        }
    }
}

public sealed class PsionL9TornadoEffect : AbilityApplyEffect {
    public override void Apply(AbilityExecutionContext context, TargetWrapper target) {
        if (context.MaybeCaster is not { } caster || target?.Unit is not { IsInGame: true } unit
            || unit.State.IsDead || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)
            || plan.Power.Id != PsionL9.Tornado)
            return;

        using (context.GetDataScope(target)) {
            if (context.ClickedTarget?.Unit == unit) {
                try { PsionL9.TornadoContact(context, unit); }
                catch (Exception ex) { Main.Log?.Error("[Psionics] Tornado direct contact failed: " + ex); }
            }
            if (unit.State.IsDead) return;

            // Execute native rules instead of building unowned Blueprint GameActions at impact.
            // Their error reporter uses BlueprintOwner.AssetGuid and can mask the actual fault.
            var save = context.TriggerRule(new RuleSavingThrow(unit, SavingThrowType.Reflex, plan.DifficultyClass));
            if (!save.IsPassed || !save.Evasion) {
                var damage = new DamageBundle(new BaseDamage[] { new DirectDamage(new DiceFormula(plan.Effect.DamageDice, DiceType.D6),PsionM4Bolster.Flat(context,plan.Bolstered,plan.Effect.DamageDice)) }) {
                    IsAoE = true,
                };
                context.TriggerRule(new RuleDealDamage(caster, unit, damage) {
                    HalfBecauseSavingThrow = save.IsPassed || save.ImprovedEvasion,
                    DisableSneakDamage = true, DisablePrecisionDamage = true,
                });
            }
            try { PsionL9.Scatter(unit, caster); }
            catch (Exception ex) { Main.Log?.Error("[Psionics] Tornado relocation failed: " + ex); }
        }
    }
}

public sealed class PsionL9TimelessDuration : UnitBuffComponentDelegate<PsionL9TimelessDuration.State>,
    ITurnBasedModeHandler, ITurnBasedUnitTurnEndedHandler, IUnitCombatHandler, ITurnBasedModeEnabledHandler {
    public sealed class State {
        [JsonProperty] public bool NextTurnStarted;
    }
    public void HandleTurnStarted(UnitEntityData unit) {
        if (Owner == unit && Buff.IsPermanent) Data.NextTurnStarted = true;
    }
    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if (Owner == unit && Data.NextTurnStarted) Buff.Remove();
    }
    public void HandleRoundStarted(int round) { }
    public void HandleSurpriseRoundStarted() { }
    public void HandleUnitControlChanged(UnitEntityData unit) { }
    public void HandleUnitNotSurprised(UnitEntityData unit, RuleSkillCheck perceptionCheck) { }
    public void HandleUnitJoinCombat(UnitEntityData unit) { }
    public void HandleUnitLeaveCombat(UnitEntityData unit) { if (Owner == unit) Buff.Remove(); }
    public void HandleTurnBasedModeStateChanged(bool enabled) { if (!enabled && Buff.IsPermanent) Buff.Remove(); }
    public void UpdateMandatoryTurnBasedModeState() { }
}

internal static class PsionL9TimelessImmunity {
    private static bool Protected(UnitEntityData unit) => PsionL9.Active(unit, PsionL9.TimelessBuff);

    [HarmonyPatch(typeof(AbilityExecutionProcess), "DoApplyEffect")]
    private static class Applications {
        private static bool Prefix(TargetWrapper target) => !Protected(target?.Unit);
    }

    [HarmonyPatch(typeof(BuffCollection), "PrepareFactForAttach", typeof(Buff))]
    private static class Buffs {
        private static bool Prefix(BuffCollection __instance, Buff fact) =>
            fact?.Blueprint.AssetGuid.ToString() == PsionL9.TimelessBuff || !Protected(__instance.Owner.Unit);
    }

    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class Healing {
        private static bool Prefix(RuleHealDamage __instance) => !Protected(__instance.Target);
    }

    [HarmonyPatch(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.OnTrigger))]
    private static class AbilityDamage {
        private static bool Prefix(RuleDealStatDamage __instance) => !Protected(__instance.Target);
    }

    [HarmonyPatch(typeof(RuleAttackRoll), nameof(RuleAttackRoll.OnTrigger))]
    private static class Attacks {
        private static void Prefix(RuleAttackRoll __instance) {
            if (Protected(__instance.Target)) __instance.AutoMiss = true;
        }
    }

    [HarmonyPatch(typeof(RuleHealStatDamage), nameof(RuleHealStatDamage.OnTrigger))]
    private static class AbilityHealing {
        private static bool Prefix(RuleHealStatDamage __instance) => !Protected(__instance.Target);
    }
    [HarmonyPatch(typeof(RuleDrainEnergy), nameof(RuleDrainEnergy.OnTrigger))]
    private static class Drain {
        private static bool Prefix(RuleDrainEnergy __instance) => !Protected(__instance.Target);
    }

    [HarmonyPatch(typeof(RuleCombatManeuver), nameof(RuleCombatManeuver.OnTrigger))]
    private static class Maneuvers {
        private static bool Prefix(RuleCombatManeuver __instance) => !Protected(__instance.Target);
    }

    [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.OnTrigger))]
    private static class Immunity {
        private static bool Prefix(RuleSpellResistanceCheck __instance) {
            if (!Protected(__instance.Target)) return true;
            __instance.TargetIsImmune = true;
            return false;
        }
    }
}








