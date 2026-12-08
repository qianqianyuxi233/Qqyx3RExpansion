using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL6Null {
    internal const string Id="null-psionic-field", Prefix="fc6ed61147dd4c5489da58c4cb97",
        Bp=Prefix+"0601", Host=Prefix+"0602", AreaId=Prefix+"0603", Member=Prefix+"0604",
        Sentinel=Prefix+"0605", Dismiss=Prefix+"0606";
    internal static readonly PsionLearning.Power[] Powers = {
#if QQYX_TRAINING_DUMMY
        new(Id,Bp,"Null Psionics Field","反灵能力场",6,11,0,2),
#endif
    };
    internal static BlueprintBuff HostBuff, MemberBuff, SafeSentinel;
    private static BlueprintAbilityAreaEffect field;
    internal static void Configure() {
#if QQYX_TRAINING_DUMMY
        var icon=PsionL5.Icon(Id);
        var native=BlueprintTool.Get<BlueprintAbilityAreaEffect>("eb638d89e10248fa857fc3a169974308");
        SafeSentinel=BuffConfigurator.New("QqyxL6Null.Sentinel",Sentinel).Configure();
        MemberBuff=BuffConfigurator.New("QqyxL6Null.Membership",Member)
            .SetDisplayName(PsionClass.L(Id+".Member.Name","Suppressed by Null Field","受反灵能力场压制"))
            .SetIcon(icon).OnConfigure(b=>b.Stacking=StackingType.Stack)
            .AddComponent(new QqyxL6NullMember()).Configure();
        field=AbilityAreaEffectConfigurator.New("QqyxL6Null.Area",AreaId)
            .OnConfigure(bp=>{bp.Shape=AreaEffectShape.Cylinder;bp.Size=10.Feet();bp.Fx=native.Fx;
                bp.AffectEnemies=true;bp.AffectDead=false;bp.SpellResistance=false;})
            .AddComponent(new QqyxL6NullArea()).Configure();
        HostBuff=BuffConfigurator.New("QqyxL6Null.Host",Host)
            .SetDisplayName(PsionClass.L(Id+".Host.Name","Null Psionics Field","反灵能力场"))
            .SetIcon(icon).OnConfigure(b=>b.Stacking=StackingType.Replace)
            .AddComponent(new AddAreaEffect{m_AreaEffect=BlueprintTool.GetRef<BlueprintAbilityAreaEffectReference>(AreaId)})
            .AddComponent(new AddFacts{m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(Dismiss)}}).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,11,false,false,
            (int e,out PsionicEffect effect)=>{effect=new PsionicEffect(0,0,0,0,Id);return e==0;}));
        PsionL4Attack.Ability(Id,Bp,"Null Psionics Field","反灵能力场",
            "A 10-foot field moves with you for 10 minutes per ML. Within it, spells and psionic powers are suppressed, not dispelled. Summoned creatures vanish while inside. Weapon enchantments remain active.",
            "半径 10 英尺的场域随你移动，每 ML 持续 10 分钟。法术和异能在场内受到压制，但不会被解除；召唤生物暂时消失。武器附魔不受影响。",
            icon,AbilityRange.Personal,false).SetCanTargetSelf(true).AddComponent(PsionL4Attack.Mark(Id))
            .AddComponent(PsionL4Attack.Run(new QqyxL6NullCast())).Configure();
        PsionL4Attack.Ability(Id+".dismiss",Dismiss,"Dismiss Null Field","解除自身反灵场",
            "Dismiss your own null field at no PP cost.","结束自己维持的反灵场，不花 PP。",
            icon,AbilityRange.Personal,false,UnitCommand.CommandType.Free)
            .SetType(AbilityType.Special).SetCanTargetSelf(true).AddComponent(PsionL4Attack.Run(new QqyxL6NullCast{Dismiss=true})).Configure();
#endif
    }
    internal static bool ValidTarget(ManifestPlan plan,UnitEntityData caster,TargetWrapper target) =>
        plan.Power.Id==Id && caster!=null && target?.Unit==caster && !Inside(caster);

    internal static bool Magical(BlueprintAbility a) =>
        a!=null && a.AssetGuid.ToString()!=Dismiss && a.Type is AbilityType.Spell or AbilityType.SpellLike or AbilityType.Supernatural;
    internal static bool Magical(Buff b) => b!=null && b.Blueprint!=HostBuff && b.Blueprint!=MemberBuff &&
        b.Blueprint!=PsionL3TimeHop.Absence && b.Context?.AssociatedBlueprint!=field &&
        (b.IsFromSpell || Magical(b.Context?.SourceAbility));
    internal static IEnumerable<AreaEffectEntityData> Fields=>field==null || Game.Instance?.State==null?
        Enumerable.Empty<AreaEffectEntityData>():Game.Instance.State.AreaEffects.Where(a=>a.Blueprint==field&&!a.IsEnded&&a.View!=null);
    internal static bool Covers(AreaEffectEntityData a,UnitEntityData u) =>
        a?.Context?.MaybeCaster is {} c && u!=null && !u.State.IsDead && c.HoldingState==u.HoldingState &&
        Covers(a,u.Position);
    private static bool Covers(AreaEffectEntityData a,Vector3 pt) {
        var center=a.Position;var delta=pt-center;
        if(Mathf.Abs(delta.y)>1.25f)return false;
        delta.y=0;
        return delta.sqrMagnitude<=Mathf.Pow(10.Feet().Meters,2)&&
            !LineOfSightGeometry.Instance.HasObstacle(center+Vector3.up*.3f,pt+Vector3.up*.3f,0);
    }
    internal static bool Inside(Vector3 point)=>field!=null && Fields.Any(a=>Covers(a,point));
    internal static bool Inside(UnitEntityData unit)=>field!=null && unit!=null && Fields.Any(a=>Covers(a,unit));
    private static bool Covered(TargetWrapper t) => t!=null&&(t.Unit!=null?Inside(t.Unit):Fields.Any(a=>Covers(a,t.Point)));

    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.IsAvailableForCast),MethodType.Getter)]
    private static class CastingAvailable {
        private static void Postfix(AbilityData __instance, ref bool __result) {
            if(__result && field!=null && Magical(__instance.Blueprint) && Inside(__instance.Caster?.Unit))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitUseAbility),"OnStart")]
    private static class CastingStart {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(UnitUseAbility __instance) {
            if(field==null || __instance.Cutscene || !Magical(__instance.Ability?.Blueprint) || !Inside(__instance.Executor))return true;
            __instance.Interrupt();return false;
        }
    }
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class CastingDelivery {
        private static void Prefix(RuleCastSpell __instance) {
            if(field!=null && !__instance.IsCutscene && Magical(__instance.Spell?.Blueprint) && Inside(__instance.Initiator))
                __instance.ForceFail=true;
        }
    }
    [HarmonyPatch(typeof(AbilityExecutionProcess),"DoApplyEffect")]
    private static class Delivery {
        private static bool Prefix(AbilityExecutionContext context,TargetWrapper target) =>
            field==null || !Magical(context?.AbilityBlueprint) ||
            (context.AbilityBlueprint.AssetGuid.ToString()==Bp && context.MaybeCaster==target?.Unit) || !Covered(target);
    }
    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class BlockPeriodicMagic {
        private static bool Prefix(RuleDealDamage __instance) {
            if(field==null || __instance.AttackRoll!=null ||
                !Magical(__instance.SourceAbility ?? __instance.Reason?.Context?.SourceAbility) ||
                !Inside(__instance.Target))return true;
            __instance.ResultList=new();return false;
        }
    }
    [HarmonyPatch(typeof(RuleCanApplyBuff),nameof(RuleCanApplyBuff.OnTrigger))]
    private static class IncomingPersistent {
        private static void Postfix(RuleCanApplyBuff __instance) {
            if(field!=null && __instance.Blueprint!=MemberBuff && __instance.Blueprint!=HostBuff
                && Magical(__instance.Context?.SourceAbility) && Inside(__instance.Initiator))
                __instance.CanApply=false;
        }
    }
    [HarmonyPatch(typeof(UnitPartBuffSuppress),nameof(UnitPartBuffSuppress.IsSuppressed))]
    private static class SuppressExisting {
        private static void Postfix(Buff buff,ref bool __result) {
            if(!__result && field!=null && Magical(buff) && buff.Owner.Unit.Get<QqyxL6NullPresence>()?.Covered==true)
                __result=true;
        }
    }
    [HarmonyPatch(typeof(AreaEffectsController),nameof(AreaEffectsController.Tick))]
    private static class RestoreSummons {
        private static void Postfix() {
            if(field==null || Game.Instance.IsLoadingSave || QqyxL6NullPhase.Hidden.Count==0)return;
            foreach(var p in QqyxL6NullPhase.Hidden.ToArray())p.Tick();
        }
    }
}

public sealed class QqyxL6NullCast:ContextAction {
    public bool Dismiss;
    public override string GetCaption()=>Dismiss?"Dismiss your null field":"Create a moving null field";
    public override void RunAction() {
        var ctx=Context?.SourceAbilityContext;var caster=ctx?.MaybeCaster;
        if(caster==null || PsionL6Null.HostBuff==null)return;
        if(Dismiss) {caster.Buffs.GetBuff(PsionL6Null.HostBuff)?.Remove();return;}
        if(!PsionicHarmonyPatches.TryGetPlan(ctx,out var plan) || plan.Power.Id!=PsionL6Null.Id)return;
        var buff=caster.Descriptor.AddBuff(PsionL6Null.HostBuff,Context,TimeSpan.FromMinutes(10*plan.Source.ManifesterLevel));
        if(buff!=null)buff.IsNotDispelable=true;
    }
}
public sealed class QqyxL6NullPresence:UnitPart {
    [JsonProperty] private HashSet<string> sources=new();
    internal bool Covered=>sources.Count>0;
    internal void Add(string id) {
        if(!sources.Add(id)||sources.Count!=1)return;
        var native=Owner.Ensure<UnitPartBuffSuppress>();
        native.PrepareForSuppression(PsionL6Null.SafeSentinel);
        native.ApplyChanges();
    }
    internal void Remove(string id) {
        if(!sources.Remove(id)||sources.Count!=0)return;
        var native=Owner.Get<UnitPartBuffSuppress>();
        if(native==null)return;
        native.PrepareForRelease(PsionL6Null.SafeSentinel);
        native.ApplyChanges();
    }
}
public sealed class QqyxL6NullMember:UnitBuffComponentDelegate {
    public override void OnActivate()=>Owner.Ensure<QqyxL6NullPresence>().Add(Buff.UniqueId);
    public override void OnDeactivate()=>Owner.Get<QqyxL6NullPresence>()?.Remove(Buff.UniqueId);
}

public sealed class QqyxL6NullArea:AbilityAreaEffectLogic {
    public override void OnUnitEnter(MechanicsContext ctx,AreaEffectEntityData a,UnitEntityData u)=>Apply(ctx,a,u);
    public override void OnUnitExit(MechanicsContext ctx,AreaEffectEntityData a,UnitEntityData u) {
        u?.Buffs.Enumerable.FirstOrDefault(x=>x.Blueprint==PsionL6Null.MemberBuff && ReferenceEquals(x.Context.ParentContext,ctx))?.Remove();
    }
    public override void OnRound(MechanicsContext ctx,AreaEffectEntityData a) {
        foreach(var unit in a.InGameUnitsInside.ToArray())Apply(ctx,a,unit);
    }
    private static void Apply(MechanicsContext ctx,AreaEffectEntityData a,UnitEntityData u) {
        if(!PsionL6Null.Covers(a,u) || u.Suppressed)return;
        // Keep independent duration instead of linking to a partially reactivated area.
        // The per-unit watchdog also removes memberships if the host moves away.
        if(!u.Buffs.Enumerable.Any(x=>x.Blueprint==PsionL6Null.MemberBuff && ReferenceEquals(x.Context.ParentContext,ctx))) {
            var member=u.Descriptor.AddBuff(PsionL6Null.MemberBuff,ctx,TimeSpan.FromSeconds(7));
            if(member!=null)member.IsNotDispelable=true;
        } else {
            var existing=u.Buffs.Enumerable.FirstOrDefault(x=>x.Blueprint==PsionL6Null.MemberBuff && ReferenceEquals(x.Context.ParentContext,ctx));
            existing?.SetDuration(TimeSpan.FromSeconds(7));
        }
        if(u.Get<UnitPartSummonedMonster>()?.Summoner!=null && !PsionL3TimeHop.Away(u))
            u.Ensure<QqyxL6NullPhase>().Hide();
    }
}
public sealed class QqyxL6NullPhase:UnitPart {
    internal static readonly HashSet<QqyxL6NullPhase> Hidden=new();
    [JsonProperty] private bool active;
    public override void OnPostLoad() {if(active)Hidden.Add(this);}
    internal void Hide() {
        if(active || Owner.Suppressed || Owner.State.IsDead)return;
        active=true;Hidden.Add(this);
        Owner.Commands.InterruptAll(true);
        Owner.View?.AgentASP?.Stop();
        Owner.Suppressed=true;
    }
    internal void Tick() {
        if(!active || Owner==null || Owner.IsDisposed || Owner.Destroyed || Owner.DestroyMark) {Hidden.Remove(this);return;}
        if(!Owner.State.IsDead && PsionL6Null.Inside(Owner))return;
        Hidden.Remove(this);active=false;
        if(!PsionL3TimeHop.Away(Owner))Owner.Suppressed=false;
    }
}
