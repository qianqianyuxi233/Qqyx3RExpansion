using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL1Control {
    internal const string PowerId = "control-object";
    internal const string Blueprint = "d0b1e3e8c0b747118956b1ef6a478da1";
    internal const string IconFile = "icon_control_object.png";

    internal static void Configure() {
        var icon = PsionPowers.RequireIcon(IconFile);
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(PowerId, 1, false, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(1, 1, 0, 0, PowerId);
                return extra == 0;
            }));

        AbilityConfigurator.New("QqyxPsionControlObject", Blueprint)
            .SetDisplayName(PsionClass.L(PowerId + ".Name", "Control Object", "操控物体"))
            .SetDescription(PsionLearning.Description(PowerId,
                "Telekinetically hurl debris at one foe. Make an ordinary ranged attack using base attack bonus and Intelligence; a hit deals 1d6 + Intelligence modifier bludgeoning damage. Medium range (100 ft. + 10 ft. per ML).",
                "用念力向一名敌人掷出杂物。以基本攻击加值与智力调整值进行普通远程攻击；命中后造成 1d6＋智力调整值的钝击伤害。中距（100 英尺＋每 ML 10 英尺）。"))
            .SetType(AbilityType.SpellLike).SetRange(AbilityRange.Medium).SetIcon(icon)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetEnemies(true)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = PowerId })
            .AddComponent(new PsionControlObjectTarget())
            .AddComponent(new AbilityDeliverProjectile {
                m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(ProjectileRefs.StoneThrow00.ToString()) },
                m_Weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(ItemWeaponRefs.MiteStoneThrow.ToString()),
                Type = AbilityProjectileType.Simple,
                NeedAttackRoll = false, // The effect delivers one native attack roll; the stone is VFX only.
            })
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] { new PsionControlObjectStrike() } },
            })
            .Configure();
    }

    internal static bool ValidTarget(UnitEntityData caster, UnitEntityData target, int ml) {
        if (ml < 1 || caster == null || target == null || !target.IsInGame || target.State.IsDead || !caster.IsEnemy(target))
            return false;
        // Match AbilityData.GetApproachDistance's edge-to-edge correction.
        float meters = (100 + 10 * ml).Feet().Meters;
        return caster.DistanceTo(target) <= meters + (caster.View?.Corpulence ?? 0f) + (target.View?.Corpulence ?? 0f);
    }

    internal static ItemEntityWeapon CreateAttackWeapon() =>
        new(BlueprintTool.Get<BlueprintItemWeapon>(ItemWeaponRefs.MiteStoneThrow.ToString()), null);
}

public sealed class PsionControlObjectTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        PsionL1Control.ValidTarget(caster, target?.Unit, Psiotheurgist.PowerML(caster,PsionL1Control.PowerId));

    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) => PsionClass.Text(
        "Select a living enemy in range.", "请选择射程内存活的敌人。");
}

public sealed class PsionControlObjectStrike : ContextAction {
    private sealed record AttackData(int Total);
    private static readonly ConditionalWeakTable<RuleAttackRoll, AttackData> AttackOverrides = new();

    public override string GetCaption() => "Resolve Control Object's single ranged attack";

    public override void RunAction() {
        var ability = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        var target = Target.Unit;
        if (caster == null || target == null || target.State.IsDead || !target.IsInGame || !caster.IsEnemy(target)
            || ability == null || !PsionicHarmonyPatches.TryGetPlan(ability, out var plan)
            || plan.Power.Id != PsionL1Control.PowerId)
            return;

        int intelligence = plan.Source.KeyModifier;
        var roll = new RuleAttackRoll(caster, target, PsionL1Control.CreateAttackWeapon(), 0) {
            AttackType = AttackType.Ranged,
            DoNotProvokeAttacksOfOpportunity = true, // Existing manifesting command already handles AoO.
        };
        AttackOverrides.Add(roll, new AttackData(caster.Stats.BaseAttackBonus.ModifiedValue + intelligence));
        try { Context.TriggerRule(roll); }
        finally { AttackOverrides.Remove(roll); }
        if (!roll.IsHit) return;

        new ContextActionDealDamage {
            DamageType = new DamageTypeDescription {
                Type = DamageType.Physical,
                Physical = new DamageTypeDescription.PhysicalData { Form = PhysicalDamageForm.Bludgeoning },
            },
            Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = 1, BonusValue = intelligence },
        }.RunAction();
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonus), nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class UseManifestingAttackBonus {
        private static bool Prefix(RuleCalculateAttackBonus __instance) {
            if (Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll roll
                || !AttackOverrides.TryGetValue(roll, out var data))
                return true;
            // Replace only this roll's attack total. Preserve the normal RuleAttackRoll
            // AC/flat-footed, concealment, mirror image, natural-roll and log handling.
            __instance.Result = data.Total;
            return false;
        }
    }
}