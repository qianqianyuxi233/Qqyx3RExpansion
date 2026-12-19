using Kingmaker.ElementsSystem;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.UnitLogic.Mechanics.Actions;
using BlueprintCore.Blueprints.Configurators.UnitLogic.ActivatableAbilities;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.ActivatableAbilities.Restrictions;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Qqyx3RExpansion.Bardic3R;

namespace Qqyx3RExpansion.NineSwords;

internal static class WhiteRavenSong {
    internal const string Toggle="88100774158d42e09ec624c95773da00";
    internal const string Feat="88100774158d42e09ec624c95773da01";
    internal const string Morale="88100774158d42e09ec624c95773da02";
    internal const string Mythic="88100774158d42e09ec624c95773da03";
    private static readonly string Source="88100774158d42e09ec624c95773da04";
    internal static int EffectiveLevel(UnitEntityData u) => ThreeRBardic.BardLevel(u)
        + MartialSourceDispatch.ClassLevel(u,MartialTrack.Warblade) + MartialSourceDispatch.ClassLevel(u,MartialTrack.Crusader);
    internal static bool ActiveStance(UnitEntityData u,string flow) =>
        u!=null && WhiteRaven.Available && WhiteRaven.Moves.Any(m=>m.Stance && m.Buff!=null &&
            NineSwordsIndex.Canonical(m.Flow)==NineSwordsIndex.Canonical(flow) && u.Buffs.GetBuff(m.Buff) is {Active:true,IsSuppressed:false});
    internal static bool KnowsManeuver(UnitEntityData u) => u!=null &&
        MartialTrainingFeats.Known(u.Descriptor).Any(key=>WhiteRaven.Find(key) is { Stance:false } move &&
            NineSwordsIndex.Canonical(move.Flow)==NineSwordsIndex.Canonical("whiteRaven"));

    private static T Clone<T>(T component) where T:class =>
        (T)AccessTools.Method(typeof(object),"MemberwiseClone").Invoke(component,null);
    internal static void Configure() {
        var native=BlueprintTool.Get<BlueprintActivatableAbility>(ThreeRBardic.Courage);
        var icon=IconLoader.Load("Art2026/nineswords_white_raven_song.png")??native.Icon;
        var name=WhiteRaven.L("SongWhiteRaven","白鸦之歌");
        var description=WhiteRaven.L("SongWhiteRaven.Desc","白鸦步法中，你可以用迅捷动作开启一次独立的激发勇气。军道之剑、天诛之剑和吟游诗人等级相加，只用于白鸦之歌的基础加值。使用原演奏轮数；可同时维持普通激发勇气或龙火鼓舞。与普通激发勇气重合的同类加值只取最高值。");
        BlueprintBuff CloneBuff(string from,string to) {
            var old=BlueprintTool.Get<BlueprintBuff>(from);
            var cfg=BuffConfigurator.New("QqyxWhiteSong"+to,to).CopyFrom(old.ToReference<BlueprintBuffReference>(),_=>false)
                .SetDisplayName(name).SetDescription(description).SetIcon(icon);
            foreach(var part in old.ComponentsArray)cfg.AddComponent(Clone(part));
            return cfg.Configure();
        }
        var baseMorale=CloneBuff(ThreeRBardic.CourageEffect,Morale);
        var mythicMorale=CloneBuff(ThreeRBardic.CourageMythic,Mythic);
        var source=BuffConfigurator.New("QqyxWhiteSongSource",Source)
            .CopyFrom(native.Buff.ToReference<BlueprintBuffReference>(),_=>false).SetDisplayName(name).SetDescription(description).SetIcon(icon);
        int found=0, idx=0;
        BlueprintBuffReference Redirect(BlueprintBuffReference old) {
            if(old==null)return null;
            var guid=old.Guid.ToString();
            if(guid==ThreeRBardic.CourageEffect){found++;return baseMorale.ToReference<BlueprintBuffReference>();}
            if(guid==ThreeRBardic.CourageMythic){found++;return mythicMorale.ToReference<BlueprintBuffReference>();}
            return old;
        }
        ActionList Rewrite(ActionList list) {
            if(list?.Actions==null)return list;
            return new ActionList{Actions=list.Actions.Select<GameAction,GameAction>(action=>{
                switch(action) {
                    case ContextActionApplyBuff apply:
                        var a=Clone(apply);a.m_Buff=Redirect(apply.m_Buff);return a;
                    case ContextActionRemoveBuff remove:
                        var r=Clone(remove);r.m_Buff=Redirect(remove.m_Buff);return r;
                    case Conditional conditional:
                        var h=Clone(conditional);h.IfTrue=Rewrite(conditional.IfTrue);h.IfFalse=Rewrite(conditional.IfFalse);return h;
                    default:return action;
                }
            }).ToArray()};
        }
        foreach(var part in native.Buff.ComponentsArray) {
            if(part is not AddAreaEffect aura){source.AddComponent(Clone(part));continue;}
            var oldArea=aura.AreaEffect;
            var area=AbilityAreaEffectConfigurator.New("QqyxWhiteSongArea"+idx,NineSwordsContent.Id("white.song.area."+idx++))
                .CopyFrom(oldArea.ToReference<BlueprintAbilityAreaEffectReference>(),_=>false);
            foreach(var areaComponent in oldArea.ComponentsArray) {
                var clone=Clone(areaComponent);
                if(clone is AbilityAreaEffectBuff applied)applied.m_Buff=Redirect(applied.m_Buff);
                else if(clone is AbilityAreaEffectRunAction actions) {
                    actions.UnitEnter=Rewrite(actions.UnitEnter);actions.UnitExit=Rewrite(actions.UnitExit);
                    actions.UnitMove=Rewrite(actions.UnitMove);actions.Round=Rewrite(actions.Round);
                }
                area.AddComponent(clone);
            }
            var copiedAura=Clone(aura);
            copiedAura.m_AreaEffect=area.Configure().ToReference<BlueprintAbilityAreaEffectReference>();
            source.AddComponent(copiedAura);
        }
        if(found==0)throw new InvalidOperationException("White Raven song: no stock Inspire Courage applied effect found.");
        var toggleCfg=ActivatableAbilityConfigurator.New("QqyxWhiteRavenSong",Toggle)
            .CopyFrom(native.ToReference<BlueprintActivatableAbilityReference>(),_=>false)
            .SetDisplayName(name).SetDescription(description).SetIcon(icon).SetBuff(source.Configure())
            .SetGroup(ActivatableAbilityGroup.None).SetActivationType(AbilityActivationType.WithUnitCommand)
            .SetActivateWithUnitCommand(UnitCommand.CommandType.Swift)
            .AddComponent(new WhiteRavenSongRestriction());
        foreach(var part in native.ComponentsArray)toggleCfg.AddComponent(Clone(part));
        var toggle=toggleCfg.Configure();
        var feat=FeatureConfigurator.New("QqyxWhiteRavenSongFeat",Feat).SkipAddToSelections().SetDisplayName(name)
            .SetDescription(description).SetIcon(NineSwordsArt.Badge("whitesong")).SetGroups(FeatureGroup.Feat)
            .AddPrerequisiteFeature("acb4df34b25ca9043a6aba1a4c92bc69").AddComponent(new WhiteRavenSongPrerequisite())
            .AddComponent(new AddFacts {m_Facts=new[]{toggle.ToReference<BlueprintUnitFactReference>()}}).Configure();
        FeatPools.AddToBasicFeats(feat);
        Main.Log?.Log("[NineSwords] Independent White Raven song registered; mirrored aura effects: "+found);
    }
}
[TypeId("88100774158d42e09ec624c95773da05")]
public sealed class WhiteRavenSongRestriction : ActivatableAbilityRestriction {
    public override bool IsAvailable()=>WhiteRavenSong.ActiveStance(Owner,"whiteRaven");
}
[TypeId("88100774158d42e09ec624c95773da06")]
public sealed class WhiteRavenSongPrerequisite : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state)=>
        WhiteRavenSong.KnowsManeuver(unit?.Unit);
    public override string GetUITextInternal(UnitDescriptor unit)=>"已学习一道白鸦招式";
}
