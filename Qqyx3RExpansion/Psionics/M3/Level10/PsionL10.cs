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
    // Original 1011 stays registered with the exact published components and descriptors.
    // The expansion variant is a different fact, so an existing active save retains its
    // original bonuses until it expires or a successful replacement is manifested.
    internal const string IronExpandedBuff=Prefix+"1014";
    internal static string CurrentIronBuff=>Main.ExpandedPsionicsEnabled?IronExpandedBuff:IronBuff;
    internal const int BaseCost=19, DestroyDice=40, SlashDice=25, Healing=12, Defense=6, SlashRange=120;
    internal static int DefenseBonus(int extra)=>Defense+extra/2;
    internal static int LongRange(int ml)=>400+40*ml;
    internal static readonly (string Guid,PsionEnergy Energy,SpellDescriptor Descriptor,string En,string Zh)[] DestructionVariants={
        (Prefix+"1020",PsionEnergy.None,SpellDescriptor.None,"Untyped","无属性"),
        (Prefix+"1021",PsionEnergy.Cold,SpellDescriptor.Cold,"Cold","寒冷"),
        (Prefix+"1022",PsionEnergy.Electricity,SpellDescriptor.Electricity,"Electricity","电击"),
        (Prefix+"1023",PsionEnergy.Fire,SpellDescriptor.Fire,"Fire","火焰"),
        (Prefix+"1024",PsionEnergy.Sonic,SpellDescriptor.Sonic,"Sonic","音波"),
    };
    internal static bool IsExpandedDestructionVariant(BlueprintAbility ability)=>ability!=null &&
        DestructionVariants.Any(v=>v.Guid==ability.AssetGuid.ToString());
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

        // Always register both variants, including with the expansion disabled. Otherwise
        // a save made while an expanded buff was active would lose its blueprint.
        AzataMysticDescriptor.Register();
        var expandedIron=Buff(Iron+".Expanded",IronExpandedBuff,"Ironclad Defense","铁壁防御",NewResourceArt.For(IronExpandedBuff,armorIcon))
            .SetDescription(PsionClass.L("L10.Buff.IronExpanded.Desc",
                "Fast healing and mystic bonuses to AC, saving throws and spell resistance.",
                "快速医疗；AC、所有豁免及法术抗力获得神秘加值。"))
            .AddComponent(new AddEffectFastHealing { Heal=Healing, Bonus=0 })
            .AddComponent(new PsionL10MysticResistance());
        foreach(var stat in new[]{StatType.AC,StatType.SaveFortitude,StatType.SaveReflex,StatType.SaveWill})
            expandedIron.AddComponent(new AddContextStatBonus {
                Stat=stat, Descriptor=AzataMysticDescriptor.Value,
                Value=new ContextValue { ValueType=ContextValueType.Shared,ValueShared=AbilitySharedValue.StatBonus },
            });
        expandedIron.Configure();

        Buff(Slash,SlashStun,"Thousand-Thought Stun","千念震慑",slashingIcon)
            .AddComponent(new SpellDescriptorComponent { Descriptor=SpellDescriptor.Stun })
            .AddComponent(new AddCondition { Condition=UnitCondition.Stunned }).Configure();

        Ability(Iron,IronBlueprint,"Ironclad Defense","铁壁防御",
            "Psychokinesis. For 1 round per ML, gain fast healing 12 and a +6 insight bonus to AC and all saves. Also gain +6 spell resistance, added to any existing value. Each extra 2 PP raises the three bonuses by 1.",
            "心灵转化系。持续每 ML 1 轮，获得快速医疗 12、AC 和所有豁免的 +6 洞察加值，以及 +6 法术抗力（可在已有法术抗力上加算）。每额外投入 2 PP，三项加值各提高 1。",
            armorIcon,AbilityRange.Personal,UnitCommand.CommandType.Swift).SetCanTargetSelf(true)
            .SetDescription(Main.ExpandedPsionicsEnabled
                ? PsionLearning.Description(Iron+".Expanded",
                    "Psychokinesis. For 1 round per ML, gain fast healing 12 and a +6 mystic bonus to AC, all saves and spell resistance (added to existing spell resistance). Mystic bonuses of the same kind do not stack. Each extra 2 PP raises the three bonuses by 1.",
                    "心灵转化系。持续每 ML 1 轮，获得快速医疗 12、AC、所有豁免及法术抗力的 +6 神秘加值（可在已有法术抗力上加算）。同类型神秘加值不叠加。每额外投入 2 PP，三项加值各提高 1。")
                : PsionLearning.Description(Iron+".Basic",
                    "Psychokinesis. For 1 round per ML, gain fast healing 12 and a +6 insight bonus to AC and all saves. Also gain +6 spell resistance, added to any existing value. Each extra 2 PP raises the three bonuses by 1.",
                    "心灵转化系。持续每 ML 1 轮，获得快速医疗 12、AC 和所有豁免的 +6 洞察加值，以及 +6 法术抗力（可在已有法术抗力上加算）。每额外投入 2 PP，三项加值各提高 1。"))
            .Configure();

        // Keep the published root's original raw effect and identity. The five new
        // children stay registered even when disabled, but only appear as options ON.
        const string destructionEn="Choose a point at long range. All creatures within 20 feet take 40d6 raw untyped damage, including allies. Every extra PP adds 2d6 damage. No save.";
        const string destructionZh="远距指定一点。半径 20 英尺内的所有生物，包括友方，受到 40d6 无类型直接伤害。每额外投入 1 PP，伤害增加 2d6。没有豁免。";
        foreach(var v in DestructionVariants) {
            string key=Destruction+"."+v.Energy;
            string en=v.Energy==PsionEnergy.None?destructionEn:
                $"Choose a point at long range. All creatures within 20 feet take 40d6 {v.En.ToLowerInvariant()} damage, including allies. Every extra PP adds 2d6 damage. No save or spell resistance. Normal energy resistance and immunity apply.";
            string zh=v.Energy==PsionEnergy.None?destructionZh:
                $"远距指定一点。半径 20 英尺内的所有生物，包括友方，受到 40d6 {v.Zh}伤害。每额外投入 1 PP，伤害增加 2d6。无豁免、无法术抗力检定；正常结算对应元素抗性及免疫。";
            string displayZh=v.Energy switch {
                PsionEnergy.Fire=>"绝对毁灭·焚界",
                PsionEnergy.Cold=>"绝对毁灭·霜寂",
                PsionEnergy.Electricity=>"绝对毁灭·雷殛",
                PsionEnergy.Sonic=>"绝对毁灭·崩音",
                _=>"绝对毁灭"
            };
            var leaf=PsionL4Attack.Ability(key,v.Guid,"Absolute Destruction — "+v.En,displayZh,en,zh,
                NewResourceArt.For(v.Guid,destructionIcon),AbilityRange.Long,false)
                .OnConfigure(bp=>bp.m_Parent=BlueprintTool.GetRef<BlueprintAbilityReference>(DestructionBlueprint))
                .AddComponent(PsionL4Attack.Mark(Destruction,v.Energy)).AddComponent(PsionL4Attack.Run(new PsionL10Effect()));
            if(v.Descriptor!=SpellDescriptor.None)leaf.AddComponent(new SpellDescriptorComponent { Descriptor=v.Descriptor });
            Area(leaf,20,TargetType.Any,Destruction).Configure();
        }
        var destruction=Area(Ability(Destruction,DestructionBlueprint,"Absolute Destruction","绝对毁灭",
            destructionEn,destructionZh,destructionIcon,AbilityRange.Long),20,TargetType.Any,Destruction);
        if(Main.ExpandedPsionicsEnabled)destruction
            .SetDescription(PsionLearning.Description(Destruction+".Expanded",
                "Choose raw untyped, cold, electricity, fire or sonic. All creatures within 20 feet of the selected long-range point take 40d6 damage, including allies. Each extra PP adds 2d6. No save or spell resistance. Elemental variants are subject to energy resistance and immunity.",
                "选择无属性、寒冷、电击、火焰或音波。远距指定一点，半径 20 英尺内所有生物（含友方）受到 40d6 伤害。每额外投入 1 PP，增加 2d6。无豁免与法术抗力检定；元素变体正常受到元素抗性与免疫影响。"))
            .AddComponent(new AbilityVariants { m_Variants=DestructionVariants.Select(v=>BlueprintTool.GetRef<BlueprintAbilityReference>(v.Guid)).ToArray() });
        destruction.Configure();

        const string slashEn="Psychokinesis and Telepathy. Choose a point within 120 feet. Enemies within 30 feet take 25d6 slashing damage. Only enemies that take damage must save (Will) or be stunned for 1 round. Each extra PP adds 1d6 damage and raises the save DC by 1.";
        const string slashZh="心灵转化系、心灵附魔系。指定 120 英尺内一点。半径 30 英尺内的敌人受到 25d6 挥砍伤害。只有实际受到伤害的敌人才需进行意志豁免；失败则震慑 1 轮。每额外投入 1 PP，伤害增加 1d6，豁免 DC 提高 1。";
        var slash=Ability(Slash,SlashBlueprint,"Thousand-Thought Slash Domain","千念斩域",slashEn,slashZh,
            slashingIcon,AbilityRange.Custom).OnConfigure(bp => {
                bp.CustomRange=SlashRange.Feet();
                bp.LocalizedSavingThrow=Main.ExpandedPsionicsEnabled?
                    PsionClass.L("L10.Slash.Save.Expanded","Will avoids death, then takes damage","意志豁免成功仍受伤，失败直接死亡"):
                    PsionClass.L("L10.Slash.Save","Will negates stun only","意志豁免仅抵消震慑");
            });
        if(Main.ExpandedPsionicsEnabled)slash.SetDescription(PsionLearning.Description(Slash+".Expanded",
            "Psychokinesis and Telepathy. Choose a point within 120 feet. Each enemy within 30 feet makes a Will save. On failure it dies; on success it takes 25d6 slashing damage. Death-effect immunity does not protect against this power. No spell resistance. Each extra PP adds 1d6 damage and 1 DC.",
            "心灵转化系、心灵附魔系。指定 120 英尺内一点，半径 30 英尺内的每名敌人进行意志豁免。失败则直接死亡；成功则受到 25d6 挥砍伤害。本异能不属于即死效果，且无法术抗力检定。每额外投入 1 PP，伤害增加 1d6，豁免 DC 提高 1。"));
        Area(slash,30,TargetType.Enemy,Slash).Configure();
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
        if(!Main.ExpandedPsionicsEnabled && PsionL10.IsExpandedDestructionVariant(cast.SourceAbility))return;
        int extra=plan.Cost-plan.Power.BaseCost;
        if(plan.Power.Id==PsionL10.Iron) {
            if(target!=caster)return;
            Context[AbilitySharedValue.StatBonus]=PsionL10.DefenseBonus(extra);
            string selected=PsionL10.CurrentIronBuff;
            string other=Main.ExpandedPsionicsEnabled?PsionL10.IronBuff:PsionL10.IronExpandedBuff;
            PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
                m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(selected),UseDurationSeconds=true,
                DurationSeconds=6f*plan.Source.ManifesterLevel,
            },plan.Power).RunAction();
            // Native Replace handles recasts of the same variant. Both GUIDs coexist in
            // the database, but never stack on the unit after a successful recast.
            if(target.Buffs.Enumerable.Any(b=>b.Blueprint.AssetGuid.ToString()==selected))
                foreach(var prior in target.Buffs.Enumerable.Where(b=>b.Blueprint.AssetGuid.ToString()==other).ToArray())
                    prior.Remove();
            return;
        }
        bool slash=plan.Power.Id==PsionL10.Slash;
        if((!slash && plan.Power.Id!=PsionL10.Destruction) || (slash && !caster.IsEnemy(target)) ||
            target.State.IsDead || !target.IsInGame) return;
        if(slash && Main.ExpandedPsionicsEnabled &&
            !Context.TriggerRule(new RuleSavingThrow(target,SavingThrowType.Will,plan.DifficultyClass) { Reason=Context }).IsPassed) {
            // Native kill retains engine death/plot safeguards and time-stop protection.
            // Do not tag the ability with the Death descriptor or test ordinary death-effect immunity.
            new ContextActionKill().RunAction();
            return;
        }
        var formula=new DiceFormula(plan.Effect.DamageDice,DiceType.D6);
        var energy=cast.SourceAbility?.GetComponent<PsionicAbilityComponent>()?.Energy??PsionEnergy.None;
        int bolsterFlat=PsionM4Bolster.Flat(Context,plan.Bolstered,formula.Rolls);
        BaseDamage raw=slash
            ? new PhysicalDamage(new ModifiableDiceFormula(formula),bolsterFlat,PhysicalDamageForm.Slashing)
            : energy switch {
                PsionEnergy.Cold=>new EnergyDamage(formula,bolsterFlat,DamageEnergyType.Cold),
                PsionEnergy.Electricity=>new EnergyDamage(formula,bolsterFlat,DamageEnergyType.Electricity),
                PsionEnergy.Fire=>new EnergyDamage(formula,bolsterFlat,DamageEnergyType.Fire),
                PsionEnergy.Sonic=>new EnergyDamage(formula,bolsterFlat,DamageEnergyType.Sonic),
                _=>new DirectDamage(formula,bolsterFlat),
            };
        var damage=Context.TriggerRule(new RuleDealDamage(caster,target,new DamageBundle(new[]{raw}) { IsAoE=true }) {
            IgnoreDamageReduction=!slash && energy==PsionEnergy.None,DisableSneakDamage=true,DisablePrecisionDamage=true,
            SourceAbility=cast.SourceAbility,Reason=Context,
        });
        if(!slash || Main.ExpandedPsionicsEnabled || damage.Result<=0 || target.State.IsDead || target.State.MarkedForDeath)return;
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

