using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.View.Animation;
using Kingmaker.Visual.Animation.Kingmaker;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using System.Linq;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>Visual-only martial abilities. The current native BlueprintAbility.Animation
/// field selects the same Special attack animation used by Devastating Blow/Piledriver.
/// Do not change command type, duration configuration, ability type, rules or effects.
/// </summary>
internal static class MartialAnimations {
    private const UnitAnimationActionCastSpell.CastAnimationStyle AttackStyle = UnitAnimationActionCastSpell.CastAnimationStyle.Special;
    private static readonly Dictionary<BlueprintAbility,UnitAnimationActionCastSpell.CastAnimationStyle> Active = new();
    private static readonly HashSet<BlueprintAbility> Charges = new();

    internal static void Register(BlueprintAbility bp, WhiteRavenMove move) {
        if (bp == null || move == null || move.Stance || move.Reactive || move.Toggle || move.AutoTriggered) return;
        if (bp.GetComponent<WhiteRavenChargeDelivery>() != null) {
            RegisterCharge(bp);
            return;
        }
        if (Active.ContainsKey(bp)) return;
        Active.Add(bp,bp.Animation);
        bp.Animation = AttackStyle;
    }

    internal static void RegisterCharge(BlueprintAbility bp) {
        if (bp != null && bp.GetComponent<WhiteRavenChargeDelivery>() != null) Charges.Add(bp);
    }

    private static WeaponAnimationStyle WeaponStyle(UnitEntityData unit, bool fast) {
        // Same convention as the engine's standard / fast ability animations.
        if (!fast && unit.View?.HandsEquipment is { InCombat:false }) return WeaponAnimationStyle.Fist;
        return unit.Body?.PrimaryHand?.GetWeaponStyle(false) ?? WeaponAnimationStyle.None;
    }

    private static bool HasAttackClip(UnitEntityData unit, WeaponAnimationStyle weapon) {
        var manager=unit?.View?.AnimationManager;
        if (manager?.GetAction(UnitAnimationType.CastSpell) is not UnitAnimationActionCastSpell cast) return false;
        var special=cast.Animations?.FirstOrDefault(e=>e.Style==AttackStyle);
        if (special == null) return false;
        var preferred=special.Overrides?.FirstOrDefault(e=>e.Weapon==weapon)?.CastClipWrapper;
        return preferred || (special.Default?.CastClipWrapper != null);
    }

    // Native Init sets a standard/move command's existing configured CastingTime.
    // Only choose a different render style. Unsupported bodies/models retain the old
    // native animation instead of being stuck with a nonexistent attack clip.
    [HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.Init))]
    private static class NativeStyle {
        private static void Postfix(UnitUseAbility __instance, UnitEntityData executor,
            ref UnitAnimationActionCastSpell.CastAnimationStyle ___m_CastAnimStyle) {
            var bp=__instance.Ability?.Blueprint;
            if (bp == null || !Active.TryGetValue(bp,out var old) || executor?.View == null) return;
            bool oneFrame=__instance.IsOneFrameCommand;
            if (oneFrame && !bp.HasFastAnimation) return;
            if (oneFrame || ___m_CastAnimStyle==AttackStyle) {
                ___m_CastAnimStyle=HasAttackClip(executor,WeaponStyle(executor,oneFrame)) ? AttackStyle : old;
            }
        }
    }

    // Native one-frame swift/free boosts normally have no bound animation. Use the
    // engine's own ExecuteIfIdle fast-animation pattern only after actual success,
    // without changing HasFastAnimation or holding the command. Never queue a second
    // animation/attack for a normal standard or move action, a reaction or a toggle.
    [HarmonyPatch(typeof(UnitUseAbility), "OnAction")]
    private static class FastVisual {
        private static void Postfix(UnitUseAbility __instance, UnitCommand.ResultType __result) {
            var bp=__instance.Ability?.Blueprint;
            var owner=__instance.Executor;
            if (__result!=UnitCommand.ResultType.Success || bp==null || !Active.ContainsKey(bp) ||
                !__instance.IsOneFrameCommand || bp.HasFastAnimation || __instance.ReactionAction ||
                __instance.ShouldSkipAnimation || __instance.Cutscene || owner?.View?.AnimationManager==null) return;
            try {
                var weapon=WeaponStyle(owner,true);
                if (!HasAttackClip(owner,weapon)) return;
                var manager=owner.View.AnimationManager;
                var handle=manager.CreateHandle(UnitAnimationType.CastSpell,false);
                if (handle==null) return;
                handle.CastStyle=AttackStyle;
                handle.CastingTime=0f;
                handle.Spell=bp;
                handle.SpecialCastBehaviour=UnitAnimationActionCastSpell.SpecialBehaviourType.NoPrecast;
                handle.AttackWeaponStyle=weapon;
                handle.AttackTargetDistance=__instance.Target==null?0f:(__instance.Target.Point-owner.Position).magnitude;
                handle.IsMounted=owner.GetSaddledUnit()!=null;
                handle.MinimalTransitionOut=bp.MinimalTransitionOut;
                manager.ExecuteIfIdle(handle);
            } catch (Exception e) { Main.Log?.Log("[Nine Swords] Optional fast attack visual unavailable: "+e.Message); }
        }
    }

    // Charge delivery itself has a genuine UnitAttack and its genuine attack clip.
    // Keep the original cast handle running (act marker/timing unchanged) but hide
    // its render contribution so we do not show a cast or a second weapon swing.
    // These are the engine's own visual-only suppression flags used by SuppressAnimation.
    private static void HideChargePrecast(UnitAnimationActionHandle handle) {
        if (handle?.Spell == null || !Charges.Contains(handle.Spell) || handle.ActiveAnimation==null) return;
        handle.ActiveAnimation.SetWeightMultiplier(0f);
        handle.ActiveAnimation.DoNotZeroOtherAnimations=true;
    }
    [HarmonyPatch(typeof(UnitAnimationActionCastSpell), nameof(UnitAnimationActionCastSpell.OnStart))]
    private static class ChargeStart { private static void Postfix(UnitAnimationActionHandle handle) => HideChargePrecast(handle); }
    [HarmonyPatch(typeof(UnitAnimationActionCastSpell), nameof(UnitAnimationActionCastSpell.OnUpdate))]
    private static class ChargeUpdate { private static void Postfix(UnitAnimationActionHandle handle) => HideChargePrecast(handle); }
}
