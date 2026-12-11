#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.UnitLogic;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Reactions;

internal enum ReactionGrant { Celerity, Lesser, Synchronicity }
internal static class ReactionSpells {
    internal const string SyncId = "synchronicity";
    internal const string SyncGuid = "fe8f7a2cf58e4cb5994148771d44a381";
    // Keep the old blueprint and stored learning choices while the playtest holds this power back.
    internal static bool SynchronicityEnabled=>false;
    internal const string CelerityGuid = "d62ea73dbe4b4a3c8241cf75951788ad";
    internal const string LesserGuid = "8215c567288549e88a1514347e72ed26";
    internal const string DazedGuid = "4f467458e32d4393a408371f8bb054f4";
    internal static BlueprintBuff Dazed;
    internal static bool Ready;
    internal static string L(string en,string zh)=>PsionClass.Text(en,zh);
    internal static string GuidFor(ReactionGrant grant)=>grant switch {
        ReactionGrant.Celerity=>CelerityGuid,
        ReactionGrant.Lesser=>LesserGuid,
        _=>SyncGuid,
    };
    internal static void Configure() {
        if(Ready)return;
        var icon=PsionPowers.RequireIcon("icon_defensive_precognition.png");
        Dazed=BuffConfigurator.New("QqyxCelerityDazed",DazedGuid)
            .SetDisplayName(PsionClass.L("Celerity.Dazed.Name","Dazed by Celerity","迅捷爆发：晕眩"))
            .SetDescription(PsionClass.L("Celerity.Dazed.Desc","You are dazed until the end of your next turn.","你陷入晕眩，直到你的下回合结束。"))
            .SetIcon(icon)
            .AddComponent(new AddCondition { Condition=UnitCondition.Dazed })
            .Configure();
        MakeArcane(ReactionGrant.Celerity,4,IconLoader.Load("Psionics/icon_arcane_celerity.png")??icon);
        MakeArcane(ReactionGrant.Lesser,2,IconLoader.Load("Psionics/icon_arcane_celerity_lesser.png")??icon);
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(SyncId,1,false,false,
            (int extra,out PsionicEffect effect)=>{
                effect=new PsionicEffect(0,1,0,0,SyncId);
                return extra is 0 or 2;
            }));
        var synchronicity=AbilityConfigurator.New("QqyxReactionSynchronicity",SyncGuid)
            .SetDisplayName(PsionClass.L("Synchronicity.Name","Synchronicity","同步术"))
            .SetDescription(PsionLearning.Description(SyncId,
                "Reserve a standard-action spell or power in the Reaction UI. It may be cast once before your next turn when a selected trigger occurs. With +2 PP you may choose the action at release instead.",
                "在反应 UI 中预备一个标准动作的法术或异能。在你下回合前，选中的条件触发时可以释放一次。增幅：额外支付 2 PP，可以在触发时再选择动作。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetSelf(true)
            .OnConfigure(bp=>{bp.m_AutoUseIsForbidden=true;bp.Hidden=!SynchronicityEnabled;})
            .AddComponent(new PsionicAbilityComponent {SourceId=PsionClass.Source,PowerId=SyncId})
            .AddComponent(new QqyxSynchronicityRestriction())
            .AddComponent(new AbilityEffectRunAction {Actions=new ActionList {Actions=new GameAction[]{new QqyxSynchronicityPrepare()}}});
        if(SynchronicityEnabled)
            synchronicity.AddComponent(new ReactionAbilityProfile { Budget=ReactionActionBudget.Standard, RequiresPreparation=true, UsesSwiftDebt=false });
        else
            synchronicity.AddComponent(new Kingmaker.Designers.Mechanics.Facts.HideFeatureInInspect());
        synchronicity.Configure();
        Ready=true;
    }
    private static void MakeArcane(ReactionGrant grant,int rank,UnityEngine.Sprite icon) {
        bool move=grant==ReactionGrant.Lesser;
        var output=AbilityConfigurator.New("QqyxReaction"+grant,GuidFor(grant))
            .SetDisplayName(PsionClass.L("Reaction."+grant+".Name",move?"Lesser Celerity":"Celerity",move?"次级迅捷爆发":"迅捷爆发"))
            .SetDescription(PsionClass.L("Reaction."+grant+".Desc",
                "In turn-based combat, configure triggers in the Reaction UI. Confirm when prompted to take one "+(move?"move":"standard")+" action out of turn. You are then dazed until the end of your next turn.",
                "在回合制战斗中，通过反应 UI 设置触发条件并在弹窗中确认，即可在自己回合外执行一次"+(move?"移动":"标准")+"动作。随后你陷入晕眩，直到自己的下回合结束。"))
            .SetIcon(icon).SetType(AbilityType.Spell).SetRange(AbilityRange.Personal)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Swift)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new SpellComponent {School=SpellSchool.Transmutation})
            .AddComponent(new ReactionAbilityProfile {
                Budget=move?ReactionActionBudget.Move:ReactionActionBudget.Standard,
                RequiresSpellbook=true, DazeAfterUse=true
            })
            .AddToSpellList(rank,BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .AddToSpellList(rank,BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.BardSpellList.ToString()));
        output.Configure();
    }
}

public sealed class QqyxCelerityRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>ReactionRuntime.Activating==ability;
    public string GetAbilityRestrictionUIText()=>ReactionSpells.L("Use the Reaction UI.","请通过反应 UI 使用。");
}
public sealed class QqyxSynchronicityRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>
        ReactionSpells.SynchronicityEnabled && (ReactionRuntime.IsCheckingSource(ability) || ReactionRuntime.CanPrepare(ability));
    public string GetAbilityRestrictionUIText()=>ReactionSpells.L("Choose a trigger and ability in the Reaction UI first.","请先在反应 UI 选择触发条件和预备能力。");
}
public sealed class QqyxSynchronicityPrepare : ContextAction {
    public override string GetCaption()=>"Prepare one standard-action reaction";
    public override void RunAction() {
        if(!ReactionSpells.SynchronicityEnabled)return;
        var source=Context?.SourceAbilityContext;
        var unit=Context?.MaybeCaster;
        if(unit!=null && source!=null && PsionicHarmonyPatches.TryGetPlan(source,out var plan))
            ReactionRuntime.Prepare(source.Ability,plan.Options.Extra>=2);
    }
}
#endif
