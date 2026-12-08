using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Attack {
    internal const string RecallAgony = "recall-agony", SwarmOfCrystals = "swarm-of-crystals",
        EgoWhip = "ego-whip", EnergyStun = "energy-stun";
    internal const string RecallAgonyBlueprint = "62ec0cbebe7c4b8ca83a5534c8861bbf",
        SwarmOfCrystalsBlueprint = "4613ea023ae540549889aee976cd5e16",
        EgoWhipBlueprint = "86b15e2b624345f69a24358914000743",
        EnergyStunBlueprint = "f41cedab45ee4abcae93fadceb34ea98";
    internal const string EgoDaze = "fe335f26eef145f2a49017f56533b861",
        EnergyStunned = "9ca5198f7cee402da276338c51d36579";
    private const string FallbackProjectile = "8cc159ce94d29fe46a94b80ce549161f";
    private static readonly (string Guid, PsionEnergy Energy, string En, string Zh, SpellDescriptor Descriptor)[] EnergyVariants = {
        ("f9ad2d1e3e314c919d88e599e30187ac", PsionEnergy.Cold, "Cold", "寒冷", SpellDescriptor.Cold),
        ("5a2a07b22e284015a96cdf31eb18b577", PsionEnergy.Electricity, "Electricity", "电击", SpellDescriptor.Electricity),
        ("fde459204d114a3fb3a00bd63f54dc17", PsionEnergy.Fire, "Fire", "火焰", SpellDescriptor.Fire),
        ("92f9f9eecbe648148be943c14aa0fd6e", PsionEnergy.Sonic, "Sonic", "音波", SpellDescriptor.Sonic),
    };

    internal static void Configure() {
        Register(RecallAgony, true, extra => (2 + extra, extra / 2));
        Register(SwarmOfCrystals, false, extra => (3 + extra, 0));
        Register(EgoWhip, true, extra => (1 + extra / 4, 2 * (extra / 4)), 4);
        Register(EnergyStun, true, extra => (1 + extra, extra));

        var agony = PsionPowers.RequireIcon("icon_recall_agony.png");
        var crystals = PsionPowers.RequireIcon("icon_swarm_of_crystals.png");
        var ego = PsionPowers.RequireIcon("icon_ego_whip.png");
        var stun = PsionPowers.RequireIcon("icon_energy_stun.png");

        Ability(RecallAgony, RecallAgonyBlueprint, "Recall Agony", "体验剧痛",
                "One creature relives its pain, taking 2d6 damage. Each extra PP adds 1d6; every 2 extra PP adds +1 to the save DC. Mind-affecting; Will halves.",
                "一个生物重历剧痛，受到 2d6 非元素伤害。每额外投入 1 PP 增加 1d6，每额外投入 2 PP 增加 1 点豁免 DC。影响心灵；意志通过则伤害减半。",
                agony, AbilityRange.Medium, true, SavingThrowType.Will)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting).AddComponent(Mark(RecallAgony))
            .AddComponent(Effect(SavingThrowType.Will)).Configure();

        Ability(SwarmOfCrystals, SwarmOfCrystalsBlueprint, "Swarm of Crystals", "水晶集群",
                "A 15-foot cone of splinters deals 3d4 slashing damage to creatures in its path, including allies. Each extra PP adds 1d4; no save.",
                "向落点放出 15 英尺锥形的水晶碎屑，锥内生物（包括盟友）受到 3d4 挥砍伤害。每额外投入 1 PP 增加 1d4；无豁免。",
                crystals, AbilityRange.Projectile, false)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetPoint(true)
            .AddComponent(Cone()).AddComponent(Mark(SwarmOfCrystals))
            .AddComponent(Effect(SavingThrowType.Unknown)).Configure();

        Buff(EgoDaze, "Ego Whip — Dazed", "自性鞭击·晕眩", ego, UnitCondition.Dazed, SpellDescriptor.MindAffecting);
        Ability(EgoWhip, EgoWhipBlueprint, "Ego Whip", "自性鞭击",
                "One creature takes 1d4 Charisma damage. On a successful Will save the damage is halved (minimum 1); otherwise the creature is also dazed for 1 round. Each extra 4 PP adds 1d4 and +2 to the DC. Mind-affecting.",
                "一个生物受到 1d4 魅力伤害。意志成功减半（至少 1 点），失败则另晕眩 1 轮。每额外投入 4 PP 增加 1d4 与 2 点豁免 DC。影响心灵。",
                ego, AbilityRange.Medium, true, SavingThrowType.Will)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting).AddComponent(Mark(EgoWhip))
            .AddComponent(Effect(SavingThrowType.Will)).Configure();

        Buff(EnergyStunned, "Energy Stun — Stunned", "能量震慑·震慑", stun, UnitCondition.Stunned, SpellDescriptor.None);
        foreach (var e in EnergyVariants) {
            var first = e.Energy == PsionEnergy.Cold ? SavingThrowType.Fortitude : SavingThrowType.Reflex;
            string modalityEn = e.Energy switch {
                PsionEnergy.Cold => "Fortitude halves; +1 damage per die.",
                PsionEnergy.Electricity => "Reflex halves; +2 save DC and +2 on the resistance check.",
                PsionEnergy.Fire => "Reflex halves; +1 damage per die.",
                _ => "Reflex halves; −1 damage per die.",
            };
            string modalityZh = e.Energy switch {
                PsionEnergy.Cold => "强韧减半；每颗伤害骰＋1。",
                PsionEnergy.Electricity => "反射减半；本异能豁免 DC＋2，抗力检定＋2。",
                PsionEnergy.Fire => "反射减半；每颗伤害骰＋1。",
                _ => "反射减半；每颗伤害骰−1。",
            };
            Ability(EnergyStun + "." + e.En, e.Guid, "Energy Stun — " + e.En, "能量震慑·" + e.Zh,
                    "At a point, deal 1d6 in a 5-foot radius to all creatures, including allies. Each extra PP adds 1d6 and +1 to the save DC. " +
                    modalityEn + " A creature that fails its first save must also succeed at a Will save or be stunned for 1 round.",
                    "以指定点为中心，对 5 英尺半径内所有生物（包括盟友）造成 1d6 伤害。每额外投入 1 PP 增加 1d6 与 1 点豁免 DC。" +
                    modalityZh + "首次豁免失败的生物还须进行意志豁免，否则震慑 1 轮。",
                    stun, AbilityRange.Close, true, first, true)
                .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true).SetCanTargetPoint(true)
                .SetSpellDescriptor(e.Descriptor)
                .OnConfigure(bp => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(EnergyStunBlueprint))
                .AddComponent(Mark(EnergyStun, e.Energy))
                .AddComponent(Area())
                .AddComponent(Effect(first)).Configure();
        }
        Ability(EnergyStun, EnergyStunBlueprint, "Energy Stun", "能量震慑",
                "Choose cold, electricity, fire, or sonic, then a point. Creatures in a 5-foot radius save individually; failure on both saves stuns for 1 round.",
                "选择寒冷、电击、火焰或音波，再选择落点。5 英尺半径内所有生物各自进行豁免；两次均失败则震慑 1 轮。",
                stun, AbilityRange.Close, true)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true).SetCanTargetPoint(true)
            .AddComponent(new AbilityVariants {
                m_Variants = EnergyVariants.Select(v => BlueprintTool.GetRef<BlueprintAbilityReference>(v.Guid)).ToArray(),
            }).Configure();
    }

    internal static bool ValidTarget(ManifestPlan plan, TargetWrapper target, UnitEntityData caster) {
        if (target == null || caster == null) return false;
        if (plan.Power.Id is SwarmOfCrystals or EnergyStun) {
            // Vanilla's Point targeting may retain a hovered UnitRef in its
            // TargetWrapper. The resolved ground point is still the anchor.
            var p = target.Point;
            if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) ||
                float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z)) return false;
            return plan.Power.Id != SwarmOfCrystals || (p - caster.Position).sqrMagnitude > .0001f;
        }
        return target.Unit is { IsInGame: true } unit && !unit.State.IsDead;
    }

    private static void Register(string id, bool resistance, Func<int, (int Dice, int DC)> augment, int step = 1) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 3, resistance, false,
            (int extra, out PsionicEffect effect) => {
                var (dice, dc) = augment(extra);
                effect = new PsionicEffect(dice, 0, 0, dc, id);
                return extra >= 0 && extra % step == 0;
            }));
    private static AbilityConfigurator Ability(string key, string id, string en, string zh, string enDesc, string zhDesc,
        Sprite icon, AbilityRange range, bool resistance, SavingThrowType first = SavingThrowType.Unknown, bool secondWill = false) =>
        AbilityConfigurator.New("QqyxPsionL2." + key, id)
            .SetDisplayName(PsionClass.L(key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => {
                bp.SpellResistance = resistance;
                bp.IgnoreSpellResistanceForAlly = false;
                bp.m_AutoUseIsForbidden = true;
                if (first != SavingThrowType.Unknown) {
                    string enSave = first == SavingThrowType.Will ? "Will half" : first == SavingThrowType.Fortitude ? "Fortitude half" : "Reflex half";
                    string zhSave = first == SavingThrowType.Will ? "意志减半" : first == SavingThrowType.Fortitude ? "强韧减半" : "反射减半";
                    bp.LocalizedSavingThrow = PsionClass.L(key + ".Save",
                        secondWill ? enSave + "; Will negates stun" : enSave,
                        secondWill ? zhSave + "；意志抵消震慑" : zhSave);
                }
            });
    private static PsionicAbilityComponent Mark(string id, PsionEnergy energy = PsionEnergy.None) =>
        new() { SourceId = PsionClass.Source, PowerId = id, Dynamic = true, Energy = energy };
    private static AbilityEffectRunAction Effect(SavingThrowType save) =>
        new() { SavingThrowType = save, Actions = new ActionList { Actions = new GameAction[] { new PsionL2AttackEffect() } } };
    private static void Buff(string id, string en, string zh, Sprite icon, UnitCondition condition, SpellDescriptor descriptor) {
        var build = BuffConfigurator.New("QqyxPsionL2Buff." + id, id)
            .SetDisplayName(PsionClass.L(id + ".Name", en, zh)).SetIcon(icon)
            .AddComponent(new AddCondition { Condition = condition })
            .OnConfigure(bp => bp.Stacking = StackingType.Replace);
        if (descriptor != SpellDescriptor.None) build.AddComponent(new SpellDescriptorComponent { Descriptor = descriptor });
        build.Configure();
    }
    private static AbilityDeliverProjectile Cone() {
        // The native cone owns preview, line of effect, edge/corpulence and delivery.
        // Use the stock Color Spray cone projectile only for presentation.
        var source = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.ColorSpray.ToString())
            ?.GetComponent<AbilityDeliverProjectile>();
        return new AbilityDeliverProjectile {
            m_Projectiles = source?.m_Projectiles?.Length > 0 ? source.m_Projectiles
                : new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(FallbackProjectile) },
            Type = AbilityProjectileType.Cone, m_Length = 15.Feet(), NeedAttackRoll = false,
        };
    }
    private static AbilityTargetsAround Area() => new PsionEnergyStunArea {
        m_Radius = 5.Feet(), m_TargetType = TargetType.Any, m_IncludeDead = false,
        m_Condition = new ConditionsChecker { Operation = Operation.And, Conditions = Array.Empty<Condition>() },
        m_SpreadSpeed = 0.Feet(),
    };
}

public sealed class PsionL2AttackEffect : ContextAction {
    public override string GetCaption() => "Apply a second-rank offensive psionic power";

    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        var target = Target?.Unit;
        var caster = context?.MaybeCaster;
        if (caster == null || target == null || target.State.IsDead
            || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;

        switch (plan.Power.Id) {
            case PsionL2Attack.RecallAgony:
                Damage(plan.Effect.DamageDice, DiceType.D6, 0,
                    new DamageTypeDescription { Type = DamageType.Direct }, halve: true);
                break;
            case PsionL2Attack.SwarmOfCrystals:
                Damage(plan.Effect.DamageDice, DiceType.D4, 0,
                    new DamageTypeDescription { Type = DamageType.Physical,
                        Physical = new DamageTypeDescription.PhysicalData { Form = PhysicalDamageForm.Slashing } },
                    area: true);
                break;
            case PsionL2Attack.EgoWhip:
                if (Context.SavingThrow is not { } egoSave) return;
                bool passed = egoSave.IsPassed;
                var roll = Context.TriggerRule(new RuleRollDice(caster,
                    new DiceFormula(Math.Max(1, plan.Effect.DamageDice), DiceType.D4)));
                int rolled = roll.Result;
                int amount = EgoWhipAmount(rolled, passed);
                // Resolve the save once. Pass a positive deterministic base roll, plus
                // the remainder, instead of putting all damage on an empty dice formula.
                // The native rule still decides immunity and whether the target can be hit.
                var damage = Context.TriggerRule(new RuleDealStatDamage(caster, target,
                    StatType.Charisma, DiceFormula.One, amount - 1));
                if (damage.Result == 0)
                    Main.Log?.Log($"[Psionics] Ego Whip: target={target.Blueprint?.name}, roll={rolled}, " +
                        $"willSaved={passed}, requested={amount}, actual={damage.Result}, immune={damage.Immune}, " +
                        $"statEnabled={damage.Stat?.Enabled}, targetInCombat={target.IsInCombat}, " +
                        $"nativeHalf={damage.HalfBecauseSavingThrow}, nativeMinStat={damage.MinStatScoreAfterDamage}.");
                if (!passed) new PsionL2AttackApplyStatus { Buff = PsionL2Attack.EgoDaze }.RunAction();
                break;
            case PsionL2Attack.EnergyStun:
                if (Context.SavingThrow == null) return;
                var energy = PsionicAbilityAdapter.Mark(context.Ability)?.Energy ?? PsionEnergy.None;
                var native = energy switch {
                    PsionEnergy.Cold => DamageEnergyType.Cold, PsionEnergy.Electricity => DamageEnergyType.Electricity,
                    PsionEnergy.Fire => DamageEnergyType.Fire, PsionEnergy.Sonic => DamageEnergyType.Sonic, _ => (DamageEnergyType?)null,
                };
                if (native == null) return;
                int perDie = energy is PsionEnergy.Cold or PsionEnergy.Fire ? 1 : energy == PsionEnergy.Sonic ? -1 : 0;
                bool shouldStunCheck = !Context.SavingThrow.IsPassed;
                Damage(plan.Effect.DamageDice, DiceType.D6, perDie * plan.Effect.DamageDice,
                    new DamageTypeDescription { Type = DamageType.Energy, Energy = native.Value }, halve: true, area: true);
                if (shouldStunCheck && !target.State.IsDead)
                    new ContextActionSavingThrow {
                        Type = SavingThrowType.Will,
                        Actions = new ActionList { Actions = new GameAction[] {
                            new PsionL2AttackApplyStatus { Buff = PsionL2Attack.EnergyStunned },
                        } },
                    }.RunAction();
                break;
        }
    }

    internal static int EgoWhipAmount(int rolled, bool saved) => Math.Max(1, saved ? rolled / 2 : rolled);

    private static void Damage(int dice, DiceType face, int bonus, DamageTypeDescription damage, bool halve = false,
        bool area = false) => new ContextActionDealDamage {
        DamageType = damage, HalfIfSaved = halve, IsAoE = area, DisableSneakDamage = true,
        Value = new ContextDiceValue { DiceType = face, DiceCountValue = dice, BonusValue = bonus },
    }.RunAction();
}

public sealed class PsionL2AttackApplyStatus : ContextAction {
    public string Buff;
    public override string GetCaption() => "Apply psionic daze or stun on a failed saving throw";
    public override void RunAction() {
        if (Context.SavingThrow is not { IsPassed: false } || Target?.Unit is not { } unit || unit.State.IsDead) return;
        new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(Buff), UseDurationSeconds = true, DurationSeconds = 6,
        }.RunAction();
    }
}

public sealed class PsionEnergyStunArea : AbilityTargetsAround {
    public override IEnumerable<TargetWrapper> Select(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext context, TargetWrapper anchor) =>
        base.Select(context, new TargetWrapper(anchor.Point));
}
