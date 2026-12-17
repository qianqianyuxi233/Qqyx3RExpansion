#if QQYX_3R_112
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Loot;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Bardic3R;

internal static class BardicCourageExtras {
    internal const string PerformancePrerequisite = "019ada4530c41274a885dfaa0fbf6218";
    internal const string InspireCouragePrerequisite = "acb4df34b25ca9043a6aba1a4c92bc69";
    internal const string BardSpellList = "25a5013493bdcf74bb2424532214d0c8";
    internal const string BadgeItem = "fa9d60c249714e35a74455a27ce8bf12";
    private const string HeartFeat = "fa9d60c249714e35a74455a27ce8bf10";
    private const string BadgeAbility = "fa9d60c249714e35a74455a27ce8bf13";
    internal const string BoostSpell = "fa9d60c249714e35a74455a27ce8bf14";
    private const string BoostBuffGuid = "fa9d60c249714e35a74455a27ce8bf15";
    private const string Woljif = "a8c181f20ae888b4aa7227c2903207e4";
    private static BlueprintFeature heart;
    internal static BlueprintBuff BoostBuff { get; private set; }
    internal static bool HasHeart(UnitEntityData caster) => heart != null && caster?.HasFact(heart)==true;
    private static bool ready;

    internal static void Configure() {
        if (ready) return;
        var heartName = PsionClass.L("Bard3R.Heart.Name","Song of the Heart","心之歌");
        var heartText = PsionClass.L("Bard3R.Heart.Desc",
            "When you begin Inspire Courage, Dragonfire Inspiration, Inspire Competence, Inspire Greatness, or Inspire Heroics, the performance's applicable bonuses increase by 1. Fascinate and Frightening Tune gain +1 to their saving throw DC. This feat does not cost additional performance rounds.",
            "激发勇气（含龙火鼓舞）、激发才能、激发卓越和激发英勇提供的相应加值提高 1。迷魂和魔王变奏的豁免 DC 提高 1。不额外消耗吟游演奏。");
        heart = FeatureConfigurator.New("QqyxSongOfTheHeart",HeartFeat).SkipAddToSelections()
            .SetDisplayName(heartName).SetDescription(heartText)
            .SetIcon(IconLoader.Load("Art2026/bard_song_of_heart.png")).SetGroups(FeatureGroup.Feat)
            .AddPrerequisiteCharacterLevel(3)
            .AddPrerequisiteFeature(BlueprintTool.GetRef<BlueprintFeatureReference>(PerformancePrerequisite))
            .AddPrerequisiteFeature(BlueprintTool.GetRef<BlueprintFeatureReference>(InspireCouragePrerequisite))
            .Configure();
        FeatPools.AddToBasicFeats(heart.ToReference<BlueprintFeatureReference>());

        var boostName = PsionClass.L("Bard3R.Boost.Name","Inspirational Boost","振奋鼓舞");
        var boostText = PsionClass.L("Bard3R.Boost.Desc",
            "Within 1 minute, the next Inspire Courage or Dragonfire Inspiration you begin grants an additional +1 to its normal bonuses. The increase lasts until that performance's effect ends.",
            "在接下来 1 分钟内，你下一次开始激发勇气（含龙火鼓舞）时，该演奏的加值提高 1，直到该次演奏的效果结束。");
        var boostIcon=IconLoader.Load("Art2026/bard_inspirational_boost.png");
        BoostBuff=BuffConfigurator.New("QqyxInspirationalBoostReady",BoostBuffGuid)
            .SetDisplayName(boostName).SetDescription(boostText).SetIcon(boostIcon)
            .SetStacking(StackingType.Replace).Configure();
        AbilityConfigurator.New("QqyxInspirationalBoost",BoostSpell)
            .SetDisplayName(boostName).SetDescription(boostText).SetIcon(boostIcon)
            .SetType(AbilityType.Spell).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Swift)
            .AddComponent(new SpellComponent { School=SpellSchool.Enchantment })
            .AddComponent(new SpellDescriptorComponent { Descriptor=SpellDescriptor.MindAffecting|SpellDescriptor.Sonic })
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[] {
                new ContextActionApplyBuff {
                    m_Buff=BoostBuff.ToReference<BlueprintBuffReference>(), IsFromSpell=true,
                    DurationValue=new ContextDurationValue {
                        Rate=DurationRate.Minutes, DiceType=DiceType.Zero, DiceCountValue=new ContextValue { Value=0 },
                        BonusValue=new ContextValue { Value=1 },
                    },
                },
            } } })
            .AddToSpellList(1,BlueprintTool.GetRef<BlueprintSpellListReference>(BardSpellList))
            .Configure();

        var badgeName=PsionClass.L("Bard3R.Badge.Name","Badge of Valor","勇气徽章");
        var badgeText=PsionClass.L("Bard3R.Badge.Desc",
            "Three times per rest, activate this badge as a swift action to increase the bonuses of your active Inspire Courage or Dragonfire Inspiration by 1. This applies only to that performance and does not stack with another activation.",
            "每次休息后可用 3 次。以迅捷动作激活，使你正在演奏的激发勇气（含龙火鼓舞）加值提高 1。只强化当前这次演奏，重复激活不会叠加。");
        var badgeIcon=IconLoader.Load("Art2026/bard_badge_valor.png");
        AbilityConfigurator.New("QqyxBadgeOfValorAbility",BadgeAbility)
            .SetDisplayName(badgeName).SetDescription(badgeText).SetIcon(badgeIcon)
            .SetType(AbilityType.Supernatural).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Swift).OnConfigure(bp=>bp.m_AutoUseIsForbidden=true)
            .AddComponent(new QqyxBadgeOfValorRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[] {
                new QqyxBadgeOfValorUse(),
            } } }).Configure();
        ItemEquipmentNeckConfigurator.New("QqyxBadgeOfValorItem",BadgeItem)
            .SetDisplayNameText(badgeName).SetDescriptionText(badgeText).SetIcon(IconLoader.Load("Items/badge_of_valor.png") ?? badgeIcon)
            .SetCost(1400).SetWeight(0f).SetCasterLevel(5).SetAbility(BadgeAbility)
            .SetSpendCharges(true).SetCharges(3).SetRestoreChargesOnRest(true)
            .AddComponent(new CustomItemAbilityActionType { name="$BadgeOfValor$Swift",m_ActionType=UnitCommand.CommandType.Swift })
            .Configure();
        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(Woljif))
            .AddComponent(new LootItemsPackFixed {
                name="$Vendor$Woljif$BadgeOfValor",
                m_Item=new LootItem { m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(BadgeItem) },
                m_Count=1,
            }).Configure();
        ready=true;
    }
}

public sealed class QqyxBadgeOfValorRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var caster=ability?.Caster?.Unit;
        var equipped=caster?.Body?.Neck?.MaybeItem;
        // Some item-generated UI ability previews omit the source item; the
        // equipped neck item still proves that the caster owns this activation.
        return equipped?.Blueprint?.AssetGuid.ToString()==BardicCourageExtras.BadgeItem &&
            (ability.SourceItem==null || ReferenceEquals(ability.SourceItem,equipped)) &&
            ThreeRBardic.CanStrengthenCourage(caster);
    }
    public string GetAbilityRestrictionUIText()=>PsionClass.Text(
        "You must be performing an Inspire Courage or Dragonfire Inspiration not yet enhanced by this badge.",
        "你必须正在演奏尚未受勇气徽章强化的激发勇气或龙火鼓舞。");
}
public sealed class QqyxBadgeOfValorUse : ContextAction {
    public override string GetCaption()=>"Strengthen the current Inspire Courage instance";
    public override void RunAction()=>ThreeRBardic.StrengthenCourage(Context?.MaybeCaster);
}
#endif