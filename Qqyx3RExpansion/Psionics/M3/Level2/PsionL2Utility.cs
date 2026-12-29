using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Controllers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Utility {
    internal const string Swap = "dimension-swap", Repair = "psionic-repair-damage";
    internal const string SwapBlueprint = "731245e284b54878a2fd4a733d79cb4e",
        RepairBlueprint = "cec82c87da0f47d29375d30da9dbc348";
    private const string ConstructType = "fd389783027d63343b4a5634bd81645f";
    private static readonly Vector3[] FootprintDirections = {
        Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
        new(.707107f, 0f, .707107f), new(.707107f, 0f, -.707107f),
        new(-.707107f, 0f, .707107f), new(-.707107f, 0f, -.707107f),
    };

    internal static void Configure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Swap, 3, false, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 2, 0, 0, Swap);
                return extra >= 0 && extra <= 6 && extra % 2 == 0;
            }));
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Repair, 3, false, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(3 + extra / 2, 1, 0, 0, Repair);
                return extra >= 0 && extra % 2 == 0;
            }));
        Ability(Swap, SwapBlueprint, "Dimension Swap", "相位互换",
            "Choose exactly two distinct allies in close range, optionally including yourself. They instantly exchange occupied positions. Both must have room to arrive and cannot bring another creature with them. Large or smaller; every extra 2 PP permits one larger size category.",
            "在近距内指定恰好两名不同的友方，可选自己。两者立即互换站位；两处必须都能容纳换入的生物，且不能带上第三个生物。基础可影响大型及以下生物，每额外投入 2 PP 放宽一级体型。",
            AbilityRange.Close, "icon_dimension_swap.png")
            .SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(new PsionDimensionSwapRestriction()).Configure();
        Ability(Repair, RepairBlueprint, "Psionic Repair Damage", "灵能修复伤害",
            "Touch a construct with at least 1 HP that is not immune to magic or psionics. Restore 3d8 HP plus your manifester level. Every extra 2 PP restores a further 1d8 HP. Cannot restore a destroyed construct.",
            "接触仍至少有 1 点生命且不免疫魔法或灵能的构装体，修复 3d8＋显能者等级点生命。每额外投入 2 PP 再修复 1d8 点生命。不能修复已毁坏的构装体。",
            AbilityRange.Touch, "icon_psionic_repair_damage.png")
            .SetCanTargetFriends(true).SetCanTargetSelf(true).SetCanTargetEnemies(true)
            .AddComponent(new PsionRepairDamageRestriction()).Configure();
    }

    private static AbilityConfigurator Ability(string id, string guid, string en, string zh, string enDescription,
        string zhDescription, AbilityRange range, string icon) =>
        AbilityConfigurator.New("QqyxPsionM3." + id, guid)
            .SetDisplayName(PsionClass.L(id + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(id, enDescription, zhDescription))
            .SetType(AbilityType.SpellLike).SetRange(range).SetIcon(PsionPowers.RequireIcon(icon))
            .SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => {
                bp.SpellResistance = false;
                bp.m_AutoUseIsForbidden = true;
                bp.LocalizedDuration = PsionClass.L(id + ".Duration", "Instantaneous", "立即");
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] { new PsionUtilityDelivery() } }
            });

    internal static bool ValidateRepair(UnitEntityData caster, UnitEntityData target) {
        if (caster == null || target is not { IsInGame: true } || target.State.IsDead || target.HPLeft < 1)
            return false;
        var construct = BlueprintTool.Get<BlueprintFeature>(ConstructType);
        if (!target.HasFact(construct))
            return false;
        var magic = target.Get<UnitPartSpellResistance>();
        if (magic == null)
            return true;
        // Native Simple immunity is not equivalent to high SR; with SpellResistance=false native
        // validation otherwise misses it. Check these two blanket types without making an SR roll.
        var ability = BlueprintTool.Get<BlueprintAbility>(RepairBlueprint);
        if (magic.IsImmune(ability, caster))
            return false;
        return !magic.Immunities.Any(immunity =>
            (immunity.Type == SpellImmunityType.Simple || immunity.Type == SpellImmunityType.AllSpells)
            && caster.Descriptor.Alignment.ValueRaw.HasComponent(immunity.Alignment)
            && (immunity.CasterIgnoreImmunityFact == null || !caster.HasFact(immunity.CasterIgnoreImmunityFact))
            && immunity.Exceptions?.Contains(ability) != true);
    }

    internal static bool ValidateSwapUnit(UnitEntityData caster, UnitEntityData unit, int ml, int extra) {
        if (caster == null || ml < 1 || unit is not { IsInGame: true }
            || unit.State.IsDead || unit.HPLeft < 1 || unit.View == null || unit.State.Features.IsUntargetable
            || (unit != caster && !caster.IsAlly(unit))
            || (int)unit.State.Size > (int)Size.Large + extra / 2
            || unit.GetSaddledUnit() != null || unit.GetRider() != null || PsionL4Utility.IsAnchored(unit))
            return false;
        float distance = (25 + 5 * (ml / 2)).Feet().Meters + caster.Corpulence + unit.Corpulence;
        return unit == caster || (caster.DistanceTo(unit) <= distance && caster.HasLOS(unit));
    }

    internal static bool ValidateSwap(UnitEntityData caster, UnitEntityData first, UnitEntityData second, ManifestPlan plan) {
        if (first == second || plan?.Power.Id != Swap)
            return false;
        int ml = plan.Source.ManifesterLevel, extra = plan.Cost - plan.Power.BaseCost;
        if (!ValidateSwapUnit(caster, first, ml, extra) || !ValidateSwapUnit(caster, second, ml, extra))
            return false;
        Vector3 a = first.Position, b = second.Position;
        return (Flat(a - b).sqrMagnitude > .0025f || Mathf.Abs(a.y - b.y) > .75f)
            && HasRoom(b, first, second) && HasRoom(a, second, first);
    }

    private static bool HasRoom(Vector3 destination, UnitEntityData incoming, UnitEntityData outgoing) {
        if (!Finite(destination) || FogOfWarController.IsInFogOfWar(destination)
            || AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(destination)))
            return false;
        var nearest = ObstacleAnalyzer.GetNearestNode(destination);
        if (nearest.node == null || !nearest.node.Walkable
            || Flat(destination - nearest.position).sqrMagnitude > .0001f
            || Mathf.Abs(destination.y - nearest.position.y) > .75f)
            return false;
        float radius = Math.Max(.15f, incoming.Corpulence);
        Vector3 centre = nearest.position;
        foreach (var direction in FootprintDirections) {
            var edge = centre + direction * radius;
            var hit = ObstacleAnalyzer.TraceAlongNavmesh(centre, edge);
            if (Flat(hit - edge).sqrMagnitude > .005f || Mathf.Abs(hit.y - edge.y) > .75f)
                return false;
        }
        foreach (var other in Game.Instance.State.Units) {
            if (other == incoming || other == outgoing || !other.IsInGame || other.State.IsDead
                || other.View == null || Mathf.Abs(other.Position.y - destination.y) >= 1.5f)
                continue;
            float combined = radius + other.Corpulence;
            if (Flat(other.Position - destination).sqrMagnitude < combined * combined)
                return false;
        }
        return true;
    }

    internal static void Exchange(UnitEntityData first, UnitEntityData second) {
        Vector3 a = first.Position, b = second.Position;
        bool aAoO = first.CombatState.PreventAttacksOfOpporunityNextFrame;
        bool bAoO = second.CombatState.PreventAttacksOfOpporunityNextFrame;
        try {
            // Same primitive as native Dimension Door, but no relocation search or asynchronous
            // routine between the two legs. Preserve the participants' orientations and actions.
            first.View.StopMoving();
            second.View.StopMoving();
            first.CombatState.PreventAttacksOfOpporunityNextFrame = true;
            second.CombatState.PreventAttacksOfOpporunityNextFrame = true;
            first.Position = b;
            second.Position = a;
            if ((first.Position - b).sqrMagnitude > .01f || (second.Position - a).sqrMagnitude > .01f)
                throw new InvalidOperationException("A native position setter did not retain the swap destination.");
        } catch {
            // Restore the other participant even if restoration of the first throws.
            try {
                first.Position = a;
            } finally {
                try { second.Position = b; }
                finally {
                    first.CombatState.PreventAttacksOfOpporunityNextFrame = aAoO;
                    second.CombatState.PreventAttacksOfOpporunityNextFrame = bAoO;
                }
            }
            throw;
        }
    }

    private static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
        || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    private static Vector3 Flat(Vector3 p) => new(p.x, 0f, p.z);
}

public sealed class PsionDimensionSwapRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        PsionL2Utility.ValidateSwapUnit(caster, target?.Unit, Psiotheurgist.PowerML(caster,PsionL2Choices.Swap),
            PsionM3General.SelectedExtra(caster, PsionL2Utility.Swap));
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a visible ally in range and within the size limit; dismount first.",
            "请选择范围内可见、体型符合要求的友方；骑乘时请先下马。");
}

public sealed class PsionRepairDamageRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        PsionL2Utility.ValidateRepair(caster, target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a construct with at least 1 HP and no magic immunity.",
            "请选择至少还有 1 点生命且不免疫魔法的构装体。");
}

public sealed class PsionUtilityDelivery : ContextAction {
    public override string GetCaption() => "Resolve Dimension Swap or Psionic Repair Damage";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        if (context == null || caster == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        if (plan.Power.Id == PsionL2Utility.Swap) {
            var picked = PsionL2Targeting.Targets(context)?.ToArray();
            if (picked?.Length == 2 && PsionL2Utility.ValidateSwap(caster, picked[0], picked[1], plan))
                PsionL2Utility.Exchange(picked[0], picked[1]);
        } else if (plan.Power.Id == PsionL2Utility.Repair && PsionL2Utility.ValidateRepair(caster, Target.Unit)) {
            Context.TriggerRule(new RuleHealDamage(caster, Target.Unit,
                new DiceFormula(plan.Effect.DamageDice, DiceType.D8), plan.Source.ManifesterLevel));
        }
    }
}
