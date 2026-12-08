using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;
using Kingmaker.View;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Shambler {
    internal const string Id="ectoplasmic-shambler", AreaId=PsionL5.Prefix+"5115",
        Control=PsionL5.Prefix+"5116", Move=PsionL5.Prefix+"5117";
    private static BlueprintAbilityAreaEffect areaBlueprint;
    private const int Radius=18;
    internal static void Configure() {
        var p=PsionL5.Powers.Single(x=>x.Id==Id);
        var icon=PsionL5.Icon(Id);
        var native=BlueprintTool.Get<BlueprintAbilityAreaEffect>("6df1ac314d4e6e9418e34470b79f90d8");
        areaBlueprint=BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities.AbilityAreaEffectConfigurator.New(
            "QqyxPsionL5.ShamblerArea",AreaId)
            .OnConfigure(bp=>{
                bp.Shape=AreaEffectShape.Cylinder;bp.Size=Radius.Feet();bp.Fx=native.Fx;
                bp.AffectEnemies=true;bp.AffectDead=false;bp.SpellResistance=false;
            }).AddComponent(new QqyxShamblerArea()).Configure();
        PsionL5.Buff(Id,Control).AddComponent(new AddFacts {
            m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(Move)},
        }).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,9,false,false,
            (int extra,out PsionicEffect effect)=> {effect=new PsionicEffect(0,0,0,0,Id);return extra==0;}));
        PsionL4Attack.Ability(Id,p.Guid,p.En,p.Zh,
            "Manifest a moving 18-foot-radius fog for 1 minute per ML. It deals half ML damage per round, limits vision to 5 feet and imposes a concentration check (DC 15 + ability level). Direct it up to 10 feet each round as a free action. The fog stays circular; wind cannot disperse it.",
            "创造半径 18 英尺的可移动星质雾，每 ML 持续 1 分钟。雾内每轮受 ML 的一半伤害，视野限 5 英尺，施法或显能需通过 DC 15＋环阶的专注。用自由动作每轮移动至多 10 英尺。雾团保持圆形，不会被风吹散。",
            icon,AbilityRange.Long,false).SetCanTargetPoint(true)
            .OnConfigure(bp=>bp.SetIsFullRoundAction(true))
            .AddComponent(PsionL4Attack.Mark(Id)).AddComponent(PsionL4Attack.Run(new QqyxShamblerSpawn())).Configure();
        PsionL4Attack.Ability(Id+".move",Move,"Direct Shambler","引导星质蔓生怪",
            "Shift the active fog up to 10 feet to unobstructed ground this round. No PP.",
            "在本轮已可见且没有阻挡的地面上移动星质雾至多 10 英尺。不花 PP。",
            icon,AbilityRange.Long,false,UnitCommand.CommandType.Free).SetType(AbilityType.Special)
            .SetCanTargetPoint(true).AddComponent(new QqyxShamblerMoveTarget())
            .AddComponent(PsionL4Attack.Run(new QqyxShamblerMove())).Configure();
    }
    internal static bool Valid(UnitEntityData caster,TargetWrapper target,int ml) {
        if(target==null || caster==null || ml<1)return false;
        var pt=target.Point;
        return PsionL4Backfill.Finite(pt) && caster.HasLOS(pt+Vector3.up*.1f)
             && caster.DistanceTo(pt)<=(400+40*ml).Feet().Meters
             && ObstacleAnalyzer.IsPointInsideNavMesh(pt) && !FogOfWarController.IsInFogOfWar(pt);
    }
    private static IEnumerable<AreaEffectEntityData> ActiveAreas()=>Game.Instance.State.AreaEffects
        .Where(x=>x.Blueprint==areaBlueprint && !x.IsEnded && x.View!=null);
    internal static AreaEffectEntityData Find(UnitEntityData caster)=>areaBlueprint==null ? null :
        ActiveAreas().FirstOrDefault(x=>x.Context.MaybeCaster==caster);
    internal static bool Inside(AreaEffectEntityData a,UnitEntityData u) =>
        u!=null&&u.IsInGame&&!u.State.IsDead && Mathf.Abs(u.Position.y-a.Position.y)<=1.25f &&
        Vector3.Distance(a.Position,u.Position)<=Radius.Feet().Meters+u.Corpulence &&
        !LineOfSightGeometry.Instance.HasObstacle(a.Position+Vector3.up*.2f,u.EyePosition,0f);
    internal static void Spawn(MechanicsContext context,UnitEntityData caster,TargetWrapper target,int ml) {
        if(!Valid(caster,target,ml))return;
        Find(caster)?.ForceEnd();
        var length=TimeSpan.FromSeconds(60*ml);
        var spawned=AreaEffectsController.Spawn(context,areaBlueprint,new TargetWrapper(target.Point),length);
        if(spawned!=null)caster.Descriptor.AddBuff(BlueprintTool.Get<BlueprintBuff>(Control),context,length);
    }

    [HarmonyPatch(typeof(UnitPartConcealment),nameof(UnitPartConcealment.Calculate),typeof(UnitEntityData),typeof(UnitEntityData),typeof(bool))]
    private static class Visibility {
        private static void Postfix(UnitEntityData initiator,UnitEntityData target,ref Concealment __result) {
            if(initiator==null || target==null || Game.Instance?.State==null || areaBlueprint==null || initiator==target)return;
            foreach(var a in ActiveAreas()) {
                bool i=Inside(a,initiator), t=Inside(a,target);
                if(!i&&!t)continue;
                var result=initiator.DistanceTo(target)>5.Feet().Meters ? Concealment.Total : Concealment.Partial;
                if(__result<result)__result=result;
            }
        }
    }
    [HarmonyPatch(typeof(UnitUseAbility),"OnAction")]
    private static class TurbulentConcentration {
        private static readonly System.Reflection.MethodInfo SetFailed=
            AccessTools.PropertySetter(typeof(UnitUseAbility),nameof(UnitUseAbility.ConcentrationCheckFailed));
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(UnitUseAbility __instance,bool __runOriginal) {
            var a=__instance.Ability;
            var caster=__instance.Executor;
            if(!__runOriginal || __instance.Cutscene || __instance.ConcentrationCheckFailed ||
                areaBlueprint==null || a==null || caster==null ||
                (a.Blueprint.Type!=AbilityType.Spell && PsionicAbilityAdapter.Mark(a)==null)
                || !ActiveAreas().Any(x=>Inside(x,caster)))return;
            if(!Rulebook.Trigger(new RuleCheckConcentration(caster,a){CustomDC=15+a.CalculateParams().SpellLevel}).Success)
                SetFailed.Invoke(__instance,new object[]{true});
        }
    }
}

public sealed class QqyxShamblerSpawn:ContextAction {
    public override string GetCaption()=> "Create a movable ectoplasmic mist";
    public override void RunAction() {
        if(Context?.SourceAbilityContext is {} cast && cast.MaybeCaster is {} caster &&
            PsionicHarmonyPatches.TryGetPlan(cast,out var plan))
            PsionL5Shambler.Spawn(Context,caster,Target,plan.Source.ManifesterLevel);
    }
}
public sealed class QqyxShamblerArea:AbilityAreaEffectLogic {
    public override void OnUnitEnter(MechanicsContext ctx,AreaEffectEntityData area,UnitEntityData unit)=>Hit(ctx,area,unit);
    public override void OnRound(MechanicsContext ctx,AreaEffectEntityData area) {
        foreach(var unit in area.InGameUnitsInside.ToArray())Hit(ctx,area,unit);
    }
    private static void Hit(MechanicsContext ctx,AreaEffectEntityData area,UnitEntityData unit) {
        if(ctx?.MaybeCaster is not {} caster || !PsionL5Shambler.Inside(area,unit) ||
            !unit.Ensure<PsionEnergyWallGate>().TryMark(area.UniqueId,PsionL3EnergyFields.RoundSlot())) return;
        ctx.TriggerRule(new RuleDealDamage(caster,unit,new DirectDamage(DiceFormula.Zero,ctx.Params.CasterLevel/2)) {
            SourceAbility=ctx.SourceAbility,SourceArea=area.Blueprint,DisableSneakDamage=true,
        });
    }
}
public sealed class QqyxShamblerMoveTarget:BlueprintComponent,IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>Landing(caster,target,out _);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        PsionClass.Text("Choose a clear destination within 10 feet of the active mist.","请选择距星质雾 10 英尺内没有阻挡的地面。");
    internal static bool Landing(UnitEntityData caster,TargetWrapper target,out AreaEffectEntityData area) {
        area=PsionL5Shambler.Find(caster);
        if(area==null||target==null||caster==null)return false;
        var pt=target.Point;
        return PsionL4Backfill.Finite(pt) && Mathf.Abs(area.Position.y-pt.y)<=1.25f &&
            Vector3.Distance(area.Position,pt)<=10.Feet().Meters+.01f && ObstacleAnalyzer.IsPointInsideNavMesh(pt) &&
            Vector3.Distance(ObstacleAnalyzer.TraceAlongNavmesh(area.Position,pt),pt)<.25f &&
            !LineOfSightGeometry.Instance.HasObstacle(area.Position+Vector3.up*.2f,pt+Vector3.up*.2f,0f) &&
            caster.Get<QqyxShamblerSteering>()?.LastMove!=PsionL3EnergyFields.RoundSlot();
    }
}
public sealed class QqyxShamblerSteering:UnitPart {
    [JsonProperty] public long LastMove=long.MinValue;
}
public sealed class QqyxShamblerMove:ContextAction {
    public override string GetCaption()=> "Move the active ectoplasmic mist once per round";
    public override void RunAction() {
        var caster=Context?.MaybeCaster;
        if(caster==null||!QqyxShamblerMoveTarget.Landing(caster,Target,out var area))return;
        caster.Ensure<QqyxShamblerSteering>().LastMove=PsionL3EnergyFields.RoundSlot();
        area.View.transform.position=Target.Point;
        area.UpdateViewAndUnits();
    }
}
