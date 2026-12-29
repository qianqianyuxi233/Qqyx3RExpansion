#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Qqyx3RExpansion.Reactions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL10LegendaryDispel {
    internal const string Id="legendary-dispel-psionics";
    private const string Prefix="34a8c489fa5645d39fc924e2276d";
    internal const string Blueprint=Prefix+"1004", TargetGuid=Prefix+"1041",
        AreaGuid=Prefix+"1042", CounterGuid=Prefix+"1043", FreeCounterGuid=Prefix+"1044";
    internal const int UnlimitedNativeCasterLevel=int.MaxValue;
    internal const string NameEn="Legendary Dispel Psionics", NameZh="传奇解除灵能";
    private const string En="Psychokinesis. At medium range, attempt to dispel every eligible spell or power on one creature or across a 20-foot radius as a standard action. When an enemy within range begins casting, you may use this power as an immediate action to try to counter it. The check is d20 + your full ML + 2 per extra PP, against 11 + the effect's caster level. Neither the ML contribution nor the augmentation bonus is capped. The total cost is still limited by your normal per-manifestation PP budget.";
    private const string Zh="心灵转化系。中距，以标准动作尝试解除一个生物身上或半径 20 英尺范围内所有可解除的法术和异能。范围内敌人开始施法时，可直接用直觉动作展现本异能反制，无需其他法术或道具。检定为 d20＋完整显能者等级＋每额外投入 1 PP 加 2，DC 为 11＋效果的施法者等级。显能者等级贡献与增幅加值均不封顶；总消耗仍受单次显能的 PP 上限限制。";

    internal static bool AcceptsExtra(int extra)=>extra>=0;
    internal static int CheckBonus(int ml,int extra)=>ml+2*extra;
    internal static int RangeFeet(int ml)=>100+10*ml;
    internal static bool IsCounter(AbilityData a)=>a?.Blueprint?.AssetGuid.ToString() is CounterGuid or FreeCounterGuid;
    internal static bool IsFreeCounter(AbilityData a)=>a?.Blueprint?.AssetGuid.ToString()==FreeCounterGuid;

    internal static void Configure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,PsionL10.BaseCost,false,false,
            (int extra,out PsionicEffect effect)=>{
                effect=new PsionicEffect(0,0,0,0,Id);
                return AcceptsExtra(extra);
            }));
        var icon=IconLoader.Load("Psionics/icon_legendary_dispel_psionics.png")
            ?? PsionPowers.RequireIcon("icon_dispel_psionics.png");
        var parent=Ref(Blueprint);
        Ability("",Blueprint,NameEn,NameZh).AddComponent(new AbilityVariants {
            m_Variants=Main.ExpandedPsionicsEnabled ? new[]{Ref(TargetGuid),Ref(AreaGuid),Ref(CounterGuid),Ref(FreeCounterGuid)} : new[]{Ref(TargetGuid),Ref(AreaGuid),Ref(CounterGuid)},
        }).Configure();
        Ability(".Target",TargetGuid,NameEn+": Target",NameZh+"：目标")
            .SetCanTargetSelf(true).SetCanTargetFriends(true).SetCanTargetEnemies(true)
            .OnConfigure(bp=>bp.m_Parent=parent)
            .AddComponent(PsionL4Attack.Run(new PsionL3DispelAction())).Configure();
        Ability(".Area",AreaGuid,NameEn+": Area",NameZh+"：区域")
            .SetCanTargetPoint(true).OnConfigure(bp=>bp.m_Parent=parent)
            .AddComponent(new PsionL3DispelRadius())
            .AddComponent(PsionL4Attack.Run(new PsionL3DispelAction { Area=true })).Configure();
        Ability(".Counter",CounterGuid,NameEn+": Counter",NameZh+"：反制",UnitCommand.CommandType.Swift)
            .SetCanTargetEnemies(true)
            .OnConfigure(bp=>bp.m_Parent=parent)
            .AddComponent(new QqyxCounterspellOnly())
            .AddComponent(new QqyxIndependentCounterTrigger())
            .AddComponent(new LegendaryCounterVariantGate())
            .AddComponent(new ReactionAbilityProfile {
                FixedTriggers=true,SupportedTriggers=ReactionTrigger.EnemySpell,
                Budget=ReactionActionBudget.Invoke,UsesSwiftDebt=true,
                FixedTriggerText=PsionClass.L("LegendaryDispel.Trigger","An enemy starts casting within range.",
                    "范围内敌人即将施法。"),
            }).Configure();

        // Stable blueprint exists even when the house rule is OFF, so an old ON save
        // can deserialize references safely. Only the ON parent exposes this variant.
        Ability(".FreeCounter",FreeCounterGuid,NameEn+": Free counter (once/round)",NameZh+"：免费反制（每轮一次）",UnitCommand.CommandType.Free)
            .SetCanTargetEnemies(true).OnConfigure(bp=>bp.m_Parent=parent)
            .AddComponent(new QqyxCounterspellOnly())
            .AddComponent(new QqyxIndependentCounterTrigger())
            .AddComponent(new LegendaryCounterVariantGate { Free=true })
            .AddComponent(new ReactionAbilityProfile {
                FixedTriggers=true,SupportedTriggers=ReactionTrigger.EnemySpell,
                Budget=ReactionActionBudget.Invoke,UsesSwiftDebt=false,
                FixedTriggerText=PsionClass.L("LegendaryDispel.FreeTrigger","First paid counter this natural combat round.","本自然战斗轮首次实际付费反制。"),
            }).Configure();
        AbilityConfigurator Ability(string key,string guid,string nameEn,string nameZh,
            UnitCommand.CommandType action=UnitCommand.CommandType.Standard)=>
            PsionL4Attack.Ability(Id+key,guid,nameEn,nameZh,
                Main.ExpandedPsionicsEnabled?En+" Once per natural combat round, the first paid counter attempt is a free action with no immediate-action debt; further attempts follow the normal immediate-action rules.":En,
                Main.ExpandedPsionicsEnabled?Zh+" 每自然战斗轮首次实际付费反制可使用自由动作，不占用下轮迅捷动作；之后仍按直觉动作规则反制。":Zh,NewResourceArt.For(guid,icon),AbilityRange.Medium,false,action)
                .AddComponent(PsionL4Attack.Mark(Id));
    }

    private static BlueprintAbilityReference Ref(string id)=>BlueprintTool.GetRef<BlueprintAbilityReference>(id);

    internal static bool ValidTarget(ManifestPlan plan,UnitEntityData caster,TargetWrapper target) {
        if(caster==null || target==null)return false;
        if(target.IsUnit)return target.Unit is { IsInGame:true } unit&&!unit.State.IsDead;
        return !float.IsNaN(target.Point.sqrMagnitude) && !float.IsInfinity(target.Point.sqrMagnitude);
    }
}
#endif

