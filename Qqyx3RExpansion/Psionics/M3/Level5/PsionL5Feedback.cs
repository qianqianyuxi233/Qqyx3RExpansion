using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Feedback {
    internal const string Id="psychofeedback";
    internal static readonly StatType[] Stats={StatType.Strength,StatType.Dexterity,StatType.Constitution,
        StatType.Intelligence,StatType.Wisdom,StatType.Charisma};
    internal static readonly string[] Short={"STR","DEX","CON","INT","WIS","CHA"};
    private static readonly BlueprintBuff[] Burns=new BlueprintBuff[6], Gains=new BlueprintBuff[3];
    internal static int Chosen(int menu)=>menu&3;
    internal static int Other(int menu,int index)=>index<Chosen(menu)?index:index+1;
    internal static int Points(int menu,int index)=>(menu>>(2+5*index))&31;
    internal static int Total(int menu)=>Enumerable.Range(0,5).Sum(i=>Points(menu,i));
    internal static bool Format(int menu)=>menu>=0 && menu<(1<<27) && Chosen(menu)<3;
    internal static PsionicCastOptions Nudge(PsionicCastOptions value,int axis,int d) {
        int menu=value.MenuOption;
        if(axis==0) {
            int boost=Chosen(menu)+d;
            return boost is >=0 and <=2 ? new(0,boost) : new(-1,-1);
        }
        if(axis is <1 or >5) return new(-1,-1);
        int prior=Points(menu,axis-1);
        return prior+d is >=0 and <=31 ? new(0,menu+(d<<(2+5*(axis-1)))) : new(-1,-1);
    }
    internal static bool Valid(UnitEntityData unit,int ml,int menu,bool allowEmpty=false) {
        if(unit==null || !Format(menu) || (!allowEmpty && Total(menu)==0) || Total(menu)>ml
            || (!allowEmpty && Gains.Any(bp=>bp!=null && unit.Buffs.GetBuff(bp)?.Active==true)))return false;
        return Enumerable.Range(0,5).All(i=>unit.Stats.GetStat(Stats[Other(menu,i)]).ModifiedValue>Points(menu,i));
    }
    internal static void Configure() {
        var p=PsionL5.Powers.Single(x=>x.Id==Id);
        for(int i=0;i<Stats.Length;i++) {
            Burns[i]=PsionL5.Buff(Id,PsionL5.Prefix+(5130+i).ToString(), i==0 ? null : "burn."+i)
                .OnConfigure(bp=>bp.Stacking=StackingType.Stack)
                .AddComponent(new AddStatBonus {Stat=Stats[i],Value=-1,Descriptor=ModifierDescriptor.UntypedStackable})
                .Configure();
            if(i<3) Gains[i]=PsionL5.Buff(Id,PsionL5.Prefix+(5140+i).ToString(), "gain."+i)
                .AddComponent(new AddContextStatBonus {Stat=Stats[i],Descriptor=ModifierDescriptor.UntypedStackable,
                    Value=new ContextValue{ValueType=ContextValueType.Shared,ValueShared=AbilitySharedValue.StatBonus}})
                .Configure();
        }
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,9,false,false,
            (int extra,out PsionicEffect effect)=>{effect=new PsionicEffect(0,0,0,0,Id);return extra==0;}));
        PsionL4Attack.Ability(Id,p.Guid,p.En,p.Zh,
            "Increase one of STR, DEX or CON for 1 round per ML. In the psionic book, allocate an equal amount of ability burn to other scores, up to ML in total. Rest restores one point to each burned score; healing magic cannot remove burn.",
            "提高 STR、DEX 或 CON 之一，每 ML 持续 1 轮。在灵能典籍中给其他属性分配等量燃烧值，总量不超过 ML。每次休息各恢复 1 点，治疗法术不能移除燃烧。",
            PsionL5.Icon(Id),AbilityRange.Personal,false).SetCanTargetSelf(true)
            .AddComponent(new QqyxL5FeedbackRestriction()).AddComponent(PsionL4Attack.Mark(Id))
            .AddComponent(PsionL4Attack.Run(new QqyxL5FeedbackAction())).Configure();
    }
    internal static void Apply(UnitEntityData unit,ManifestPlan plan,MechanicsContext context) {
        int menu=plan.MenuOption,ml=plan.Source.ManifesterLevel;
        if(!Valid(unit,ml,menu))return;
        var applied=new List<Kingmaker.UnitLogic.Buffs.Buff>();
        bool ok=false;
        try {
            for(int i=0;i<5;i++)for(int n=0;n<Points(menu,i);n++) {
                var b=unit.Descriptor.AddBuff(Burns[Other(menu,i)],context);
                if(b==null)return;
                b.IsNotDispelable=true;
                applied.Add(b);
            }
            context[AbilitySharedValue.StatBonus]=Total(menu);
            var gain=unit.Descriptor.AddBuff(Gains[Chosen(menu)],context,TimeSpan.FromSeconds(6*ml));
            if(gain==null)return;
            gain.IsFromSpell=true;
            unit.Ensure<QqyxL5BurnRest>();
            ok=true;
        } finally {if(!ok)foreach(var b in applied)b.Remove();}
    }
    internal static void HealNaturally(UnitEntityData unit) {
        foreach(var bp in Burns)if(bp!=null)unit.Buffs.GetBuff(bp)?.Remove();
    }
}
public sealed class QqyxL5FeedbackRestriction:BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>ability?.Caster?.Unit is {} unit
        && PsionicAbilityAdapter.TryPlan(ability,out var plan)
        && PsionL5Feedback.Valid(unit,plan.Source.ManifesterLevel,plan.MenuOption);
    public string GetAbilityRestrictionUIText()=>PsionClass.Text("Choose a legal boost and burn allocation first.","请先在典籍里分配合法的属性增益和燃烧值。");
}
public sealed class QqyxL5FeedbackAction:ContextAction {
    public override string GetCaption()=> "Apply attribute boost and independent rest-healed burn";
    public override void RunAction() {
        if(Context?.SourceAbilityContext is {} cast && cast.MaybeCaster is {} unit &&
            PsionicHarmonyPatches.TryGetPlan(cast,out var plan)) PsionL5Feedback.Apply(unit,plan,Context);
    }
}
public sealed class QqyxL5BurnRest:UnitPart,IUnitRestHandler {
    public void HandleUnitRest(UnitEntityData unit) {
        if(unit==Owner && !unit.State.IsDead)PsionL5Feedback.HealNaturally(unit);
    }
}
