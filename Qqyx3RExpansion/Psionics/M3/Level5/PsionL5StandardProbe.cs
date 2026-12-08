#if QQYX_TRAINING_DUMMY
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Combat;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5StandardProbe {
    internal const string Guid=PsionL5.Prefix+"5190";
    internal static bool Ready {get;private set;}
    internal static void Configure() {
        AbilityConfigurator.New("QqyxPsionL5.StandardProbe",Guid)
            .SetDisplayName(PsionClass.L("L5.StandardProbe.Name","Test: extra standard action","测试：额外标准动作"))
            .SetDescription(PsionClass.L("L5.StandardProbe.Desc","Own-turn swift action. Grants one extra standard non-full-round ability this turn. Test build only.",
                "自己回合的迅捷动作。本回合多施放一次非整轮的标准动作能力。仅测试版可用。"))
            .SetIcon(PsionL5.Icon(PsionL5.Temporal)).SetActionType(UnitCommand.CommandType.Swift)
            .SetRange(AbilityRange.Personal).SetType(AbilityType.Special).SetCanTargetSelf(true)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new QqyxStandardProbeRestriction())
            .AddComponent(PsionL4Attack.Run(new QqyxStandardProbeGrant())).Configure();
        Ready=true;
    }
    internal static TurnController Window(UnitEntityData unit) {
        if(!Ready || unit?.IsInCombat!=true || !unit.IsDirectlyControllable || !unit.State.CanAct
            || unit.IsSurprising() || unit.IsStandardActionRestricted() || !CombatController.IsInTurnBasedCombat()) return null;
        var turn=Game.Instance.TurnBasedCombatController.CurrentTurn;
        return turn?.Rider==unit && turn.Mount==null ? turn : null;
    }
    private static QqyxStandardProbeCredit Available(UnitEntityData unit) {
        var state=unit?.Get<QqyxStandardProbeCredit>();
        return state?.Open==true && Window(unit)==state.Turn ? state : null;
    }
    private static bool NormalSpent(UnitEntityData unit)=>unit.UsedStandardAction() || unit.UsedTwoMoveAction();
    [HarmonyPatch(typeof(UnitCombatState),nameof(UnitCombatState.HasCooldownForCommand),typeof(UnitCommand))]
    private static class CommandAdmission {
        private static void Postfix(UnitCombatState __instance,UnitCommand command,ref bool __result) {
            if(__result && command is UnitUseAbility && command.Type==UnitCommand.CommandType.Standard
                && !command.IsFullRoundAbility() && !command.IsFullRoundAction()
                && __instance.Unit.Commands.GetCommand(UnitCommand.CommandType.Move)?.IsRunning!=true
                && Available(__instance.Unit)!=null) __result=false;
        }
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.HasExtraAction))]
    private static class TurnContinuation {
        private static void Postfix(TurnController __instance,UnitEntityData unit,ref bool __result) {
            if(!__result && Available(unit)?.Turn==__instance) __result=true;
        }
    }
    [HarmonyPatch(typeof(UnitEntityData),nameof(UnitEntityData.SpendAction))]
    private static class NativeDebit {
        private static bool Prefix(UnitEntityData __instance,UnitCommand.CommandType type,bool isFullRound) {
            if(type!=UnitCommand.CommandType.Standard || isFullRound || !NormalSpent(__instance) ||
                Available(__instance) is not { } credit ||
                __instance.Commands.GetCommand(UnitCommand.CommandType.Standard) is not UnitUseAbility acted
                || !acted.IsActed || acted.IsFullRoundAbility()) return true;
            credit.Open=false;
            return false; // waive only this debit, never erase native cooldown.
        }
    }
}

public sealed class QqyxStandardProbeCredit : UnitPart,ITurnBasedUnitTurnEndedHandler,IGlobalSubscriber {
    internal TurnController Turn;
    internal bool Open;
    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if(unit==Owner) { Turn=null; Open=false; }
    }
}
public sealed class QqyxStandardProbeRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var unit=ability?.Caster?.Unit;
        var turn=PsionL5StandardProbe.Window(unit);
        return turn!=null && unit.Get<QqyxStandardProbeCredit>()?.Turn!=turn;
    }
    public string GetAbilityRestrictionUIText()=>PsionClass.Text("Use once on your own turn.","只可在自己的每个回合使用一次。");
}
public sealed class QqyxStandardProbeGrant : ContextAction {
    public override string GetCaption()=> "Grant one standard ability credit, not a new turn";
    public override void RunAction() {
        var unit=Context?.MaybeCaster;
        var turn=PsionL5StandardProbe.Window(unit);
        if(turn==null)return;
        var credit=unit.Ensure<QqyxStandardProbeCredit>();
        if(credit.Turn==turn)return;
        credit.Turn=turn;
        credit.Open=true;
    }
}
#endif
