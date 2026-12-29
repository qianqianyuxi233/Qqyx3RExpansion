using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Current {
    internal const string Id="energy-current", Bp=PsionL5.Prefix+"5014", Channel=PsionL5.Prefix+"5114",
        Maintain=PsionL5.Prefix+"5150", Stop=PsionL5.Prefix+"5151";
    private static readonly (PsionEnergy Energy,string En,string Zh,SpellDescriptor Descriptor)[] Energies={
        (PsionEnergy.Cold,"Cold","寒冷",SpellDescriptor.Cold),
        (PsionEnergy.Electricity,"Electricity","电击",SpellDescriptor.Electricity),
        (PsionEnergy.Fire,"Fire","火焰",SpellDescriptor.Fire),
        (PsionEnergy.Sonic,"Sonic","音波",SpellDescriptor.Sonic),
    };
    internal static BlueprintBuff ChannelBuff { get;private set; }
    [ThreadStatic] internal static bool PulseChecking;
    internal static bool Valid(UnitEntityData caster,UnitEntityData target,int ml) =>
        caster!=null && target is { IsInGame:true,Suppressed:false } && !target.State.IsDead &&
        caster.IsEnemy(target) && caster.HoldingState==target.HoldingState && caster.HasLOS(target) &&
        caster.DistanceTo(target)<=(25+5*(ml/2)).Feet().Meters+target.Corpulence;
    internal static void Configure() {
        var p=PsionL5.Powers.Single(x=>x.Id==Id);
        var icon=PsionL5.Icon(Id);
        var variants=Enumerable.Range(0,4).Select(i=>PsionL5.Prefix+(5152+i).ToString()).ToArray();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,9,true,false,
            (int extra,out PsionicEffect effect)=>{
                effect=new PsionicEffect(9+extra,0,0,0,Id);return extra>=0;
            }));
        const string en="Maintain up to 1 round per ML, spending a full-round action each subsequent round. Hit a primary enemy for 9d6, and a secondary enemy within 15 feet for half the primary's final damage before HP absorption, with separate saves. Buy additional dice or secondary targets in the book.";
        const string zh="每 ML 最多专注 1 轮，后续每轮用整轮动作维持。主敌人受 9d6，15 英尺内次目标取主目标扣除临时生命前的结算伤害的一半，并独立豁免。在典籍中分配额外骰和次目标。";
        AbilityConfigurator Menu(string key,string id,string name,string cn)=>PsionL4Attack.Ability(key,id,name,cn,en,zh,icon,AbilityRange.Close,true)
            .SetCanTargetEnemies(true);
        Menu(Id,Bp,p.En,p.Zh).AddComponent(new AbilityVariants {
            m_Variants=variants.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray(),
        }).Configure();
        for(int i=0;i<variants.Length;i++) {
            var e=Energies[i];
            Menu(Id+"."+e.En,variants[i],p.En+" — "+e.En,p.Zh+" · "+e.Zh)
                .SetSpellDescriptor(e.Descriptor)
                .SetLocalizedSavingThrow(PsionClass.L(Id+"."+e.En+".Save",i==0?"Fortitude half":"Reflex half",i==0?"强韧减半":"反射减半"))
                .OnConfigure(bp=>bp.m_Parent=BlueprintTool.GetRef<BlueprintAbilityReference>(Bp))
                .AddComponent(PsionL4Attack.Mark(Id,e.Energy))
                .AddComponent(PsionL4Attack.Run(new QqyxL5CurrentStart())).Configure();
        }
        foreach(bool stop in new[]{false,true})
            AbilityConfigurator.New("QqyxPsionL5.Current."+(stop?"Stop":"Maintain"),stop?Stop:Maintain)
                .SetDisplayName(PsionClass.L(Id+(stop?".Stop":".Maintain"),stop?"End Energy Current":"Maintain Energy Current",stop?"结束能量乱流":"维持能量乱流"))
                .SetIcon(icon).SetType(AbilityType.Special).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
                .SetActionType(stop?Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Free:
                    Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Standard)
                .OnConfigure(bp=>{bp.SetIsFullRoundAction(!stop);bp.m_AutoUseIsForbidden=true;})
                .AddComponent(new QqyxL5CurrentRestriction{Stop=stop})
                .AddComponent(PsionL4Attack.Run(new QqyxL5CurrentContinue{Stop=stop})).Configure();
        ChannelBuff=PsionL5.Buff(Id,Channel)
            .AddComponent(new AddFacts {m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(Maintain),BlueprintTool.GetRef<BlueprintUnitFactReference>(Stop)}})
            .AddComponent(new QqyxL5CurrentDamage()).Configure();
    }
    [HarmonyPatch(typeof(RuleSpellResistanceCheck),nameof(RuleSpellResistanceCheck.OnTrigger))]
    private static class DelayResistance {
        private static void Prefix(RuleSpellResistanceCheck __instance) {
            if(!PulseChecking && PsionicAbilityAdapter.Mark(__instance.Context?.SourceAbilityContext?.Ability)?.PowerId==Id)
                __instance.IgnoreSpellResistance=true;
        }
    }
    [HarmonyPatch(typeof(UnitBuffsController),nameof(UnitBuffsController.TickOnUnit))]
    private static class Tick {
        private static void Postfix(UnitEntityData unit)=>unit?.Get<QqyxL5CurrentState>()?.Tick();
    }
    [HarmonyPatch(typeof(UnitUseAbility),"OnStart")]
    private static class ConcentrationOverwrite {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(UnitUseAbility __instance,bool __runOriginal) {
            if(__runOriginal && !__instance.IsFinished && !__instance.Cutscene &&
                __instance.Ability?.Blueprint.Type is AbilityType.Spell or AbilityType.SpellLike)
                __instance.Executor.Get<QqyxL5CurrentState>()?.End();
        }
    }
}

public sealed class QqyxL5CurrentStart:ContextAction {
    public override string GetCaption()=> "Start the sustained psionic energy arc";
    public override void RunAction() {
        var cast=Context?.SourceAbilityContext;
        if(cast?.MaybeCaster is not {} caster || !PsionicHarmonyPatches.TryGetPlan(cast,out var plan))return;
        var selected=PsionL2Targeting.Targets(cast);
        if(selected.Count!=2+plan.MenuOption || !selected.All(x=>PsionL5Current.Valid(caster,x,plan.Source.ManifesterLevel)))return;
        var part=caster.Ensure<QqyxL5CurrentState>();part.End();
        var buff=caster.Descriptor.AddBuff(PsionL5Current.ChannelBuff,Context,TimeSpan.FromSeconds(6*(plan.Source.ManifesterLevel+1)));
        if(buff!=null)part.Start(buff,plan,selected,PsionicAbilityAdapter.Mark(cast.Ability).Energy);
    }
}
public sealed class QqyxL5CurrentRestriction:BlueprintComponent,IAbilityRestriction {
    public bool Stop;
    public bool IsAbilityRestrictionPassed(AbilityData a)=>a?.Caster?.Unit.Get<QqyxL5CurrentState>() is {} part && (Stop?part.Active:part.CanMaintain);
    public string GetAbilityRestrictionUIText()=>PsionClass.Text("No Energy Current to maintain this round.","本轮没有可维持的能量乱流。");
}
public sealed class QqyxL5CurrentContinue:ContextAction {
    public bool Stop;
    public override string GetCaption()=>Stop?"End the sustained energy arc":"Maintain the sustained energy arc";
    public override void RunAction() {
        var p=Context?.MaybeCaster?.Get<QqyxL5CurrentState>();
        if(Stop)p?.End();else p?.Maintain();
    }
}
public sealed class QqyxL5CurrentState:UnitPart,ITurnBasedUnitTurnEndedHandler,IGlobalSubscriber {
    [JsonProperty] private string instance,area;
    [JsonProperty] private int ml,dc,dice,round,secondary;
    [JsonProperty] private bool paid,tb,bolstered;
    [JsonProperty] private TimeSpan next;
    [JsonProperty] private PsionEnergy energy;
    [JsonProperty] private List<UnitReference> picks=new();
    [JsonProperty] private Dictionary<string,bool> penetrated=new();
    internal Buff Focus=>Owner?.Buffs.Enumerable.FirstOrDefault(b=>b.UniqueId==instance && b.Blueprint==PsionL5Current.ChannelBuff);
    internal bool Active=>Focus is {Active:true,IsSuppressed:false};
    private static TimeSpan Now=>Game.Instance.TimeController.GameTime;
    internal bool CanMaintain=>Active && Owner.State.CanAct && round<ml &&
        (tb?!paid:Now>=next && Now<next+TimeSpan.FromSeconds(7));
    internal void Start(Buff buff,ManifestPlan p,IReadOnlyList<UnitEntityData> selected,PsionEnergy type) {
        instance=buff.UniqueId; area=PsionL2BrainLock.Area;ml=p.Source.ManifesterLevel;dc=p.DifficultyClass;
        bolstered=p.Bolstered; secondary=1+p.MenuOption;dice=p.Effect.DamageDice-4*p.MenuOption;energy=type;
        picks=selected.Select(x=>new UnitReference(x)).ToList();penetrated.Clear();
        round=0;paid=false;tb=CombatController.IsInTurnBasedCombat(); Pulse();
    }
    internal void Maintain() { if(CanMaintain)Pulse(); }
    internal void End() {
        var buff=Focus;instance=null;
        buff?.Remove();picks.Clear();penetrated.Clear();paid=false;
    }
    internal void Tick() {
        if(instance==null || Game.Instance.IsLoadingSave)return;
        if(!Active || !Owner.IsInGame || !Owner.State.CanAct || area!=PsionL2BrainLock.Area
            || tb!=CombatController.IsInTurnBasedCombat() || (!tb && Now>=next+TimeSpan.FromSeconds(7)))End();
    }
    public void HandleUnitTurnEnded(UnitEntityData unit) {
        if(unit!=Owner || !tb || !Active)return;
        if(!paid || round>=ml)End();else paid=false;
    }
    private bool Eligible(UnitEntityData u)=>PsionL5Current.Valid(Owner,u,ml);
    private static bool Nearby(UnitEntityData a,UnitEntityData b)=>a!=b && a.DistanceTo(b)<=15.Feet().Meters && a.HasLOS(b);
    private void Pulse() {
        var c=Focus?.Context;
        if(c==null)return;
        round++;paid=true;next=Now+TimeSpan.FromSeconds(6);
        var pool=Game.Instance.State.Units.Where(Eligible).OrderBy(u=>Owner.DistanceTo(u)).ThenBy(u=>u.UniqueId).ToArray();
        var primary=picks.FirstOrDefault().Value;
        if(!Eligible(primary))primary=pool.FirstOrDefault();
        if(primary==null){End();return;}
        var secondaryTargets=picks.Skip(1).Select(x=>x.Value).Concat(pool).Where(u=>Eligible(u)&&Nearby(primary,u))
            .Distinct().Take(secondary).ToArray();
        var attacked=new List<UnitReference>();
        int per=energy is PsionEnergy.Cold or PsionEnergy.Fire ? 1 : energy==PsionEnergy.Sonic ? -1 : 0;
        int damage=Hit(c,primary,dice,per*dice);
        attacked.Add(new UnitReference(damage>0&&!primary.State.IsDead?primary:null));
        foreach(var other in secondaryTargets)
            if(damage>0 && Hit(c,other,0,damage/2)>0 && !other.State.IsDead)attacked.Add(new UnitReference(other));
        picks=attacked;
        if (round>=ml && !tb)End();
    }
    private int Hit(Kingmaker.UnitLogic.Mechanics.MechanicsContext c, UnitEntityData target,int count,int bonus) {
        if(!penetrated.TryGetValue(target.UniqueId,out bool allowed)) {
            PsionL5Current.PulseChecking=true;
            try {allowed=!c.TriggerRule(new RuleSpellResistanceCheck(c,target)).IsSpellResisted;}
            finally {PsionL5Current.PulseChecking=false;}
            penetrated[target.UniqueId]=allowed;
        }
        if(!allowed)return 0;
        var check=c.TriggerRule(new RuleSavingThrow(target,energy==PsionEnergy.Cold?SavingThrowType.Fortitude:SavingThrowType.Reflex,dc){Reason=c});
        if(check.IsPassed&&check.Evasion)return 0;
        var kind=PsionL4Attack.EnergyType(energy).Energy;
        return c.TriggerRule(new RuleDealDamage(Owner,target,new EnergyDamage(new DiceFormula(count,count==0?DiceType.Zero:DiceType.D6),bonus+PsionM4Bolster.Flat(c,bolstered,count),kind)){
            SourceAbility=c.SourceAbility,HalfBecauseSavingThrow=check.IsPassed||check.ImprovedEvasion,DisableSneakDamage=true,
        }).Result;
    }
}
public sealed class QqyxL5CurrentDamage:UnitBuffComponentDelegate,
    ITargetRulebookHandler<RuleDealDamage>,IRulebookHandler<RuleDealDamage>,ISubscriber,ITargetRulebookSubscriber {
    public void OnEventAboutToTrigger(RuleDealDamage evt){ }
    public void OnEventDidTrigger(RuleDealDamage evt) {
        if(evt.Result<=0 || evt.Target!=Owner || Owner.Get<QqyxL5CurrentState>() is not {} p || p.Focus!=Buff)return;
        var a=Buff.Context?.SourceAbilityContext?.Ability;
        if(a==null || !Rulebook.Trigger(new RuleCheckConcentration(Owner,a,evt){CustomDC=10+evt.Result}).Success)p.End();
    }
}
