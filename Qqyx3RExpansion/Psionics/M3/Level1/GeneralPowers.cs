using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using System.Reflection;
using System.Reflection.Emit;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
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
using AbilityAoERange = Kingmaker.UI.AbilityTarget.AbilityAoERange;
using Kingmaker.UI.Selection;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM3General {
    internal const string Deceleration = "deceleration", Demoralize = "demoralize";
    internal const string DecelerationBlueprint = "7d672cf099bd499eabd8411fd6d931b9",
        DemoralizeBlueprint = "b4e1db561be04058a926b5114681811f";
    internal const string DecelerationBuffId = "a7f5e547efe0412bbb90789b63ced0e9",
        DemoralizeBuffId = "69130e162076416496fb0d55d5242e20";
    internal static BlueprintBuff DecelerationBuff { get; private set; }

    internal static void Configure() {
        var slowIcon = PsionPowers.RequireIcon("icon_deceleration.png");
        var shakenIcon = PsionPowers.RequireIcon("icon_demoralize.png");
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Deceleration, 1, true, true, TrySlowAugment));
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Demoralize, 1, true, true, TryDemoralizeAugment));
        DecelerationBuff = Buff(Deceleration, DecelerationBuffId, "Deceleration", "减速术", slowIcon)
            .AddComponent(new PsionDecelerationSpeedRefresh()).Configure();
        Buff(Demoralize, DemoralizeBuffId, "Demoralize", "打压士气", shakenIcon)
            .AddComponent(new AddCondition { Condition = UnitCondition.Shaken })
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting }).Configure();

        Ability(Deceleration, DecelerationBlueprint, "Deceleration", "减速术",
                "Halve one creature's movement speed for 1 minute per ML. Repeated manifestations do not stack. Medium or smaller; each extra 2 PP permits one larger size category.",
                "使一个生物的移动速度减半，持续每显能等级 1 分钟。重复显能不叠加。基础至多中型，每多投入 2 PP 可影响大一级的体型。",
                slowIcon, AbilityRange.Close, SavingThrowType.Reflex)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(new PsionDecelerationTarget()).Configure();
        Ability(Demoralize, DemoralizeBlueprint, "Demoralize", "打压士气",
                "Enemies with Intelligence in a spread centered on you become shaken for 1 minute per ML unless they save. Base radius 30 ft; each extra 2 PP adds 5 ft to the radius and +1 to the save DC. Mind-affecting.",
                "使以自身为中心范围内有智力值的敌人陷入战栗；豁免通过则无效，否则持续每显能等级 1 分钟。基础半径 30 英尺，每多投入 2 PP 同时增加 5 英尺半径和 1 点豁免 DC。影响心灵。",
                shakenIcon, AbilityRange.Personal, SavingThrowType.Will)
            .SetCanTargetSelf(true).SetSpellDescriptor(SpellDescriptor.MindAffecting)
            .AddComponent(PsionDemoralizeArea.Create()).Configure();
    }
    internal static bool TrySlowAugment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(0, 1, 0, 0, Deceleration);
        return extra >= 0 && extra % 2 == 0 && extra <= PsionPowers.EctoplasmMaximumExtra;
    }
    internal static bool TryDemoralizeAugment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(0, 0, 0, extra / 2, Demoralize);
        return extra >= 0 && extra % 2 == 0;
    }
    internal static int Radius(int extra) => 30 + 5 * (extra / 2);
    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData target) =>
        target is { IsInGame: true } && !target.State.IsDead
        && PsionPowers.AllowedSize(target, plan.Cost - plan.Power.BaseCost);
    internal static bool CanDemoralize(UnitEntityData caster, UnitEntityData target) =>
        target is { IsInGame: true } && !target.State.IsDead && caster?.IsEnemy(target) == true
        // The engine clamps ability scores to at least 1, even for 0-INT blueprints.
        // Do not accidentally exclude an actual Int-1 or Int-2 creature.
        && (target.Blueprint.Intelligence > 0 || target.Stats.Intelligence.BaseValue > 1);

    internal static int SelectedExtra(UnitEntityData caster, string power) =>
        PsionicHarmonyPatches.TryGetFrozenChoice(caster, power, out var choice)
            ? choice.Extra : PsionAugmentMenu.Extra(caster, power);

    private static BuffConfigurator Buff(string key, string guid, string en, string zh, Sprite icon) =>
        BuffConfigurator.New("QqyxPsionM3Buff." + key, guid)
            .SetDisplayName(PsionClass.L(key + ".Name", en, zh)).SetIcon(icon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace);
    private static AbilityConfigurator Ability(string key, string guid, string en, string zh,
        string enDesc, string zhDesc, Sprite icon, AbilityRange range, SavingThrowType save) =>
        AbilityConfigurator.New("QqyxPsionM3." + key, guid)
            .SetDisplayName(PsionClass.L(key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range)
            .SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.m_AutoUseIsForbidden = true;
                bp.LocalizedDuration = PsionClass.L(key + ".Duration", "1 minute per ML", "每显能等级 1 分钟");
                bp.LocalizedSavingThrow = save == SavingThrowType.Reflex
                    ? PsionClass.L(key + ".Save", "Reflex negates", "反射通过则无效")
                    : PsionClass.L(key + ".Save", "Will negates", "意志通过则无效");
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = key, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction {
                SavingThrowType = save,
                Actions = new ActionList { Actions = new GameAction[] { new PsionM3GeneralEffect() } },
            });
}

public sealed class PsionDecelerationTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        target?.Unit is { IsInGame: true } unit && !unit.State.IsDead
        && PsionPowers.AllowedSize(unit, PsionM3General.SelectedExtra(caster, PsionM3General.Deceleration));
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("This target is invalid or exceeds the selected size limit.", "目标不可选或体型大于所投入 PP 的限制。");
}

public sealed class PsionDemoralizeArea : AbilityTargetsAround, IAbilityAoERadiusProvider {
    internal static PsionDemoralizeArea Create() => new() {
        m_Radius = 30.Feet(), m_TargetType = TargetType.Enemy, m_IncludeDead = false,
        m_Condition = new ConditionsChecker { Operation = Operation.And, Conditions = Array.Empty<Condition>() },
        m_SpreadSpeed = 0.Feet(),
    };
    private static AbilityTargetsAround NativeSelector(int extra) => new() {
        m_Radius = PsionM3General.Radius(extra).Feet(), m_TargetType = TargetType.Enemy, m_IncludeDead = false,
        m_Condition = new ConditionsChecker { Operation = Operation.And, Conditions = Array.Empty<Condition>() },
        m_SpreadSpeed = 0.Feet(),
    };

    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context, TargetWrapper anchor) {
        var caster = context?.MaybeCaster;
        if (caster == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return Array.Empty<TargetWrapper>();
        return NativeSelector(plan.Cost - plan.Power.BaseCost)
            .Select(context, new TargetWrapper(caster))
            .Where(t => PsionM3General.CanDemoralize(caster, t.Unit));
    }
    public new bool WouldTargetUnit(AbilityData ability, Vector3 targetPos, UnitEntityData unit) {
        var caster = ability?.Caster?.Unit;
        if (!PsionM3General.CanDemoralize(caster, unit)) return false;
        return NativeSelector(PsionM3General.SelectedExtra(caster, PsionM3General.Demoralize))
            .WouldTargetUnit(ability, caster.EyePosition, unit);
    }
}

public sealed class PsionM3GeneralEffect : ContextAction {
    public override string GetCaption() => "Apply Deceleration or Demoralize";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        if (context == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)
            || Context.SavingThrow is not { IsPassed: false }) return;
        var target = Target?.Unit;
        string buff;
        if (plan.Power.Id == PsionM3General.Deceleration && PsionM3General.ValidTarget(plan, target))
            buff = PsionM3General.DecelerationBuffId;
        else if (plan.Power.Id == PsionM3General.Demoralize && PsionM3General.CanDemoralize(context.MaybeCaster, target))
            buff = PsionM3General.DemoralizeBuffId;
        else return;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff),
            UseDurationSeconds = true, DurationSeconds = 60 * plan.Source.ManifesterLevel,
        }, plan.Power).RunAction();
    }
}

// WotR shares one tactical movement stat. Scale the final speed, not its
// racial base, so any armor/haste/terrain modifier is resolved before halving.
[HarmonyPatch(typeof(ModifiableValueSpeed), "OnUpdate")]
internal static class PsionDecelerationSpeed {
    private static readonly AccessTools.FieldRef<ModifiableValue, int> Value =
        AccessTools.FieldRefAccess<ModifiableValue, int>("<ModifiedValue>k__BackingField");
    private static void Postfix(ModifiableValueSpeed __instance) {
        if (!PsionDecelerationSpeedRefresh.IsSlowed(__instance.Owner?.Unit)) return;
        // UpdateValue has just resolved modifiers and applied the game's minimum.
        // Updating the cache here also reaches movement callers with inlined getters.
        ref int speed = ref Value(__instance);
        speed = Math.Max(__instance.MinValue, speed / 2);
    }
}

public sealed class PsionDecelerationSpeedRefresh : UnitFactComponentDelegate {
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData, HashSet<object>> Active = new();

    internal static bool IsSlowed(UnitEntityData unit) =>
        unit != null && Active.TryGetValue(unit, out var facts) && facts.Count > 0;

    public override void OnTurnOn() {
        var unit = Owner;
        if (unit != null && Active.GetOrCreateValue(unit).Add(Fact)) unit.Stats.Speed.UpdateValue();
    }
    public override void OnTurnOff() {
        var unit = Owner;
        if (unit != null && Active.TryGetValue(unit, out var facts) && facts.Remove(Fact)) unit.Stats.Speed.UpdateValue();
    }
}

// Native PC overlays ask for a blueprint-only radius. At the three callers
// that do have AbilityData, feed the selected caster's own preview instead.
// Never mutate the shared blueprint or patch radius reads globally.
[HarmonyPatch]
internal static class PsionDemoralizeDecalRadius {
    private static IEnumerable<MethodBase> TargetMethods() {
        yield return AccessTools.Method(typeof(CharacterUIDecal), nameof(CharacterUIDecal.HandleAbilityTargetHover));
        yield return AccessTools.Method(typeof(CharacterUIDecal), "HandleCurrentAbilityShow");
    }
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
        var original = AccessTools.PropertyGetter(typeof(BlueprintAbility), nameof(BlueprintAbility.AoERadius));
        var contextual = AccessTools.Method(typeof(PsionDemoralizeDecalRadius), nameof(GetRadius));
        foreach (var instruction in instructions) {
            if (instruction.Calls(original)) {
                var arg = new CodeInstruction(OpCodes.Ldarg_1);
                arg.labels.AddRange(instruction.labels);
                instruction.labels.Clear();
                yield return arg;
                instruction.opcode = OpCodes.Call;
                instruction.operand = contextual;
            }
            yield return instruction;
        }
    }
    private static Feet GetRadius(BlueprintAbility blueprint, AbilityData ability) =>
        TryRadius(ability, out var radius) ? radius : blueprint.AoERadius;

    internal static bool TryRadius(AbilityData ability, out Feet radius) {
        var caster = ability?.Caster?.Unit;
        var id = PsionicAbilityAdapter.Mark(ability)?.PowerId;
        if (caster == null || id != PsionM3General.Demoralize) {
            radius = default;
            return false;
        }
        radius = PsionM3General.Radius(PsionM3General.SelectedExtra(caster, id)).Feet();
        return true;
    }
}

[HarmonyPatch(typeof(AbilityAoERange), "GetRadius")]
internal static class PsionDemoralizeAimingRadius {
    private static readonly FieldInfo ActiveAbility = AccessTools.Field(typeof(AbilityAoERange), "Ability");
    private static void Postfix(AbilityAoERange __instance, ref float __result) {
        if (PsionDemoralizeDecalRadius.TryRadius(ActiveAbility?.GetValue(__instance) as AbilityData, out var radius)) __result = radius.Meters * 2f;
    }
}
