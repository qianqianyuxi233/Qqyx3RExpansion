using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using QqyxCore.Reactions;
using UnityEngine;
using TurnBased.Controllers;
using Method = Qqyx3RExpansion.Spellthief.SpellthiefPanel.Method;
using Hand = Qqyx3RExpansion.Spellthief.SpellthiefPanel.Hand;
using Preference = Qqyx3RExpansion.Spellthief.SpellthiefPanel.Preference;
using Configuration = Qqyx3RExpansion.Spellthief.SpellthiefPanel.Configuration;
using Loot = Qqyx3RExpansion.Spellthief.SpellthiefPanel.Loot;
using Bucket = Qqyx3RExpansion.Spellthief.SpellthiefPanel.Bucket;

namespace Qqyx3RExpansion.Spellthief;

[TypeId("6a471fb723d7414dafe5ef1c5e5a23bb")]
public sealed class SpellthiefHandPart : UnitPart {
    [JsonProperty] internal bool Enabled = true, Fallback = true, AutoAbsorb=true;
    [JsonProperty] internal int Budget = 1;
    [JsonProperty] internal Method First = Method.Spell, Second = Method.Disabled;
    [JsonProperty] internal SpellthiefPanel.Element FirstElement, SecondElement;
    [JsonProperty] internal SpellthiefPanel.Basic FirstBasic, SecondBasic;
    [JsonProperty] internal Preference Preference;
    [JsonProperty] internal List<Method> Allowed = new() { Method.Spell };
    [JsonProperty] internal long DoubleRound = long.MinValue;
    [JsonProperty] internal long ConfigRevision, LootRevision;
    [JsonProperty] internal string LastResult, LastLootId;
    internal Configuration Config => new(Enabled,new Hand(First,FirstElement,FirstBasic),new Hand(Second,SecondElement,SecondBasic),Preference,
        (Allowed ?? new()).ToArray(),Fallback,Budget,AutoAbsorb);
    internal void Save(Configuration c) {
        Enabled=c.Enabled; Fallback=c.Fallback; Budget=c.Budget; AutoAbsorb=c.AutoAbsorb; First=c.First.Method; Second=c.Second.Method;
        FirstElement=c.First.Element; SecondElement=c.Second.Element; FirstBasic=c.First.Basic; SecondBasic=c.Second.Basic;
        Preference=c.Preference; Allowed=c.AllowedMethods?.Distinct().ToList() ?? new(); ++ConfigRevision;
    }
}

internal static class SpellthiefRuntime {
    internal static bool Ready;
    internal static void Configure() {
        SpellthiefClass.Configure();
        SpellthiefStats.Configure();
        SpellthiefCasting.Configure();
        SpellthiefPanel.Attach(new Backend());
        var o=new GameObject("Spellthief clock");
        UnityEngine.Object.DontDestroyOnLoad(o);
        o.AddComponent<SpellthiefTicker>();
        Ready=true;
    }
    internal static int Level(UnitEntityData u) => u==null?0:SpellthiefClass.Level(u);
    internal static int Cost(Method m) => m switch {Method.Basic or Method.Supernatural => 2, Method.SpellResistance=>3, Method.Disabled or Method.Auto=>0,_=>1};
    internal static Method[] Methods(int level) => new[]{Method.Spell,Method.Effect,Method.Resistance,Method.SpellLike,Method.Basic,Method.Supernatural,Method.SpellResistance}
        .Where(m=>level>=(m switch {Method.Spell=>1,Method.Effect=>2,Method.Resistance=>3,Method.SpellLike=>5,Method.Basic=>11,Method.Supernatural=>12,Method.SpellResistance=>15,_=>21})).ToArray();
    internal static long RoundStamp(UnitEntityData u) {
        var g=Game.Instance;
        if(g?.TimeController==null)return long.MinValue;
        var c=g.TurnBasedCombatController;
        if(u?.IsInCombat==true && c?.RoundNumber>0 && g.Player?.IsInCombat==true && CombatController.IsInTurnBasedCombat())
            return c.RoundStartTime.Ticks;
        return (g.TimeController.GameTime.Ticks/TimeSpan.FromSeconds(6).Ticks)*TimeSpan.FromSeconds(6).Ticks;
    }
    private static string L(string en,string zh)=>SpellthiefPanel.L(en,zh);
    internal static void Report(UnitEntityData unit,string text,string lootId=null) {
        if(unit==null)return;
        var p=unit.Ensure<SpellthiefHandPart>();
        if(p.LastResult==text && lootId==null)return;
        p.LastResult=text; p.LastLootId=lootId; ++p.LootRevision;
        try{Main.Log?.Log("[Spellthief] "+unit.CharacterName+": "+text);}catch{}
        try {EventBus.RaiseEvent<ILogMessageUIHandler>(x=>x.HandleLogMessage(unit.CharacterName+L(": ","：")+text));} catch(Exception e) {Main.Log?.Log("[Spellthief] combat log "+e.Message);}
    }
    private sealed record Candidate(Method Method,string Id,string Name,int? CL,bool Permanent,bool Innate,double? Duration,Func<bool> Apply);
    private static IEnumerable<Candidate> Candidates(UnitEntityData thief,UnitEntityData target,Method m,Hand h) {
        if(m is Method.Spell or Method.SpellLike or Method.Supernatural) {
            var list=m==Method.Spell?SpellthiefCasting.GetSpellCandidates(thief,target):SpellthiefCasting.GetActiveCandidates(thief,target,m==Method.Supernatural);
            foreach(var item in list) {
                var x=item;
                yield return new Candidate(m,x.Id,x.Name,x.CL,false,x.IsInnate,null,()=>{
                    if(!SpellthiefCasting.TrySteal(thief,target,x,out var reason))return false;
                    Report(thief,L($"Stole {x.Name} from {target.CharacterName}.",$"从{target.CharacterName}盗得{x.Name}。"),SpellthiefCasting.Entries(thief).LastOrDefault()?.Id);return true;
                });
            }
        }
        if(m is Method.Effect or Method.SpellLike or Method.Supernatural) {
            foreach(var x in SpellthiefEffects.Candidates(thief,target,Level(thief))) {
                var kind=x.Kind.ToString();
                if(m==Method.Effect && kind!="SpellEffect" || m==Method.SpellLike && kind!="SpellLikePassive" ||
                   m==Method.Supernatural && kind!="SupernaturalPassive")continue;
                var item=x;
                yield return new Candidate(m,item.Key,item.Name,item.CasterLevel,item.Permanent,item.IsInnate,item.RemainingSeconds,()=>{
                    if(!SpellthiefEffects.TrySteal(thief,target,item,Level(thief),out var id))return false;
                    Report(thief,L($"Stole {item.Name} from {target.CharacterName}"+(item.Permanent?" permanently.":" temporarily."),$"从{target.CharacterName}盗得{item.Name}"+(item.Permanent?"（永久）。":"（暂时）。")),id);return true;
                });
            }
        }
        if(m is Method.Resistance or Method.Basic or Method.SpellResistance) {
            foreach(var x in SpellthiefStats.Candidates(thief,target,m,h)) {
                var item=x;
                yield return new Candidate(m,item.Id,item.Name,null,false,false,null,()=>{
                    if(!item.Apply())return false;
                    Report(thief,L($"Stole {item.Name} from {target.CharacterName}.",$"从{target.CharacterName}盗得{item.Name}。"));return true;
                });
            }
        }
    }
    private static Candidate[] SafeCandidates(UnitEntityData thief,UnitEntityData target,Method m,Hand h) {
        try {return Candidates(thief,target,m,h).ToArray();}
        catch(Exception e){Main.Log?.Error("[Spellthief] candidate scan "+m+": "+e);return Array.Empty<Candidate>();}
    }
    private static int BucketOf(Candidate x,Preference p) => p switch {
        Preference.Permanent => x.Permanent?0:1,
        Preference.Innate => x.Innate?x.Permanent?0:1:2,
        _=>x.CL.HasValue?0:1
    };
    private static int DoHand(UnitEntityData u,UnitEntityData t,Configuration c,Hand h,int budget,HashSet<string> seen,HashSet<Method> usedMethods) {
        if(h.Method==Method.Disabled || budget<1)return 0;
        var unlocked=Methods(Level(u));
        IEnumerable<Method> allowed=h.Method==Method.Auto?unlocked.Where(c.AllowedMethods.Contains):unlocked.Where(x=>x==h.Method);
        var candidates=allowed.Where(x=>Cost(x)<=budget&&!usedMethods.Contains(x)).SelectMany(m=>SafeCandidates(u,t,m,h)).Where(x=>!seen.Contains(x.Id))
            .OrderBy(x=>BucketOf(x,c.Preference)).ThenByDescending(x=>x.CL.HasValue).ThenByDescending(x=>x.CL??int.MinValue)
            .ThenByDescending(x=>x.Permanent?double.PositiveInfinity:x.Duration??-1)
            .ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        foreach(var item in candidates) {
            if(!c.Fallback && BucketOf(item,c.Preference)>0 &&
                (h.Method==Method.Auto || item.Method is Method.Effect or Method.SpellLike or Method.Supernatural))continue;
            bool complete; try{complete=item.Apply();}catch(Exception e){Main.Log?.Error("[Spellthief] failed theft "+e);continue;} if(!complete)continue;
            seen.Add(item.Id);usedMethods.Add(item.Method);
            return Cost(item.Method);
        }
        return 0;
    }
    internal static int StealOnSneak(UnitEntityData u,UnitEntityData t,int dice) {
        int lv=Level(u);
        if(!Ready||lv<1||dice<1||t==null||t.State.IsDead||!u.IsEnemy(t))return 0;
        var state=u.Ensure<SpellthiefHandPart>();var c=state.Config;
        if(!c.Enabled)return 0;
        int budget=Math.Min(dice,c.Budget);var seen=new HashSet<string>();var usedMethods=new HashSet<Method>();
        int spent=DoHand(u,t,c,c.First,budget,seen,usedMethods);
        if(spent==0){Report(u,L("No ability suitable for theft. Sneak attack damage is retained.","未能盗取能力，保留偷袭伤害。"));return 0;}
        var stamp=RoundStamp(u);
        if(lv>=8 && u.IsInCombat && stamp!=long.MinValue && state.DoubleRound!=stamp && c.Second.Method!=Method.Disabled) {
            int second=DoHand(u,t,c,c.Second,budget-spent,seen,usedMethods);
            if(second>0){state.DoubleRound=stamp;spent+=second;}
        }
        return spent;
    }
    internal static bool Voluntary(UnitEntityData u,UnitEntityData t) {
        if(!Ready||Level(u)<1||u==t||u.IsEnemy(t)||!t.IsDirectlyControllable||!t.IsAlly(u))return false;
        var c=u.Ensure<SpellthiefHandPart>().Config;
        if(c.First.Method==Method.Basic){Report(u,L("Stealing a basic trait requires a successful sneak attack.","盗取基础能力需要成功偷袭。"));return false;}
        c=c with {AllowedMethods=c.AllowedMethods.Where(m=>m!=Method.Basic).ToArray()};
        int n=DoHand(u,t,c,c.First,int.MaxValue,new(),new());
        if(n==0)Report(u,L("There is no ability this ally can transfer using the selected method.","盟友没有可按所选手法移交的能力。"));
        return n>0;
    }
    private static bool Check(UnitEntityData u,int cl) => Rulebook.Trigger(new RuleRollD20(u)).Result + Level(u) >= 10+cl;
    private static bool TrueRank(AbilityData a,out int rank){
        rank=-1;if(a==null)return false;
        if(a.Spellbook!=null){rank=a.Spellbook.GetSpellLevel(a);return rank>=0;}
        return SpellthiefCasting.TryGetEffectRank(a.Blueprint,out rank);
    }
    internal static bool CounterCandidate(UnitEntityData u,UnitUseAbility pending,out AbilityParams parameters,out int rank) {
        parameters=null;rank=0;
        if(!Ready||Level(u)<13||pending?.Ability?.Blueprint?.Type!=AbilityType.Spell||pending.Cutscene||pending.IsFinished||
            pending.IsStarted||pending.Ability.SourceItem!=null||pending.Ability.SourceItemForTouch!=null||!u.IsEnemy(pending.Executor)||
            u.DistanceTo(pending.Executor)>60.Feet().Meters)return false;
        if(!TrueRank(pending.Ability,out rank))return false;
        parameters=pending.Ability.CalculateParams();
        return parameters!=null&&SpellthiefCasting.CanGrant(u,pending.Ability.Blueprint,parameters,rank,out _);
    }
    internal static void Counter(UnitEntityData u) {
        if(ReactionApi.Reactor!=u || ReactionApi.PendingCommand is not UnitUseAbility pending ||
           !CounterCandidate(u,pending,out _,out _))return;
        bool staged=SpellthiefInterceptionBridge.TryStage(u,pending,(spell,p)=>{
            if(!Ready||spell?.Caster?.Unit is not {} source||u.State.IsDead||!u.IsEnemy(source)||
               Level(u)<13||spell.Blueprint.Type!=AbilityType.Spell||!TrueRank(spell,out var rank)||!SpellthiefCasting.CanGrant(u,spell.Blueprint,p,rank,out _))return false;
            if(!Check(u,p.CasterLevel)){Report(u,L("Spell interception failed; the enemy casts normally.","夺法截断检定失败；敌方法术照常施展。"));return false;}
            if(!SpellthiefCasting.TryGrant(u,source,spell.Blueprint,p,rank,TimeSpan.FromHours(1),out var entry,out _))return false;
            try{SpellthiefCasting.MarkDonorState(source,TimeSpan.FromHours(1));}catch(Exception e){SpellthiefCasting.RollbackGrant(u,entry);Main.Log?.Error("[Spellthief] donor state "+e);return false;}
            Report(u,L("Spell intercepted: "+entry.Name,"夺法截断成功："+entry.Name),entry.Id);
            return true;
        });
        Main.Log?.Log("[Spellthief] native interception staged="+staged+"; original="+pending.Ability?.Name);
    }
    // A native ability-effect delivery coroutine occurs AFTER UnitUseAbility.OnAction
    // and its Core castScope have returned. Arm the one-shot interception synchronously
    // only for the successful native reaction's rule. The 3R compatibility bridge queries Core's public exact
    // current Invoke command, confirms Core's actual swift debt, waits for native OnAction
    // success, and resolves the original enemy RuleCastSpell with real parameters.
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class StageCounterOnNativeCast {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(RuleCastSpell __instance) {
            if(!Ready||!__instance.Success||__instance.Result==null||__instance.ForceFail||__instance.IsCutscene||
                __instance.Spell?.Blueprint!=SpellthiefClass.CounterTheftAbility||
                __instance.Spell.Caster?.Unit is not {} reactor||__instance.Initiator!=reactor||
                ReactionApi.Reactor!=reactor||!ReactionApi.IsExecuting(__instance.Spell))return;
            try{Counter(reactor);}catch(Exception e){Main.Log?.Error("[Spellthief] native interception staging: "+e);}
        }
    }
    internal static void Touch(UnitEntityData u,UnitEntityData target) {
        if(!Ready||Level(u)<10||target==null||target==u)return;
        var pref=u.Ensure<SpellthiefHandPart>().Preference;
        foreach(var item in SpellthiefEffects.Candidates(u,target,Level(u),true)
            .Where(x=>x.CasterLevel.HasValue&&x.SourceBlueprint!=null)
            .OrderBy(x=>pref==Preference.Permanent?(x.Permanent?0:1):pref==Preference.Innate?(x.IsInnate?0:1):0)
            .ThenByDescending(x=>x.CasterLevel).ThenByDescending(x=>x.Permanent?double.PositiveInfinity:x.RemainingSeconds??-1).ThenBy(x=>x.Key,StringComparer.Ordinal)) {
            var bp=item.SourceBlueprint;
            // Rank must be real, not inferred from CL. Effects exposing no original rank are not eligible.
            if(item.SpellLevel is not int rank || item.OriginalParams is not { } p)continue;
            if(!SpellthiefCasting.CanGrant(u,bp,p,rank,out _))continue;
            if(!Check(u,p.CasterLevel)){Report(u,L("Steal magical effect check failed.","盗取魔法效应检定失败。"));return;}
            var duration=bp.Type==AbilityType.Spell?TimeSpan.FromHours(1):TimeSpan.FromMinutes(1);
            if(!SpellthiefCasting.TryGrant(u,target,bp,p,rank,duration,out var entry,out _)){Report(u,L("Unable to steal a use of the spell.","未能夺得法术的施展次数。"));return;}
            bool terminated=false; try{terminated=SpellthiefEffects.TryTerminateForCredential(u,target,item,Level(u),out _);} finally{if(!terminated)SpellthiefCasting.RollbackGrant(u,entry);}
            if(!terminated){Report(u,L("Unable to end the magical effect.","未能终止该魔法效应。"));return;}
            try{SpellthiefCasting.MarkDonorState(target,duration);}catch(Exception e){Main.Log?.Error("[Spellthief] terminated effect donor state "+e);}
            Report(u,L("Ended the effect and stole "+entry.Name,"已终止魔法效应并盗得"+entry.Name),entry.Id);return;
        }
        Report(u,L("No magical effect can be stolen in this way.","目标没有可用此手法盗取的魔法效应。"));
    }
    // AbilityEffectRunAction selects its own final (including persistent) native save before ActionList.Run.
    // The hook never changes a die and only suppresses this effect for the intended direct target.
    private sealed class AbsorbMark { internal bool Success; }
    private static readonly ConditionalWeakTable<AbilityExecutionContext,AbsorbMark> Absorptions=new();
    [HarmonyPatch(typeof(ActionList),nameof(ActionList.Run))]
    private static class AbsorbAfterSave {
        private static bool Prefix(ActionList __instance){
            try{return CheckAbsorption(__instance);}catch(Exception e){Main.Log?.Error("[Spellthief] absorption: "+e);return true;}
        }
        private static bool CheckAbsorption(ActionList actions){
            if(!Ready)return true;
            var scope=ContextData<MechanicsContext.Data>.Current;
            var ctx=scope?.Context as AbilityExecutionContext;
            var u=scope?.CurrentTarget?.Unit;
            if(ctx==null||Level(u)<7||!u.Ensure<SpellthiefHandPart>().AutoAbsorb||ctx.MainTarget?.Unit!=u||ctx.MaybeCaster==null||!u.IsEnemy(ctx.MaybeCaster)||
               ctx.Ability?.Blueprint?.Type!=AbilityType.Spell||ctx.Ability.Blueprint.CanTargetPoint||
               ctx.Ability.Blueprint.AoERadius.Meters>0||ctx.Ability.SourceItem!=null||ctx.Ability.SourceItemForTouch!=null)
                return true;
            if(Absorptions.TryGetValue(ctx,out var known))return !known.Success;
            var save=ContextData<SavingThrowData>.Current?.Rule;
            if(save?.Initiator!=u||!save.IsPassed||!ReferenceEquals(save.Reason?.Context?.SourceAbilityContext,ctx))return true;
            // Suppress the real whole effect, never award a credential for only one
            // successful nested save when sibling components/actions can still affect the target.
            if(ctx.Ability.MagicHackData!=null)return true;
            var deliver=ctx.Ability.GetDeliverBlueprint(false);
            var applications=deliver?.ComponentsArray.OfType<AbilityApplyEffect>().ToArray();
            if(applications?.Length!=1||applications[0] is not AbilityEffectRunAction run||run.Actions==null)return true;
            bool full=ReferenceEquals(run.Actions,actions);
            if(!full)full=run.Actions.Actions?.Length==1&&run.Actions.Actions[0] is ContextActionSavingThrow single&&ReferenceEquals(single.Actions,actions);
            if(!full)return true;
            var mark=Absorptions.GetOrCreateValue(ctx);
            var p=ctx.Params;if(!TrueRank(ctx.Ability,out var rank))return true;
            if(!SpellthiefCasting.CanGrant(u,ctx.Ability.Blueprint,p,rank,out _))return true;
            if(!Check(u,p.CasterLevel)){Report(u,L("Spell absorption check failed.","法术吸取检定失败。"));return true;}
            if(SpellthiefCasting.TryGrant(u,ctx.MaybeCaster,ctx.Ability.Blueprint,p,rank,TimeSpan.FromHours(1),out var entry,out _)) {
                try{SpellthiefCasting.MarkDonorState(ctx.MaybeCaster,TimeSpan.FromHours(1));}catch(Exception e){SpellthiefCasting.RollbackGrant(u,entry);Main.Log?.Error("[Spellthief] donor state "+e);return true;} mark.Success=true;Report(u,L("Spell absorbed: "+entry.Name,"法术吸取成功："+entry.Name),entry.Id);
                return false;
            }
            return true;
        }
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class SneakCost {
        private static void Prefix(RulePrepareDamage __instance,out BaseDamage[] __state) {
            __state=Ready&&Level(__instance.Initiator)>0?__instance.DamageBundle.Where(x=>x.Sneak).ToArray():null;
        }
        [HarmonyPriority(Priority.First)]
        private static void Postfix(RulePrepareDamage __instance,BaseDamage[] __state) {
            if(__state==null||__instance.ParentRule?.AttackRoll is not {IsHit:true,IsFake:false,IsSneakAttack:true,FortificationNegatesSneakAttack:false} roll)return;
            var damage=__instance.DamageBundle.FirstOrDefault(x=>x.Sneak&&!__state.Contains(x));
            if(damage==null)return;
            var dice=damage.Dice.ModifiedValue;
            int count=dice.Rolls;if(count<1)return;
            int spent=StealOnSneak(__instance.Initiator,__instance.Target,count);
            if(spent<=0)return;
            if(spent>=count){__instance.ParentRule.Remove(x=>ReferenceEquals(x,damage));return;}
            damage.Dice.Modify(new DiceFormula(count-spent,dice.Dice),ModifierDescriptor.UntypedStackable);
            // Native preparation adds per-die modifiers to this very packet; remove the paid share only.
            var bonus=__instance.Initiator.Get<UnitPartSneakAttackModifications>();
            if(bonus!=null){
                int per=bonus.AdditionalDamagePerDice+(roll.Weapon?.Blueprint.IsRanged==true?bonus.AdditionalDamagePerRangedDice:0);
                if(per!=0)damage.Bonus-=per*spent;
            }
        }
    }
    private sealed class Backend:SpellthiefPanel.IBackend {
        public bool Visible(UnitEntityData u)=>Ready&&Level(u)>0;
        public SpellthiefPanel.Snapshot Read(UnitEntityData u) {
            int level=Level(u);var p=u.Ensure<SpellthiefHandPart>();
            var entries=SpellthiefCasting.Entries(u);
            var loot=new List<Loot>();
            foreach(var x in entries){ bool standard=SpellthiefCasting.CanInvoke(u,x,false), swift=SpellthiefCasting.CanInvoke(u,x,true);
                loot.Add(new Loot(x.Id,Bucket.Castable,x.Name,x.Icon,x.Source,x.Blueprint?.Type switch {AbilityType.Supernatural=>L("Supernatural ability","超自然能力"),AbilityType.SpellLike=>L("Spell-like ability","类法术"),_=>L("Spell","法术")},x.CL,x.DC,
                x.Rank<0?null:x.Rank,x.Uses,FormatTime(x.RemainingSeconds),Action:L("Cast ability","施展能力"),Status:standard||swift?L("Ready","可施展"):L("Unavailable","暂不可用"),Ready:standard||swift,
                CanSwift:swift,CanInvokeFromPanel:standard||swift,NativeHint:L("Cast from the ability bar or drag to the quick bar.","可在能力栏施展，也可拖至快捷栏。"),CanStandard:standard,CanConvertKnownSpell:SpellthiefCasting.BorrowChoices(u,x).Any(),DisabledReason:standard||swift?null:L("Required action or casting conditions are unavailable.","当前没有可用动作，或不满足施展条件。")));}
            foreach(var x in SpellthiefEffects.Owned(u))loot.Add(new Loot(x.TransferId,x.Permanent?Bucket.Permanent:Bucket.Temporary,x.Name,x.Icon,x.SourceName,x.Kind switch {SpellthiefEffectKind.SpellLikePassive=>L("Spell-like ability","类法术"),SpellthiefEffectKind.SupernaturalPassive=>L("Supernatural ability","超自然能力"),_=>L("Spell effect","法术效果")},x.CasterLevel,x.DifficultyClass,
                Remaining:x.Permanent?L("Permanent","永久"):FormatTime(x.RemainingSeconds??0),Status:x.Permanent?L("Permanent","永久所得"):L("Active","暂时生效"),Outcome:L("Stolen","已盗取"),Innate:x.IsInnate));
            loot.AddRange(SpellthiefStats.Inventory(u));
            int used=entries.Where(x=>x.Rank>=0).Sum(x=>Math.Max(1,2*x.Rank)*x.Uses);
            int sneak=u.Stats.SneakAttack.ModifiedValue;
            // While clocks tick, status text is recomputed; revisions only change on structure.
            long rev=loot.Aggregate(p.LootRevision,(n,l)=>unchecked(n*31+l.Id.GetHashCode()+31*(l.Uses??0)+(l.CanSwift?1:0)));
            return new SpellthiefPanel.Snapshot(level,sneak,Math.Max(1,sneak),used,level*2,p.DoubleRound==RoundStamp(u),p.Config,Methods(level),
                loot,p.ConfigRevision,rev,RoundStamp(u),p.LastResult,p.LastLootId);
        }
        public bool TryUpdate(UnitEntityData u,long expected,Configuration c,out string reason) {
            reason=null;if(!Visible(u)){reason=L("Selected character changed.","所选角色已变更。");return false;}
            var p=u.Ensure<SpellthiefHandPart>();if(p.ConfigRevision!=expected){reason=L("The setting changed. Please try again.","设置已变更，请重试。");return false;}
            int lv=Level(u);var methods=Methods(lv);
            if(c.Budget<0||c.Budget>Math.Max(1,u.Stats.SneakAttack.ModifiedValue)){reason=L("Not enough sneak attack dice.","当前偷袭骰不足。");return false;}
            bool Valid(Hand h)=>h.Method is Method.Auto or Method.Disabled||methods.Contains(h.Method);
            if(!Valid(c.First)||!Valid(c.Second)||lv<8&&c.Second.Method!=Method.Disabled){reason=L("This method has not been unlocked.","尚未解锁此手法。");return false;}
            if(c.First.Method==c.Second.Method&&c.First.Method is not (Method.Auto or Method.Disabled)){reason=L("Multiple theft requires two different methods.","多重盗取须选择两种不同手法。");return false;}
            p.Save(c);return true;
        }
        public bool TryUse(UnitEntityData unit,string lootId,long expectedLootRevision,bool swift,out string reason){
            reason=null;if(!Visible(unit)||Read(unit).LootRevision!=expectedLootRevision){reason=L("Your loot has changed. Please try again.","战利品已变更，请重试。");return false;} return SpellthiefCasting.TryInvoke(unit,lootId,swift,out reason);
        }
    }
    internal static string FormatTime(double seconds)=>seconds<60?L($"{Math.Max(0,Math.Ceiling(seconds))} sec",$"{Math.Max(0,Math.Ceiling(seconds))}秒"):L($"{Math.Ceiling(seconds/60)} min",$"{Math.Ceiling(seconds/60)}分钟");
    private sealed class SpellthiefTicker:MonoBehaviour {
        private float due;
        private void Update(){
            if(!Ready||Time.unscaledTime<due)return;due=Time.unscaledTime+.25f;
            var g=Game.Instance;if(g?.Player==null||g.IsLoadingSave||g.CurrentlyLoadedArea==null)return;
            void Safe(Action update){try{update();}catch(Exception e){Main.Log?.Error("[Spellthief] update "+e);}}
            Safe(SpellthiefEffects.Tick);Safe(SpellthiefStats.Tick);Safe(SpellthiefCasting.Tick);
        }
    }
}

[TypeId("97f134c011cf47ef947edaffdc52f496")]
public sealed class SpellthiefTouchTheft:AbilityApplyEffect {
    public override void Apply(AbilityExecutionContext context,TargetWrapper target)=>SpellthiefRuntime.Touch(context.MaybeCaster,target?.Unit);
}
[TypeId("ca31db484ece47a38a11ba8f805e65cd")]
public sealed class SpellthiefVoluntaryTheft:AbilityApplyEffect {
    public override void Apply(AbilityExecutionContext context,TargetWrapper target)=>SpellthiefRuntime.Voluntary(context.MaybeCaster,target?.Unit);
}
[TypeId("1728405d3b6d4a788434570cc275b020")]
public sealed class SpellthiefCounterEffect:AbilityApplyEffect,IReactionTriggerFilter {
    public bool MatchesReactionTrigger(UnitCommand command,UnitEntityData reactor,ReactionTrigger observed)=>command is UnitUseAbility u&&SpellthiefRuntime.CounterCandidate(reactor,u,out _,out _);
    // The native effect delivery is asynchronous. Stage only in the successful native
    // RuleCastSpell hook above while Core owns the actual UnitUseAbility cast scope.
    public override void Apply(AbilityExecutionContext context,TargetWrapper target) { }
}
