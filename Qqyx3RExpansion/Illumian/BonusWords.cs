using System.Reflection;
using System.Reflection.Emit;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Illumian;
internal static partial class IllumianRace {
    static partial void ConfigureBonusAndMetaWords(){ IllumianBookWords.Configure(); IllumianInfusion.Configure(); }
}
public sealed class IllumianBookChoices : UnitPart {
    [JsonProperty] public string Selected; [JsonProperty] public Dictionary<string,int> HiddenPool=new();
    [JsonProperty] public Dictionary<string,int> Pending=new();
    [JsonProperty] public Dictionary<string,int> Active=new();
}
internal static class IllumianBookWords {
    internal static bool Patched;
    static readonly Dictionary<BlueprintAbility,int> Controls=new();
    internal static StatType? Allowed(UnitEntityData u) =>
        IllumianRace.HasWord(u,Rune.Aesh,Rune.Krau)?StatType.Strength:
        IllumianRace.HasWord(u,Rune.Uur,Rune.Krau)?StatType.Dexterity:null;
    internal static bool Eligible(Spellbook b)=>b?.Blueprint?.SpellsPerDay!=null && !b.Blueprint.IsAlchemist && !b.IsStandaloneMythic &&
        b.Blueprint.ComponentsArray.All(c=>c?.GetType().Name!="MagicHackSpellbookComponent");
    static string Key(Spellbook b)=>b.Blueprint.AssetGuid.ToString();
    static List<Spellbook> Books(UnitEntityData u)=>u.Descriptor.Spellbooks.Where(Eligible).OrderBy(Key,StringComparer.Ordinal).ToList();
    static Spellbook Selected(UnitEntityData u){
        var books=Books(u);string id=u.Get<IllumianBookChoices>()?.Selected;
        return books.FirstOrDefault(b=>Key(b)==id)??books.FirstOrDefault();
    }
    static bool IsSelected(Dictionary<string,int> states,string id,StatType? attr)=>attr.HasValue && states!=null && states.TryGetValue(id,out int v)&&v==(int)attr.Value;
    internal static void Act(UnitEntityData u,int op){
        if(!Ready(u))return;
        var p=u.Ensure<IllumianBookChoices>();var b=Selected(u); if(b==null)return;
        if(op==0){var books=Books(u);p.Selected=Key(books[(books.IndexOf(b)+1)%books.Count]);}
        else {p.Pending??=new();p.Pending[Key(b)]=op==1?(int)Allowed(u).Value:-1;}
    }
    internal static bool Ready(UnitEntityData u)=>u!=null && !u.IsInCombat && Patched && Allowed(u).HasValue && Books(u).Count>0;
    internal static int Gap(int original,Spellbook b,int level){
        if(level<1||b?.Owner?.Unit is not {} u||u.Get<IllumianBookChoices>() is not {} p)return original;
        var attr=Allowed(u);if(!IsSelected(p.Active,Key(b),attr))return original;
        var s=u.Stats.GetStat(attr.Value) as ModifiableValueAttributeStat;
        return s==null?original:((u.IsPlayerFaction?s.CalculatePermanentValueWithoutTempBuffs():s.BaseValue)-10)/2-level;
    }
    internal static void UsePending(Spellbook b){
        if(b?.Owner?.Unit is not {} u||u.Get<IllumianBookChoices>() is not {} p)return;
        var id=Key(b);p.Active??=new();if(p.HiddenPool!=null)foreach(var k in p.HiddenPool.Keys.Where(k=>k.StartsWith(id+"/",StringComparison.Ordinal)).ToArray())p.HiddenPool.Remove(k);
        if(!Eligible(b)||!Allowed(u).HasValue)return;
        if(p.Pending!=null&&p.Pending.TryGetValue(id,out var value)){if(value<0)p.Active.Remove(id);else p.Active[id]=value;p.Pending.Remove(id);}
    }
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.Rest))]
    static class Rest {static void Prefix(Spellbook __instance){if(IllumianEffectiveRest.IsRestoring(__instance))UsePending(__instance);}}
    [HarmonyPatch(typeof(IllumianSwitch),nameof(IllumianSwitch.RunAction))]
    static class Suppress {
        static void Prefix(IllumianSwitch __instance,out bool __state){
            var u=__instance.Context?.MaybeCaster;__state=IllumianRace.Active(u);
        }
        static void Postfix(IllumianSwitch __instance,bool __state){
            var u=__instance.Context?.MaybeCaster;if(u?.Get<IllumianBookChoices>() is not {} p||IllumianRace.Active(u)==__state)return;
            p.HiddenPool??=new();
            foreach(var b in Books(u)){
                if(p.Active==null||!p.Active.ContainsKey(Key(b)))continue;
                b.UpdateAllSlotsSize(true);if(!b.Blueprint.Spontaneous)continue;
                for(int l=1;l<=Math.Min(10,b.MaxSpellLevel);l++){
                    string key=Key(b)+"/"+l;int n=b.GetSpontaneousSlots(l),cap=b.GetSpellsPerDay(l);
                    if(__state){p.HiddenPool[key]=Math.Max(0,n-cap);b.m_SpontaneousSlots[l]=Math.Min(n,cap);}
                    else {p.HiddenPool.TryGetValue(key,out var withheld);b.m_SpontaneousSlots[l]=Math.Min(cap,n+withheld);p.HiddenPool.Remove(key);}
                }
            }
        }
    }
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.RestoreSpontaneousSlots))]
    static class LegitRestore {
        static void Prefix(Spellbook __instance,int level,out int __state){__state=__instance.GetSpontaneousSlots(level);}
        static void Postfix(Spellbook __instance,int level,int __state){
            var p=__instance.Owner.Unit.Get<IllumianBookChoices>();if(p?.HiddenPool==null||p.HiddenPool.Count==0)return;
            var key=Key(__instance)+"/"+level;
            if(p.HiddenPool.TryGetValue(key,out var n))p.HiddenPool[key]=Math.Max(0,n-Math.Max(0,__instance.GetSpontaneousSlots(level)-__state));
        }
    }
    static bool Store(CodeInstruction i)=>i.opcode==OpCodes.Stloc||i.opcode==OpCodes.Stloc_S||i.opcode==OpCodes.Stloc_0||i.opcode==OpCodes.Stloc_1||i.opcode==OpCodes.Stloc_2||i.opcode==OpCodes.Stloc_3;
    [HarmonyPatch(typeof(Spellbook),nameof(Spellbook.GetSpellsPerDay))]
    static class Daily{
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
            var a=instructions.ToList();int idx=-1;var gap=AccessTools.Method(typeof(IllumianBookWords),nameof(Gap));
            for(int i=0;i<a.Count-14;i++){
                if(!Store(a[i])||!a.Skip(Math.Max(0,i-22)).Take(Math.Min(i,22)).Any(x=>(x.operand as MethodInfo)?.Name=="get_BaseValue")||
                   !a.Skip(Math.Max(0,i-22)).Take(Math.Min(i,22)).Any(x=>(x.operand as MethodInfo)?.Name=="CalculatePermanentValueWithoutTempBuffs")||
                   !a.Skip(Math.Max(0,i-20)).Take(Math.Min(i,20)).Count(x=>x.opcode==OpCodes.Div).Equals(2)||
                   a[i-1].opcode!=OpCodes.Sub||
                   !a.Skip(i+1).Take(14).Zip(a.Skip(i+2),(x,y)=>x.LoadsConstant(4)&&y.opcode==OpCodes.Div).Any(x=>x))continue;
                if(idx>=0){idx=-2;break;}idx=i;
            }
            Patched=idx>=0;
            if(!Patched){Main.Log?.Log("Illumian: unsupported daily-slot IL. Bonus-stat control disabled.");return a;}
            var first=new CodeInstruction(OpCodes.Ldarg_0);first.labels.AddRange(a[idx].labels);a[idx].labels.Clear();
            first.blocks.AddRange(a[idx].blocks);a[idx].blocks.Clear();
            a.InsertRange(idx,new[]{first,new CodeInstruction(OpCodes.Ldarg_1),new CodeInstruction(OpCodes.Call,gap)});return a;
        }
    }
    // Native ability menu works on gamepad / action bar; book identity is never inferred
    // from a transient UI singleton or a global option shared across party members.
    internal static void Configure(){
        foreach(var first in new[]{Rune.Aesh,Rune.Uur}){
            var word=IllumianRace.GetWord(first,Rune.Krau);var k="Bonus."+first;
            string stat=first==Rune.Aesh?"力量":"敏捷",eng=first==Rune.Aesh?"STR":"DEX";
            string[] cn={"切换法术书","下次休息采用"+stat,"下次休息采用原属性"};
            string[] en={"Select next spellbook","Use "+eng+" after rest","Use casting attribute after rest"};
            var actions=new List<BlueprintAbility>();
            for(int n=0;n<3;n++){
                string id=k+"."+n;
                var bp=AbilityConfigurator.New("QqyxIllumian."+id,IllumianRace.Id(id))
                    .SetDisplayName(IllumianRace.L(id+".N",en[n],cn[n]))
                    .SetDescription(IllumianRace.L(k+".D","Outside combat, select a spellbook, then choose the ability governing ONLY its bonus daily slots after the next rest. Casting requirements, DC, spell levels and spells prepared by an arcanist do not change.","战斗外选择法术书，为下次休息指定额外每日法术位的属性。施法门槛、豁免DC、可施环阶与奥能师的准备数量不变。"))
                    .SetIcon(word.Icon).SetType(AbilityType.Extraordinary).SetActionType(UnitCommand.CommandType.Free)
                    .SetRange(AbilityRange.Personal).SetCanTargetSelf(true).AddComponent(new IllumianBonusRestriction())
                    .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new IllumianBonusSetting{Operation=n}}}})
                    .OnConfigure(x=>{x.m_AutoUseIsForbidden=true;x.SpellResistance=false;}).Configure();
                Controls[bp]=n;actions.Add(bp);
            }
            var root=AbilityConfigurator.New("QqyxIllumian."+k+".Menu",IllumianRace.Id(k+".Menu")).SetDisplayName(word.m_DisplayName).SetDescription(word.m_Description)
                .SetType(AbilityType.Extraordinary).SetActionType(UnitCommand.CommandType.Free).SetRange(AbilityRange.Personal).SetCanTargetSelf(true).SetIcon(word.Icon)
                .AddComponent(new AbilityVariants{m_Variants=actions.Select(x=>x.ToReference<BlueprintAbilityReference>()).ToArray()}).Configure();
            foreach(var a in actions)a.m_Parent=root.ToReference<BlueprintAbilityReference>();FeatureConfigurator.For(word).AddComponent(IllumianRace.Grant(root)).Configure();
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.Name),MethodType.Getter)]
    static class Caption{
        static void Postfix(AbilityData __instance,ref string __result){
            if(__instance?.Blueprint==null||!Controls.ContainsKey(__instance.Blueprint)||__instance.Caster?.Unit is not {} u || Selected(u) is not {} b)return;
            var p=u.Get<IllumianBookChoices>();var key=Key(b);var a=Allowed(u);
            string val(bool alt)=>alt?(a==StatType.Strength?"STR":"DEX"):b.Blueprint.CastingAttribute.ToString();
            bool now=IsSelected(p?.Active,key,a), next=p?.Pending?.ContainsKey(key)==true?IsSelected(p.Pending,key,a):now;
            __result+=" · "+b.Blueprint.DisplayName+" ["+val(now)+" → "+val(next)+"]";
        }
    }
}
public sealed class IllumianBonusRestriction:BlueprintComponent,IAbilityRestriction{
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>IllumianBookWords.Ready(ability?.Caster?.Unit);
    public string GetAbilityRestrictionUIText()=>IllumianRace.L("Bonus.Block","Available outside combat with an eligible spellbook.","需处于战斗外，并拥有适用的法术书。").ToString();
}
[TypeId("2fc479c238544c7d936577952978ffd2")]
public sealed class IllumianBonusSetting:ContextAction{
    public int Operation;public override string GetCaption()=>"Set bonus spellbook preference";
    public override void RunAction()=>IllumianBookWords.Act(Context?.MaybeCaster,Operation);
}
internal static class IllumianEffectiveRest {
    // The native ApplyRest scope (implemented by the slot-word ledger) excludes levels,
    // scroll restoration, loading and brief rest-without-recovery.
    internal static bool IsRestoring(Spellbook b)=>IllumianSlotLedger.Restoring(b);
}



