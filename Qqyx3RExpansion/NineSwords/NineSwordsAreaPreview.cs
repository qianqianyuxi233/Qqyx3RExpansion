using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UI.AbilityTarget;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal static class NineSwordsAreaPreview {
    internal const int ConeFeet=30;
    private static readonly AccessTools.FieldRef<Kingmaker.UI.AbilityTarget.AbilityRange,AbilityData> DisplayedAbility =
        AccessTools.FieldRefAccess<Kingmaker.UI.AbilityTarget.AbilityRange,AbilityData>("Ability");
    internal static BlueprintComponent For(string key) => key switch {
        "dw-hatchling" or "dw-dragon" or "dw-wyrm" => new NineSwordsConePreview {
            Type=AbilityProjectileType.Cone, m_Length=ConeFeet.Feet(),
            m_Projectiles=Array.Empty<BlueprintProjectileReference>()
        },
        "dw-flourish" => new NineSwordsCirclePreview { Key=key, RadiusFeet=30 },
        "dw-mark" => new NineSwordsCirclePreview { Key=key, RadiusFeet=10 },
        "dw-blast" => new NineSwordsCirclePreview { Key=key, RadiusFeet=60 },
        "sd-earthstrike" => new NineSwordsCirclePreview { Key=key, RadiusFeet=20 },
        IronHeartContent.Tornado or IronHeartContent.Vortex => new NineSwordsCirclePreview { Key=key, RadiusFeet=5, Victims=TargetType.Enemy },
        "tigerFountainOfBlood" or "devotedCastigate" => new NineSwordsCirclePreview { Key=key, RadiusFeet=30, Victims=TargetType.Enemy },
        "devotedRally" => new NineSwordsCirclePreview { Key=key, RadiusFeet=30, Victims=TargetType.Ally },
        _=>null
    };

    internal static bool Living(UnitEntityData caster,UnitEntityData v) =>
        caster!=null && v!=caster && v?.IsInGame==true && v.View!=null && !v.State.IsDead;
    internal static bool Burst(UnitEntityData caster,UnitEntityData v,Vector3 center,int feet) =>
        Living(caster,v) && (v.Position-center).sqrMagnitude<=Math.Pow(WhiteRavenRules.Ft(feet)+v.Corpulence,2);
    internal static bool Flourish(UnitEntityData caster,UnitEntityData v) =>
        Living(caster,v) && caster.DistanceTo(v)<=WhiteRavenRules.Ft(30)+v.Corpulence && caster.HasLOS(v);
    internal static bool Earthstrike(UnitEntityData caster,UnitEntityData v) =>
        StoneDragonContent.Grounded(caster) && v!=caster && v?.IsInGame==true &&
        !v.State.IsDead && !v.Suppressed && StoneDragonContent.Grounded(v) && WhiteRavenRules.Near(caster,v,20);
    internal static int MarkFeet(UnitEntityData target) => ((int)target.State.Size-(int)Kingmaker.Enums.Size.Medium) switch {
        <=-1=>5,0=>10,1=>20,2=>30,3=>40,_=>50
    };
    internal static bool Cone(UnitEntityData caster,Vector3 clicked,UnitEntityData v) {
        if(!Living(caster,v))return false;
        Vector3 direction=clicked-caster.Position;direction.y=0f;
        if(direction.sqrMagnitude<0.01f)return false;
        Vector3 offset=v.Position-caster.Position;offset.y=0f;
        return offset.sqrMagnitude<=Math.Pow(WhiteRavenRules.Ft(ConeFeet)+v.Corpulence,2) &&
            Vector3.Dot(direction.normalized,offset.normalized)>=0.70710677f && caster.HasLOS(v);
    }

    internal static UnitEntityData PointTarget(AbilityData ability) {
        var game=Game.Instance;var pointer=game?.ClickEventsController;
        if(pointer==null || game.SelectedAbilityHandler==null)return null;
        var hit=game.SelectedAbilityHandler.GetTarget(pointer.PointerOn,pointer.WorldPosition,ability)?.Unit;
        return hit?.IsInGame==true && !hit.State.IsDead && ability.Caster?.Unit is {} caster && caster.IsEnemy(hit)?hit:null;
    }

    internal static UnitEntityData MarkAt(AbilityData ability,Vector3 center) {
        if(ability?.Caster?.Unit is not {} caster)return null;
        var pointer=PointTarget(ability);
        if(pointer!=null && (pointer.Position-center).sqrMagnitude<=.0025f)return pointer;
        return Game.Instance?.State?.Units?.FirstOrDefault(u=>Living(caster,u) && caster.IsEnemy(u) &&
            (u.Position-center).sqrMagnitude<=.0025f);
    }

    [HarmonyPatch(typeof(AbilityConeRange),"SetFirstSpecs")]
    private static class ConeLength {
        static void Postfix(AbilityConeRange __instance) {
            var shown=DisplayedAbility(__instance);
            if(shown?.GetDeliverBlueprint()?.GetComponent<NineSwordsConePreview>()==null || !__instance.Range)return;
            float diameter=ConeFeet.Feet().Meters*2;
            var tr=__instance.Range.transform;
            tr.localScale=new Vector3(diameter,tr.localScale.y,diameter);
        }
    }

    [HarmonyPatch(typeof(AbilityConeRange),"SetRangeToWorldPosition")]
    private static class ConeOrigin {
        static void Postfix(AbilityConeRange __instance) {
            var shown=DisplayedAbility(__instance);
            if(shown?.GetDeliverBlueprint()?.GetComponent<NineSwordsConePreview>()==null || !__instance.Range)return;
            __instance.Range.transform.position=shown.Caster.Unit.Position;
        }
    }

    [HarmonyPatch(typeof(AbilityAoERange),"SetRangeToWorldPosition")]
    private static class RingOrigin {
        static bool Prefix(AbilityAoERange __instance) {
            var shown=DisplayedAbility(__instance);
            var s=shown?.GetDeliverBlueprint()?.GetComponent<NineSwordsCirclePreview>();
            if(s==null || !__instance.Range)return true;
            var tr=__instance.Range.transform;
            // Owner rings normally come from native action bar hover.
            var caster=shown.Caster?.Unit;
            if(caster==null)return true;
            var mark=s.NeedsPrimary?PointTarget(shown):null;
            bool allowed=!s.NeedsPrimary || (mark!=null && (s.Key=="dw-mark" ||
                DevotedSpiritRemaining.Different(caster,mark)));
            int feet=allowed?(s.Key=="dw-mark"?MarkFeet(mark):s.RadiusFeet):0;
            Vector3 center=s.Key=="devotedRally"?caster.Position:(mark?.Position??caster.Position);
            float diameter=feet.Feet().Meters*2;
            tr.position=center;
            tr.localScale=new Vector3(diameter,tr.localScale.y,diameter);
            if(feet==0)EventBus.RaiseEvent((IShowAoEAffectedUIHandler h)=>h.HandleAoECancel());
            else EventBus.RaiseEvent((IShowAoEAffectedUIHandler h)=>h.HandleAoEMove(mark?.Position??center,shown));
            return false;
        }
    }

    // Native WouldCurrentlyTarget applies the PRIMARY unit-target predicate to every
    // potential AoE victim. Death Mark selects an enemy but also hurts allies.
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.WouldCurrentlyTarget))]
    private static class MarkAffected {
        static void Postfix(AbilityData __instance,Vector3 targetPos,UnitEntityData unit,
            IShowAoEAffectedUIHandler.AoeType aoeType,ref bool __result) {
            var provider=__instance?.GetDeliverBlueprint()?.GetComponent<NineSwordsCirclePreview>();
            if(provider?.NeedsPrimary==true && aoeType!=IShowAoEAffectedUIHandler.AoeType.ConeOrLine)
                __result=provider.WouldTargetUnit(__instance,targetPos,unit);
        }
    }
}

[TypeId("83110daac3c74ca690a50a949916b090")]
public sealed class NineSwordsCirclePreview : BlueprintComponent,IAbilityAoERadiusProvider {
    public string Key;
    public int RadiusFeet;
    public TargetType Victims=TargetType.Any;
    internal bool NeedsPrimary => Key is "dw-mark" or "devotedRally" or "devotedCastigate";
    public Feet AoERadius => RadiusFeet.Feet();
    public TargetType Targets => Victims;
    public bool WouldTargetUnit(AbilityData ability,Vector3 targetPos,UnitEntityData unit) {
        if(ability?.Caster?.Unit is not {} caster)return false;
        return Key switch {
            "dw-flourish"=>NineSwordsAreaPreview.Flourish(caster,unit),
            "dw-mark"=>NineSwordsAreaPreview.MarkAt(ability,targetPos) is {} mark &&
                NineSwordsAreaPreview.Burst(caster,unit,mark.Position,NineSwordsAreaPreview.MarkFeet(mark)),
            "dw-blast"=>NineSwordsAreaPreview.Burst(caster,unit,caster.Position,RadiusFeet),
            "sd-earthstrike"=>NineSwordsAreaPreview.Earthstrike(caster,unit),
            IronHeartContent.Tornado or IronHeartContent.Vortex=>IronHeartContent.AdjacentSweepVictim(caster,unit),
            "tigerFountainOfBlood"=>TigerClawContent.FountainPreview(caster,unit),
            "devotedRally"=>NineSwordsAreaPreview.MarkAt(ability,targetPos) is {} rally &&
                DevotedSpiritRemaining.Different(caster,rally) && DevotedSpiritRemaining.Allies(caster,RadiusFeet).Contains(unit),
            "devotedCastigate"=>NineSwordsAreaPreview.MarkAt(ability,targetPos) is {} castigate &&
                DevotedSpiritRemaining.Different(caster,castigate) && DevotedSpiritRemaining.CastigateVictim(caster,castigate,unit),
            _=>false
        };
    }
}

[TypeId("f2f67be19c1b4a7d82a329170accbf39")]
public sealed class NineSwordsConePreview : AbilityDeliverProjectile {
    // Deliver only the original clicked anchor; the authoritative action resolves once.
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context,TargetWrapper target) {
        if(target!=null)yield return new AbilityDeliveryTarget(target);
    }
    public override bool WouldTargetUnit(AbilityData ability,Vector3 targetPos,UnitEntityData unit,AbilityParams cachedParams=null) =>
        NineSwordsAreaPreview.Cone(ability?.Caster?.Unit,targetPos,unit);
}
