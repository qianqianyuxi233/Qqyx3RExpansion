using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialTrainingFeats {
    // Only maneuvers whose delivery and scaling can be reproduced without manufacturing a class source.
    private static readonly HashSet<string> SafeMoves = new(StringComparer.Ordinal) {
        "lead","douse","strike","hammer","sd-mountain-hammer","sd-elder-hammer","sun-mighty",
        "sun-soaring","sun-ballista","dw-hatchling","dw-dragon","dw-wyrm","devotedEntangle","devotedSurge",
        "tigerWolfFang","tigerRabidWolf","ironWind","devotedVanguard"
    };
    private static readonly HashSet<string> SafeStances = new(StringComparer.Ordinal) {
        "voice","sd-stonefoot","sd-roots","sun-step","sun-small","shSpider","shMoth","dw-phoenix","dw-assault"
    };
    private static readonly Dictionary<string,BlueprintFeature> Choices = new(StringComparer.Ordinal);
    private static readonly Dictionary<string,NineSwordsCustomTarget> Targets = new(StringComparer.Ordinal);
    private static readonly BlueprintFeature[] Stages = new BlueprintFeature[4];
    private static StatType? ClassSkill(string flow)=>NineSwordsIndex.Canonical(flow) switch {
        "desert" or "iron" or "石龙"=>StatType.SkillMobility,
        "devoted" or "白鸦"=>StatType.SkillPersuasion,
        "tiger"=>StatType.SkillAthletics,
        "shadow"=>StatType.SkillStealth,
        "sun"=>StatType.SkillPerception,
        _=>null,
    };
    internal static void Configure() {
        for(int stage=0;stage<4;stage++) {
            bool stance=stage==3;
            string family=stance?"Stance":"Study"+(stage+1);
            string name=stance?"武术架势":"武术学习"+(stage==0?"":$"（第 {stage+1} 次）");
            string summary=stance?"选择一个已接触流派的步法，不增加可同时生效的步法数量。":"选择一项招式，通过独立能力使用，每场遭遇一次，不占职业的准备位置。";
            var opts=new List<Blueprint<BlueprintFeatureReference>>();
            foreach(var m in WhiteRaven.Moves.Where(m=>m.Stance==stance&&(stance?SafeStances.Contains(m.Key):SafeMoves.Contains(m.Key)))) {
                var src=m.Ability??m.SourceAbilities.Values.FirstOrDefault();
                if(src==null||m.Reactive||src.GetComponent<WhiteRavenChargeDelivery>()!=null)continue;
                string id=family+"."+m.Key;
                var skill=stance?null:ClassSkill(m.Flow);
                var details=WhiteRaven.L("Training."+id+".Desc",m.Text+"\n"+summary+(skill.HasValue?" 该流派对应的技能也成为本职技能。":""));
                var display=WhiteRaven.L("Training."+id,m.Name+"（"+name+"）");
                var config=AbilityConfigurator.New("QqyxTraining."+id,NineSwordsContent.Id("training.ability."+id))
                    .SetDisplayName(display).SetDescription(details).SetIcon(src.Icon)
                    .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(src.ActionType).SetRange(src.Range)
                    .SetCanTargetEnemies(src.CanTargetEnemies).SetCanTargetSelf(src.CanTargetSelf).SetCanTargetFriends(src.CanTargetFriends)
                    .SetCanTargetPoint(src.CanTargetPoint).SetIsFullRoundAction(src.IsFullRoundAction)
                    .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
                    .AddComponent(new MartialTrainingCastRestriction{Id=id,Key=m.Key})
                    .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new MartialTrainingEffect{Id=id,Key=m.Key}}}});
                if(src.GetComponent<NineSwordsCustomTarget>() is {} target)
                {
                    var rule=new NineSwordsCustomTarget{Key=target.Key,Melee=target.Melee,RequiresEnemy=target.RequiresEnemy};
                    Targets.Add(id,rule);
                    config.AddComponent(rule);
                }
                if(src.GetComponent<WhiteRavenTarget>() is {} whiteTarget)
                    config.AddComponent(new WhiteRavenTarget{Key=whiteTarget.Key});
                if(NineSwordsAreaPreview.For(m.Key) is {} area)config.AddComponent(area);
                var ab=config.Configure();
                MartialAnimations.Register(ab,m);
                var granted=stance?MartialStanceToggles.RegisterFeat(m,id,ab).ToReference<BlueprintUnitFactReference>():ab.ToReference<BlueprintUnitFactReference>();
                var featConfig=FeatureConfigurator.New("QqyxTraining."+id+".Feat",NineSwordsContent.Id("training.feat."+id))
                    .SetDisplayName(display).SetDescription(details).SetIcon(src.Icon)
                    .AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{granted})
                    .AddComponent(new MartialTrainingPrerequisite{Stage=stage,Key=m.Key});
                if(skill.HasValue)featConfig.AddComponent(new AddClassSkill{Skill=skill.Value});
                var f=featConfig.Configure();
                Choices.Add(id,f);
                opts.Add(f.ToReference<BlueprintFeatureReference>());
            }
            Stages[stage]=FeatureSelectionConfigurator.New("QqyxTraining."+family,NineSwordsContent.Id("training.selection."+family))
                .SetIcon(NineSwordsArt.Badge(family)).SetDisplayName(WhiteRaven.L("Training."+family,name))
                .SetDescription(WhiteRaven.L("Training."+family+".Desc",summary)).SetGroups(FeatureGroup.Feat,FeatureGroup.CombatFeat)
                .SetAllFeatures(opts.ToArray()).SetRanks(1)
                .AddComponent(new MartialTrainingPrerequisite{Stage=stage}).Configure();
        }
    }
    internal static bool Has(UnitDescriptor u,string id)=>u!=null&&Choices.TryGetValue(id,out var f)&&u.HasFact(f);
    internal static IEnumerable<string> Known(UnitDescriptor u) {
        if(u?.Unit?.Get<WhiteRavenPart>() is {} p)
            foreach(MartialTrack track in Enum.GetValues(typeof(MartialTrack)))
                foreach(var key in p.State(track).Known)yield return key;
        foreach(var key in FeatKnown(u))yield return key;
    }
    internal static IEnumerable<string> FeatKnown(UnitDescriptor u) {
        foreach(var kv in Choices)
            if(u?.HasFact(kv.Value)==true)yield return kv.Key.Substring(kv.Key.IndexOf('.')+1);
    }
    internal static bool CanChoose(UnitDescriptor u,int stage,string key) {
        if(u==null||stage<0||stage>=Stages.Length)return false;
        if(stage is 1 or 2 && (Stages[stage-1]==null||!u.HasFact(Stages[stage-1])))return false;
        if(Stages[stage]!=null&&u.HasFact(Stages[stage])&&string.IsNullOrEmpty(key))return false;
        var known=Known(u).Distinct(StringComparer.Ordinal).ToArray();
        if(stage==3&&known.Length==0)return false;
        if(string.IsNullOrEmpty(key))return true;
        if(known.Contains(key)||WhiteRaven.Find(key) is not {} m)return false;
        int il=InitiatorLevelRules.HighestManeuverRank(Math.Max(u.Progression.CharacterLevel/2,
            Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>().Select(t=>MartialSourceDispatch.Initiator(u.Unit,t)).DefaultIfEmpty(0).Max()));
        int same=known.Count(k=>WhiteRaven.Find(k) is {} other&&NineSwordsIndex.Canonical(other.Flow)==NineSwordsIndex.Canonical(m.Flow));
        return m.Rank<=il&&same>=Math.Max(m.Prerequisite,stage==3?1:0)&&NineSwordsContent.LearningAllowed(u.Unit,key);
    }
    internal static bool Available(UnitEntityData u,string id,string key) {
        if(u?.State.CanAct!=true||!Has(u.Descriptor,id)||WhiteRaven.Find(key) is not {} m||
           !NineSwordsContent.Available(u,key))return false;
        return m.Stance||u.IsInCombat&&u.Get<MartialTrainingUsePart>()?.Spent(key)!=true;
    }
    internal static void Execute(UnitEntityData u,string id,string key,TargetWrapper target,Kingmaker.UnitLogic.Mechanics.MechanicsContext ctx) {
        if(!Available(u,id,key)||WhiteRaven.Find(key) is not {} m)return;
        if(m.Stance) {
            var part=u.Ensure<WhiteRavenPart>();
            if(WhiteRavenRules.Has(u,m.Buff)) {
                WhiteRavenRules.Remove(u,m.Buff);
                part.ClearStanceSource(key);
            } else {
                WhiteRavenRules.MakeRoomForStance(u,part);
                WhiteRavenRules.Buff(u,m.Buff,u,-1);
            }
            return;
        }
        if(Targets.TryGetValue(id,out var rule)&&!rule.IsTargetRestrictionPassed(u,target))return;
        if(!WhiteRavenRules.CanResolveManeuver(u,key,target))return;
        if(u.Ensure<MartialTrainingUsePart>().Spend(key))WhiteRavenRules.ResolvePaidManeuver(u,key,target,ctx);
    }
}

[TypeId("88c586b38cdb47e184018237d43cb186")]
public sealed class MartialTrainingUsePart: UnitPart,IUnitCombatHandler {
    [JsonProperty] private HashSet<string> used=new(StringComparer.Ordinal);
    internal bool Spent(string key)=>used.Contains(key);
    internal bool Spend(string key)=>used.Add(key);
    public void HandleUnitJoinCombat(UnitEntityData unit){}
    public void HandleUnitLeaveCombat(UnitEntityData unit){if(Owner==unit)used.Clear();}
}

[TypeId("c105dbd201f740f1b764a31867c74a8a")]
public sealed class MartialTrainingPrerequisite:Prerequisite {
    public int Stage;
    public string Key;
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state)=>
        MartialTrainingFeats.CanChoose(unit,Stage,Key);
    public override string GetUITextInternal(UnitDescriptor unit)=>"须满足该流派的已学武技和武道家等级要求。";
}

[TypeId("031a83fad57e4531b9f3627590c63118")]
public sealed class MartialTrainingCastRestriction:BlueprintComponent,IAbilityRestriction {
    public string Id, Key;
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>MartialTrainingFeats.Available(ability?.Caster?.Unit,Id,Key);
    public string GetAbilityRestrictionUIText()=>"需要拥有专长、能行动且本遭遇尚未使用该招式。";
}

[TypeId("88bc420d039a45a3a2b55dd1923527d1")]
public sealed class MartialTrainingEffect:ContextAction {
    public string Id, Key;
    public override string GetCaption()=>"Use the maneuver granted by a training feat.";
    public override void RunAction()=>MartialTrainingFeats.Execute(Context?.MaybeCaster,Id,Key,Target,Context);
}
