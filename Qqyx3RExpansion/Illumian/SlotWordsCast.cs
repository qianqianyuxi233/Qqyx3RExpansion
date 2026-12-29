using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Qqyx3RExpansion.Psionics;
using System.Runtime.CompilerServices;
using static Qqyx3RExpansion.Illumian.IllumianSlotLedger;
namespace Qqyx3RExpansion.Illumian;
internal sealed class SlotExchange {
    internal readonly UnitEntityData Owner;internal readonly Spellbook Source,Pay;
    internal readonly SpellSlot From,Slot;internal readonly AbilityData Original,Copy;
    internal readonly int M,L;readonly long se,pe;
    internal bool Debited,Spent;internal UnitUseAbility Command;
    internal SlotExchange(Spellbook b,SpellSlot s,AbilityData copy,Spellbook p,SpellSlot dest,int mode){
        Owner=b.Owner.Unit;Source=b;From=s;Original=s.SpellShell;Copy=copy;Pay=p;Slot=dest;M=mode;L=s.SpellLevel;se=Epoch(b);pe=Epoch(p);
    }
    internal bool Valid()=>!Spent&&!Debited&&Mode(Owner)==M&&Epoch(Source)==se&&Epoch(Pay)==pe&&ReferenceEquals(From.SpellShell,Original)&&
        SlotWords.SourceOK(Source,From)&&SlotWords.PayerOK(Owner,Pay,Slot,L,M);
    internal bool Charge(){
        if(!Valid())return false;var d=Owner.Ensure<IllumianSlots>();
        if(Slot!=null){Slot.Spend();if(Slot.Available)return false;d.Open.Remove(Key(Pay,Slot));}
        else {int n=Pay.GetSpontaneousSlots(L);if(n<1)return false;Pay.m_SpontaneousSlots[L]=n-1;}
        if(M==14)d.Used++;
        Debited=true;Owner.Descriptor.UISettings.SetDirty();return true;
    }
}
internal static class SlotWords {
    static readonly ConditionalWeakTable<AbilityData,SlotExchange> Copies=new();
    [ThreadStatic]static UnitUseAbility executing;
    internal static bool IsExchange(UnitUseAbility cmd)=>cmd?.Ability!=null&&Copies.TryGetValue(cmd.Ability,out _);
    internal static bool SourceOK(Spellbook b,SpellSlot s){
        if(s==null||!ValidLevel(b,s.SpellLevel)||!b.Blueprint.MemorizeSpells||!s.IsMainSlot||!s.Available||
           !b.GetMemorizedSpellSlots(s.SpellLevel).Any(x=>ReferenceEquals(x,s))||
           s.LinkedSlots?.Any(x=>!x.Available||!b.GetMemorizedSpellSlots(s.SpellLevel).Contains(x))==true)return false;
        var a=s.SpellShell;return a!=null&&ReferenceEquals(a.Spellbook,b)&&a.SourceItem==null&&a.ConvertedFrom==null&&
            a.Blueprint.Type==AbilityType.Spell&&!PsionAzataPowers.IsPower(a)&&!PsionAzataPowers.IsPower(a.Blueprint)&&!Spellthief.SpellthiefCasting.IsLiveLoan(a)&&
            a.SpellSlotCost==1&&a.MagicHackData==null&&!a.IsMysticTheurgeCombinedSpell&&a.Fact==null&&
            a.OverrideCasterLevel==null&&a.OverrideCasterModifier==null&&a.OverrideDC==null&&a.OverrideSpellLevel==null&&
            a.SpellLevel==s.SpellLevel&&a.IsAvailable&&b.CanSpend(a,false);
    }
    internal static bool PayerOK(UnitEntityData u,Spellbook p,SpellSlot s,int l,int m){
        if(!ValidLevel(p,l)||!ReferenceEquals(p.Owner.Unit,u)||(m!=6&&m!=14)||Mode(u)!=m)return false;
        if(m==14&&(u.Get<IllumianSlots>()?.Used??0)>=2)return false;
        if(s==null)return m==14&&p.Blueprint.Spontaneous&&p.GetSpontaneousSlots(l)>0;
        return s.SpellLevel==l&&IsEligible(p,s)&&(m==6?Lock(p,s)==6:!IsLocked(p,s));
    }
    internal static IEnumerable<(Spellbook,SpellSlot)> Payers(UnitEntityData u,int l,int m){
        foreach(var b in u.Descriptor.Spellbooks.Distinct().Where(b=>ValidLevel(b,l))){
            if(b.Blueprint.Spontaneous){if(PayerOK(u,b,null,l,m))yield return(b,null);continue;}
            if(!Grid(b))continue;
            foreach(var s in b.GetMemorizedSpellSlots(l))if(PayerOK(u,b,s,l,m))yield return(b,s);
        }
    }
    internal static AbilityData MakeCast(Spellbook b,SpellSlot s,Spellbook payer,SpellSlot dest,BlueprintAbility variant=null){
        if(!SourceOK(b,s))return null;var root=s.SpellShell;int m=Mode(b.Owner.Unit);
        if(!PayerOK(b.Owner.Unit,payer,dest,s.SpellLevel,m))return null;
        var copy=new AbilityData(root.Blueprint,b,root.SpellLevelInSpellbook??(s.SpellLevel-(root.MetamagicData?.SpellLevelCost??0))){
            SpellLevelInSpellbook=root.SpellLevelInSpellbook,MetamagicData=root.MetamagicData?.Clone(),IsFromMythicSpellList=root.IsFromMythicSpellList};
        if(!copy.Equals((object)root)||copy.SpellLevel!=s.SpellLevel)return null;
        if(root.Blueprint.HasVariants){
            if(variant==null||variant.HasVariants||root.AbilityVariants?.Variants.Contains(variant)!=true)return null;
            copy=new AbilityData(copy,variant);
        }else if(variant!=null)return null;
        if(!ReferenceEquals(copy.Spellbook,b)||copy.SpellLevel!=s.SpellLevel||!copy.IsAvailable)return null;
        var t=new SlotExchange(b,s,copy,payer,dest,m);copy.UniqueId="qqyx-illumian-exchange:"+Guid.NewGuid().ToString("N");Copies.Add(copy,t);return copy;
    }
    static bool Marked(AbilityData a)=>a?.UniqueId?.StartsWith("qqyx-illumian-exchange:",StringComparison.Ordinal)==true;
    internal static bool Launch(Spellbook b,SpellSlot s,Spellbook payer,SpellSlot dest,BlueprintAbility variant=null){
        var copy=MakeCast(b,s,payer,dest,variant);if(copy==null)return false;
        var owner=b.Owner.Unit;var game=Game.Instance;
        EventBus.RaiseEvent<INewServiceWindowUIHandler>(h=>h.HandleCloseAll());
        Kingmaker.Utility.CoroutineRunner.Start(ReturnToMap(game,owner,copy,++nextAim));
        return true;
    }
    static int nextAim;
    static System.Collections.IEnumerator ReturnToMap(Game game,UnitEntityData owner,AbilityData copy,int attempt){
        // Closing a fullscreen book schedules the mode change. Its public pointer controller is null until the map owns input again.
        yield return null;float limit=UnityEngine.Time.realtimeSinceStartup+5;
        while(ReferenceEquals(game,Game.Instance)&&attempt==nextAim&&UnityEngine.Time.realtimeSinceStartup<limit){
            if(!owner.IsInGame||owner.State.IsDead||owner.View==null||UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.Escape))yield break;
            if(game.SelectedAbilityHandler!=null&&game.ClickEventsController!=null&&
               (game.CurrentMode==Kingmaker.GameModes.GameModeType.Default||game.CurrentMode==Kingmaker.GameModes.GameModeType.Pause)){
                if(!Copies.TryGetValue(copy,out var t)||!t.Valid()||!ReferenceEquals(game.SelectionCharacter.SelectedUnit.Value.Value,owner))yield break;
                if(copy.TargetAnchor==AbilityTargetAnchor.Owner)owner.Commands.Run(UnitUseAbility.CreateCastCommand(copy,owner));
                else {var selector=game.SelectedAbilityHandler;if(selector.SelectedAbility!=null)selector.DropAbility();selector.SetAbility(copy);}
                yield break;
            }
            yield return null;
        }
    }
    [HarmonyPatch(typeof(UnitUseAbility),"OnAction")]
    static class Call {
        static bool Prefix(UnitUseAbility __instance,ref UnitCommand.ResultType __result,out UnitUseAbility __state){
            __state=executing;executing=__instance;var original=__instance.m_AbilityOriginal??__instance.Ability;
            if(!Copies.TryGetValue(original,out var t)){if(!Marked(original))return true;__result=UnitCommand.ResultType.Fail;return false;}
            if(!ReferenceEquals(__instance.Ability,t.Copy)||!t.Valid()||t.Command!=null&&!ReferenceEquals(t.Command,__instance)
                ||__instance.m_IsEldritchArcherSpell){__result=UnitCommand.ResultType.Fail;return false;}
            t.Command=__instance;return true;
        }
        static Exception Finalizer(Exception __exception,UnitUseAbility __state){executing=__state;return __exception;}
    }
    [HarmonyPatch(typeof(UnitUseAbility),"FailIfConcentrationCheckFailed")]
    static class Concentration {
        static void Prefix(UnitUseAbility __instance,out UnitUseAbility __state){__state=executing;executing=__instance;
            if(__instance.ConcentrationCheckFailed&&Copies.TryGetValue(__instance.Ability,out var t)&&t.Command==null)t.Command=__instance;}
        static Exception Finalizer(Exception __exception,UnitUseAbility __state){executing=__state;return __exception;}
    }
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    static class BeforeCast {
        [HarmonyPriority(Priority.Last)]
        static bool Prefix(RuleCastSpell __instance){
            if(!Copies.TryGetValue(__instance.Spell,out var t)){if(!Marked(__instance.Spell))return true;__instance.ForceFail=true;return false;}if(__instance.ForceFail)return true;
            if(t.Command==null||!ReferenceEquals(t.Command,executing)||!t.Charge()){__instance.ForceFail=true;return false;}
            return true;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.Spend))]
    static class Spend {
        static bool Prefix(AbilityData __instance){if(!Copies.TryGetValue(__instance,out var t))return !Marked(__instance);
            if(t.Spent||executing==null||!ReferenceEquals(t.Command,executing)||(!t.Debited&&!t.Charge()))return false;
            t.Spent=true;return true;}
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.SpendFromSpellbook))]
    static class OnlyBook {static bool Prefix(AbilityData __instance)=>!Marked(__instance)&&!Copies.TryGetValue(__instance,out _);}
    [HarmonyPatch(typeof(RuleCalculateArcaneSpellFailureChance),nameof(RuleCalculateArcaneSpellFailureChance.OnTrigger))]
    static class Armor {static void Prefix(RuleCalculateArcaneSpellFailureChance __instance){
        if(Rulebook.CurrentContext?.PreviousEvent is RuleCastSpell cast&&Copies.TryGetValue(cast.Spell,out var t)
            &&t.M==6&&t.Debited&&ReferenceEquals(cast.Initiator,__instance.Initiator))__instance.IgnoreArmor=__instance.IgnoreShield=true;}}
    [HarmonyPatch(typeof(RuleCalculateAbilityParams),nameof(RuleCalculateAbilityParams.OnTrigger))]
    static class DC {static void Prefix(RuleCalculateAbilityParams __instance){
        var a=__instance.AbilityData;if(a?.Blueprint==null||!IllumianRace.HasWord(__instance.Initiator,Rune.Naen,Rune.Krau)||
            a.Blueprint.Type!=AbilityType.Spell||a.SourceItem!=null||!Real(a.Spellbook)||PsionAzataPowers.IsPower(a)||PsionAzataPowers.IsPower(a.Blueprint))return;
        if(Effective(__instance.Initiator,8).Contains(a.SpellLevel))__instance.AddBonusDC(1);
    }}
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    static class Hit {static void Prefix(RuleCalculateAttackBonus __instance){
        var u=__instance.Initiator;if(!IllumianRace.HasWord(u,Rune.Uur,Rune.Naen))return;
        bool unarmed=__instance.Weapon?.Blueprint?.Category==WeaponCategory.UnarmedStrike;
        bool sneak=Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll r&&ReferenceEquals(r.AttackBonusRule,__instance)&&
            !r.ImmuneToSneakAttack&&r.IsAttackRollSuitableForSneakAttack()&&(r.IsTargetFlatFooted||r.Target.CombatState.IsFlanked)&&u.Stats.SneakAttack>0;
        if(unarmed||sneak){int l=Effective(u,11).DefaultIfEmpty(0).Max();
            if(l>0)__instance.AddModifier(l,u.Descriptor.GetFact(IllumianRace.GetWord(Rune.Naen,Rune.Uur)),ModifierDescriptor.Insight);}
    }}
}