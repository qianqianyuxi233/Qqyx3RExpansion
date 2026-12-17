#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Parts;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Reactions;

internal static class ReactionGreaterMirrorImage {
    internal const string SpellGuid="b1c489e4ac104e90af0933313b303a4b";
    internal const string BuffGuid="72d7848d95e74d2aa50ff8a9aac64ab2";
    private const string DismissGuid="d184d5cabb3a4d25b6ebba235b05a8ab";
    private static bool Ready;

    internal static void Configure() {
        if(Ready)return;
        var vanilla=BlueprintTool.Get<BlueprintBuff>(BuffRefs.MirrorImageBuff.ToString());
        var name=PsionClass.L("GreaterMirrorImage.Name","Greater Mirror Image","高等镜影术");
        var description=PsionClass.L("GreaterMirrorImage.Desc",
            "As an immediate action, create 1d4 images plus one per three caster levels (maximum eight). The images work as mirror image. After the first round, one image returns per round, up to eight. The spell ends when the last image is destroyed. It lasts 1 minute per caster level and can be dismissed as a standard action.",
            "以一个即时动作创造 1d4 个镜影，且施法者等级每有 3 级便多创造 1 个，最多 8 个。镜影的作用与镜影术相同。第一轮结束后，每轮恢复 1 个镜影，最多 8 个；最后一个镜影被摧毁时，法术立刻结束。持续时间为每施法者等级 1 分钟，可用标准动作解除。");
        BuffConfigurator.New("QqyxGreaterMirrorImageBuff",BuffGuid)
            .SetDisplayName(name).SetDescription(description).SetIcon(IconLoader.Load("Art2026/mirror_image_greater.png"))
            .OnConfigure(bp=>{
                bp.FxOnStart=vanilla.FxOnStart;
                bp.FxOnRemove=vanilla.FxOnRemove;
                bp.Stacking=StackingType.Replace;
                bp.Frequency=DurationRate.Rounds;
            })
            .AddComponent(new QqyxGreaterMirrorImagePool())
            .AddComponent(new AddFacts { m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(DismissGuid)} })
            .Configure();

        AbilityConfigurator.New("QqyxDismissGreaterMirrorImage",DismissGuid)
            .SetDisplayName(PsionClass.L("GreaterMirrorImage.Dismiss","Dismiss Greater Mirror Image","解除高等镜影术"))
            .SetDescription(PsionClass.L("GreaterMirrorImage.Dismiss.Desc",
                "End your active greater mirror image.","结束你身上的高等镜影术。"))
            .SetIcon(IconLoader.Load("Art2026/mirror_image_greater.png")).SetType(AbilityType.Special).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetSelf(true)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[]{new QqyxDismissGreaterMirrorImage()} } })
            .Configure();

        AbilityConfigurator.New("QqyxGreaterMirrorImage",SpellGuid)
            .SetDisplayName(name).SetDescription(description).SetIcon(IconLoader.Load("Art2026/mirror_image_greater.png"))
            .SetType(AbilityType.Spell).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Swift).SetCanTargetSelf(true)
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new SpellComponent { School=SpellSchool.Illusion })
            .AddComponent(new ReactionAbilityProfile {
                Budget=ReactionActionBudget.Invoke,
                RequiresSpellbook=true,UsesSwiftDebt=true,AllowOnOwnTurn=true,
            })
            .AddComponent(new ContextRankConfig {
                m_Type=AbilityRankType.Default,m_BaseValueType=ContextRankBaseValueType.CasterLevel,
                m_Progression=ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[]{
                new ContextActionApplyBuff {
                    m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(BuffGuid),
                    ToCaster=true,IsFromSpell=true,IsNotDispelable=false,
                    DurationValue=new ContextDurationValue {
                        Rate=DurationRate.Minutes,m_IsExtendable=true,
                        BonusValue=new ContextValue { ValueType=ContextValueType.Rank,ValueRank=AbilityRankType.Default },
                    }
                }
            } } })
            .AddToSpellList(4,BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.BardSpellList.ToString()))
            .AddToSpellList(4,BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .Configure();
        Ready=true;
    }
}

internal static class GreaterMirrorImageRules {
    internal const int MaxImages=8;
    internal static int InitialCount(int d4,int casterLevel)=>Math.Min(MaxImages,d4+Math.Max(0,casterLevel)/3);
    internal static int NextImageId(int completedRounds,List<int> mechanical,List<int> visual) {
        // Buff's first native tick occurs after the casting round; never resurrect a depleted
        // or currently reserved final image. Visual ids can include pending hit animations.
        if(completedRounds<1 || mechanical.Count==0 || visual.Count>=MaxImages)return 0;
        for(int id=1;id<=MaxImages;id++)
            if(!visual.Contains(id) && !mechanical.Contains(id))return id;
        return 0;
    }
}

public sealed class QqyxGreaterMirrorImagePool : UnitBuffComponentDelegate,ITickEachRound {
    public override void OnActivate() {
        if(Owner.Get<UnitPartMirrorImage>()?.Source is { } previous) {
            if(previous==Buff)return; // An already restored native pool retains its saved counts.
            previous.Remove();
        }
        int count=GreaterMirrorImageRules.InitialCount(UnityEngine.Random.Range(1,5),Context?.Params.CasterLevel??0);
        Owner.Ensure<UnitPartMirrorImage>().Init(count,Buff);
    }

    public override void OnDeactivate() {
        if(!IsReapplying && Owner.Get<UnitPartMirrorImage>()?.Source==Buff)
            Owner.Remove<UnitPartMirrorImage>();
    }

    void ITickEachRound.OnNewRound() {
        var pool=Owner.Get<UnitPartMirrorImage>();
        if(pool?.Source!=Buff)return;
        int id=GreaterMirrorImageRules.NextImageId(Buff.RoundNumber,pool.MechanicsImages,pool.VisualImages);
        if(id==0)return;
        pool.MechanicsImages.Add(id);
        pool.VisualImages.Add(id);
        // Existing entries are loaded at FX initialization, so refresh native visuals only
        // after a successful addition. Native hit rules continue to use this same pool.
        Buff.ClearParticleEffect();
        Buff.TrySpawnParticleEffect();
    }
}

public sealed class QqyxDismissGreaterMirrorImage : ContextAction {
    public override string GetCaption()=>"Dismiss greater mirror image";
    public override void RunAction() {
        var source=Context?.MaybeCaster?.Get<UnitPartMirrorImage>()?.Source;
        if(source?.Blueprint.GetComponent<QqyxGreaterMirrorImagePool>()!=null)source.Remove();
    }
}

// Vanilla Init ignores a second source and AddMirrorImage.OnDeactivate unconditionally
// removes its part. Only intervene across this mod's ownership boundary: the new normal
// cast replaces Greater rather than leaving a dormant buff that later clears mirrors.
[HarmonyPatch(typeof(UnitPartMirrorImage),nameof(UnitPartMirrorImage.Init))]
internal static class GreaterMirrorImageNativeReplacement {
    static bool Prefix(UnitPartMirrorImage __instance,int imagesCount,Buff source) {
        var old=__instance.Source;
        if(old==null || source==null || old==source ||
           old.Blueprint.GetComponent<QqyxGreaterMirrorImagePool>()==null ||
           source.Blueprint.GetComponent<QqyxGreaterMirrorImagePool>()!=null)return true;
        var unit=source.Owner?.Unit;
        if(unit==null)return true;
        old.Remove();
        unit.Ensure<UnitPartMirrorImage>().Init(imagesCount,source);
        return false;
    }
}
#endif
