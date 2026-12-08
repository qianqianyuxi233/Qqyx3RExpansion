using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using Blueprints = Kingmaker.UnitLogic.Abilities.Blueprints;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Combat;
using Kingmaker.Blueprints;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3Hustle {
    internal const string Id = "hustle", Blueprint = "4b966bae37ba4e09bfe334d54fb0aacf";
    private const string CreditBlueprint = "b06e9efe2ac348e5a37bd513dd61e21e";
    internal static BlueprintBuff Credit { get; private set; }

    internal static void Configure() {
        if (Credit != null) return;
        var icon = PsionPowers.RequireIcon("icon_hustle.png");
        Credit = BuffConfigurator.New("QqyxPsionL3.HustleCredit", CreditBlueprint)
            .SetDisplayName(PsionClass.L(Id + ".Credit.Name", "Hustle: Extra Move", "急速术：额外移动"))
            .SetDescription(PsionClass.L(Id + ".Credit.Desc", "One independent move action; no extra standard action.",
                "获得独立的一次移动动作，不提供额外标准动作。"))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 5, false, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, Id);
                return extra == 0;
            }));
        AbilityConfigurator.New("QqyxPsionL3.Hustle", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Hustle", "急速术"))
            .SetDescription(PsionLearning.Description(Id,
                "Gain one extra move action this turn, but no extra standard action. Movement can still provoke attacks of opportunity. In real-time mode, you may use the extra move action within 6 seconds. Ordinary walking does not spend it.",
                "本回合额外获得一次移动动作，不能改作标准动作；移动仍可引发借机攻击。实时模式下，可在 6 秒内使用这次额外移动动作，普通走路不消耗它。"))
            .SetIcon(icon).SetType(Blueprints.AbilityType.SpellLike).SetRange(Blueprints.AbilityRange.Personal)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Swift)
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(new PsionHustleRestriction())
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] { new PsionHustleGrant() } } })
            .Configure();
    }

    internal static PsionHustleCredit Available(UnitEntityData unit) {
        var state = unit?.Get<PsionHustleCredit>();
        if (state == null || !state.IsCurrent || state.Remaining <= .001f
            || !unit.State.CanAct || !unit.State.CanMove
            || unit.GetRider() != null || unit.GetSaddledUnit() != null) return null;
        return state.TurnBased && unit.IsMoveActionRestricted() ? null : state;
    }

    internal static float NativeRemaining(UnitEntityData unit) =>
        Math.Max(0f, Math.Min(6f, 3f * ((unit.IsMoveActionRestricted() ? 1f : 2f)
            - (unit.UsedStandardAction() ? 1f : 0f)) - unit.CombatState.Cooldown.MoveAction));

    [HarmonyPatch(typeof(UnitEntityData), nameof(UnitEntityData.HasMoveAction))]
    private static class MoveAdmission {
        private static void Postfix(UnitEntityData __instance, ref bool __result) {
            if (!__result) __result = Available(__instance) is { TurnBased: true, Remaining: >= 2.999f };
        }
    }

    [HarmonyPatch(typeof(UnitCombatState), nameof(UnitCombatState.HasCooldownForCommand), typeof(UnitCommand.CommandType))]
    private static class RealTimeMoveAdmission {
        private static void Postfix(UnitCombatState __instance, UnitCommand.CommandType commandType, ref bool __result) {
            if (__result && commandType == UnitCommand.CommandType.Move
                && Available(__instance.Unit) is { TurnBased: false, Remaining: >= 2.999f }) __result = false;
        }
    }

    [HarmonyPatch(typeof(UnitEntityData), nameof(UnitEntityData.SpendAction))]
    private static class SpendDiscreteMove {
        private static void Prefix(UnitEntityData __instance, UnitCommand.CommandType type, out (PsionHustleCredit, float) __state) {
            __state = default;
            if (type != UnitCommand.CommandType.Move || !__instance.IsInCombat
                || Available(__instance) is not { Remaining: >= 2.999f } credit) return;
            __state = (credit, __instance.CombatState.Cooldown.MoveAction);
        }
        private static void Postfix(UnitEntityData __instance, (PsionHustleCredit credit, float before) __state) {
            if (__state.credit == null) return;
            // Spend only when the stock method's actual Move branch settles.
            __state.credit.Spend(3f);
            __instance.CombatState.Cooldown.MoveAction = __state.before;
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.GetRemainingTime))]
    private static class TotalMovement {
        private static void Postfix(TurnController __instance, UnitEntityData unit, ref float __result) {
            if (Available(unit) is { TurnBased: true } credit && !__instance.ShouldRestrictNormalMovement(unit))
                __result += credit.Remaining;
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.GetRemainingMovementTime))]
    private static class PreviewMovement {
        private static void Postfix(TurnController __instance, UnitEntityData unit, bool total, bool singleActionMove, ref float __result) {
            if (Available(unit) is not { TurnBased: true } credit || __instance.ShouldRestrictNormalMovement(unit)
                || (__instance.GetEnabledFiveFootStep(unit) && !singleActionMove)) return;
            __result = total && !singleActionMove ? NativeRemaining(unit) + credit.Remaining : credit.Remaining;
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.GetRemainingActionMovementRangeFeet))]
    private static class PreviewActionRange {
        private static void Postfix(TurnController __instance, UnitEntityData unit, UnitCommand.CommandType commandtype, ref Kingmaker.Utility.Feet __result) {
            if (Available(unit) is not { TurnBased: true } credit || __instance.ShouldRestrictNormalMovement(unit)) return;
            float native = NativeRemaining(unit);
            if (commandtype == UnitCommand.CommandType.Move) {
                __result = new Kingmaker.Utility.Feet(credit.Remaining * unit.CurrentSpeedMps / .3048f);
            } else if (commandtype == UnitCommand.CommandType.Standard) {
                float stockStandard = native > 3f ? 3f : unit.CombatState.Cooldown.MoveAction >= 3f ? native : 0f;
                __result = new Kingmaker.Utility.Feet(stockStandard * unit.CurrentSpeedMps / .3048f);
            }
        }
    }

    [HarmonyPatch(typeof(TurnController), "TickMovement")]
    private static class SettlePathMovement {
        private static void Prefix(TurnController __instance, UnitEntityData unit, bool isInForceMode,
            out (PsionHustleCredit credit, float before, bool autoStop) __state) {
            __state = default;
            if (isInForceMode || __instance.GetEnabledFiveFootStep(unit)
                || Available(unit) is not { TurnBased: true } credit) return;
            __state = (credit, unit.CombatState.Cooldown.MoveAction, __instance.m_AutoStopAfterFirstMoveAction);
        }
        private static void Postfix(TurnController __instance, UnitEntityData unit,
            (PsionHustleCredit credit, float before, bool autoStop) __state) {
            if (__state.credit == null) return;
            var native = unit.CombatState.Cooldown;
            float actuallyCharged = native.MoveAction - __state.before;
            if (actuallyCharged <= 0f) return;
            native.MoveAction -= __state.credit.Spend(actuallyCharged);
            // Do not trigger a native first-move stop from a transient debit that the bonus paid.
            if (!__state.autoStop && native.MoveAction < 3f) __instance.m_AutoStopAfterFirstMoveAction = false;
        }
    }
}

public sealed class PsionHustleRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var unit = ability?.Caster?.Unit;
        return unit?.IsInCombat == true && unit.GetRider() == null && unit.GetSaddledUnit() == null
            && unit.Get<PsionHustleCredit>()?.IsCurrent != true;
    }
    public string GetAbilityRestrictionUIText() => PsionClass.Text(
        "Use independently while in combat, with no active Hustle allowance.", "需要在战斗中独立行动，且没有生效中的急速术额度。");
}

public sealed class PsionHustleGrant : ContextAction {
    public override string GetCaption() => "Grant one independent movement action to the manifester";
    public override void RunAction() {
        var unit = Context?.MaybeCaster;
        if (unit == null || !unit.IsInCombat || unit.GetRider() != null || unit.GetSaddledUnit() != null) return;
        var state = unit.Parts.Ensure<PsionHustleCredit>();
        if (state.IsCurrent) return;
        if (unit.Descriptor.AddBuff(PsionL3Hustle.Credit, Context, TimeSpan.FromSeconds(6)) == null) return;
        state.Begin();
    }
}

public sealed class PsionHustleCredit : UnitPart, ITurnBasedUnitTurnEndedHandler, IGlobalSubscriber {
    [JsonProperty] private bool live;
    [JsonProperty] public bool TurnBased { get; private set; }
    [JsonProperty] public float Remaining { get; private set; }
    [JsonProperty] private TimeSpan end;
    [JsonProperty] private string area;

    internal bool IsCurrent => live && Owner?.IsInCombat == true && !Owner.State.IsDead
        && Game.Instance?.CurrentlyLoadedArea?.AssetGuid.ToString() == area
        && TurnBased == CombatController.IsInTurnBasedCombat()
        && (TurnBased || Game.Instance.Player.GameTime < end);

    internal void Begin() {
        live = true;
        Remaining = 3f;
        TurnBased = CombatController.IsInTurnBasedCombat();
        end = Game.Instance.Player.GameTime + TimeSpan.FromSeconds(6);
        area = Game.Instance.CurrentlyLoadedArea?.AssetGuid.ToString();
    }

    internal float Spend(float amount) {
        float paid = Math.Min(amount, Remaining);
        Remaining -= paid;
        return paid;
    }

    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if (unit != Owner || !TurnBased) return;
        live = false;
        Owner.Buffs.Enumerable.FirstOrDefault(buff => buff.Blueprint == PsionL3Hustle.Credit)?.Remove();
    }
}

