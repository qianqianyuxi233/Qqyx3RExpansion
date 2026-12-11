#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;
using Qqyx3RExpansion.Reactions;

namespace Qqyx3RExpansion;

internal static class ArcaneTimeStop {
    internal const string SpellGuid = "46aaecff9e0840d280d29b3c1e44d3d7";
    internal const int SpellLevel = 9;
    private static bool ready;

    internal static bool Eligible(UnitEntityData unit) =>
        PsionL6Temporal.Eligible(unit) &&
        !ReactionRuntime.IsControlTurn(Game.Instance.TurnBasedCombatController.CurrentTurn);

    internal static int PrivateRounds(int d4) => d4 + 1;

    internal static void Configure() {
        if (ready) return;
        AbilityConfigurator.New("Qqyx3R.TimeStop", SpellGuid)
            .SetDisplayName(PsionClass.L("ArcaneTimeStop.Name", "Time Stop", "时间暂停"))
            .SetDescription(PsionClass.L("ArcaneTimeStop.Description",
                "Take 1d4+1 private turns. You can move, buff or heal yourself and allies, and summon creatures. You cannot directly target enemies; area effects do not affect enemies and summons cannot act until time resumes. Antimagic bars entry. When time resumes, continue your original turn with its remaining actions. Only usable in turn-based combat on your own turn while unmounted.",
                "获得 1d4+1 个额外回合。期间可以移动，为自己或友方施加增益和治疗，也可以召唤生物。不能直接指定敌人为目标。时间恢复前，范围效果不影响敌人，召唤物也不会行动。不能进入反魔场。时间恢复后，继续原回合的剩余动作。仅可在回合制战斗中于自己的回合使用，骑乘时不可用。"))
            .SetIcon(PsionPowers.RequireIcon("icon_arcane_time_stop.png"))
            .SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .SetCanTargetFriends(false)
            .SetCanTargetEnemies(false)
            .AddComponent(new SpellComponent { School = SpellSchool.Transmutation })
            .AddComponent(new QqyxArcaneTimeStopEligibility())
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] { new QqyxArcaneTimeStopEnter() } }
            })
            .AddToSpellList(SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;
                bp.m_AutoUseIsForbidden = true;
                bp.LocalizedDuration = PsionClass.L("ArcaneTimeStop.Duration", "1d4+1 rounds (apparent time)", "1d4+1 轮（自身感知时间）");
                bp.LocalizedSavingThrow = PsionClass.L("ArcaneTimeStop.Save", "None", "无");
                bp.AvailableMetamagic = Metamagic.CompletelyNormal;
            })
            .Configure();
        ready = true;
    }
}

public sealed class QqyxArcaneTimeStopEligibility : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ArcaneTimeStop.Eligible(ability?.Caster?.Unit);

    public string GetAbilityRestrictionUIText() => PsionClass.Text(
        "Use in turn-based combat on your own regular turn, while unmounted and outside antimagic.",
        "须在回合制战斗中于自己的正常回合使用，且不能骑乘或处于反魔场内。");
}

public sealed class QqyxArcaneTimeStopEnter : ContextAction {
    public override string GetCaption() => "Stop time for 1d4+1 private rounds";

    public override void RunAction() {
        if (Context?.SourceAbilityContext?.MaybeCaster is { } unit && ArcaneTimeStop.Eligible(unit))
            PsionL6Temporal.RequestArcaneStop(unit, Context, ArcaneTimeStop.PrivateRounds(UnityEngine.Random.Range(1, 5)));
    }
}
#endif
