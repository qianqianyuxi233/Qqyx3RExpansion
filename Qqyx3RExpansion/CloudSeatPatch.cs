using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;

namespace Qqyx3RExpansion;

/// <summary>
/// 「云座」：持有「云座的洞察」buff 时，2 级或更低的**预言系**法术忽略原本的动作。
///
/// <para>
/// 和 <see cref="IaijutsuActionTypePatch"/> 同一个思路：直接 patch
/// <c>AbilityData.get_ActionType</c>，所有读取方都统一看到迅捷动作。
/// 蓝图缓存懒加载，拿不到就下次重试，避免把 null 永久缓存。
/// </para>
/// </summary>
[HarmonyPatch(typeof(AbilityData), "get_ActionType")]
internal static class CloudSeatActionTypePatch {

    private static BlueprintBuff s_Buff;
    private static bool s_Loaded;

    [HarmonyPostfix]
    public static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result) {
        if (__instance == null) return;

        // 只处理 2 级或更低的法术
        int level = __instance.SpellLevel;
        if (level < 1 || level > 2) return;

        // 只要预言系
        if (__instance.SpellSchool != SpellSchool.Divination) return;

        var caster = __instance.Caster;
        if (caster == null || caster.Unit == null) return;

        EnsureLoaded();
        if (s_Buff == null || !caster.HasFact(s_Buff)) return;

        // 已经是自由动作就不动
        if (__result == UnitCommand.CommandType.Free) return;
        __result = UnitCommand.CommandType.Swift;
    }

    private static void EnsureLoaded() {
        if (s_Loaded) return;
        try {
            s_Buff = BlueprintTool.Get<BlueprintBuff>(CloudSeat.BuffGuid);
            s_Loaded = s_Buff != null;
        } catch {
            // 蓝图尚未就绪，留待下次
        }
    }
}
