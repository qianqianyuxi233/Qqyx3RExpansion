using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Mental {
    internal const string Id = PsionL2Choices.Mental, Blueprint = "2f102f6bb0a64a32959d1b7eb44457c2";
    private const string Dazed = "9934fedff1b14994ea90205d189c8759";
    internal static void Configure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 3, true, false,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 0, 1, 0, Id);
                return extra >= 0 && extra % 2 == 0;
            }));
        AbilityConfigurator.New("QqyxPsionMentalDisruption", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Mental Disruption", "精神瓦解"))
            .SetDescription(PsionLearning.Description(Id,
                "Choose any creatures within a 10-ft spread centered on you. Will negates; failed save dazes for 1 round. Every additional 2 PP buys +1 DC or +5 ft radius, independently. Click a selected target again to manifest. Mind-affecting.",
                "逐个选择自身周围 10 英尺内的生物。意志失败则晕眩 1 轮。每额外投入 2 PP 可任选＋1 DC 或＋5 英尺半径。再次点击一个已选目标确认显能。影响心灵。"))
            .SetIcon(PsionPowers.RequireIcon("icon_mental_disruption.png")).SetType(AbilityType.SpellLike)
            .SetRange(AbilityRange.Custom).SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting)
            .OnConfigure(bp => {
                bp.SpellResistance = true;
                bp.m_AutoUseIsForbidden = true;
                bp.LocalizedDuration = PsionClass.L(Id + ".Duration", "1 round", "1 轮");
                bp.LocalizedSavingThrow = PsionClass.L(Id + ".Save", "Will negates", "意志通过则无效");
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new PsionL2MentalDelivery())
            .AddComponent(new AbilityEffectRunAction {
                SavingThrowType = SavingThrowType.Will,
                Actions = new ActionList { Actions = new GameAction[] { new PsionL2MentalApply() } },
            }).Configure();
    }
    internal static BlueprintBuffReference DazedRef => BlueprintTool.GetRef<BlueprintBuffReference>(Dazed);
}
public sealed class PsionL2MentalDelivery : AbilityDeliverEffect {
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper target) {
        foreach (var unit in PsionL2Targeting.Targets(context))
            if (unit != null && unit.IsInGame && !unit.State.IsDead) yield return new AbilityDeliveryTarget(new TargetWrapper(unit));
    }
}
public sealed class PsionL2MentalApply : ContextAction {
    public override string GetCaption() => "Daze after failed Mental Disruption Will save";
    public override void RunAction() {
        if (Context?.SavingThrow is not { IsPassed: false }) return;
        new ContextActionApplyBuff {
            m_Buff = PsionL2Mental.DazedRef,
            UseDurationSeconds = true,
            DurationSeconds = 6,
        }.RunAction();
    }
}
