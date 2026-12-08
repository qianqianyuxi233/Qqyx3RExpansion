using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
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
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

public enum PsionEnergy { None, Cold, Electricity, Fire, Sonic }

internal static class PsionPowers {
    internal const string Ectoplasm = "entangling-ectoplasm";
    internal const string Vigor = "vigor";
    internal const string Armor = "inertial-armor";
    internal const string Missile = "energy-missile";
    internal const string EctoplasmBlueprint = "a7e7fbbd0d994a37b49725c4dc402ec0";
    internal const string VigorBlueprint = "a0eef4c870f9441095e0fe9c854d2895";
    internal const string ArmorBlueprint = "e59f1ae427be41c497363a145590fa51";
    internal const string MissileBlueprint = "ca211f7adec44aca8539b3937e24f6ee";
    internal const string DismissBlueprint = "7d78e3da2460402dae2f254ad1888949";
    internal const string EctoplasmBuff = "f03d0aee4dad464fae579f841b69482d";
    internal const string VigorBuff = "9dabba3daebb4b4682a7f162223a7fac";
    internal const string ArmorBuff = "94464c951ce442318f4d587fe75cff5b";
    private static readonly (string Guid, PsionEnergy Energy, string En, string Zh)[] Energies = {
        ("59585d1e55fd4bda9355cbfbcfff50cc", PsionEnergy.Cold, "Cold", "寒冷"),
        ("a46c70f2c7e54eb7ad8a19b2de9baf4c", PsionEnergy.Electricity, "Electricity", "电击"),
        ("83f29308f4384e698fd4b6d5eb22fff5", PsionEnergy.Fire, "Fire", "火焰"),
        ("da46cb595f8b4dca808e6469cc06bc78", PsionEnergy.Sonic, "Sonic", "音波"),
    };
    internal static bool Ready { get; private set; }

    public static void Configure() {
        var ectoplasm = RequireIcon("icon_entangling_ectoplasm.png");
        var vigor = RequireIcon("icon_vigor.png");
        var armor = RequireIcon("icon_inertial_armor.png");
        var missile = RequireIcon("icon_energy_missile.png");

        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Ectoplasm, 1, false, true, EctoplasmAugment));
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Vigor, 1, false, true, VigorAugment));
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Armor, 1, false, true, ArmorAugment));
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Missile, 3, true, false, MissileAugment));

        Buff(Ectoplasm, EctoplasmBuff, "Entangling Ectoplasm", "星质纠缠", ectoplasm,
            new AddCondition { Condition = UnitCondition.Entangled });
        Buff(Vigor, VigorBuff, "Vigor", "活力术", vigor, new TemporaryHitPointsFromAbilityValue {
            Descriptor = ModifierDescriptor.UntypedStackable, Value = SharedBonus(), RemoveWhenHitPointsEnd = true,
        });
        Buff(Armor, ArmorBuff, "Inertial Armor", "惰性护甲", armor, new AddContextStatBonus {
            Descriptor = ModifierDescriptor.Armor, Stat = StatType.AC, Value = SharedBonus(),
        });

        Ability(Ectoplasm, EctoplasmBlueprint, "Entangling Ectoplasm", "星质纠缠",
            "Ranged touch. Entangles for 5 rounds. Each additional 2 PP raises the target size limit by one.",
            "远程接触攻击。命中后纠缠 5 轮。每增加 2 PP，允许影响体型大一级的目标。", ectoplasm, AbilityRange.Close)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .AddComponent(Mark(Ectoplasm))
            .AddComponent(new EctoplasmPreview())
            .AddComponent(new AbilityDeliverProjectile {
                m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>("8cc159ce94d29fe46a94b80ce549161f") },
                m_Weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>("f6ef95b1f7bb52b408a5b345a330ffe8"),
                Type = AbilityProjectileType.Simple, NeedAttackRoll = true,
            })
            .AddComponent(Actions(new PsionPowerEffect()))
            .Configure();
        Ability(Vigor, VigorBlueprint, "Vigor", "活力术", "Gain 5 temporary HP per PP for 1 minute per ML. Replaces previous Vigor.",
            "每投入 1 PP 获得 5 点临时生命，持续每显能等级 1 分钟。替换上一次活力术。", vigor, AbilityRange.Personal)
            .SetCanTargetSelf(true).AddComponent(Mark(Vigor)).AddComponent(Actions(new PsionPowerEffect())).Configure();
        Ability(Armor, ArmorBlueprint, "Inertial Armor", "惰性护甲", "Gain +4 armor AC, plus 1 per extra 2 PP, for 1 hour per ML.",
            "获得 +4 盔甲 AC，每额外 2 PP 再加 1，持续每显能等级 1 小时。", armor, AbilityRange.Personal)
            .SetCanTargetSelf(true).AddComponent(Mark(Armor)).AddComponent(Actions(new PsionPowerEffect())).Configure();
        Ability("dismiss", DismissBlueprint, "Dismiss Inertial Armor", "解消惰性护甲", "End your Inertial Armor without spending PP.",
            "结束自己的惰性护甲，不消耗 PP。", armor, AbilityRange.Personal)
            .SetType(AbilityType.Special).SetCanTargetSelf(true)
            .AddComponent(new DismissArmorRestriction())
            .AddComponent(Actions(new ContextActionRemoveBuff {
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(ArmorBuff), OnlyFromCaster = true,
            })).Configure();

        foreach (var energy in Energies) {
            Ability("missile." + energy.Energy, energy.Guid, "Energy Missile — " + energy.En, "能量飞弹 · " + energy.Zh,
                "Select a primary enemy. The missile also hits up to four eligible enemies within 15 ft of every chosen target. Base 3d6; each extra PP adds 1d6 and +1 DC.",
                "选择主目标。最多再命中四个符合条件的敌人，各目标两两相距不超过 15 英尺。基础 3d6，每额外 1 PP 增加 1d6 与 1 点 DC。", missile, AbilityRange.Medium)
                .SetCanTargetEnemies(true)
                .OnConfigure(bp => {
                    bp.SpellResistance = true;
                    bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(MissileBlueprint);
                })
                .AddComponent(Mark(Missile, energy.Energy))
                .AddComponent(new EnergyMissileAnchor())
                .AddComponent(new EnergyMissileDelivery())
                .AddComponent(Actions(new PsionPowerEffect(), energy.Energy == PsionEnergy.Cold ? SavingThrowType.Fortitude : SavingThrowType.Reflex))
                .Configure();
        }
        Ability(Missile, MissileBlueprint, "Energy Missile", "能量飞弹",
            "Choose cold, electricity, fire or sonic. Adjust PP in the in-game Psion panel before targeting.", "选择寒冷、电击、火焰或音波。瞄准前可在游戏内灵能面板调整 PP。", missile, AbilityRange.Medium)
            .SetCanTargetEnemies(true).OnConfigure(bp => bp.SpellResistance = true)
            .AddComponent(new AbilityVariants { m_Variants = Energies.Select(x => BlueprintTool.GetRef<BlueprintAbilityReference>(x.Guid)).ToArray() })
            .Configure();
        Ready = true;
    }

    internal static Sprite RequireIcon(string name) => IconLoader.Load(System.IO.Path.Combine("Psionics", name))
        ?? throw new InvalidOperationException("Missing Psion power icon " + name);

    private static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enDescription, string zhDescription,
        Sprite icon, AbilityRange range) => AbilityConfigurator.New("QqyxPsion." + key, guid)
        .SetDisplayName(PsionClass.L(key + ".Name", en, zh))
        .SetDescription(PsionLearning.Description(key, enDescription, zhDescription))
        .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range)
        .SetActionType(UnitCommand.CommandType.Standard)
        .OnConfigure(bp => bp.m_AutoUseIsForbidden = true);

    private static void Buff(string key, string id, string en, string zh, Sprite icon, BlueprintComponent effect) =>
        BuffConfigurator.New("QqyxPsionBuff." + key, id)
            .SetDisplayName(PsionClass.L(key + ".Name", en, zh))
            .SetIcon(icon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(effect)
            .Configure();

    private static ContextValue SharedBonus() => new() { ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus };
    private static AbilityEffectRunAction Actions(GameAction action, SavingThrowType save = SavingThrowType.Unknown)
        => new() { Actions = new ActionList { Actions = new[] { action } }, SavingThrowType = save };
    private static PsionicAbilityComponent Mark(string power, PsionEnergy energy = PsionEnergy.None)
        => new() { SourceId = PsionClass.Source, PowerId = power, Dynamic = true, Energy = energy };

    internal static int EctoplasmMaximumExtra => 2 * ((int)Size.Colossal - (int)Size.Medium);
    private static bool EctoplasmAugment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(0, 1, 5, 0, Ectoplasm);
        return extra % 2 == 0 && extra <= EctoplasmMaximumExtra;
    }
    private static bool VigorAugment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(0, 1, 0, 0, Vigor);
        return true;
    }
    private static bool ArmorAugment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(0, 1, 0, 0, Armor);
        return extra % 2 == 0;
    }
    private static bool MissileAugment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(3 + extra, 5, 0, extra, Missile);
        return true;
    }

    internal static bool AllowedSize(UnitEntityData unit, int extra) =>
        unit != null && (int)unit.State.Size <= (int)Size.Medium + extra / 2;

    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData target, UnitEntityData caster = null) => plan.Power.Id switch {
        Ectoplasm => AllowedSize(target, plan.Cost - plan.Power.BaseCost),
        Missile => target != null && caster?.IsEnemy(target) == true && target.IsInGame && !target.State.IsDead,
        _ => !PsionM3.RequiresLivingTarget(plan.Power.Id) || (target != null && target.IsInGame && !target.State.IsDead),
    };
}

public sealed class EctoplasmPreview : BlueprintComponent, IAbilityTargetRestriction {
    // Final targeting uses the command's frozen PP in the main adapter.
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        int extra = PsionicHarmonyPatches.TryGetFrozenChoice(caster, PsionPowers.Ectoplasm, out var frozen)
            ? frozen.Extra : PsionAugmentMenu.Extra(caster, PsionPowers.Ectoplasm);
        return PsionPowers.AllowedSize(target?.Unit, extra);
    }

    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Target is too large for the selected PP.", "目标过大，请提高投入 PP。");
}
public sealed class DismissArmorRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ability?.Caster?.Unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionPowers.ArmorBuff)) != null;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No active Inertial Armor.", "当前没有惰性护甲。");
}

public sealed class EnergyMissileAnchor : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        target?.Unit is { IsInGame: true } unit && !unit.State.IsDead && caster?.IsEnemy(unit) == true;

    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a living enemy.", "请选择存活的敌对生物。");
}
public sealed class EnergyMissileDelivery : AbilityDeliverEffect {
    private const float Separation = 15 * 0.3048f;

    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper target) {
        var caster = context.MaybeCaster;
        var anchor = target?.Unit;
        if (caster == null || anchor == null || !caster.IsEnemy(anchor)
            || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) yield break;

        float range = (100 + 10 * plan.Source.ManifesterLevel) * 0.3048f;
        var chosen = new List<UnitEntityData> { anchor };
        var nearby = GameHelper.GetTargetsAround(anchor.Position, Separation, checkLOS: true)
            .Where(unit => unit != anchor && unit.IsInGame && caster.IsEnemy(unit) && !unit.State.IsDead
                && (unit.Position - caster.Position).sqrMagnitude <= range * range && GameHelper.CheckLOS(caster, unit))
            .OrderBy(unit => (unit.Position - anchor.Position).sqrMagnitude)
            .ThenBy(unit => unit.UniqueId, StringComparer.Ordinal);
        foreach (var unit in nearby) {
            if (chosen.Count == plan.Effect.MaximumTargets) break;
            if (chosen.All(other => other.UniqueId != unit.UniqueId &&
                (other.Position - unit.Position).sqrMagnitude <= Separation * Separation)) chosen.Add(unit);
        }
        foreach (var unit in chosen) yield return new AbilityDeliveryTarget(new TargetWrapper(unit));
    }
}

public sealed class PsionPowerEffect : ContextAction {
    public override string GetCaption() => "Apply psionic manifestation plan";

    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        if (context == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        switch (plan.Power.Id) {
            case PsionPowers.Ectoplasm:
                if (PsionPowers.ValidTarget(plan, Target.Unit)) Apply(PsionPowers.EctoplasmBuff, plan.Effect.DurationRounds * 6, 0, plan);
                break;
            case PsionPowers.Vigor:
                Apply(PsionPowers.VigorBuff, plan.Source.ManifesterLevel * 60, plan.Cost * 5, plan);
                break;
            case PsionPowers.Armor:
                Apply(PsionPowers.ArmorBuff, plan.Source.ManifesterLevel * 3600, 4 + (plan.Cost - 1) / 2 + PsionMythicAbilities.ArmorBonus(context.MaybeCaster, Target?.Unit, context.Ability.SourceItem != null), plan);
                break;
            case PsionPowers.Missile:
                MissileDamage(context, plan.Effect.DamageDice);
                break;
        }
    }

    private void Apply(string buff, int seconds, int rank, ManifestPlan plan) {
        Context[AbilitySharedValue.StatBonus] = rank;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff), UseDurationSeconds = true, DurationSeconds = seconds,
        }, plan.Power).RunAction();
    }

    private static void MissileDamage(AbilityExecutionContext context, int dice) {
        var energy = PsionicAbilityAdapter.Mark(context.Ability)?.Energy;
        var damageType = energy switch {
            PsionEnergy.Cold => DamageEnergyType.Cold,
            PsionEnergy.Electricity => DamageEnergyType.Electricity,
            PsionEnergy.Sonic => DamageEnergyType.Sonic,
            _ => DamageEnergyType.Fire,
        };
        int modifier = energy == PsionEnergy.Cold || energy == PsionEnergy.Fire ? dice : energy == PsionEnergy.Sonic ? -dice : 0;
        new ContextActionDealDamage {
            DamageType = new DamageTypeDescription { Type = DamageType.Energy, Energy = damageType },
            Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = dice, BonusValue = modifier },
            HalfIfSaved = true,
        }.RunAction();
    }
}


