using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3Attack {
    internal const string Bolt = "energy-bolt", Burst = "energy-burst", Cone = "energy-cone", Blast = "psionic-blast";
    internal const string BoltBp = "a7c351b6003c479a91cabf3ea0d37750", BurstBp = "a2fb31ffae8f49d28aeaa3101366ff21",
        ConeBp = "e143b1af06d64c3db03aaba11958e6ae", BlastBp = "9a294c0f6ca74a908dc52e70e3543b52";
    internal const string BlastStunned = "8ba781e20cd14dba9e60c3020a9035a0";
    private static readonly (PsionEnergy Energy, string Key, string En, string Zh, SpellDescriptor Descriptor)[] Elements = {
        (PsionEnergy.Cold, "cold", "Cold", "寒冷", SpellDescriptor.Cold),
        (PsionEnergy.Electricity, "electricity", "Electricity", "电击", SpellDescriptor.Electricity),
        (PsionEnergy.Fire, "fire", "Fire", "火焰", SpellDescriptor.Fire),
        (PsionEnergy.Sonic, "sonic", "Sonic", "音波", SpellDescriptor.Sonic),
    };

    internal static void Configure() {
        Energy(Bolt, BoltBp, "Energy Bolt", "能量束", "A 120-foot line deals 5d6 to creatures in its path, including allies.",
            "120 英尺直线内的生物（包括盟友）受到 5d6 伤害。", "icon_energy_bolt.png",
            new[] { "db6e8cc9045f439a84aa41bcd04562b5", "cbb1fa49b81d46ea88e81b7d9cedec70", "fa5553aae5ca4decb863135032d3232e", "f0a903cf469f4a989607e62da0fc28ac" });
        Energy(Burst, BurstBp, "Energy Burst", "能量爆发", "A 40-foot burst centered on you deals 5d6 to other creatures, including allies. The caster is unaffected.",
            "以你为中心的 40 英尺爆发对区域内其他生物（包括盟友）造成 5d6 伤害；施者不受影响。", "icon_energy_burst.png",
            new[] { "96271151ef0946a4b2f820df7f9ada72", "a5ec33f872a64206a172070b11c073ef", "d36913f802e24789b2996b506a00e9fb", "9114bcb861c34bf282741f103a647505" });
        Energy(Cone, ConeBp, "Energy Cone", "能量锥", "A 60-foot cone deals 5d6 to creatures in its path, including allies.",
            "60 英尺锥形内的生物（包括盟友）受到 5d6 伤害。", "icon_energy_cone.png",
            new[] { "677b1edac9de4118b37cb5074cb9a220", "50c40343403f4921a244b2aa2966d623", "9912f231cb3444b8b3471a7db799945e", "4a9e0b01381c40ce8f86a1c2cd007af1" });

        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Blast, 5, true, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1 + extra / 2, 0, 0, Blast);
                return extra >= 0 && extra % 2 == 0;
            }));
        var icon = PsionPowers.RequireIcon("icon_psionic_blast.png");
        BuffConfigurator.New("QqyxPsionL3Attack.BlastStun", BlastStunned)
            .SetDisplayName(PsionClass.L("psionic-blast.stun.Name", "Psionic Blast: Stunned", "灵能震爆：震慑"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddCondition { Condition = UnitCondition.Stunned })
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting })
            .Configure();
        Ability(Blast, BlastBp, "Psionic Blast", "灵能震爆",
                "A 30-foot cone stuns creatures, including allies, for 1 round. Will negates. Mind-affecting. Every 2 extra PP adds 1 round.",
                "30 英尺锥形内的生物（包括盟友）震慑 1 轮，意志成功无效，影响心灵。每额外 2 PP 延长 1 轮。",
                icon, false, SavingThrowType.Will)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting)
            .AddComponent(Projectile(AbilityProjectileType.Cone, 30, "8cc159ce94d29fe46a94b80ce549161f"))
            .AddComponent(Mark(Blast))
            .AddComponent(Effect(SavingThrowType.Will))
            .Configure();
    }

    private static void Energy(string id, string guid, string en, string zh, string enShape, string zhShape,
        string iconName, string[] variants) {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 5, true, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(5 + extra, 0, 0, extra / 2, id);
                return extra >= 0;
            }));
        var icon = PsionPowers.RequireIcon(iconName);
        const string EnAugment = " Each extra PP adds 1d6, and every 2 extra PP adds +1 to the save DC.";
        const string ZhAugment = "每额外 1 PP 增加 1d6，每额外 2 PP 增加 1 豁免 DC。";
        bool self = id == Burst;
        var parent = Ability(id, guid, en, zh,
                enShape + " Choose cold, electricity, fire, or sonic." + EnAugment,
                zhShape + "选择寒冷、电击、火焰或音波。" + ZhAugment, icon, self)
            .AddComponent(new AbilityVariants {
                m_Variants = variants.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray(),
            });
        parent.AddComponent(Shape(id)).Configure();
        for (int i = 0; i < Elements.Length; i++) {
            var (energy, suffix, label, cn, descriptor) = Elements[i];
            var save = energy == PsionEnergy.Cold ? SavingThrowType.Fortitude : SavingThrowType.Reflex;
            var (enMode, zhMode) = energy switch {
                PsionEnergy.Cold => (" Fortitude halves; +1 damage per die.", "强韧减半；每骰伤害 +1。"),
                PsionEnergy.Electricity => (" Reflex halves; +2 to the save DC and resistance check.", "反射减半；豁免 DC 与抗力检定均 +2。"),
                PsionEnergy.Fire => (" Reflex halves; +1 damage per die.", "反射减半；每骰伤害 +1。"),
                _ => (" Reflex halves; −1 damage per die. Affects creatures, not objects.",
                    "反射减半；每骰伤害 −1。只影响生物，不伤及物体。"),
            };
            var builder = Ability(id + "." + suffix, variants[i], en + " · " + label, zh + "·" + cn,
                    enShape + EnAugment + enMode, zhShape + ZhAugment + zhMode, icon, self, save)
                .SetSpellDescriptor(descriptor)
                .OnConfigure(bp => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(guid))
                .AddComponent(Mark(id, energy))
                .AddComponent(Effect(save));
            builder.AddComponent(Shape(id)).Configure();
        }
    }

    private static BlueprintComponent Shape(string id) => id switch {
        Burst => new PsionL3CasterBurst {
            m_Radius = 40.Feet(), m_TargetType = TargetType.Any, m_IncludeDead = false,
            m_Condition = new ConditionsChecker { Operation = Operation.And, Conditions = Array.Empty<Condition>() },
            m_SpreadSpeed = 0.Feet(),
        },
        Bolt => Projectile(AbilityProjectileType.Line, 120, "c7734162c01abdc478418bfb286ed7a5"),
        Cone => Projectile(AbilityProjectileType.Cone, 60, "79a66a3766ae87146beb6000a73e8213"),
        _ => throw new ArgumentOutOfRangeException(nameof(id)),
    };

    private static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enDesc, string zhDesc,
        Sprite icon, bool self, SavingThrowType save = SavingThrowType.Unknown) =>
        AbilityConfigurator.New("QqyxPsionL3Attack." + key, guid)
            .SetDisplayName(PsionClass.L(key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetActionType(UnitCommand.CommandType.Standard)
            .SetRange(self ? AbilityRange.Personal : AbilityRange.Projectile)
            .SetCanTargetSelf(self).SetCanTargetPoint(!self).SetCanTargetEnemies(!self)
            // AoE selection also consults this flag; Personal owner anchoring still prevents an ally click.
            .SetCanTargetFriends(true)
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.IgnoreSpellResistanceForAlly = false;
                bp.m_AutoUseIsForbidden = true;
                if (save != SavingThrowType.Unknown) {
                    var (enSave, zhSave) = save == SavingThrowType.Will ? ("Will negates", "意志无效")
                        : save == SavingThrowType.Fortitude ? ("Fortitude half", "强韧减半") : ("Reflex half", "反射减半");
                    bp.LocalizedSavingThrow = PsionClass.L(key + ".Save", enSave, zhSave);
                }
            });

    private static PsionicAbilityComponent Mark(string id, PsionEnergy energy = PsionEnergy.None) =>
        new() { SourceId = PsionClass.Source, PowerId = id, Dynamic = true, Energy = energy };
    private static AbilityEffectRunAction Effect(SavingThrowType save) =>
        new() { SavingThrowType = save, Actions = new ActionList { Actions = new GameAction[] { new PsionL3AttackEffect() } } };
    private static AbilityDeliverProjectile Projectile(AbilityProjectileType type, int distance, string projectile) {
        // Reuse stock visuals and line/cone selectors, not the parent spell effects.
        AbilityDeliverProjectile delivery = type == AbilityProjectileType.Line ? new PsionL3EnergyLine() : new AbilityDeliverProjectile();
        delivery.m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(projectile) };
        delivery.Type = type;
        delivery.m_Length = distance.Feet();
        delivery.m_LineWidth = 5.Feet();
        delivery.NeedAttackRoll = false;
        return delivery;
    }
    internal static bool ValidTarget(ManifestPlan plan, TargetWrapper target, UnitEntityData caster) {
        if (target == null || caster == null) return false;
        if (plan.Power.Id == Burst) return ReferenceEquals(target.Unit, caster);
        // Native point aiming can retain a hovered unit. Reject only invalid/zero directions.
        var point = target.Point;
        var delta = point - caster.Position;
        return !float.IsNaN(point.x) && !float.IsNaN(point.y) && !float.IsNaN(point.z)
            && !float.IsInfinity(point.x) && !float.IsInfinity(point.y) && !float.IsInfinity(point.z)
            && delta.x * delta.x + delta.z * delta.z > .0001f;
    }
}

public sealed class PsionL3CasterBurst : AbilityTargetsAround, IAbilityAoERadiusProvider {
    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context, TargetWrapper anchor) {
        if (context.MaybeCaster is not { } caster) yield break;
        foreach (var target in base.Select(context, new TargetWrapper(caster)))
            if (target.Unit != caster) yield return target;
    }
    bool IAbilityAoERadiusProvider.WouldTargetUnit(AbilityData ability, Vector3 targetPos, UnitEntityData unit) =>
        ability.Caster?.Unit is { } caster && unit != caster && unit.IsUnitInRange(caster.EyePosition, AoERadius.Meters, true);
}

public sealed class PsionL3EnergyLine : AbilityDeliverProjectile {
    public override bool WouldTargetUnit(AbilityData ability, Vector3 targetPos, UnitEntityData unit, AbilityParams cachedParams = null) =>
        ability.Caster?.Unit is { } caster && unit != caster && Clear(caster.EyePosition, unit)
        && base.WouldTargetUnit(ability, targetPos, unit, cachedParams);

    public override IEnumerator<AbilityDeliveryTarget> StepBasedDeliver(AbilityExecutionContext context, Vector3 castPosition,
        Vector3 direction, Kingmaker.Controllers.Projectiles.Projectile projectile, UnitEntityData caster) {
        using var native = base.StepBasedDeliver(context, castPosition, direction, projectile, caster);
        while (native.MoveNext()) {
            var selection = native.Current;
            if (selection == null || selection.Target.Unit is { } unit && Clear(castPosition, unit))
                yield return selection;
        }
    }
    private static bool Clear(Vector3 origin, UnitEntityData unit) =>
        !LineOfSightGeometry.Instance.HasObstacle(origin, unit.EyePosition, 0f);
}

public sealed class PsionL3AttackEffect : ContextAction {
    public override string GetCaption() => "Apply a third-rank damaging or stunning psionic power";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        var target = Target?.Unit;
        var caster = context?.MaybeCaster;
        if (target == null || caster == null || target == caster || target.State.IsDead
            || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)
            || Context.SavingThrow is not { } savingThrow) return;
        if (plan.Power.Id == PsionL3Attack.Blast) {
            if (!savingThrow.IsPassed)
                new ContextActionApplyBuff {
                    m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(PsionL3Attack.BlastStunned),
                    UseDurationSeconds = true, DurationSeconds = plan.Effect.DurationRounds * 6,
                }.RunAction();
            return;
        }
        var marker = PsionicAbilityAdapter.Mark(context.Ability);
        var energy = marker?.Energy ?? PsionEnergy.None;
        var damage = energy switch {
            PsionEnergy.Fire => DamageEnergyType.Fire,
            PsionEnergy.Cold => DamageEnergyType.Cold,
            PsionEnergy.Electricity => DamageEnergyType.Electricity,
            PsionEnergy.Sonic => DamageEnergyType.Sonic,
            _ => (DamageEnergyType?)null,
        };
        if (damage == null) return;
        int perDie = energy is PsionEnergy.Fire or PsionEnergy.Cold ? 1 : energy == PsionEnergy.Sonic ? -1 : 0;
        new ContextActionDealDamage {
            DamageType = new DamageTypeDescription { Type = DamageType.Energy, Energy = damage.Value },
            HalfIfSaved = true, IsAoE = true, DisableSneakDamage = true,
            Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = plan.Effect.DamageDice,
                BonusValue = perDie * plan.Effect.DamageDice },
        }.RunAction();
    }
}
