using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Designers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4Attack {
    internal const string Ball = "energy-ball", Flash = "energy-flash", Breath = "gemstone-breath",
        Crystal = "crystalstorm", Push = "energy-push";
    internal const string BallBp = "99035bf259c94dbe93f4ecf6a051cd0c", FlashBp = "21b9f74947ff44e6ac84d5b10085ddea",
        BreathBp = "c44ea8ff4f6f4a038eb712b00053f8ee", CrystalBp = "341c948eb10f47aa80d49e649ed5086a",
        PushBp = "0aee10863d8241f09065d2c743887140";
    internal const string FlashDaze = "98042f8288c44cbab593d5cdc6468664";
    private const string RayProjectile = "8cc159ce94d29fe46a94b80ce549161f";
    private const string RayWeapon = "f6ef95b1f7bb52b408a5b345a330ffe8";
    private const string TouchWeapon = "bb337517547de1a4189518d404ec49d4";
    private const string FireballProjectile = "8927afa172e0fc54484a29fa0c4c40c4";
    private static readonly (PsionEnergy Kind, string En, string Zh, SpellDescriptor Desc)[] Elements = {
        (PsionEnergy.Cold, "Cold", "寒冷", SpellDescriptor.Cold),
        (PsionEnergy.Electricity, "Electricity", "电击", SpellDescriptor.Electricity),
        (PsionEnergy.Fire, "Fire", "火焰", SpellDescriptor.Fire),
        (PsionEnergy.Sonic, "Sonic", "音波", SpellDescriptor.Sonic),
    };

    internal static void Configure() {
        Energy(Ball, BallBp, "Energy Ball", "能量球", 7, 7, 1, AbilityRange.Medium,
            "Choose a point. Every creature in a 20-foot burst, including allies and the caster, takes 7d6 energy damage.",
            "选择落点。20 英尺半径内的全部生物（包括盟友和施者）受到 7d6 能量伤害。", "icon_energy_ball.png",
            new[] { "b496f004d7b045e8bdbbdbab46d86644", "4eefe706cb1241278c47895e853afa6a", "5e459a853784455da8fdf72184415463", "b286778e6ae5452b94870999900817bd" });
        var flashIcon = PsionPowers.RequireIcon("icon_energy_flash.png");
        Condition("energy-flash.daze", FlashDaze, "Energy Flash: Dazed", "能量闪光：晕眩", flashIcon, UnitCondition.Dazed);
        Energy(Flash, FlashBp, "Energy Flash", "能量闪光", 7, 5, 1, AbilityRange.Touch,
            "On a melee touch hit, deal 5d6 energy damage. The same Fortitude save halves damage and negates the 1-round daze.",
            "近战接触命中后造成 5d6 能量伤害。同一次强韧豁免成功，伤害减半且免除 1 轮晕眩。", "icon_energy_flash.png",
            new[] { "d88e790c8ae6415cb5bec16356013c2f", "fd7c78c9e8f248f9b74d4586c8d27c60", "5d552c19fb02423e94623f455ac184ac", "9d4f48aa2d34445d8a7af49e51c88f1f" });
        Energy(Push, PushBp, "Energy Push", "能量冲撞", 3, 2, 2, AbilityRange.Medium,
            "A ranged touch hit deals 2d6 energy damage. A creature at most one size category larger that fails a Strength check against the power's DC is pushed 5 feet plus 5 feet per 5 damage taken, without provoking. Hitting a solid obstacle deals 2d6 impact damage.",
            "远程接触命中造成 2d6 能量伤害。体型至多比施者大一级的生物若力量检定失败（DC 同异能），被推开 5 英尺，每实受 5 点伤害再推 5 英尺，不触发借机。撞上实体障碍另受 2d6 冲击伤害。", "icon_energy_push.png",
            new[] { "a6bf32caf26a45989b3ae30570c7adcc", "1b17bed60913443ab75369be3e90fc15", "2916ac40775347f2a799fcc27dd46208", "1df7fb7bce6043d5abb1d7001d83176c" });
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Crystal, 3, false, false,
            (int extra, out PsionicEffect result) => {
                result = new PsionicEffect(2 + extra, 1, 0, 0, Crystal);
                return extra >= 0;
            }));
        Ability(Crystal, CrystalBp, "Crystalstorm", "水晶风暴",
            "A ranged touch hit deals 2d4 slashing damage. A living target also takes 1d4 Constitution damage unless it succeeds on a Fortitude save. Spend extra PP on slashing dice (1 PP per 1d4) or +1 Constitution damage per 2 PP. The save does not reduce slashing damage.",
            "远程接触命中造成 2d4 挥砍伤害。活物强韧豁免失败时另受 1d4 体质伤害；豁免不减挥砍。额外 PP 每 1 点可增加 1d4 挥砍，或每 2 点可增加 1 点体质伤害。",
            PsionPowers.RequireIcon("icon_crystalstorm.png"), AbilityRange.Close, false)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).AddComponent(Mark(Crystal))
            .AddComponent(Projectile(RayProjectile, true)).AddComponent(Run(new PsionL4OffenseEffect()))
            .OnConfigure(bp => bp.LocalizedSavingThrow = PsionClass.L("crystalstorm.Save", "Fortitude partial", "强韧部分"))
            .Configure();
        PsionGemstoneBreath.Configure();
    }

    internal static bool ValidTarget(ManifestPlan plan, TargetWrapper target, UnitEntityData caster) {
        if (target == null || caster == null) return false;
        if (plan.Power.Id == Breath) return ReferenceEquals(target.Unit, caster);
        if (plan.Power.Id == Ball) {
            Vector3 p = target.Point;
            return Finite(p.x) && Finite(p.y) && Finite(p.z);
        }
        return target.Unit is { IsInGame: true } unit && unit != caster && !unit.State.IsDead;
    }

    private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    private static void Energy(string id, string guid, string en, string zh, int pp, int dice, int step,
        AbilityRange range, string enText, string zhText, string iconName, string[] variants) {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, pp, true, false,
            (int extra, out PsionicEffect result) => {
                result = new PsionicEffect(dice + extra / step, 1, 0, extra / 2, id);
                return extra >= 0 && extra % step == 0;
            }));
        var icon = PsionPowers.RequireIcon(iconName);
        bool area = id == Ball;
        string desc = enText + (step == 2 ? " Every 2 extra PP adds one damage die to the ray and impact, and +1 save DC."
            : " Each extra PP adds one damage die; every 2 extra PP adds +1 save DC.");
        string cn = zhText + (step == 2 ? "每额外 2 PP，射线和撞击各增加一骰，豁免 DC +1。"
            : "每额外 1 PP 增加一骰；每额外 2 PP 增加 1 豁免 DC。");
        Ability(id, guid, en, zh, desc + " Select one of four energy types.", cn + "选择四种能量之一。", icon, range, true)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(area).SetCanTargetPoint(area)
            .AddComponent(new AbilityVariants { m_Variants = variants.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray() })
            .Configure();
        for (int i = 0; i < Elements.Length; i++) {
            var e = Elements[i];
            var save = id == Flash || e.Kind == PsionEnergy.Cold ? SavingThrowType.Fortitude : SavingThrowType.Reflex;
            string key = id + "." + e.En.ToLowerInvariant();
            var (extraEn, extraZh) = e.Kind switch {
                PsionEnergy.Electricity => (" +2 save DC and +2 on the resistance check.", "豁免 DC 和抗力检定各 +2。"),
                PsionEnergy.Sonic => (" −1 damage per energy die. Affects creatures, not objects.",
                    "每骰能量伤害 −1。只影响生物，不伤及物体。"),
                _ => (" +1 damage per energy die.", "每骰能量伤害 +1。"),
            };
            var configure = Ability(key, variants[i], en + " · " + e.En, zh + "·" + e.Zh, desc + extraEn, cn + extraZh,
                    icon, range, true)
                .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(area).SetCanTargetPoint(area)
                .SetSpellDescriptor(e.Desc).AddComponent(Mark(id, e.Kind))
                .OnConfigure(bp => {
                    bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(guid);
                    bp.LocalizedSavingThrow = save == SavingThrowType.Fortitude
                        ? PsionClass.L(key + ".Save", "Fortitude half", "强韧减半")
                        : PsionClass.L(key + ".Save", "Reflex half", "反射减半");
                }).AddComponent(Run(new PsionL4OffenseEffect(), save));
            if (area) {
                configure.AddComponent(Projectile(FireballProjectile, false));
                configure.AddComponent(new PsionL4EnergyBallArea {
                    m_Radius = 20.Feet(), m_TargetType = TargetType.Any, m_IncludeDead = false,
                    m_Condition = new ConditionsChecker { Operation = Operation.And, Conditions = Array.Empty<Condition>() },
                    m_SpreadSpeed = 0.Feet(),
                });
            } else if (id == Flash) {
                configure.AddComponent(new AbilityDeliverTouch { m_TouchWeapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(TouchWeapon) });
            } else configure.AddComponent(Projectile(RayProjectile, true));
            configure.Configure();
        }
    }

    internal static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enText, string zhText,
        Sprite icon, AbilityRange range, bool pr, UnitCommand.CommandType action = UnitCommand.CommandType.Standard) =>
        AbilityConfigurator.New("QqyxPsionL4Attack." + key, guid)
            .SetDisplayName(PsionClass.L(key + ".Name", en, zh)).SetDescription(PsionLearning.Description(key, enText, zhText))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetActionType(action).SetRange(range)
            .OnConfigure(bp => { bp.SpellResistance = pr; bp.IgnoreSpellResistanceForAlly = false; bp.m_AutoUseIsForbidden = true; });
    internal static PsionicAbilityComponent Mark(string id, PsionEnergy energy = PsionEnergy.None) =>
        new() { SourceId = PsionClass.Source, PowerId = id, Dynamic = true, Energy = energy };
    internal static AbilityEffectRunAction Run(GameAction effect, SavingThrowType save = SavingThrowType.Unknown) =>
        new() { SavingThrowType = save, Actions = new ActionList { Actions = new[] { effect } } };
    internal static void Condition(string key, string guid, string en, string zh, Sprite icon, UnitCondition condition) =>
        BuffConfigurator.New("QqyxPsionL4Attack." + key, guid).SetDisplayName(PsionClass.L(key + ".Name", en, zh)).SetIcon(icon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace).AddComponent(new AddCondition { Condition = condition }).Configure();

    private static AbilityDeliverProjectile Projectile(string guid, bool attacks) {
        AbilityDeliverProjectile delivery = attacks ? new AbilityDeliverProjectile() : new PsionL4EnergyBallFlight();
        delivery.m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(guid) };
        delivery.Type = AbilityProjectileType.Simple;
        delivery.NeedAttackRoll = attacks;
        delivery.m_Weapon = attacks ? BlueprintTool.GetRef<BlueprintItemWeaponReference>(RayWeapon) : null;
        return delivery;
    }

    internal static bool Living(UnitEntityData unit) => unit != null && !unit.State.IsDead
        && !unit.HasFact(BlueprintTool.Get<BlueprintUnitFact>("fd389783027d63343b4a5634bd81645f"))
        && !unit.HasFact(BlueprintTool.Get<BlueprintUnitFact>("734a29b693e9ec346ba2951b27987e33"));
    internal static DamageTypeDescription EnergyType(PsionEnergy type) => new() {
        Type = DamageType.Energy, Energy = type switch {
            PsionEnergy.Cold => DamageEnergyType.Cold, PsionEnergy.Electricity => DamageEnergyType.Electricity,
            PsionEnergy.Fire => DamageEnergyType.Fire, _ => DamageEnergyType.Sonic,
        },
    };
    internal static DamageTypeDescription Physical(PhysicalDamageForm form) =>
        new() { Type = DamageType.Physical, Physical = new DamageTypeDescription.PhysicalData { Form = form } };
    internal static void ApplyTimed(string buff, int seconds) =>
        new ContextActionApplyBuff { m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff),
            UseDurationSeconds = true, DurationSeconds = seconds }.RunAction();
    internal static int Deal(DamageTypeDescription type, int dice, DiceType face, int bonus, bool half, bool aoe,
        MechanicsContext context, bool readResult = false) {
        int previous = readResult ? context[AbilitySharedValue.Damage] : 0;
        if (readResult) context[AbilitySharedValue.Damage] = 0;
        try {
            new ContextActionDealDamage {
                DamageType = type, HalfIfSaved = half, IsAoE = aoe, DisableSneakDamage = true,
                WriteResultToSharedValue = readResult, ResultSharedValue = AbilitySharedValue.Damage,
                Value = new ContextDiceValue { DiceType = face, DiceCountValue = dice, BonusValue = bonus },
            }.RunAction();
            return readResult ? context[AbilitySharedValue.Damage] : 0;
        } finally { if (readResult) context[AbilitySharedValue.Damage] = previous; }
    }
}

public sealed class PsionL4EnergyBallFlight : AbilityDeliverProjectile {
    public override IEnumerator<Kingmaker.UnitLogic.Abilities.Components.Base.AbilityDeliveryTarget> Deliver(
        AbilityExecutionContext context, TargetWrapper target) => base.Deliver(context, new TargetWrapper(target.Point));
}

public sealed class PsionL4EnergyBallArea : AbilityTargetsAround {
    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context, TargetWrapper anchor) =>
        base.Select(context, new TargetWrapper(anchor.Point));
}

public sealed class PsionL4OffenseEffect : ContextAction {
    public override string GetCaption() => "Apply a psionic energy or crystal strike";
    public override void RunAction() {
        var source = Context?.SourceAbilityContext;
        var caster = source?.MaybeCaster;
        var target = Target?.Unit;
        if (caster == null || target == null || target.State.IsDead
            || !PsionicHarmonyPatches.TryGetPlan(source, out var plan)) return;
        string id = plan.Power.Id;
        if (id == PsionL4Attack.Crystal) {
            int conPP = plan.MenuOption;
            if (conPP < 0 || conPP > plan.Cost - 3 || conPP % 2 != 0) return;
            PsionL4Attack.Deal(PsionL4Attack.Physical(PhysicalDamageForm.Slashing), plan.Effect.DamageDice - conPP,
                DiceType.D4, 0, false, false, Context);
            if (PsionL4Attack.Living(target) && !Context.TriggerRule(
                    new RuleSavingThrow(target, SavingThrowType.Fortitude, plan.DifficultyClass) { Reason = Context }).IsPassed)
                Context.TriggerRule(new RuleDealStatDamage(caster, target, StatType.Constitution, new DiceFormula(1, DiceType.D4), conPP / 2));
            return;
        }
        var energy = PsionicAbilityAdapter.Mark(source.Ability)?.Energy ?? PsionEnergy.None;
        if (energy == PsionEnergy.None) return;
        int perDie = energy is PsionEnergy.Cold or PsionEnergy.Fire ? 1 : energy == PsionEnergy.Sonic ? -1 : 0;
        bool push = id == PsionL4Attack.Push;
        int damage = PsionL4Attack.Deal(PsionL4Attack.EnergyType(energy), plan.Effect.DamageDice, DiceType.D6,
            perDie * plan.Effect.DamageDice, true, id == PsionL4Attack.Ball, Context, push);
        if (id == PsionL4Attack.Flash && !target.State.IsDead && Context.SavingThrow is { IsPassed: false })
            PsionL4Attack.ApplyTimed(PsionL4Attack.FlashDaze, 6);
        if (push && !target.State.IsDead) DriveBack(caster, target, damage, plan);
    }

    private void DriveBack(UnitEntityData caster, UnitEntityData target, int damage, ManifestPlan plan) {
        if ((int)target.State.Size > (int)caster.State.Size + 1 || target.View == null
            || GameHelper.IsAttackingGreenNPC(caster, target) || !global::AstarPath.active
            || Context.TriggerRule(RuleStatCheck.Create(target, StatType.Strength, plan.DifficultyClass)).Success) return;
        var start = target.Position;
        var direction = start - caster.Position;
        direction.y = 0;
        if (direction.sqrMagnitude < .0001f) return;
        direction.Normalize();
        float requested = (5 + 5 * (Math.Max(0, damage) / 5)).Feet().Meters;
        var end = start + direction * requested;
        var landing = ObstacleAnalyzer.TraceAlongNavmesh(start, end);
        float actual = Mathf.Clamp(Vector3.Dot(landing - start, direction), 0, requested);
        // The same navmesh clip used by native forced movement, plus solid LOS obstruction.
        // A ledge, disconnected navmesh, or another creature alone is not a wall impact.
        bool solid = actual + .10f < requested
            && LineOfSightGeometry.Instance.HasObstacle(target.EyePosition, target.EyePosition + direction * requested, 0f);
        if (actual >= .05f) target.Ensure<UnitPartForceMove>().Push(direction, actual, false);
        if (solid) PsionL4Attack.Deal(PsionL4Attack.Physical(PhysicalDamageForm.Bludgeoning), plan.Effect.DamageDice,
            DiceType.D6, 0, false, false, Context);
    }
}
