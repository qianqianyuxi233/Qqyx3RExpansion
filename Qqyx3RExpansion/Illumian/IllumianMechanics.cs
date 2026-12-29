using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.CasterCheckers;
using Kingmaker.UnitLogic.Buffs;using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Illumian;

internal static partial class IllumianRace {
    internal static BlueprintBuff Hidden,Grace;
    static BlueprintFeature BuildLuminous(){
        Hidden=BuffConfigurator.New("QqyxIllumian.Darkened",Id("Suppressed")).SetDisplayName(L("Dark.N","Suppressed sigils","符文隐匿"))
            .SetDescription(L("Dark.D","Your power sigils, their light and your illumian word are suppressed.","头顶符文熄灭，能量符文及其组合能力暂时失效。")).Configure();
        Grace=BuffConfigurator.New("QqyxIllumian.Grace",Id("Grace")).SetDisplayName(L("Grace.N","Aeshuur","力之优雅"))
            .SetDescription(L("Grace.D","+2 dodge AC until your next turn.","AC获得 +2 闪避加值，持续至下回合开始。"))
            .AddComponent(new AddStatBonus{Stat=StatType.AC,Value=2,Descriptor=ModifierDescriptor.Dodge}).AddComponent(new IllumianExpireOnTurn()).Configure();
        var actions=new List<BlueprintAbility>();
        foreach(bool hide in new[]{true,false}){
            string k=hide?"Dim":"Rekindle"; var desc=hide?("As a standard action suppress the light and all benefits of your power sigils and word.","标准动作：隐去光之符文，同时停止能量符文与符文之语的效果。"):("As a free action restore your power sigils and word.","自由动作：恢复光之符文及其能力。");
            actions.Add(AbilityConfigurator.New("QqyxIllumian."+k,Id(k)).SetDisplayName(L(k+".N",hide?"Suppress Sigils":"Rekindle Sigils",hide?"隐去符文":"唤醒符文"))
            .SetDescription(L(k+".D",desc.Item1,desc.Item2)).SetIcon(IconLoader.Load(System.IO.Path.Combine("Illumian","Race.png")))
            .SetType(AbilityType.Supernatural).SetActionType(hide?UnitCommand.CommandType.Standard:UnitCommand.CommandType.Free).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .AddComponent(hide?(BlueprintComponent)new AbilityCasterHasNoFacts{m_Facts=new[]{Hidden.ToReference<BlueprintUnitFactReference>()},m_FactsPets=Array.Empty<BlueprintUnitFactReference>()}:new AbilityCasterHasFacts{m_Facts=new[]{Hidden.ToReference<BlueprintUnitFactReference>()},NeedsAll=true})
            .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new IllumianSwitch{Hide=hide}}}})
            .OnConfigure(b=>{b.SpellResistance=false;b.m_AutoUseIsForbidden=true;}).Configure());
        }
        return Feature("Luminous","Luminous Sigils","光之符文","Your power sigils orbit your head. You can suppress them as a standard action, or restore them as a free action. While suppressed, their powers and your illumian word cease to function.",
            "发光的符文环绕头顶。可用标准动作隐去符文，或用自由动作唤醒。符文隐去时，能量符文及符文之语均不生效。","Race").AddComponent(new IllumianAttachHalo()).AddComponent(Grant(actions.ToArray())).Configure();
    }
    [HarmonyPatch(typeof(RuleCalculateAbilityParams),nameof(RuleCalculateAbilityParams.OnTrigger))]
    static class KrauCL{
        [HarmonyPriority(Priority.Last)]
        static void Postfix(RuleCalculateAbilityParams __instance){
            var e=__instance;var u=e.Initiator;var a=e.Spell;var p=e.Result;
            if(p==null || a==null || (a.Type!=AbilityType.Spell && a.Type!=AbilityType.SpellLike) || e.AbilityData?.SourceItem!=null || !HasRune(u,Rune.Krau) || (e.AbilityData!=null && PsionicAbilityAdapter.Mark(e.AbilityData)!=null))return;
            int add=Math.Min(2,u.Descriptor.Progression.CharacterLevel-p.CasterLevel);
            if(add<=0)return;p.CasterLevel+=add;p.RankBonus+=add;if(e.ReplaceConcentration==null)p.Concentration+=add;
        }
    }
    [HarmonyPatch(typeof(RuleSkillCheck),nameof(RuleSkillCheck.OnTrigger))]
    static class SigilCheck{
        static void Prefix(RuleSkillCheck __instance){
            var e=__instance;var u=e.Initiator;
            if(!Active(u))return;
            var s=u.Stats.GetStat(e.StatType);
            var t=s is ModifiableValueSkill skill?skill.BaseAttribute?.Type:s is ModifiableValueAttributeStat?e.StatType:null;
            Rune? r=t switch{StatType.Strength=>Rune.Aesh,StatType.Wisdom or StatType.Constitution=>Rune.Hoon,StatType.Intelligence=>Rune.Naen,StatType.Dexterity=>Rune.Uur,StatType.Charisma=>Rune.Vaul,_=>null};
            if(r.HasValue && HasRune(u,r.Value)){var source=u.Descriptor.GetFact(Runes[r.Value]);if(!e.Bonus.Modifiers.Any(m=>m.Source==source))e.Bonus.AddModifier(2,source,ModifierDescriptor.UntypedStackable);}
        }
    }
    [HarmonyPatch(typeof(RuleInitiativeRoll),nameof(RuleInitiativeRoll.OnTrigger))]
    static class SigilInitiative{
        static void Postfix(RuleInitiativeRoll __instance){if(HasRune(__instance.Initiator,Rune.Uur))__instance.Modifier+=2;}
    }
    internal static void GiveGrace(UnitEntityData u){
        if(!HasWord(u,Rune.Aesh,Rune.Uur)||Grace==null)return;
        var old=u.Buffs.GetBuff(Grace); if(old!=null)old.Remove();
        u.Buffs.AddBuff(Grace,u,TimeSpan.FromSeconds(6));
    }
    [HarmonyPatch(typeof(RuleAttackRoll),nameof(RuleAttackRoll.OnTrigger))]
    static class ConfirmCrit{
        static void Postfix(RuleAttackRoll __instance){if(!__instance.IsFake&&__instance.IsHit&&__instance.IsCriticalConfirmed&& !__instance.FortificationNegatesCriticalHit)GiveGrace(__instance.Initiator);}
    }
    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    static class RealSneak{
        static void Postfix(RuleDealDamage __instance){var e=__instance;if(e.Result>0 && !e.DisablePrecisionDamage && e.AttackRoll is {IsFake:false,IsHit:true,IsSneakAttack:true,FortificationNegatesSneakAttack:false} && e.ResultList!=null && e.ResultList.Any(x=>x.Source?.Sneak==true && x.FinalValue>0))GiveGrace(e.Initiator);}
    }
}
[TypeId("3908b3f274045d221158b2b9228dbdb3")]
public sealed class IllumianSwitch:ContextAction{
    public bool Hide;
    public override string GetCaption()=>Hide?"Suppress Illumian sigils":"Rekindle Illumian sigils";
    public override void RunAction(){var u=Context?.MaybeCaster;if(u?.Descriptor?.Progression?.Race!=IllumianRace.Race||IllumianRace.Hidden==null)return;
        if(Hide){if(!u.Descriptor.HasFact(IllumianRace.Hidden))u.Buffs.AddBuff(IllumianRace.Hidden,u,null);u.Buffs.GetBuff(IllumianRace.Grace)?.Remove();}
        else u.Buffs.GetBuff(IllumianRace.Hidden)?.Remove();}
}
[TypeId("750aaafe00594e53ab6d737100f6cf6d")]
public sealed class IllumianExpireOnTurn:UnitBuffComponentDelegate,IUnitNewCombatRoundHandler,IUnitCombatHandler{
    public void HandleNewCombatRound(UnitEntityData unit){if(unit==Owner)Buff.Remove();}
    public void HandleUnitJoinCombat(UnitEntityData unit){}
    public void HandleUnitLeaveCombat(UnitEntityData unit){if(unit==Owner)Buff.Remove();}
}
[TypeId("a98c2d4e85e24cffb8d95d6ab3a0cd8b")]
public sealed class IllumianShadowSave:UnitFactComponentDelegate,IInitiatorRulebookHandler<RuleSavingThrow>{
    public void OnEventAboutToTrigger(RuleSavingThrow e){var c=e.Reason.Context;
        if(c?.IsShadow==true || c?.SourceAbility?.AbilityShadowSpell!=null || e.Reason.Ability?.Blueprint?.AbilityShadowSpell!=null)
            e.AddModifier(2,Fact,ModifierDescriptor.Racial);}
    public void OnEventDidTrigger(RuleSavingThrow e){}
}
[TypeId("05b9ccaa975240dcb1e5ffe477b74aa5")]
public sealed class IllumianAttachHalo:UnitFactComponentDelegate{
    public override void OnTurnOn(){if(Owner?.View!=null)IllumianHalo.Bind(Owner.View.gameObject,Owner,false);}
    public override void OnApplyPostLoadFixes(){if(Fact.IsActive)OnTurnOn();}
}