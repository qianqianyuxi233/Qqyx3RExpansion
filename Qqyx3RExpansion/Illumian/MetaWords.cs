using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;
using Newtonsoft.Json;
namespace Qqyx3RExpansion.Illumian;
public sealed class IllumianInfusionPart:UnitPart{
    [JsonProperty]public string Signature,TicketId;
    [JsonProperty]public int Bit,Rise;
    public void Clear(){Signature=null;TicketId=null;Bit=0;Rise=0;}
}
internal static class IllumianInfusion{
    internal static BlueprintAbilityResource Daily;
    static BlueprintAbility prepare,discard;
    sealed class Offer{
        public AbilityData Source;public Metamagic Bit;public int Rise;public string Label;
        public string Ticket;
    }
    static readonly ConditionalWeakTable<AbilityData,Offer> Offers=new(),Casts=new();
    static readonly HashSet<string> Executing=new(StringComparer.Ordinal);
    static bool Owned(UnitEntityData u)=>IllumianRace.HasWord(u,Rune.Naen,Rune.Hoon);
    static bool Real(AbilityData a)=>a!=null && a.Caster?.Unit is {} u && Owned(u)&&a.Blueprint?.Type==AbilityType.Spell && a.Spellbook is {} b &&
        a.SourceItem==null && !b.Blueprint.IsAlchemist && a.SpellSource is SpellSource.Arcane or SpellSource.Divine &&
        (a.ConvertedFrom==null || a.ConvertedFrom.Blueprint.HasVariant(a.Blueprint)) && PsionicAbilityAdapter.Mark(a)==null;
    static string Key(AbilityData a)=>a.Spellbook.Blueprint.AssetGuid+"/"+a.Blueprint.AssetGuid+"/"+a.ConvertedFrom?.Blueprint?.AssetGuid+"/"+a.SpellLevel+"/"+
        (int)(a.MetamagicData?.MetamagicMask??0)+"/"+(a.MetamagicData?.HeightenLevel??0)+"/"+(a.MetamagicData?.SpellLevelCost??0);
    static int Price(Metamagic b,int k)=>b==Metamagic.Heighten?k:b.DefaultCost();
    static int Effective(AbilityData a)=>a.SpellLevel-(a.MetamagicData?.SpellLevelCost??0)+(a.MetamagicData?.HeightenLevel??0);
    static bool Usable(AbilityData a,Metamagic b,int k){
        if(!Real(a)||a.Blueprint.HasVariants || a.HasMetamagic(b)||(a.Blueprint.AvailableMetamagic&b)!=b||
            (unchecked((uint)b)&(unchecked((uint)b)-1))!=0 ||Price(b,k)<1)return false;
        if(b==Metamagic.Heighten&&(a.OverrideSpellLevel.HasValue||a.OverrideDC.HasValue||k<1||Effective(a)+k>9))return false;
        return true;
    }
    static IEnumerable<Offer> Options(AbilityData a){
        if(!Real(a)||a.Blueprint.HasVariants)yield break;
        var feats=Rulebook.Trigger(new RuleCollectMetamagic(a.Spellbook,a.Blueprint,a.SpellLevel)).KnownMetamagics;
        var seen=new HashSet<Metamagic>();
        foreach(var f in feats){
            var component=f?.GetComponent<AddMetamagicFeat>();
            if(f==null||!f.IsActive||component==null||!seen.Add(component.Metamagic))continue;
            var b=component.Metamagic;
            for(int k=b==Metamagic.Heighten?1:0;k<=(b==Metamagic.Heighten?9-Effective(a):0);k++)
                if(Usable(a,b,k))yield return new Offer{Source=a,Bit=b,Rise=k,Label=f.Name+(k>0?" +"+k:"")};
        }
    }
    static bool Eligible(Offer o)=>o?.Source is {} a && Usable(a,o.Bit,o.Rise)&&a.Spellbook.CanSpend(a.ConvertedFrom??a)&&Options(a).Any(f=>f.Bit==o.Bit&&f.Rise==o.Rise);
    internal static void Configure(){
        var w=IllumianRace.GetWord(Rune.Naen,Rune.Hoon);var id="Infusion";
        Daily=AbilityResourceConfigurator.New("QqyxIllumian."+id+".Daily",IllumianRace.Id(id+".Daily")).SetMaxAmount(ResourceAmountBuilder.New(2)).Configure();
        BlueprintAbility Build(bool cancel){
            var k=id+(cancel?".Discard":".Prepare");
            return AbilityConfigurator.New("QqyxIllumian."+k,IllumianRace.Id(k))
                .SetDisplayName(IllumianRace.L(k+".N",cancel?"Release paid infusion":"Infuse spell",cancel?"放弃已付费的意志之质":"意志之质"))
                .SetDescription(IllumianRace.L(k+".D",cancel?"Discard the current paid infusion without refund.":"Swift action. Select an owned metamagic on a spell's conversion menu. Pay channel uses equal to its level increase; then use the paid entry on that same spell. Two uses per day.",
                cancel?"放弃当前灌注，不退还次数。":"迅捷动作。展开具体法术的转换菜单，选择一项已掌握的超魔；消耗相当于其加环数的引导次数及1次每日次数。然后从同一法术的转换菜单施展已灌注的法术，消耗正常法术位。每日2次。"))
                .SetIcon(w.Icon).SetType(AbilityType.Supernatural).SetActionType(cancel?UnitCommand.CommandType.Free:UnitCommand.CommandType.Swift)
                .SetRange(AbilityRange.Personal).SetCanTargetSelf(true).AddComponent(new IllumianInfusionRestriction())
                .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new IllumianInfuseAction{Cancel=cancel}}}})
                .OnConfigure(x=>{x.SpellResistance=false;x.m_AutoUseIsForbidden=true;}).Configure();
        }
        prepare=Build(false);discard=Build(true);FeatureConfigurator.For(w).AddAbilityResources(resource:Daily,restoreAmount:true).AddComponent(IllumianRace.Grant(discard)).Configure();
    }
    static bool HasTicket(AbilityData a,Offer o)=>a?.Caster?.Unit is {} u&&u.Get<IllumianInfusionPart>() is {} p&&
        p.TicketId!=null&&p.TicketId==o.Ticket&&p.Signature==Key(o.Source)&&Owned(u);
    static IEnumerable<AbilityData> Append(AbilityData source,IEnumerable<AbilityData> original){
                if(original!=null)foreach(var d in original){
            yield return d;
            if(source?.Blueprint?.HasVariants==true && d?.ConvertedFrom==source && d.Blueprint!=source.Blueprint && source.Blueprint.HasVariant(d.Blueprint) && Real(d))
                foreach(var leaf in Append(d,null))yield return leaf;
        }
        if(prepare==null||!Real(source)||Casts.TryGetValue(source,out _))yield break;
        var u=source.Caster.Unit;var p=u.Get<IllumianInfusionPart>();
        if(p?.TicketId!=null){
            if(p.Signature!=Key(source))yield break;
            var copy=new AbilityData(source,source.Blueprint){SpellLevelInSpellbook=source.SpellLevel,OverrideCasterLevel=source.OverrideCasterLevel,OverrideDC=source.OverrideDC,OverrideSpellLevel=source.OverrideSpellLevel};
            Casts.Add(copy,new Offer{Source=source,Bit=(Metamagic)p.Bit,Rise=p.Rise,Ticket=p.TicketId});
            yield return copy;yield break;
        }
        foreach(var offer in Options(source)){
            var act=new AbilityData(prepare,source.Caster);Offers.Add(act,offer);yield return act;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetConversions))]
    static class Menu{static void Postfix(AbilityData __instance,ref IEnumerable<AbilityData> __result)=>__result=Append(__instance,__result);}
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.Name),MethodType.Getter)]
    static class Names{static void Postfix(AbilityData __instance,ref string __result){
        if(Offers.TryGetValue(__instance,out var o))__result+=" · "+o.Source.Blueprint.Name+" · "+o.Label+" ("+Price(o.Bit,o.Rise)+")";
        if(Casts.TryGetValue(__instance,out _))__result+=" · "+IllumianRace.L("Inf.Paid","Infused","已灌注");
    }}
    internal static bool Ready(AbilityData a){
        if(a?.Caster?.Unit is not {} u || !Owned(u))return false;
        if(a.Blueprint==discard)return u.Get<IllumianInfusionPart>()?.TicketId!=null;
        return (u.Get<IllumianSlots>()?.Used??0)<2 && Offers.TryGetValue(a,out var o)&&u.Get<IllumianInfusionPart>()?.TicketId==null&&Eligible(o)&&
            u.Resources.GetResourceAmount(Daily)>0&&SacredChannelFuel.GetPools(a.Caster).Sum(x=>x.Uses)>=Price(o.Bit,o.Rise);
    }
    internal static void Activate(AbilityData a,bool cancel){
        if(!Ready(a))return;var u=a.Caster.Unit;var p=u.Ensure<IllumianInfusionPart>();
        if(cancel){p.Clear();return;} var o=Offers.GetValue(a,_=>null);int left=Price(o.Bit,o.Rise);
        var debits=new List<(BlueprintAbilityResource res,int n)>();bool ok=false;
        bool Charge(BlueprintAbilityResource r,int n){
            int before=u.Resources.GetResourceAmount(r);if(before<n)return false;
            try{u.Resources.Spend(r,n);}finally{int delta=Math.Min(n,Math.Max(0,before-u.Resources.GetResourceAmount(r)));if(delta>0)debits.Add((r,delta));}
            return u.Resources.GetResourceAmount(r)==before-n;
        }
        try{
            foreach(var pool in SacredChannelFuel.GetPools(a.Caster)){int take=Math.Min(pool.Uses,left);if(take==0)continue;
                if(!Charge(pool.Resource,take*pool.CostPerUse))return;left-=take;if(left==0)break;}
            if(left>0||!Charge(Daily,1))return;
            p.Signature=Key(o.Source);p.Bit=(int)o.Bit;p.Rise=o.Rise;p.TicketId=Guid.NewGuid().ToString("N");u.Ensure<IllumianSlots>().Used++;ok=true;
        }finally{if(!ok)for(int i=debits.Count-1;i>=0;i--)u.Resources.Restore(debits[i].res,debits[i].n);}
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetUnavailableReason))]
    static class Stale {
        static void Postfix(AbilityData __instance,ref string __result){
            if(!string.IsNullOrEmpty(__result)||!Casts.TryGetValue(__instance,out var o))return;
            if(!HasTicket(__instance,o)||!Usable(o.Source,o.Bit,o.Rise) ||
                o.Bit==Metamagic.Quicken && __instance.Caster.Unit.IsInCombat && __instance.Caster.Unit.CombatState.HasCooldownForCommand(UnitCommand.CommandType.Swift))
                __result=IllumianRace.L("Inf.Stale","This infusion or its swift action is not available.","此灌注或其所需的迅捷动作当前不可用。").ToString();
        }
    }
    static bool Paid(AbilityData a,out Offer o){o=null;return a!=null&&Casts.TryGetValue(a,out o)&&HasTicket(a,o);}
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.HasMetamagic))]
    static class Has{static void Postfix(AbilityData __instance,Metamagic metamagic,ref bool __result){
        if(!__result&&Paid(__instance,out var o)&&o.Bit==metamagic)__result=true;
    }}
    [HarmonyPatch(typeof(RuleCalculateAbilityParams),nameof(RuleCalculateAbilityParams.OnTrigger))]
    static class Apply{static void Prefix(RuleCalculateAbilityParams __instance){
        if(Paid(__instance.AbilityData,out var o)&&!__instance.HasMetamagic(o.Bit)){
            __instance.AddMetamagic(o.Bit);if(o.Bit==Metamagic.Heighten)__instance.m_MetamagicData.HeightenLevel=o.Rise;
        }
    }}
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    static class Commit{
        static bool Prefix(RuleCastSpell __instance,out string __state){
            __state=null;var a=__instance.Spell;if(!Casts.TryGetValue(a,out var o))return true;
            if(!HasTicket(a,o)||!Usable(o.Source,o.Bit,o.Rise)||!Options(o.Source).Any(f=>f.Bit==o.Bit&&f.Rise==o.Rise)||!Executing.Add(o.Ticket)){__instance.ForceFail=true;return false;}
            __state=o.Ticket;return true;
        }
        static void Finalizer(RuleCastSpell __instance,string __state){if(__state!=null){Executing.Remove(__state);if(__instance.Spell.Caster.Unit.Get<IllumianInfusionPart>() is {} p&&p.TicketId==__state)p.Clear();}}
    }
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.Rest))]
    static class Rest{static void Prefix(Spellbook __instance){if(IllumianEffectiveRest.IsRestoring(__instance))__instance.Owner.Unit.Get<IllumianInfusionPart>()?.Clear();}}
}
public sealed class IllumianInfusionRestriction:BlueprintComponent,IAbilityRestriction{
    public bool IsAbilityRestrictionPassed(AbilityData a)=>IllumianInfusion.Ready(a);
    public string GetAbilityRestrictionUIText()=>IllumianRace.L("Inf.Block","Check active sigils, metamagic, slots, daily uses, and channel pool.","请检查符文、超魔专长、法术位、每日次数与引导资源。").ToString();
}
[TypeId("279b1eaa228e459f93f74940a360aa01")]
public sealed class IllumianInfuseAction:ContextAction{
    public bool Cancel;public override string GetCaption()=>"Pay or release infused spell";
    public override void RunAction()=>IllumianInfusion.Activate(Context?.SourceAbilityContext?.Ability,Cancel);
}



