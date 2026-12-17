using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;
using Kingmaker.View;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Buffer {
    internal const string Id="telekinetic-buffer", Bp=PsionL5.Prefix+"5016",
        Guard=PsionL5.Prefix+"5118", GuardPush=PsionL5.Prefix+"5119", Push=PsionL5.Prefix+"5160";
    private static BlueprintBuff simple,withPush;
    internal static int Radius(int menu)=>5*(menu&3);
    internal static bool HasPush(int menu)=>(menu&4)!=0;
    internal static PsionicCastOptions Nudge(PsionicCastOptions c,int axis,int n) {
        int m=c.MenuOption,e=c.Extra;
        return axis switch {
            0 when (m&3)+n is >=0 and <=3 => new(e,m+n),
            1 => new(e+4*n,m),
            2 when n>0&&!HasPush(m)=>new(e+4,m|4),
            2 when n<0&&HasPush(m)=>new(e-4,m&3),
            _=>new(-1,-1),
        };
    }
    internal static bool Format(int e,int m)=>e>=0 && e%4==0 && m is >=0 and <=7 && (!HasPush(m)||e>=4);
    internal static int MaxSize(int e,int m)=>(int)Size.Large+(e-(HasPush(m)?4:0))/4;
    internal static void Configure() {
        var p=PsionL5.Powers.Single(x=>x.Id==Id);
        simple=PsionL5.Buff(Id,Guard).Configure();
        withPush=PsionL5.Buff(Id,GuardPush,"push").AddComponent(new AddFacts {
            m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(Push)},
        }).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,9,false,false,
            (int extra,out PsionicEffect effect)=>{effect=new PsionicEffect(0,0,0,0,Id);return extra>=0&&extra%4==0;}));
        PsionL4Attack.Ability(Id,p.Guid,p.En,p.Zh,
            "A moving personal field provides +4 cover AC against opponents for 1 round per ML. Creatures of Large size or less moving through it are slowed. Set the radius to 0, 5, 10 or 15 feet. A narrow passage can slow you. Extra PP buys larger size limits or an active push.",
            "每 ML 维持 1 轮随身念控场，对敌人的攻击提供 +4 掩护 AC。穿过场域且不超过大型的生物半速移动。可选 0/5/10/15 英尺半径；窄道也可令施者半速。额外 PP 提高体型上限，或解锁主动推离。",
            PsionL5.Icon(Id),AbilityRange.Personal,true)
            .SetCanTargetSelf(true).OnConfigure(bp=>bp.IgnoreSpellResistanceForAlly=true)
            .AddComponent(PsionL4Attack.Mark(Id)).AddComponent(PsionL4Attack.Run(new QqyxBufferManifest())).Configure();
        PsionL4Attack.Ability(Id+".push",Push,"Telekinetic Push","念控推离",
            "Make the field push an opponent, once per round as a standard action. Requires their Strength check against 30.",
            "每轮至多一次，以标准动作推离场内敌人。它需进行 DC 30 的力量检定。",
            PsionL5.Icon(Id),AbilityRange.Close,false).SetType(AbilityType.Special).SetCanTargetEnemies(true)
            .AddComponent(new QqyxBufferPushTarget()).AddComponent(PsionL4Attack.Run(new QqyxBufferPush())).Configure();
    }
    internal static void Begin(UnitEntityData caster,Kingmaker.UnitLogic.Mechanics.MechanicsContext context,ManifestPlan p) {
        int extra=p.Cost-p.Power.BaseCost;
        if(!Format(extra,p.MenuOption))return;
        caster.Buffs.GetBuff(simple)?.Remove();caster.Buffs.GetBuff(withPush)?.Remove();
        var b=caster.Descriptor.AddBuff(HasPush(p.MenuOption)?withPush:simple,context,TimeSpan.FromSeconds(6*p.Source.ManifesterLevel));
        if(b==null)return;
        b.IsFromSpell=true;
        caster.Ensure<QqyxBufferState>().Arm(b,Radius(p.MenuOption),MaxSize(extra,p.MenuOption),HasPush(p.MenuOption));
    }
    internal static bool SameFloor(UnitEntityData a,UnitEntityData b)=>a.IsInGame&&b.IsInGame
        && a.HoldingState==b.HoldingState && Mathf.Abs(a.Position.y-b.Position.y)<1.25f &&
        !LineOfSightGeometry.Instance.HasObstacle(a.EyePosition,b.EyePosition,0f);
    internal static bool CanTarget(UnitEntityData caster,UnitEntityData target) {
        if(caster==null || target==null || !caster.IsEnemy(target) || target.State.IsDead || target.Suppressed
            || GameHelper.IsAttackingGreenNPC(caster,target) || target.GetRider()!=null || target.GetSaddledUnit()!=null)return false;
        var part=caster.Get<QqyxBufferState>();
        return part?.CanPush==true && SameFloor(caster,target) && caster.DistanceTo(target)<=part.RadiusMeters+target.Corpulence;
    }

    [HarmonyPatch(typeof(RuleCalculateAC),nameof(RuleCalculateAC.OnTrigger))]
    private static class Cover {
        private static void Prefix(RuleCalculateAC __instance) {
            var target=__instance.Target;var foe=__instance.Initiator;
            if(target?.Get<QqyxBufferState>()?.Active is {} b && foe!=null && target.IsEnemy(foe))
                __instance.AddModifier(4,b,ModifierDescriptor.UntypedStackable);
        }
    }

    // Do not roll SR from an arbitrary speed getter. Use the native unit heartbeat
    // for each new target; the movement query below only reads cached eligibility.
    [HarmonyPatch(typeof(Kingmaker.Controllers.Units.UnitBuffsController),nameof(Kingmaker.Controllers.Units.UnitBuffsController.TickOnUnit))]
    private static class Poll {
        private static void Postfix(UnitEntityData unit) {
            var part=unit?.Get<QqyxBufferState>();
            if(part?.Active!=null)part.Observe();
        }
    }
    [HarmonyPatch(typeof(UnitEntityData),nameof(UnitEntityData.CurrentSpeedMps),MethodType.Getter)]
    private static class Slow {
        private static void Postfix(UnitEntityData __instance,ref float __result) {
            if(simple==null || Game.Instance?.State==null || __instance?.IsInGame!=true)return;
            foreach(var u in Game.Instance.State.Units) {
                var state=u.Get<QqyxBufferState>();
                if(state?.Active==null || state.RadiusMeters<=0)continue;
                if(u==__instance?state.Narrow():state.Slowed(__instance)) {__result*=.5f;return;}
            }
        }
    }
}

public sealed class QqyxBufferState:UnitPart {
    [JsonProperty] private string id;
    [JsonProperty] private int radius,maxSize;
    [JsonProperty] private bool push;
    [JsonProperty] private long last=long.MinValue,observed=long.MinValue;
    [JsonProperty] private Dictionary<string,bool> affected=new();
    internal float RadiusMeters=>radius.Feet().Meters;
    internal Buff Active=>Owner==null||Owner.State.IsDead?null:
        Owner.Buffs.Enumerable.FirstOrDefault(b=>b.UniqueId==id && b.Active && !b.IsSuppressed);
    internal bool CanPush=>push&&Active!=null&&last!=PsionL3EnergyFields.RoundSlot();
    internal void Spend()=>last=PsionL3EnergyFields.RoundSlot();
    internal void Arm(Buff b,int ft,int size,bool extra) {
        id=b.UniqueId;radius=ft;maxSize=size;push=extra;
        last=long.MinValue;observed=long.MinValue;affected.Clear();
    }
    internal void Observe() {
        long tick=Game.Instance.TimeController.GameTime.Ticks/TimeSpan.FromMilliseconds(150).Ticks;
        if(tick==observed || RadiusMeters<=0 || Active is not {} b)return;
        observed=tick;
        foreach(var unit in Game.Instance.State.Units.Where(x=>Includes(x)&&!affected.ContainsKey(x.UniqueId)).ToArray())
            affected[unit.UniqueId]=!b.Context.TriggerRule(new RuleSpellResistanceCheck(b.Context,unit)).IsSpellResisted;
    }
    internal bool Includes(UnitEntityData unit)=>unit!=Owner&&!unit.State.IsDead&&(int)unit.State.Size<=maxSize
        && Owner.DistanceTo(unit)<=RadiusMeters+unit.Corpulence&&PsionL5Buffer.SameFloor(Owner,unit);
    internal bool Slowable(UnitEntityData u)=>affected.TryGetValue(u.UniqueId,out var allowed)&&allowed;
    internal bool Slowed(UnitEntityData u)=>Includes(u)&&Slowable(u);
    internal bool Narrow() {
        if(Owner.View==null || RadiusMeters<=0 || !global::AstarPath.active)return false;
        var right=Quaternion.Euler(0,Owner.Orientation,0)*Vector3.right;
        var start=Owner.Position;
        var l=start-right*RadiusMeters;var r=start+right*RadiusMeters;
        return Vector3.Distance(l,ObstacleAnalyzer.TraceAlongNavmesh(start,l))>.25f
            && Vector3.Distance(r,ObstacleAnalyzer.TraceAlongNavmesh(start,r))>.25f;
    }
}
public sealed class QqyxBufferManifest:ContextAction {
    public override string GetCaption()=> "Create a moving telekinetic buffer";
    public override void RunAction() {
        var cast=Context?.SourceAbilityContext;
        if(cast?.MaybeCaster is {} caster && PsionicHarmonyPatches.TryGetPlan(cast,out var plan))
            PsionL5Buffer.Begin(caster,Context,plan);
    }
}
public sealed class QqyxBufferPushTarget:BlueprintComponent,IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>PsionL5Buffer.CanTarget(caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        PsionClass.Text("Target a legal opponent inside the field.","请选择场内可被推离的敌人。");
}
public sealed class QqyxBufferPush:ContextAction {
    public override string GetCaption()=> "Push a legal opponent along the native collision-clipped path";
    public override void RunAction() {
        var caster=Context?.MaybeCaster;var unit=Target?.Unit;
        if(!PsionL5Buffer.CanTarget(caster,unit) || !global::AstarPath.active)return;
        var state=caster.Get<QqyxBufferState>();state.Spend();
        if(state.Active?.Context is not {} source || source.TriggerRule(new RuleSpellResistanceCheck(source,unit)).IsSpellResisted)return;
        var check=Context.TriggerRule(RuleStatCheck.Create(unit,StatType.Strength,30));
        if(check.Success)return;
        var dir=unit.Position-caster.Position;dir.y=0;
        if(dir.sqrMagnitude<.0001f)return;
        dir.Normalize();
        float max=(5+5*(Math.Max(0,30-check.RollResult)/5)).Feet().Meters;
        var start=unit.Position;
        var clipped=ObstacleAnalyzer.TraceAlongNavmesh(start,start+dir*max);
        float travel=Mathf.Clamp(Vector3.Dot(clipped-start,dir),0f,max);
        while(travel>.05f && LineOfSightGeometry.Instance.HasObstacle(unit.EyePosition,unit.EyePosition+dir*travel,0f))
            travel-=.25f;
        if(travel>.05f)unit.Ensure<UnitPartForceMove>().Push(dir,travel,false);
    }
}
