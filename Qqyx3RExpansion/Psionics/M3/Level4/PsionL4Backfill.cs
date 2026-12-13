using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers;
using Kingmaker.Designers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Kingmaker.View.MapObjects;
using Kingmaker.View.MapObjects.SriptZones;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4Backfill {
    internal const string Grease="grease-psionic", Forecast=PsionL4Choices.Forecast, Amethyst="amethyst-burst", Twist=PsionL4Choices.Twist;
    internal const string GreaseBp="d8392c13729e4f6585a7a82013710201", ForecastBp="d8392c13729e4f6585a7a82013710202",
        AmethystBp="d8392c13729e4f6585a7a82013710203", TwistBp="d8392c13729e4f6585a7a82013710204";
    internal const string GreaseArea="d8392c13729e4f6585a7a82013710205", ForecastBuff="d8392c13729e4f6585a7a82013710206";
    private const string ForecastStandard="d8392c13729e4f6585a7a82013710207", ForecastSwift="d8392c13729e4f6585a7a82013710208";
    private const string NativeGreaseArea="d46313be45054b248a1f1656ddb38614";
    private const string NativeGreaseBuff="5f9910ccdd124294e905b391d01b4ade";

    internal static void Configure() {
        Register(Grease,1,false,true,0,0,0);
        Register(Forecast,1,false,true,3,0,0);
        Register(Amethyst,3,false,false,2,2,1);
        Register(Twist,5,true,false,2,5,0);

        var grease = PsionPowers.RequireIcon("icon_grease_psionic.png");
        var native = BlueprintTool.Get<BlueprintAbilityAreaEffect>(NativeGreaseArea);
        AbilityAreaEffectConfigurator.New("QqyxPsionBackfill.Grease.Area",GreaseArea)
            .SetFx(native.Fx)
            .OnConfigure(b => { b.Shape=AreaEffectShape.Wall; b.Size=10.Feet(); b.AffectEnemies=true; b.SpellResistance=false; })
            .AddComponent(new AbilityAreaEffectBuff {
                m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(NativeGreaseBuff),
                Condition=new ConditionsChecker { Conditions=Array.Empty<Condition>() },
            }).Configure();
        Ability(Grease,GreaseBp,"Psionic Grease","灵能油腻术",
            "Cover a 10-foot square of ground with slippery ectoplasm for 1 round per ML. Creatures entering or standing there may fall on a failed Reflex save; allies are affected. Ground targeting only.",
            "用灵质覆盖一块 10 英尺见方的地面，每显能等级持续 1 轮。进入或停留的生物反射失败时摔倒，包括盟友。只能指定地面。",
            grease,AbilityRange.Close).SetCanTargetPoint(true).SetCanTargetFriends(true).SetCanTargetEnemies(true)
            .SetSpellDescriptor(SpellDescriptor.Ground)
            .AddComponent(new PsionGreasePreview { m_Radius=7.1f.Feet(),m_TargetType=TargetType.Any })
            .AddComponent(Mark(Grease)).AddComponent(Run()).Configure();

        var forecast=PsionPowers.RequireIcon("icon_offensive_precognition.png");
        BuffConfigurator.New("QqyxPsionBackfill.Forecast.Buff",ForecastBuff)
            .SetDisplayName(PsionClass.L(Forecast+".Buff.Name","Offensive Precognition","战斗预知")).SetIcon(forecast)
            .OnConfigure(b=>b.Stacking=StackingType.Replace)
            .AddComponent(new AddContextStatBonus { Stat=StatType.AdditionalAttackBonus,
                Descriptor=ModifierDescriptor.Insight,Value=new ContextValue { ValueType=ContextValueType.Shared,ValueShared=AbilitySharedValue.StatBonus } }).Configure();
        const string en="Gain +1 insight on attack rolls for 1 minute per ML. Every 3 extra PP adds +1; optionally pay 6 PP independently for a swift action.";
        const string zh="攻击检定获得 +1 洞察加值，每显能等级持续 1 分钟。每额外 3 PP 再加 1；另可独立投入 6 PP 改为迅捷动作。";
        Ability(Forecast,ForecastBp,"Offensive Precognition","战斗预知",en,zh,forecast,AbilityRange.Personal)
            .SetCanTargetSelf(true).AddComponent(new AbilityVariants { m_Variants=new[] {
                BlueprintTool.GetRef<BlueprintAbilityReference>(ForecastStandard),BlueprintTool.GetRef<BlueprintAbilityReference>(ForecastSwift) } }).Configure();
        for(int i=0;i<2;i++) {
            bool swift=i==1;
            Ability(Forecast+(swift?".swift":".standard"),swift?ForecastSwift:ForecastStandard,
                "Offensive Precognition"+(swift?" · Swift":" · Standard"),"战斗预知"+(swift?"·迅捷":"·标准"),
                en,zh,forecast,AbilityRange.Personal)
                .SetCanTargetSelf(true).SetActionType(swift?UnitCommand.CommandType.Swift:UnitCommand.CommandType.Standard)
                .OnConfigure(b=>b.m_Parent=BlueprintTool.GetRef<BlueprintAbilityReference>(ForecastBp))
                .AddComponent(Mark(Forecast,swift?6:0)).AddComponent(Run()).Configure();
        }

        Ability(Amethyst,AmethystBp,"Amethyst Burst","紫晶爆发",
            "A 20-foot burst deals 2d6 force damage, including to allies. Reflex halves. Every 2 extra PP adds 1d6 and +1 save DC.",
            "20 英尺爆发造成 2d6 力场伤害，也会波及盟友。反射减半。每额外 2 PP 增加 1d6 及 1 点豁免 DC。",
            PsionPowers.RequireIcon("icon_amethyst_burst.png"),AbilityRange.Close)
            .SetSpellDescriptor(SpellDescriptor.Force).SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(b=>b.LocalizedSavingThrow=PsionClass.L(Amethyst+".Save","Reflex half","反射减半"))
            .AddComponent(new AbilityTargetsAround { m_Radius=20.Feet(),m_TargetType=TargetType.Any,
                m_Condition=new ConditionsChecker { Conditions=Array.Empty<Condition>() } })
            .AddComponent(Mark(Amethyst)).AddComponent(Run(SavingThrowType.Reflex)).Configure();

        Ability(Twist,TwistBp,"Dimension Twister","次元扭曲",
            "Choose a Medium or smaller creature, then a clear destination. Will negates the relocation and 5d6 damage. Every 2 extra PP independently buys one size step, 5 feet of relocation range, or 1d6. Does not move mounted creatures, mounts, creatures trapped in pits, or objects. The destination must be in an explored area.",
            "先选择一个中型或更小的生物，再选一处可落脚的空地。意志成功则位移与 5d6 伤害均无效。每额外 2 PP 可独立购买一级体型、5 英尺位移距离或 1d6 伤害。无法移动骑手、坐骑、陷入坑中的生物或物件。只能选已探索区域内的落点。",
            PsionPowers.RequireIcon("icon_dimension_twist.png"),AbilityRange.Close,true)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(b=>b.LocalizedSavingThrow=PsionClass.L(Twist+".Save","Will negates","意志无效"))
            .AddComponent(new PsionDimensionalTwistTarget())
            .AddComponent(Mark(Twist)).AddComponent(Run(SavingThrowType.Will)).Configure();
    }

    private static void Register(string id,int cost,bool resist,bool dispel,int step,int dice,int dc) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id,cost,resist,dispel,(int e,out PsionicEffect fx)=>{
            fx=new PsionicEffect(dice+(id==Amethyst?e/2:0),1,0,dc*e/2,id);
            return e>=0&&(step==0?e==0:e%step==0);
        }));
    private static AbilityConfigurator Ability(string key,string guid,string en,string zh,string desc,string descZh,Sprite icon,AbilityRange range,bool sr=false) =>
        AbilityConfigurator.New("QqyxPsionBackfill."+key,guid)
            .SetDisplayName(PsionClass.L(key+".Name",en,zh)).SetDescription(PsionLearning.Description(key,desc,descZh))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(b=>{b.SpellResistance=sr;b.IgnoreSpellResistanceForAlly=false;b.m_AutoUseIsForbidden=true;});
    private static AbilityEffectRunAction Run(SavingThrowType save=SavingThrowType.Unknown) =>
        new() { SavingThrowType=save,Actions=new ActionList {Actions=new GameAction[]{new PsionBackfillEffect()} } };
    private static PsionicAbilityComponent Mark(string id,int fixedExtra=0) =>
        new() { SourceId=PsionClass.Source,PowerId=id,Dynamic=true,FixedExtraPoints=fixedExtra };

    internal static bool Twistable(UnitEntityData caster,UnitEntityData unit,int menu) =>
        caster!=null && unit is { IsInGame:true } && !unit.State.IsDead && !unit.State.Features.IsUntargetable
        && unit.View!=null && unit.HoldingState==caster.HoldingState && !unit.DestroyMark
        && unit.GetRider()==null && unit.GetSaddledUnit()==null && unit.Get<UnitPartInPit>()?.IsCaptured!=true
        && (int)unit.State.Size <= (int)Size.Medium+PsionL4Choices.Size(menu)
        && !PsionL4Utility.IsAnchored(unit);

    internal static bool Finite(Vector3 v) => !(float.IsNaN(v.x)||float.IsNaN(v.y)||float.IsNaN(v.z)||float.IsInfinity(v.x)||float.IsInfinity(v.y)||float.IsInfinity(v.z));
    private static float FloorDistance(Vector3 a,Vector3 b) {
        var d=a-b;
        return d.x*d.x+d.z*d.z;
    }
    internal static bool Landing(ManifestPlan plan,UnitEntityData caster,UnitEntityData target,Vector3 desired,out Vector3 landing) {
        landing=default;
        if(!Twistable(caster,target,plan.MenuOption)||!Finite(desired)||Mathf.Abs(desired.y-target.Position.y)>1.25f
            || AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(target.Position))) return false;
        float max=(25+5*(plan.Source.ManifesterLevel/2)+5*PsionL4Choices.Second(plan.MenuOption)).Feet().Meters;
        if(FloorDistance(target.Position,desired)>max*max || FloorDistance(target.Position,desired)<.0025f
            || !Walkable(desired,out var center)) return false;
        for(int ring=0;ring<=10;ring++){
            int n=ring==0?1:32;
            for(int i=0;i<n;i++){
                float angle=2*Mathf.PI*i/n;
                var xy=center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*ring*.15f;
                if(!Walkable(xy,out var p) || FloorDistance(target.Position,p)>max*max || FloorDistance(target.Position,p)<.0025f) continue;
                float radius=Math.Max(.15f,target.Corpulence);
                bool room=true;
                for(int j=0;j<8;j++){
                    float a=Mathf.PI*j/4;
                    var edge=p+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius;
                    var hit=ObstacleAnalyzer.TraceAlongNavmesh(p,edge);
                    if(FloorDistance(edge,hit)>.005f||Mathf.Abs(hit.y-p.y)>.75f){room=false;break;}
                }
                if(!room || Game.Instance.State.Units.Any(other=>other!=target&&other.IsInGame&&!other.State.IsDead&&other.View!=null
                    && Mathf.Abs(other.Position.y-p.y)<1.25f && FloorDistance(other.Position,p)<Mathf.Pow(radius+other.Corpulence,2))) continue;
                landing=p;return true;
            }
        }
        return false;
    }
    private static bool Walkable(Vector3 point,out Vector3 position){
        var nn=ObstacleAnalyzer.GetNearestNode(point);
        position=nn.position;
        return nn.node!=null&&nn.node.Walkable&&FloorDistance(nn.position,point)<=.005f&&Mathf.Abs(nn.position.y-point.y)<=.75f
            && !FogOfWarController.IsInFogOfWar(nn.position)
            && !AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(new TargetWrapper(nn.position));
    }

    [HarmonyPatch(typeof(AreaEffectView),"InitShape")]
    private static class Square {
        private static void Postfix(AreaEffectView __instance, BlueprintAbilityAreaEffect __0) {
            if(__0.AssetGuid==BlueprintGuid.Parse(GreaseArea) && __instance.Shape is ScriptZoneBox box)
                box.Bounds=new Bounds(Vector3.zero,new Vector3(10.Feet().Meters,2.5f,10.Feet().Meters));
        }
    }
}

public sealed class PsionGreasePreview : AbilityAoERadius,IAbilityAoERadiusProvider {
    bool IAbilityAoERadiusProvider.WouldTargetUnit(AbilityData ability,Vector3 p,UnitEntityData unit) {
        var d=unit.Position-p;
        float half=5.Feet().Meters+unit.Corpulence;
        return Mathf.Abs(d.x)<=half&&Mathf.Abs(d.z)<=half&&Mathf.Abs(d.y)<=1.25f;
    }
}

public sealed class PsionDimensionalTwistTarget : BlueprintComponent,IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target) =>
        PsionL4Backfill.Twistable(caster,target?.Unit,PsionicHarmonyPatches.TryGetFrozenChoice(caster,PsionL4Backfill.Twist,out var c)
            ? c.MenuOption:PsionAugmentMenu.Selection(caster,PsionL4Backfill.Twist).MenuOption);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target) =>
        PsionClass.Text("Select an eligible creature first.","先选择符合体型、未受次元锚及骑乘等限制的生物。");
}

public sealed class PsionBackfillEffect : ContextAction {
    public override string GetCaption()=>"Resolve an M3 backfill power";
    public override void RunAction() {
        var execution=Context?.SourceAbilityContext;
        if(execution==null||!PsionicHarmonyPatches.TryGetPlan(execution,out var p)) return;
        int extra=p.Cost-p.Power.BaseCost;
        var unit=Target?.Unit;
        switch(p.Power.Id) {
            case PsionL4Backfill.Grease:
                AreaEffectsController.Spawn(Context,BlueprintTool.Get<BlueprintAbilityAreaEffect>(PsionL4Backfill.GreaseArea),
                    new TargetWrapper(Target.Point,0f),TimeSpan.FromSeconds(6*p.Source.ManifesterLevel));
                return;
            case PsionL4Backfill.Forecast:
                int timing=PsionicAbilityAdapter.Mark(execution.Ability)?.FixedExtraPoints??0;
                Context[AbilitySharedValue.StatBonus]=1+(extra-timing)/3;
                PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
                    m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionL4Backfill.ForecastBuff),
                    UseDurationSeconds=true,DurationSeconds=p.Source.ManifesterLevel*60,
                },p.Power).RunAction();
                return;
            case PsionL4Backfill.Amethyst:
                Damage(p.Effect.DamageDice,true,new DamageTypeDescription {Type=DamageType.Force});
                return;
            case PsionL4Backfill.Twist:
                if(unit==null||Context.SavingThrow is not { IsPassed:false }
                    ||!PsionL2Targeting.TryLanding(execution,out var desired)
                    ||!PsionL4Backfill.Landing(p,execution.MaybeCaster,unit,desired,out var landing)) return;
                unit.View.StopMoving();
                unit.CombatState.PreventAttacksOfOpporunityNextFrame=true;
                unit.Position=landing;
                Damage(5+extra/2-PsionL4Choices.Size(p.MenuOption)-PsionL4Choices.Second(p.MenuOption),false,
                    new DamageTypeDescription {Type=DamageType.Direct});
                return;
        }
    }
    private static void Damage(int dice,bool half,DamageTypeDescription damage) =>
        new ContextActionDealDamage { DamageType=damage,HalfIfSaved=half,IsAoE=half,DisableSneakDamage=true,
            Value=new ContextDiceValue { DiceType=DiceType.D6,DiceCountValue=dice,BonusValue=0 } }.RunAction();
}
