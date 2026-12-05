using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;

namespace Qqyx3RExpansion;

[HarmonyPatch(typeof(AbilityData), "get_ActionType")]
internal static class CloudSeatActionTypePatch {
    [ThreadStatic]
    private static bool s_SkipOverride;

    [HarmonyPostfix]
    public static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result) {
        if (s_SkipOverride || !CanAccelerate(__result)
            || __instance?.Blueprint.IsSpell != true || __instance.SpellSchool != SpellSchool.Divination) {
            return;
        }

        var caster = __instance.Caster;
        var insight = CloudSeat.InsightBuff;
        if (insight == null || caster == null || !caster.HasFact(insight) || !IsEligibleSpell(__instance)) {
            return;
        }
        var resource = insight.GetComponent<CloudSeatChargeOnCast>()?.Resource?.Get();
        if (resource != null && caster.Resources.HasEnoughResource(resource, 1)) {
            __result = UnitCommand.CommandType.Swift;
        }
    }

    internal static bool IsEligibleSpell(AbilityData spell) {
        return spell?.Blueprint.IsSpell == true && spell.SpellSchool == SpellSchool.Divination
            && spell.SourceItem == null && spell.StickyTouch == null && spell.SpellLevel is >= 0 and <= 2;
    }

    // 重读动作时只跳过云座自己的改写；原本已是迅捷/自由的法术不消耗云座。
    internal static bool WouldAccelerate(AbilityData spell) {
        var previous = s_SkipOverride;
        s_SkipOverride = true;
        try {
            return CanAccelerate(spell.ActionType);
        } finally {
            s_SkipOverride = previous;
        }
    }

    private static bool CanAccelerate(UnitCommand.CommandType actionType) {
        return actionType is UnitCommand.CommandType.Standard or UnitCommand.CommandType.Move;
    }
}

/// <summary>激活时仍检查并显示每日资源，但延到实际施法再扣除。</summary>
[AllowedOn(typeof(BlueprintAbility), false)]
[TypeId("3fe8efceb54242e9a759f37615dd381e")]
public class CloudSeatDeferredResourceLogic : AbilityResourceLogic {
    public override void Spend(AbilityData ability) { }
}

[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("64c7ac32f28c49f8bd0110b2e75da8a9")]
public class CloudSeatChargeOnCast : UnitBuffComponentDelegate, IInitiatorRulebookHandler<RuleCastSpell> {
    public BlueprintAbilityResourceReference Resource;

    public void OnEventAboutToTrigger(RuleCastSpell evt) { }

    public void OnEventDidTrigger(RuleCastSpell evt) {
        if (evt.IsCutscene || !evt.ShouldSpendResource || evt.Context.CommandType != UnitCommand.CommandType.Swift
            || !CloudSeatActionTypePatch.IsEligibleSpell(evt.Spell) || !CloudSeatActionTypePatch.WouldAccelerate(evt.Spell)) {
            return;
        }

        var resource = Resource?.Get();
        var resources = Owner.Descriptor.Resources;
        if (resource != null && resources.HasEnoughResource(resource, 1)) {
            resources.Spend(resource, 1);
            Buff.Remove();
        }
    }
}
