using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.ElementsSystem;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialRecoveryFeats {
    internal static BlueprintFeature ExtraGrant, ExtraReadied, Quick, Vital;
    internal static void Configure() {
        var action=AbilityConfigurator.New("QqyxNineQuickRecoveryAbility",NineSwordsContent.Id("feat.quick-recovery.ability"))
            .SetIcon(NineSwordsArt.Badge("quickRecoveryFeat")).SetDisplayName(WhiteRaven.L("quickRecovery","快速恢复"))
            .SetDescription(WhiteRaven.L("quickRecovery.desc","迅捷动作。独立专长，不是职业恢复能力。每次长休一次。恢复选定来源职业的一项已消耗招式。只有一项时可以直接恢复；有多项时在九剑准备页指定。天诛之剑同时获得此招的授予。"))
            .SetType(AbilityType.Extraordinary).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Swift).OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new MartialQuickRecoveryRestriction())
            .AddComponent(new AbilityEffectRunAction {Actions=new ActionList {Actions=new GameAction[]{new MartialQuickRecoveryAction()}}}).Configure();
        BlueprintFeature Build(string key,string title,string desc,int need,BlueprintAbility fact=null) {
            var cfg=FeatureConfigurator.New("QqyxNineRecovery."+key,NineSwordsContent.Id("feat.recovery."+key)).SkipAddToSelections()
                .SetIcon(NineSwordsArt.Badge(key)).SetDisplayName(WhiteRaven.L(key,title)).SetDescription(WhiteRaven.L(key+".desc",desc)).SetGroups(FeatureGroup.Feat)
                .AddComponent(new MartialRecoveryPrerequisite {Need=need});
            if(fact!=null)cfg.AddComponent(new AddFacts {m_Facts=new[]{fact.ToReference<BlueprintUnitFactReference>()}});
            var f=cfg.Configure();
            FeatPools.AddToBasicFeats(f.ToReference<BlueprintFeatureReference>());
            return f;
        }
        ExtraGrant=Build("extraGrant","额外武术掌握","天诛之剑开战与每次重洗时额外获得一项已准备招式的授予，不增加准备数量。",0);
        ExtraReadied=Build("extraReadied","额外准备武术","贤者之剑可以多准备一项招式，不增加学会的招式数量。",1);
        Quick=Build("quickRecoveryFeat","快速恢复","每次长休一次。迅捷动作恢复选定来源职业的一项已消耗招式，不会同时恢复其他职业。有多项时在准备页指定。若它属于天诛之剑，立即获得该招的授予。",2,action);
        Vital=Build("vitalRecovery","恢复活力","每场遭遇首次真正恢复至少一项已消耗的招式时，恢复 3＋人物等级点生命值。",3);
    }
}

[TypeId("f1142694e1ab4c93adf5d2e9bd77eb90")]
public sealed class MartialRecoveryPrerequisite : Prerequisite {
    public int Need;
    public override bool CheckInternal(Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState selectionState, UnitDescriptor unit,
        Kingmaker.UnitLogic.Class.LevelUp.LevelUpState state) {
        if(unit?.Unit==null)return false;
        if(Need<2)return MartialSourceDispatch.ClassLevel(unit.Unit,Need==0?MartialTrack.Crusader:MartialTrack.Swordsage)>=1;
        var part=unit.Unit.Get<WhiteRavenPart>();
        return part!=null && WhiteRaven.Moves.Where(m=>!m.Stance).Count(m=>Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>().Any(t=>part.Knows(new MartialMoveSource(t,m.Key))))>=Need-1;
    }
    public override string GetUITextInternal(UnitDescriptor unit)=>Need switch {0=>"天诛之剑 1 级",1=>"贤者之剑 1 级",2=>"已知一项武技",_=>"已知两项武技"};
}

[TypeId("f1142694e1ab4c93adf5d2e9bd77eb91")]
public sealed class MartialQuickRecoveryRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>ability?.Caster?.Unit?.Get<WhiteRavenPart>()?.CanQuickRecover==true;
    public string GetAbilityRestrictionUIText()=>"需要在战斗中选定已消耗的招式，且本次长休后还没有使用过。";
}
[TypeId("f1142694e1ab4c93adf5d2e9bd77eb92")]
public sealed class MartialQuickRecoveryAction : ContextAction {
    public override string GetCaption()=>"Recover one expended martial maneuver";
    public override void RunAction()=>Context?.MaybeCaster?.Get<WhiteRavenPart>()?.QuickRecover();
}
