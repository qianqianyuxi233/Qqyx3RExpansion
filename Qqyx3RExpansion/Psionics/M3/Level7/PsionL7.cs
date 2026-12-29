using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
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
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL7 {
    internal const string Decerebrate="decerebrate", MindBlank="mind-blank-personal",
        Eyes="eyes-of-basilisk", Oak="oak-body", Ultra="ultrablast";
    internal const string Prefix="27c6eb2a1ce24b968fa05f077450";
    internal const string DecerebrateBuff=Prefix+"0711", MindBlankBuff=Prefix+"0712", EyesBuff=Prefix+"0713",
        OakBuff=Prefix+"0714", GazeCooldown=Prefix+"0715", GazeBlueprint=Prefix+"0723",
        DismissEyes=Prefix+"0733", DismissOak=Prefix+"0734";
    internal const string Petrified="ea0361160ee769242b6de33b4e82c093";
    internal const SpellDescriptor NullMind=SpellDescriptor.MindAffecting | SpellDescriptor.Emotion | SpellDescriptor.Fear |
        SpellDescriptor.NegativeEmotion | SpellDescriptor.Charm | SpellDescriptor.Compulsion;
    internal static readonly PsionLearning.Power[] Powers={
        new(Decerebrate,Prefix+"0701","Decerebrate","切脑术",7,13,0),
        new(MindBlank,Prefix+"0702","Personal Mind Blank","个人心灵屏障",7,13,0),
        new(Eyes,Prefix+"0703","Eyes of the Basilisk","石化蜥蜴之眼",7,13,0),
        new(Oak,Prefix+"0704","Oak Body","橡木身躯",7,13,1),
        new(Ultra,Prefix+"0705","Ultrablast","超频震爆",7,13,1),
    };
    internal static UnityEngine.Sprite Icon(string id)=>PsionPowers.RequireIcon("icon_"+id.Replace('-','_')+".png");
    private static BuffConfigurator Buff(string id,string guid,string en,string zh)=>BuffConfigurator.New("QqyxPsionL7Buff."+id,guid)
        .SetDisplayName(PsionClass.L("L7.Buff."+id,en,zh)).SetIcon(Icon(id.Split('.')[0]))
        .OnConfigure(bp=>bp.Stacking=StackingType.Replace);
    internal static Buff Find(UnitEntityData caster,string id) {
        if(caster==null)return null;
        var guid=BlueprintGuid.Parse(id);
        return caster.Buffs.Enumerable.FirstOrDefault(b=>b.Blueprint.AssetGuid==guid);
    }
    internal static bool IsProtectedFromScrying(UnitEntityData caster)=>Active(caster,MindBlankBuff);
    internal static bool Active(UnitEntityData caster,string id)=>Find(caster,id)?.Active==true;
    private static bool Live(UnitEntityData u)=>u is { IsInGame:true } && !u.State.IsDead;
    internal static bool ValidTarget(ManifestPlan plan,UnitEntityData caster,TargetWrapper target) {
        var u=target?.Unit;
        return plan?.Power.Id switch {
            Decerebrate => caster!=null && u!=caster && Live(u) && PsionL4Attack.Living(u),
            MindBlank or Eyes or Oak or Ultra => caster!=null && u==caster,
            _ => false,
        };
    }

    internal static void Configure() {
        Buff(Decerebrate,DecerebrateBuff,"Decerebrated","脑干受损")
            .AddComponent(new AddCondition { Condition=UnitCondition.CantAct })
            .AddComponent(new AddCondition { Condition=UnitCondition.CantMove })
            .AddComponent(new AddCondition { Condition=UnitCondition.Helpless })
            .AddComponent(new AddCondition { Condition=UnitCondition.Blindness })
            .AddComponent(new QqyxDecerebrateEnd()).Configure();
        Buff(MindBlank,MindBlankBuff,"Personal Mind Blank","个人心灵屏障")
            .AddComponent(new SpellImmunityToSpellDescriptor { Descriptor=NullMind })
            .AddComponent(new BuffDescriptorImmunity { Descriptor=NullMind }).Configure();
        Buff(Eyes,EyesBuff,"Eyes of the Basilisk","石化蜥蜴之眼")
            .AddComponent(new AddFacts { m_Facts=new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(GazeBlueprint) } }).Configure();
        Buff(Eyes+".cooldown",GazeCooldown,"Gaze Used","本轮已凝视")
            .OnConfigure(bp=>bp.m_Flags|=BlueprintBuff.Flags.HiddenInUi).Configure();
        PsionL7Oak.Configure(Buff(Oak,OakBuff,"Oak Body","橡木身躯"));

        foreach(var power in Powers) {
            string id=power.Id;
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id,13,id is Decerebrate or Ultra,
                id is MindBlank or Eyes or Oak, (int extra,out PsionicEffect effect)=>{
                    effect=new PsionicEffect(id==Ultra?13+extra:0,1,0,0,id);
                    return extra>=0 && (power.Step!=0 || extra==0);
                }));
            var (en,zh)=id switch {
                Decerebrate=>("One living creature loses its senses and ability to act for 1 round, then dies. Fortitude negates.",
                    "一名活物失去感觉与自主行动能力，持续 1 轮，随后死亡。强韧成功则无效。"),
                MindBlank=>("For 24 hours, you are immune to mind-affecting effects, including fear, charm, compulsion, and emotion effects.",
                    "持续 24 小时。你免疫影响心灵的效果，包括恐惧、魅惑、胁迫和情绪效果。"),
                Eyes=>("For 1 round per ML, use one standard-action gaze each round against a creature within 30 feet. Fortitude negates permanent petrification. Dismissible.",
                    "持续每 ML 1 轮；每轮可用一次标准动作凝视 30 英尺内一个生物。强韧成功则免于永久石化。可解消。"),
                Oak=>("For (ML + extra PP) minutes, gain DR 10/slashing, nonstacking +5 natural armor, +4 enhancement Strength, and the immunities of living wood. Cold damage is halved and fire damage increased by half. Dexterity -2 (minimum 1), half speed, no potions, -4 armor check, 25% arcane spell failure. Unarmed strikes count as armed and deal club damage. Dismissible.",
                    "持续 ML＋额外 PP 分钟。获得 DR 10／挥砍、不叠加的＋5 天生护甲、＋4 力量增强及活木免疫。寒冷伤害减半、火焰伤害增加一半。敏捷−2（最低 1）、速度减半、不可使用药水、−4 防具检定、25% 奥术失败。徒手视为持械，伤害同木棒。可解消。"),
                _=>("Enemies in a 15-foot spread centered on you take 13d6 mind-affecting damage, +1d6 per extra PP. Will halves.",
                    "以自身为起点的 15 英尺扩散内，敌人受到 13d6 影响心灵的伤害；每额外 1 PP 增加 1d6。意志成功减半。"),
            };
            var bp=PsionL4Attack.Ability(id,power.Guid,power.En,power.Zh,en,zh,Icon(id),
                id==Decerebrate?AbilityRange.Close:AbilityRange.Personal,id is Decerebrate or Ultra)
                .SetCanTargetSelf(id!=Decerebrate).SetCanTargetEnemies(id==Decerebrate).SetCanTargetFriends(id==Decerebrate)
                .AddComponent(PsionL4Attack.Mark(id))
                .AddComponent(PsionL4Attack.Run(new QqyxL7Effect(),id==Decerebrate?SavingThrowType.Fortitude:
                    id==Ultra?SavingThrowType.Will:SavingThrowType.Unknown));
            if(id==Decerebrate) bp.AddComponent(new QqyxL7LivingTarget())
                .OnConfigure(b=>b.LocalizedSavingThrow=PsionClass.L("L7."+id+".Save","Fortitude negates","强韧成功则无效"));
            if(id==Ultra) bp.SetSpellDescriptor(SpellDescriptor.MindAffecting)
                .AddComponent(new PsionL3CasterBurst { m_Radius=15.Feet(), m_TargetType=TargetType.Enemy, m_IncludeDead=false,
                    m_Condition=new ConditionsChecker { Conditions=Array.Empty<Condition>() } })
                .OnConfigure(b=>b.LocalizedSavingThrow=PsionClass.L("L7."+id+".Save","Will half","意志成功减半"));
            bp.Configure();
        }

        PsionL4Attack.Ability("eyes-gaze",GazeBlueprint,"Petrifying Gaze","石化凝视",
            "Use the active Eyes of the Basilisk once this round. Fortitude negates. No additional PP.",
            "本轮使用一次石化蜥蜴之眼。强韧成功则无效，不额外消耗 PP。",
            Icon(Eyes),AbilityRange.Custom,false)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .SetSpellDescriptor(SpellDescriptor.Petrified)
            .OnConfigure(bp=>{bp.CustomRange=30.Feet();bp.LocalizedSavingThrow=PsionClass.L("L7.Gaze.Save","Fortitude negates","强韧成功则无效");})
            .AddComponent(new QqyxL7GazeRestriction()).AddComponent(new QqyxL7GazeTarget())
            .AddComponent(PsionL4Attack.Run(new QqyxL7Gaze())).Configure();
        Dismiss(Eyes,DismissEyes,EyesBuff);
        Dismiss(Oak,DismissOak,OakBuff);
    }
    private static void Dismiss(string id,string guid,string fact) {
        PsionL4Attack.Ability("dismiss-"+id,guid,"Dismiss "+Powers.Single(x=>x.Id==id).En,"解除"+Powers.Single(x=>x.Id==id).Zh,
            "End this manifestation. Costs 0 PP.","结束自己的本次显能，不消耗 PP。",Icon(id),AbilityRange.Personal,false)
            .SetType(AbilityType.Special).SetCanTargetSelf(true)
            .AddComponent(new QqyxL7DismissRestriction { Buff=BlueprintTool.GetRef<BlueprintBuffReference>(fact) })
            .AddComponent(PsionL4Attack.Run(new ContextActionRemoveBuff {
                m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(fact), OnlyFromCaster=true
            })).Configure();
    }
    internal static bool GazeTarget(UnitEntityData caster, UnitEntityData unit) => caster!=null && unit!=caster && Live(unit)
        && !caster.State.HasCondition(UnitCondition.Blindness) && !unit.State.HasCondition(UnitCondition.Blindness)
        && caster.DistanceTo(unit)<=30.Feet().Meters && caster.HasLOS(unit);
}

public sealed class QqyxL7LivingTarget : BlueprintComponent,IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>
        target?.Unit is { IsInGame:true } u && u!=caster && !u.State.IsDead && PsionL4Attack.Living(u);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        PsionClass.Text("Select one living creature.","选择一名活物。");
}
public sealed class QqyxL7DismissRestriction : BlueprintComponent,IAbilityRestriction {
    public BlueprintBuffReference Buff;
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>ability?.Caster?.Unit?.Buffs.GetBuff(Buff.Get())!=null;
    public string GetAbilityRestrictionUIText()=>PsionClass.Text("No active effect.","当前没有此显能效果。");
}
public sealed class QqyxL7GazeTarget : BlueprintComponent,IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>PsionL7.GazeTarget(caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        PsionClass.Text("Select one sighted creature within 30 feet and line of sight.","请选择 30 英尺且在视线内的一名有视觉生物。");
}
public sealed class QqyxL7GazeRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>PsionL7.Active(ability?.Caster?.Unit,PsionL7.EyesBuff)
        && !PsionL7.Active(ability?.Caster?.Unit,PsionL7.GazeCooldown);
    public string GetAbilityRestrictionUIText()=>PsionClass.Text("Eyes of the Basilisk must be active and unused this round.",
        "石化蜥蜴之眼必须生效，且本轮尚未凝视。");
}
public sealed class QqyxL7Gaze : ContextAction {
    public override string GetCaption()=> "Use the active basilisk gaze";
    public override void RunAction() {
        var caster=Context?.MaybeCaster;
        var target=Target?.Unit;
        if(!PsionL7.GazeTarget(caster,target) || PsionL7.Find(caster,PsionL7.EyesBuff) is not { Active:true } eyes
            || PsionL7.Active(caster,PsionL7.GazeCooldown))return;
        var original=eyes.Context;
        using(original.GetDataScope(caster))
            new ContextActionApplyBuff { m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionL7.GazeCooldown),
                UseDurationSeconds=true,DurationSeconds=6,IsNotDispelable=true }.RunAction();
        using(original.GetDataScope(target)) {
            if(QqyxGazeResistance.Check(original,target))return;
            var save=original.TriggerRule(new RuleSavingThrow(target,SavingThrowType.Fortitude,original.Params.DC));
            if(!save.IsPassed) new ContextActionApplyBuff {
                m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionL7.Petrified),Permanent=true,IsFromSpell=true
            }.RunAction();
        }
    }
}

[HarmonyPatch(typeof(RuleSpellResistanceCheck),nameof(RuleSpellResistanceCheck.HasResistanceRoll),MethodType.Getter)]
internal static class QqyxGazeResistance {
    [ThreadStatic] private static RuleSpellResistanceCheck active;
    internal static bool Check(MechanicsContext source,UnitEntityData target) {
        var old=active;
        var check=new RuleSpellResistanceCheck(source,target);
        active=check;
        try { return source.TriggerRule(check).IsSpellResisted; }
        finally { active=old; }
    }
    private static void Postfix(RuleSpellResistanceCheck __instance,ref bool __result) {
        // The personal manifestation does not test its own SR. Only this later gaze does.
        if(ReferenceEquals(__instance,active)) __result=__instance.HasSpellResistance;
    }
}

public sealed class QqyxDecerebrateEnd : UnitFactComponentDelegate {
    public override void OnDeactivate() {
        if(Fact is not Buff b || b.TimeLeft>TimeSpan.Zero || Owner.State.IsDead || b.Context==null)return;
        using(b.Context.GetDataScope(Owner))new ContextActionKill().RunAction();
        UnitLifeController.ForceTickOnUnit(Owner.Descriptor);
    }
}
public sealed class QqyxL7Effect : ContextAction {
    public override string GetCaption()=> "Resolve a seventh-rank manifestation";
    public override void RunAction() {
        var source=Context?.SourceAbilityContext;
        if(source?.MaybeCaster is not { } caster || !PsionicHarmonyPatches.TryGetPlan(source,out var plan)) return;
        int ml=plan.Source.ManifesterLevel,extra=plan.Cost-13;
        if(plan.Power.Id==PsionL7.Ultra) {
            if(Target?.Unit is not { } enemy || !caster.IsEnemy(enemy))return;
            new ContextActionDealDamage { DamageType=new DamageTypeDescription { Type=DamageType.Direct },
                HalfIfSaved=true,DisableSneakDamage=true,IsAoE=true,
                Value=new ContextDiceValue{DiceType=DiceType.D6,DiceCountValue=13+extra,BonusValue=0} }.RunAction();
            return;
        }
        if(!PsionL7.ValidTarget(plan,caster,Target))return;
        if(plan.Power.Id==PsionL7.Decerebrate && Context.SavingThrow?.IsPassed!=false)return;
        var (buff,seconds)=plan.Power.Id switch {
            PsionL7.Decerebrate=>(PsionL7.DecerebrateBuff,6),
            PsionL7.MindBlank=>(PsionL7.MindBlankBuff,86400),
            PsionL7.Eyes=>(PsionL7.EyesBuff,6*ml),
            PsionL7.Oak=>(PsionL7.OakBuff,60*(ml+extra)),
            _=>(null,0),
        };
        if(buff==null || (plan.Power.Id==PsionL7.Decerebrate && PsionL7.Active(Target?.Unit,buff)))return;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(buff),UseDurationSeconds=true,DurationSeconds=seconds,
        },plan.Power).RunAction();
    }
}

