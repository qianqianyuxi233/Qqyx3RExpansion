using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL10 {
    internal const string Iron="ironclad-defense", Destruction="absolute-destruction", Slash="thousand-thought-slash-domain";
    private const string Prefix="34a8c489fa5645d39fc924e2276d";
    internal const string IronBlueprint=Prefix+"1001", DestructionBlueprint=Prefix+"1002", SlashBlueprint=Prefix+"1003";
    internal const string IronBuff=Prefix+"1011", SlashStun=Prefix+"1013";
    internal const int BaseCost=19, DestroyDice=40, SlashDice=25, Healing=12, Defense=6, SlashRange=120;
    internal static int DefenseBonus(int extra)=>Defense+extra/2;
    internal static int LongRange(int ml)=>400+40*ml;
    private static bool ready;

    internal static void Configure() {
        if (ready) return;
        Register(Iron);
        Register(Destruction);
        Register(Slash);

        var armorIcon=PsionPowers.RequireIcon("icon_ironclad_defense.png");
        var destructionIcon=PsionPowers.RequireIcon("icon_absolute_destruction.png");
        var slashingIcon=PsionPowers.RequireIcon("icon_thousand_thought_slash.png");
        var iron=Buff(Iron,IronBuff,"Ironclad Defense","铁壁防御",armorIcon)
            .AddComponent(new AddEffectFastHealing { Heal=Healing, Bonus=0 })
            .AddComponent(new PsionL10AdditiveResistance());
        foreach(var stat in new[]{StatType.AC,StatType.SaveFortitude,StatType.SaveReflex,StatType.SaveWill})
            iron.AddComponent(new AddContextStatBonus {
                Stat=stat,Descriptor=ModifierDescriptor.Insight,
                Value=new ContextValue { ValueType=ContextValueType.Shared,ValueShared=AbilitySharedValue.StatBonus },
            });
        iron.Configure();
        Buff(Slash,SlashStun,"Thousand-Thought Stun","千念震慑",slashingIcon)
            .AddComponent(new SpellDescriptorComponent { Descriptor=SpellDescriptor.Stun })
            .AddComponent(new AddCondition { Condition=UnitCondition.Stunned }).Configure();

        Ability(Iron,IronBlueprint,"Ironclad Defense","铁壁防御",
            "Psychokinesis. For 1 round per ML, gain fast healing 12 and a +6 insight bonus to AC and all saves. Also gain +6 spell resistance, added to any existing value. Each extra 2 PP raises the three bonuses by 1.",
            "心灵转化系。持续每 ML 1 轮，获得快速医疗 12、AC 和所有豁免的 +6 洞察加值，以及 +6 法术抗力（可在已有法术抗力上加算）。每额外投入 2 PP，三项加值各提高 1。",
            armorIcon,AbilityRange.Personal,UnitCommand.CommandType.Swift).SetCanTargetSelf(true).Configure();

        Area(Ability(Destruction,DestructionBlueprint,"Absolute Destruction","绝对毁灭",
            "Choose a point at long range. All creatures within 20 feet take 40d6 raw untyped damage, including allies. Every extra PP adds 2d6 damage. No save.",
            "远距指定一点。半径 20 英尺内的所有生物，包括友方，受到 40d6 无类型直接伤害。每额外投入 1 PP，伤害增加 2d6。没有豁免。",
            destructionIcon,AbilityRange.Long),20,TargetType.Any,Destruction).Configure();

        Area(Ability(Slash,SlashBlueprint,"Thousand-Thought Slash Domain","千念斩域",
            "Psychokinesis and Telepathy. Choose a point within 120 feet. Enemies within 30 feet take 25d6 slashing damage. Only enemies that take damage must save (Will) or be stunned for 1 round. Each extra PP adds 1d6 damage and raises the save DC by 1.",
            "心灵转化系、心灵附魔系。指定 120 英尺内一点。半径 30 英尺内的敌人受到 25d6 挥砍伤害。只有实际受到伤害的敌人才需进行意志豁免；失败则震慑 1 轮。每额外投入 1 PP，伤害增加 1d6，豁免 DC 提高 1。",
            slashingIcon,AbilityRange.Custom).OnConfigure(bp => {
                bp.CustomRange=SlashRange.Feet();
                bp.LocalizedSavingThrow=PsionClass.L("L10.Slash.Save","Will negates stun only","意志豁免仅抵消震慑");
            }),30,TargetType.Enemy,Slash).Configure();
        ready=true;
    }
    private static void Register(string id) => PsionicAbilityAdapter.RegisterPower(
        new PsionicPowerDefinition(id,BaseCost,false,id!=Destruction,(int extra,out PsionicEffect effect)=>{
            effect=new PsionicEffect(id==Destruction?DestroyDice+2*extra:id==Slash?SlashDice+extra:0,
                id==Iron?1:0,0,id==Slash?extra:0,id);
            return extra>=0 && (id!=Iron || extra%2==0);
        }));
    private static BuffConfigurator Buff(string id,string guid,string en,string zh,Sprite icon)=>
        BuffConfigurator.New("QqyxPsionL10Buff."+guid,guid)
            .SetDisplayName(PsionClass.L("L10.Buff."+id,en,zh)).SetIcon(icon)
            .OnConfigure(bp=>bp.Stacking=StackingType.Replace);
    private static AbilityConfigurator Ability(string id,string guid,string en,string zh,string descriptionEn,string descriptionZh,
        Sprite icon,AbilityRange range,UnitCommand.CommandType action=UnitCommand.CommandType.Standard)=>
        PsionL4Attack.Ability(id,guid,en,zh,descriptionEn,descriptionZh,icon,range,false,action)
            .AddComponent(PsionL4Attack.Mark(id)).AddComponent(PsionL4Attack.Run(new PsionL10Effect()));
    private static AbilityConfigurator Area(AbilityConfigurator ability,int radius,TargetType targets,string id)=>
        ability.SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(bp=>{
                bp.EffectOnEnemy=AbilityEffectOnUnit.Harmful;
                bp.EffectOnAlly=id==Destruction?AbilityEffectOnUnit.Harmful:AbilityEffectOnUnit.None;
            })
            .AddComponent(new PsionL10Area {
                Power=id,m_Radius=radius.Feet(),m_TargetType=targets,m_IncludeDead=false,
                m_Condition=new ConditionsChecker { Conditions=Array.Empty<Condition>() }
            });

    // Both range checks and area delivery use the same center for point and unit clicks.
    internal static bool TryAreaCenter(TargetWrapper target,out Vector3 point) {
        point=default;
        if(target==null)return false;
        if(target.IsUnit) {
            if(target.Unit is not { IsInGame:true } unit || unit.DestroyMark || unit.State.IsDead)return false;
            point=unit.Position;
        } else {
            point=target.Point;
        }
        return PsionL4Backfill.Finite(point);
    }

    internal static bool ValidTarget(ManifestPlan plan,UnitEntityData caster,TargetWrapper target) {
        if (plan==null || caster==null || target==null || plan.Source.ManifesterLevel<=0) return false;
        if (plan.Power.Id==Iron) return caster==target.Unit;
        if (plan.Power.Id is not (Destruction or Slash) || !TryAreaCenter(target,out var point)) return false;
        Vector3 offset=point-caster.Position;
        offset.y=0;
        float range=(plan.Power.Id==Destruction?LongRange(plan.Source.ManifesterLevel):SlashRange).Feet().Meters+caster.Corpulence;
        return offset.sqrMagnitude<=range*range;
    }
}

public sealed class PsionL10Area : AbilityTargetsAround {
    public string Power;
    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context,TargetWrapper anchor) {
        if(!PsionL10.TryAreaCenter(context.ClickedTarget??anchor,out var point))
            return Array.Empty<TargetWrapper>();
        if(Power==PsionL10.Destruction)
            return GameHelper.GetTargetsAround(point,AoERadius,true,false).Select(u=>new TargetWrapper(u));
        return base.Select(context,new TargetWrapper(point));
    }
}

public sealed class PsionL10Effect : ContextAction {
    public override string GetCaption()=> "Resolve a tenth-rank manifestation";
    public override void RunAction() {
        var cast=Context?.SourceAbilityContext;
        if(cast?.MaybeCaster is not { } caster || Target?.Unit is not { } target ||
            !PsionicHarmonyPatches.TryGetPlan(cast,out var plan)) return;
        int extra=plan.Cost-plan.Power.BaseCost;
        if(plan.Power.Id==PsionL10.Iron) {
            if(target!=caster)return;
            Context[AbilitySharedValue.StatBonus]=PsionL10.DefenseBonus(extra);
            PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
                m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionL10.IronBuff),UseDurationSeconds=true,
                DurationSeconds=6f*plan.Source.ManifesterLevel,
            },plan.Power).RunAction();
            return;
        }
        bool slash=plan.Power.Id==PsionL10.Slash;
        if((!slash && plan.Power.Id!=PsionL10.Destruction) || (slash && !caster.IsEnemy(target)) ||
            target.State.IsDead || !target.IsInGame) return;
        var formula=new DiceFormula(plan.Effect.DamageDice,DiceType.D6);
        BaseDamage raw=slash
            ? new PhysicalDamage(new ModifiableDiceFormula(formula),0,PhysicalDamageForm.Slashing)
            : new DirectDamage(formula);
        var damage=Context.TriggerRule(new RuleDealDamage(caster,target,new DamageBundle(new[]{raw}) { IsAoE=true }) {
            IgnoreDamageReduction=!slash,DisableSneakDamage=true,DisablePrecisionDamage=true,
            SourceAbility=cast.SourceAbility,Reason=Context,
        });
        if(!slash || damage.Result<=0 || target.State.IsDead || target.State.MarkedForDeath)return;
        if(Context.TriggerRule(new RuleSavingThrow(target,SavingThrowType.Will,plan.DifficultyClass) { Reason=Context }).IsPassed)return;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionL10.SlashStun),UseDurationSeconds=true,DurationSeconds=6,
        },plan.Power).RunAction();
    }
}

public sealed class PsionL10AdditiveResistance : UnitFactComponentDelegate<PsionL10AdditiveResistance.State> {
    public sealed class State {
        [JsonProperty] public int? Holder;
        [JsonProperty] public int? Bonus;
    }
    public override void OnTurnOn()=>Attach();
    public override void OnPostLoad() { if(Fact.IsActive)Attach(); }
    private void Attach() {
        int value=Fact.MaybeContext?[AbilitySharedValue.StatBonus]??0;
        if(value<=0)return;
        var sr=Owner.Ensure<UnitPartSpellResistance>();
        if(Data.Holder is { } holder && sr.SRs.Any(x=>x.Id==holder && x.FactId==Fact.UniqueId) &&
            Data.Bonus is { } active && sr.Bonuses.TryGetValue(active,out int existing) && existing==value)return;
        // Preserve the part if another SR buff expires first. This has no base value;
        // the independent bonus is added by native SR resolution to its current maximum.
        int sentinel=sr.AddResistance(0,Fact.UniqueId,null,null,null);
        if(Data.Bonus is { } oldBonus)sr.RemoveBonus(oldBonus);
        if(Data.Holder is { } oldHolder && sr.SRs.Any(x=>x.Id==oldHolder && x.FactId==Fact.UniqueId))sr.Remove(oldHolder);
        Data.Holder=sentinel;
        Data.Bonus=sr.SetBonus(value);
    }
    public override void OnTurnOff() {
        var sr=Owner.Get<UnitPartSpellResistance>();
        if(Data.Bonus is { } bonus)sr?.RemoveBonus(bonus);
        if(Data.Holder is { } holder && sr!=null && sr.SRs.Any(x=>x.Id==holder && x.FactId==Fact.UniqueId))sr.Remove(holder);
        Data.Bonus=Data.Holder=null;
    }
}

