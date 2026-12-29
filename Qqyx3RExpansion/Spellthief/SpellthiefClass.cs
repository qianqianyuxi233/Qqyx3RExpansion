using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.Configurators.Classes.Spells;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Spells;
using BlueprintCore.Blueprints.Configurators.Root;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UI.MVVM._VM.ServiceWindows.Spellbook.Characteristics;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;
using QqyxCore.Reactions;
using UnityEngine;

namespace Qqyx3RExpansion.Spellthief;

/// <summary>UC Spellthief: native class, native PF delayed caster level, 3.5 spells known/per-day tables and class abilities.</summary>
internal static class SpellthiefClass {
    // Stable, never regenerate when renaming localized content.
    internal const string ClassGuid="95d7dc0ff2ca4b0397e5a8d4d80207a1";
    internal const string SpellbookGuid="95d7dc0ff2ca4b0397e5a8d4d80207a2";
    internal const string SpellListGuid="95d7dc0ff2ca4b0397e5a8d4d80207a3";
    private const string RogueGuid="299aa766dee3cbf4790da4efb8c72484";
    private const string WizardListGuid="ba0401fdeb4062f40a7aa95b6f07fe89";
    private const string BABMedium="4c936de4249b61e419a3fb775b9f2581";
    private const string SaveHigh="ff4662bde9e75f145853417313842751";
    private const string SaveLow="dc0c7c1aba755c54f96c089cdf7d14a3";
    internal static BlueprintCharacterClass Class {get;private set;}
    internal static BlueprintSpellbook Spellbook {get;private set;}
    internal static BlueprintAbility TouchDispelAbility {get;private set;}
    internal static BlueprintAbility VoluntaryTouchAbility {get;private set;}
    internal static BlueprintAbility CounterTheftAbility {get;private set;}
    internal static BlueprintAbility DetectMagicAbility {get;private set;}
    internal static BlueprintAbility ArcaneSightAbility {get;private set;}
    internal static readonly Dictionary<string,string> FeatureIds=new(StringComparer.Ordinal);
    private static readonly Dictionary<int,BlueprintFeature> Primary=new();
    internal static BlueprintFeature FeatureFor(int level)=>Primary.TryGetValue(level,out var f)?f:null;
    internal static int Level(UnitEntityData unit)=>Class==null||unit==null?0:unit.Progression.GetClassLevel(Class);
    internal static int MagicGraceBonus(int level)=>level>=20?3:level>=11?2:level>=2?1:0;
    internal static string Id(string key) {
        using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("qqyx-uc-spellthief:1:"+key)),0,16).Replace("-","").ToLowerInvariant();
    }
    private static Sprite Icon=>BlueprintTool.Get<BlueprintFeature>(FeatureRefs.SneakAttack.ToString()).Icon;
    private static Kingmaker.Localization.LocalizedString L(string key,string en,string zh)=>PsionClass.L("Spellthief.Class."+key,en,zh);
    private const string DescEn="Spellthieves wrest spells, magical effects and special abilities from their enemies through sneak attacks, then turn stolen powers against them. Starting at 4th level, a spellthief casts a limited selection of arcane spells spontaneously using Charisma. Their base caster level is their spellthief level minus three; prestige advancement of this spellbook counts normally. Light armor does not cause arcane spell failure for these spells.";
    private const string DescZh="盗法者以偷袭夺取敌人的法术、魔法效果和特殊能力，再将这些力量用于自己。自4级起，盗法者以魅力自发施展少量奥术，基础施法者等级等于盗法者等级减三，推进本法术书的进阶等级照常计入。穿着轻甲施展本职业奥术时不会受到盔甲施法失败率影响。";
    // Rows are actual class levels 0–20, with explicit -1 for unavailable spell tiers and 0 for bonus-only slots.
    internal static readonly int[][] Daily={
        Array.Empty<int>(),Array.Empty<int>(),Array.Empty<int>(),Array.Empty<int>(),
        new[]{-1,0},new[]{-1,0},new[]{-1,1},new[]{-1,1},new[]{-1,1,0},new[]{-1,1,0},
        new[]{-1,1,1},new[]{-1,1,1,0},new[]{-1,1,1,1},new[]{-1,1,1,1},new[]{-1,2,1,1,0},
        new[]{-1,2,1,1,1},new[]{-1,2,2,1,1},new[]{-1,2,2,2,1},new[]{-1,3,2,2,1},new[]{-1,3,3,3,2},new[]{-1,3,3,3,3}
    };
    internal static readonly int[][] Known={
        Array.Empty<int>(),Array.Empty<int>(),Array.Empty<int>(),Array.Empty<int>(),
        new[]{0,2},new[]{0,2},new[]{0,3},new[]{0,3},new[]{0,4,2},new[]{0,4,2},
        new[]{0,4,3},new[]{0,4,3,2},new[]{0,4,4,3},new[]{0,4,4,3},new[]{0,4,4,4,2},
        new[]{0,4,4,4,3},new[]{0,4,4,4,3},new[]{0,5,4,4,4},new[]{0,5,5,4,4},new[]{0,5,5,5,4},new[]{0,5,5,5,5}
    };
    internal static void Configure(){
        if(Class!=null)return;
        var list=ConfigureSpellList();
        var daily=CreateTable("Daily",Daily);var known=CreateTable("Known",Known);
        Spellbook=SpellbookConfigurator.New("QqyxSpellthiefSpellbook",SpellbookGuid)
            .SetName(L("Name","UC Spellthief","UC盗法者"))
            .SetSpellsPerDay(daily).SetSpellsKnown(known).SetSpellList(list).SetCharacterClass(ClassGuid)
            .SetCastingAttribute(StatType.Charisma).SetAllSpellsKnown(false).SetSpontaneous(true)
            .SetIsArcane(true).SetCantripsType(CantripsType.Cantrips)
            .OnConfigure(b=>{b.CanCopyScrolls=false;b.SpellsPerLevel=0;b.CasterLevelModifier=-3;}).Configure();
        var prof=Make("proficiencies","Spellthief proficiencies","武器与护甲熟练","Proficient with simple weapons and light armor, but not shields.","熟练所有简易武器与轻甲，不擅长盾牌。",f=>f.AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{FeatureRefs.SimpleWeaponProficiency.ToString(),FeatureRefs.LightArmorProficiency.ToString()}));
        var sneak=BlueprintTool.Get<BlueprintFeature>(FeatureRefs.SneakAttack.ToString());
        var traps=Make("trapfinding","Trapfinding","寻陷阱","Add half your Spellthief level (minimum 1) to Perception checks.","察觉检定获得等于盗法者等级一半（至少1）的加值。",f=>f.AddComponent(new ContextRankConfig {name="$Spellthief$TrapRank",m_Type=AbilityRankType.Default,m_BaseValueType=ContextRankBaseValueType.ClassLevel,m_Progression=ContextRankProgression.Div2,m_UseMin=true,m_Min=1,m_Class=new[]{BlueprintTool.GetRef<BlueprintCharacterClassReference>(ClassGuid)}}).AddComponent(new AddContextStatBonus {name="$Spellthief$Trap",Stat=StatType.SkillPerception,Descriptor=ModifierDescriptor.None,Value=new ContextValue{ValueType=ContextValueType.Rank,ValueRank=AbilityRankType.Default}}).OnConfigure(b=>b.ReapplyOnLevelUp=true));
        VoluntaryTouchAbility=Ability("VoluntaryTheft","Voluntary transfer","自愿移交","Touch a willing ally you directly control as a standard action, using your selected first theft method. Normal theft restrictions apply. Basic trait theft requires a successful sneak attack.","以标准动作接触一名由你控制的自愿盟友，按照第一手手法取得其一项能力，仍受正常盗取限制。盗取基础能力需要成功偷袭。",AbilityRange.Touch,UnitCommand.CommandType.Standard,false,true,false,new SpellthiefVoluntaryTheft());
        var steal=Make("spell1","Steal spell (1st)","盗取法术（一环）","When you land a sneak attack, sacrifice 1d6 of sneak attack damage to steal a spell from your target. You can cast the stolen spell once within 1 hour, using its original caster level and save DC. Your total stored spell levels cannot exceed your Spellthief level; cantrips occupy half a spell level. Choose your theft methods in the Spellthief panel.","成功偷袭时，可放弃1d6偷袭伤害以盗取目标的一道法术。你可以在1小时内施展该法术一次，沿用其原本的施法者等级和豁免DC。储存的法术总环阶不能超过盗法者等级，0环法术占用半环。可在盗法面板选择盗取手法。",f=>f.AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{VoluntaryTouchAbility}));
        var magicGrace=Make("grace1","Spellgrace +1","魔法庇佑 +1","Gain a +1 competence bonus on saving throws against spells; increases to +2 at 11 and +3 at 20.","对抗法术的豁免获得+1能力加值；11级提升至+2，20级提升至+3。",f=>f.AddComponent(new SpellthiefClassMagicGrace()));
        /* Legacy saved feature/ability/resource IDs: register, but no longer grant on level-up. */ Inspection("detect","Detect magic","侦测魔法",false,60,UnitCommand.CommandType.Standard,out var detectAbility);DetectMagicAbility=detectAbility;
        var effect=Make("effect","Steal spell effect","盗取法术效果","Sacrifice 1d6 of sneak attack damage to steal a transferable spell or spell-like effect. Its caster level cannot exceed your Spellthief level plus your Charisma modifier. A timed effect lasts no longer than its remaining duration or 1 minute per Spellthief level, whichever is shorter; a permanent effect can be stolen permanently.","成功偷袭时，可放弃1d6偷袭伤害以盗取目标身上可转移的法术或类法术效果。其施法者等级不得超过盗法者等级与魅力调整值之和。限时效果至多持续每盗法者等级1分钟，且不超过原剩余持续时间；永久效果可被永久盗取。");
        var resist=Make("resist10","Steal energy resistance 10","盗取元素抗力 10","Sacrifice 1d6 of sneak attack damage to steal up to 10 points of the target’s chosen energy resistance for 1 minute. The limit increases to 20 at 11th level and 30 at 19th level. An immune target can grant resistance up to this limit, but you do not gain immunity.","成功偷袭时，可放弃1d6偷袭伤害以盗取目标指定元素至多10点抗力，持续1分钟。11级上限提高至20点，19级提高至30点。若目标免疫该元素，仍可获得上限数值的抗力，但不会获得免疫。");
        var casting=Make("casting","Arcane spellcasting","奥术施法","Cast known 1st–4th-level arcane spells spontaneously using Charisma. Your base caster level is your spellthief level minus three; prestige advancement of this spellbook counts normally. Light armor does not cause arcane spell failure for these spells. You may also spend a stolen spell to cast a known Spellthief spell of the same or a lower level.","以魅力自发施展已知的一至四环奥术。基础施法者等级等于盗法者等级减三，推进本法术书的进阶等级照常计入。轻甲不会使这些法术受到盔甲施法失败率影响。你还可以消耗盗得的法术，改为施展同环或较低环的本职业已知法术。");
        var sla=Make("sla","Steal spell-like ability","盗取类法术","Sacrifice 1d6 of sneak attack damage to steal a spell-like ability whose spell level is at most one third of your Spellthief level (rounded down). An active ability may be used once within 1 minute; a transferable permanent effect can be stolen permanently.","成功偷袭时，可放弃1d6偷袭伤害以盗取目标的一项类法术，其环阶不得超过盗法者等级的三分之一（向下取整）。主动能力可在1分钟内施展一次；可转移的永久效果可以永久盗取。");
        var absorption=Make("absorb","Absorb spell","法术吸取","After succeeding on a saving throw against a spell targeting only you, you may attempt a check of 1d20 + Spellthief level against DC 10 + the spell’s caster level. On success, absorb a use of the spell, subject to normal spell theft level and capacity limits. This can be toggled in the Spellthief panel.","成功通过仅以你为目标的法术豁免后，可以进行1d20＋盗法者等级对抗DC 10＋该法术施法者等级的检定。成功则吸取该法术一次施展机会，仍受正常盗取环阶及储法容量限制。在盗法面板可以关闭或开启自动法术吸取。");
        var doubleTheft=Make("double","Multiple theft","多重盗取","Once per round, if you have enough sneak attack dice, you can use two different theft methods on the same successful sneak attack.","每轮一次，偷袭骰充足时，可在一次成功偷袭中发动两种不同的盗取手法。");
        var arcane=Inspection("arcane","Arcane sight","奥法视觉",true,120,UnitCommand.CommandType.Swift,out var arcaneAbility);ArcaneSightAbility=arcaneAbility;
        var flexible=Make("flexible","Flexible use","灵活运用","On the same round as a successful theft, you may cast a stolen standard-action ability as a swift action.","成功盗取的当轮，可以迅捷动作施展原本需要标准动作的盗得能力。");
        TouchDispelAbility=Ability("TouchDispel","Steal magical effect","盗取魔法效应","Touch a creature bearing a magical effect and roll 1d20 + Spellthief level against DC 10 + its caster level. Success ends that effect and grants a casting subject to normal theft limits.","以标准动作接触受持续魔法影响的目标，进行1d20＋盗法者等级对抗DC 10＋施法者等级的检定。成功则终止该魔法效应，并取得一次施展机会，受正常盗取环阶及储法容量限制。",AbilityRange.Touch,UnitCommand.CommandType.Standard,true,true,false,new SpellthiefTouchTheft());
        var magicEffect=Make("magic-effect","Steal magical effect","盗取魔法效应", "Touch a creature as a standard action and attempt to end a magical effect and steal one casting.","以标准动作接触目标，尝试终止持续魔法并夺得一次施展机会。",f=>f.AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{TouchDispelAbility}));
        var grace2=Make("grace2","Spellgrace +2","魔法庇佑 +2","Spellgrace's bonus increases to +2.","对抗法术的豁免能力加值提高至+2。");
        var resist20=Make("resist20","Steal energy resistance 20","盗取元素抗力 20","Your stolen energy resistance increases to 20 points.","夺取的元素抗力提高至20点。");
        var basic=Make("basic","Steal basic trait","盗取基础能力","Sacrifice 2d6 sneak attack damage to steal 2 BAB, 2 points of one ability score, or 2 points on all three saves for 1 minute. Only one such theft can remain active.","成功偷袭时，可放弃2d6偷袭伤害以盗取目标2点基本攻击加值、某项属性2点，或强韧、反射及意志豁免各2点，持续1分钟。再次盗取基础能力时，之前的效果结束。");
        var supernatural=Make("supernatural","Steal supernatural ability","盗取超自然能力","Sacrifice 2d6 of sneak attack damage to steal one supernatural ability. An active ability may be used once within 1 minute; a transferable permanent effect may be stolen permanently.","成功偷袭时，可放弃2d6偷袭伤害以盗取目标的一项超自然能力。主动能力可在1分钟内施展一次；可转移的永久效果可以永久盗取。");
        var counterProfile=ReactionApi.Immediate(ReactionTrigger.EnemySpell);counterProfile.RequiresSpellbook=false;
        CounterTheftAbility=Ability("Counter","Spell interception","夺法截断","When an enemy within 60 feet casts a spell, make an immediate-action check (1d20 + class level vs. 10 + caster level). Success counters the spell and steals one use, within the normal level and capacity limits.","60尺内敌人施法时，以直觉动作进行1d20+盗法者等级对抗10+施法者等级的检定；成功反制并取得一次施展机会，遵守环阶与容量限制。",AbilityRange.Personal,UnitCommand.CommandType.Swift,false,false,true,new SpellthiefCounterEffect(),counterProfile);
        var counter=Make("counter","Spell interception","夺法截断","React to an enemy's spell within 60 feet; success counters the cast and steals a use if the spell is eligible and capacity permits.","60尺内敌人施法时，可以直觉动作尝试反制并盗取其法术，受正常盗取环阶及储法容量限制。",f=>f.AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{CounterTheftAbility}));
        var sr=Make("sr","Steal spell resistance","盗取法术抗力","Sacrifice 3d6 of sneak attack damage to steal spell resistance for a number of rounds equal to your Charisma modifier (minimum 1). The target loses 5 points of spell resistance; you gain an amount of resistance no greater than your Spellthief level + 5, up to 25 and no higher than the target’s resistance.","成功偷袭时，可放弃3d6偷袭伤害以盗取法术抗力，持续等于魅力调整值的轮数（至少1轮）。目标失去5点法术抗力；你获得不超过其原有法术抗力、盗法者等级＋5且最高25点的法术抗力。");
        var resist30=Make("resist30","Steal energy resistance 30","盗取元素抗力 30","Your stolen energy resistance increases to 30 points.","夺取的元素抗力提高至30点。");
        var grace3=Make("grace3","Spellgrace +3","魔法庇佑 +3","Spellgrace's bonus increases to +3.","对抗法术的豁免能力加值提高至+3。");
        var immediate=Make("immediate","Immediate stolen casting","直觉释法","You may cast a stolen spell or ability as an immediate action.","你可以用直觉动作施展盗得的法术或能力。");
        BlueprintFeature Tier(int ring)=>Make("spell"+ring,"Steal spell ("+ring+")","盗取法术（"+"一二三四五六七八九"[ring-1]+"环）","You can now steal spells up to level "+ring+".","现在可盗取最高"+ring+"环的法术。");
        var tier2=Tier(2);var tier3=Tier(3);var tier4=Tier(4);var tier5=Tier(5);var tier6=Tier(6);var tier7=Tier(7);var tier8=Tier(8);var tier9=Tier(9);
        var progression=ProgressionConfigurator.New("QqyxSpellthiefProgression",Id("progression")).SetClasses(ClassGuid)
            .AddToLevelEntry(1,prof,sneak,traps,steal).AddToLevelEntry(2,magicGrace,effect).AddToLevelEntry(3,resist)
            .AddToLevelEntry(4,tier2,casting).AddToLevelEntry(5,sneak,sla).AddToLevelEntry(6,tier3).AddToLevelEntry(7,absorption)
            .AddToLevelEntry(8,tier4,doubleTheft).AddToLevelEntry(9,sneak,arcane,flexible).AddToLevelEntry(10,tier5,magicEffect)
            .AddToLevelEntry(11,grace2,resist20,basic).AddToLevelEntry(12,tier6,supernatural).AddToLevelEntry(13,sneak,counter)
            .AddToLevelEntry(14,tier7).AddToLevelEntry(15,sr).AddToLevelEntry(16,tier8).AddToLevelEntry(17,sneak)
            .AddToLevelEntry(18,tier9).AddToLevelEntry(19,resist30).AddToLevelEntry(20,grace3,immediate)
            .SetIsClassFeature(true).SetRanks(1).SetDisplayName("").SetDescription(L("Description",DescEn,DescZh)).Configure();
        var prim=new[]{steal,effect,resist,tier2,sla,tier3,absorption,doubleTheft,flexible,magicEffect,basic,supernatural,counter,tier7,sr,tier8,sneak,tier9,resist30,immediate};
        for(int i=0;i<prim.Length;i++)Primary[i+1]=prim[i];
        Class=CharacterClassConfigurator.New("QqyxSpellthief",ClassGuid)
            .SetLocalizedName(L("Name","UC Spellthief","UC盗法者")).SetLocalizedDescription(L("Description",DescEn,DescZh)).SetLocalizedDescriptionShort(L("Short",DescEn,DescZh))
            .SetSkillPoints(4).SetHitDie(DiceType.D6).SetPrestigeClass(false).SetBaseAttackBonus(BABMedium)
            .SetFortitudeSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(SaveLow)).SetReflexSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(SaveLow)).SetWillSave(BlueprintTool.GetRef<BlueprintStatProgressionReference>(SaveHigh))
            .SetProgression(progression).SetClassSkills(new[]{StatType.SkillAthletics,StatType.SkillMobility,StatType.SkillThievery,StatType.SkillStealth,StatType.SkillKnowledgeArcana,StatType.SkillKnowledgeWorld,StatType.SkillPerception,StatType.SkillPersuasion,StatType.SkillUseMagicDevice})
            .SetRecommendedAttributes(StatType.Dexterity,StatType.Charisma,StatType.Intelligence).SetDifficulty(3).SetStartingGold(125)
            .AddComponent(new PrerequisiteIsPet {name="$Spellthief$NotPet",Not=true,HideInUI=true})
            .OnConfigure(b=>{b.m_Spellbook=Spellbook.ToReference<BlueprintSpellbookReference>();b.IsArcaneCaster=true;b.IsDivineCaster=false;
                var rogue=BlueprintTool.Get<BlueprintCharacterClass>(RogueGuid);b.MaleEquipmentEntities=rogue.MaleEquipmentEntities;b.FemaleEquipmentEntities=rogue.FemaleEquipmentEntities;b.PrimaryColor=rogue.PrimaryColor;b.SecondaryColor=rogue.SecondaryColor;b.m_Icon=NewResourceArt.For(ClassGuid,Icon);b.m_DefaultBuild=null;/* no borrowed rogue auto-level. */ b.m_StartingItems=rogue.m_StartingItems.Select(r=>r.Get()?.AssetGuid.ToString()=="08c7987d7320d1645a4a1f005ab2dfcb"?BlueprintTool.GetRef<BlueprintItemReference>("4abc27631e2894f4b8b70270e31694f1"):r).ToArray();})
            .Configure();
        RootConfigurator.For(RootRefs.BlueprintRoot).ModifyProgression(root=>{if(!root.m_CharacterClasses.Any(r=>r.Get()==Class))root.m_CharacterClasses=root.m_CharacterClasses.Concat(new[]{Class.ToReference<BlueprintCharacterClassReference>()}).ToArray();}).Configure();
        Main.Log?.Log("[Spellthief] class/20 progression levels/arcane spellbook registered; source spells="+list.SpellsByLevel.Sum(r=>r.SpellsRefs.Count));
    }
    private static BlueprintFeature Make(string key,string en,string zh,string descEn,string descZh,Action<FeatureConfigurator> edit=null){
        var guid=Id("feature:"+key);FeatureIds[key]=guid;
        var c=FeatureConfigurator.New("QqyxSpellthief_"+key.Replace('-','_'),guid).SetDisplayName(L(key+".Name",en,zh)).SetDescription(L(key+".Desc",descEn,descZh)).SetIcon(NewResourceArt.For(guid,Icon)).SetIsClassFeature(true);
        edit?.Invoke(c);return c.Configure();
    }
    private static BlueprintAbility Ability(string key,string en,string zh,string de,string dz,AbilityRange range,UnitCommand.CommandType command,bool enemy,bool friend,bool self,AbilityApplyEffect effect,ReactionAbilityProfile profile=null){
        var c=AbilityConfigurator.New("QqyxSpellthief_"+key,Id("ability:"+key)).SetDisplayName(L(key+".Name",en,zh)).SetDescription(L(key+".Desc",de,dz)).SetIcon(NewResourceArt.For(Id("ability:"+key),Icon)).SetType(AbilityType.Supernatural).SetRange(range).SetActionType(command).SetCanTargetEnemies(enemy).SetCanTargetFriends(friend).SetCanTargetSelf(self).SetCanTargetPoint(false).AddComponent(effect).OnConfigure(b=>b.m_AutoUseIsForbidden=true);
        if(profile!=null)c.AddComponent(profile);return c.Configure();
    }
    private static BlueprintFeature Inspection(string key,string en,string zh,bool detailed,int feet,UnitCommand.CommandType action,out BlueprintAbility ability){
        var resource=AbilityResourceConfigurator.New("QqyxSpellthief_"+key+"_Resource",Id("resource:"+key)).SetMaxAmount(ResourceAmountBuilder.New(0).IncreaseByStat(StatType.Charisma)).OnConfigure(r=>r.m_Min=1).Configure();
        var enDesc="Inspect active, visible magical effects on a creature within "+feet+" feet. "+(detailed?"Also reveals their caster levels when available. ":"")+"Daily uses equal your Charisma modifier (minimum 1).";
        var zhDesc="侦测"+feet+"尺内一个生物身上正在生效的可见魔法效果。"+(detailed?"并辨识能够辨认的施法者等级。":"")+"每日使用次数等于魅力调整值（至少1）。";
        ability=AbilityConfigurator.New("QqyxSpellthief_"+key+"_Ability",Id("ability:"+key)).SetDisplayName(L(key+".Name",en,zh)).SetDescription(L(key+".Desc",enDesc,zhDesc)).SetIcon(NewResourceArt.For(Id("ability:"+key),Icon))
            .SetType(AbilityType.SpellLike).SetRange(AbilityRange.Custom).SetCustomRange(feet.Feet()).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true).SetCanTargetPoint(false).SetActionType(action)
            .AddAbilityResourceLogic(requiredResource:resource,isSpendResource:true,amount:1).AddComponent(new SpellthiefClassInspectMagic{Detailed=detailed}).OnConfigure(b=>b.m_AutoUseIsForbidden=true).Configure();
        var a=ability;return Make(key,en,zh,enDesc,zhDesc,f=>f.AddFacts(new List<Blueprint<BlueprintUnitFactReference>>{a}).AddAbilityResources(resource:resource,restoreAmount:true));
    }
    private static BlueprintSpellsTable CreateTable(string name,int[][] table){
        // Spellbook.BaseLevel is class advancement minus three. Row 1 = class 4; explicit row 0 has no spells.
        var rows=new List<SpellsLevelEntry>();for(int index=0;index<=37;index++)rows.Add(new SpellsLevelEntry{Count=index==0?Array.Empty<int>():table[Math.Min(index+3,20)].ToArray()});
        return SpellsTableConfigurator.New("QqyxSpellthief_"+name,Id("table:"+name)).SetLevels(rows.ToArray()).Configure();
    }
    private static BlueprintSpellList ConfigureSpellList(){
        var source=BlueprintTool.Get<BlueprintSpellList>(WizardListGuid);
        var schools=new HashSet<SpellSchool>{SpellSchool.Abjuration,SpellSchool.Divination,SpellSchool.Enchantment,SpellSchool.Illusion,SpellSchool.Transmutation};
        var levels=Enumerable.Range(0,5).Select(x=>new SpellLevelList(x)).ToArray();
        foreach(var row in source.SpellsByLevel.Where(r=>r.SpellLevel>=1&&r.SpellLevel<=4)){
            var seen=new HashSet<BlueprintGuid>();foreach(var reference in row.SpellsRefs){var spell=reference?.Get();if(spell!=null&&spell.Type==AbilityType.Spell&&schools.Contains(spell.School)&&seen.Add(spell.AssetGuid))levels[row.SpellLevel].SpellsRefs.Add(spell.ToReference<BlueprintAbilityReference>());}
        }
        return SpellListConfigurator.New("QqyxSpellthief_SpellList",SpellListGuid).OnConfigure(b=>b.SpellsByLevel=levels).Configure();
    }
}

[TypeId("ea38d47cbe604482bd5765ac3ed017bf")]
public sealed class SpellthiefClassMagicGrace : UnitFactComponentDelegate,IInitiatorRulebookHandler<RuleSavingThrow> {
    public void OnEventAboutToTrigger(RuleSavingThrow evt){
        if((evt.Reason?.Ability?.Blueprint??evt.Reason?.Context?.SourceAbility)?.Type!=AbilityType.Spell)return;
        var bonus=SpellthiefClass.MagicGraceBonus(SpellthiefClass.Level(Owner));if(bonus>0)evt.AddModifier(bonus,Fact,ModifierDescriptor.Competence);
    }
    public void OnEventDidTrigger(RuleSavingThrow evt){}
}

[TypeId("ea38d47cbe604482bd5765ac3ed017be")]
public sealed class SpellthiefClassInspectMagic : AbilityApplyEffect {
    public bool Detailed;
    public override void Apply(AbilityExecutionContext context,TargetWrapper target){
        var caster=context.MaybeCaster;var unit=target?.Unit;if(caster==null||unit==null)return;
        var effects=unit.Buffs.RawFacts.Where(b=>b.Active&&!b.IsSuppressed&&!b.Hidden&&!b.HiddenInInspector&&b.Context?.SourceAbility?.Type is AbilityType.Spell or AbilityType.SpellLike)
            .Select(b=>b.Blueprint.Name+(Detailed?SpellthiefPanel.L(" (caster level "+(b.Context?.Params?.CasterLevel.ToString()??"unknown")+")","（施法者等级"+(b.Context?.Params?.CasterLevel.ToString()??"未知")+"）"):"")).Distinct().ToArray();
        SpellthiefRuntime.Report(caster,unit.CharacterName+SpellthiefPanel.L(": ","：")+(effects.Length==0?SpellthiefPanel.L("No visible active magical effects.","没有正在生效的可见魔法效果。"):string.Join(SpellthiefPanel.L("; ","；"),effects.Take(12))+(effects.Length>12?SpellthiefPanel.L($"; and {effects.Length-12} more",$"；另外还有{effects.Length-12}项"):"")));
    }
}

[HarmonyPatch(typeof(RuleCalculateArcaneSpellFailureChance),nameof(RuleCalculateArcaneSpellFailureChance.OnTrigger))]
internal static class SpellthiefClassLightArmor {
    [HarmonyPrefix] private static void Prefix(RuleCalculateArcaneSpellFailureChance __instance){
        var uiBook=SpellthiefClassSpellbookUi.CurrentBook;
        var book=Rulebook.CurrentContext?.PreviousEvent is RuleCastSpell cast?cast.Spell?.Spellbook:(ReferenceEquals(uiBook?.Owner?.Unit,__instance.Initiator)?uiBook:null);
        if(book?.Blueprint.AssetGuid.ToString()!=SpellthiefClass.SpellbookGuid)return;
        if(__instance.Armor?.Blueprint?.Type?.ProficiencyGroup==ArmorProficiencyGroup.Light)__instance.IgnoreArmor=true;
    }
}




// Tracks the active book solely for the light-armor failure preview. CL is fully native.
internal static class SpellthiefClassSpellbookUi {
    [ThreadStatic] internal static Spellbook CurrentBook;
}
[HarmonyPatch(typeof(SpellbookCharacteristicsVM),"RefreshData")]
internal static class SpellthiefClassSpellbookCharacteristics {
    [HarmonyPrefix] private static void Prefix(SpellbookCharacteristicsVM __instance,out Spellbook __state){
        __state=SpellthiefClassSpellbookUi.CurrentBook;SpellthiefClassSpellbookUi.CurrentBook=__instance.m_Spellbook?.Value;
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception,Spellbook __state){SpellthiefClassSpellbookUi.CurrentBook=__state;return __exception;}
}
