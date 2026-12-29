using System.Collections.Generic;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using System;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics.Actions;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 「忏悔匣」：按使用者**当前 HD** 一次性发放若干等级能力（每 2 HD 一项，最多 9 项）。
///
/// <para>
/// 原文：能力仅会在前往该魔法地点时一次性获得，后续 HD 成长不会自动获得新能力。
/// 所以这里是**快照式**发放 —— 用掉的瞬间算一次，之后不再变动。
/// </para>
///
/// <para>
/// 快速医疗不按等级叠加：原文是「提高至」，所以按当前档位只挂**一个**快速医疗 buff
/// （1 / 2 / 3 / 5 / 10），而不是把 1+2+3+5+10 叠起来。
/// </para>
/// </summary>
[TypeId("46f3ebcf7d464a29874ce4c254765c1d")]
public class ContextActionGrantShriver : ContextAction {

    /// <summary>9 个等级能力（下标记 0..8 对应第 1..9 项）。</summary>
    public BlueprintFeatureReference[] m_Features;

    /// <summary>5 个快速医疗 buff，按 1 / 2 / 3 / 5 / 10 排列。</summary>
    public BlueprintBuffReference[] m_FastHealing;

    public override string GetCaption() {
        return "Grant Shriver benefits (HD snapshot)";
    }

    internal static int HighestTier(int requested,IEnumerable<int> current) =>
        Math.Max(requested,current.DefaultIfEmpty(-1).Max());

    [HarmonyPatch(typeof(UnitEntityData),"OnApplyPostLoadFixes")]
    private static class RepairLegacyTiers {
        private static void Postfix(UnitEntityData __instance) {
            if(__instance?.Descriptor?.Buffs==null) return;
            var owned=__instance.Buffs.Enumerable
                .Select(b=>(Buff:b,Tier:Array.IndexOf(Shriver.FastHealingGuids,b.Blueprint.AssetGuid.ToString())))
                .Where(x=>x.Tier>=0).OrderByDescending(x=>x.Tier).ToArray();
            foreach(var stale in owned.Skip(1)) stale.Buff.Remove();
        }
    }

    public override void RunAction() {
        var unit = base.Target.Unit;
        if (unit == null) {
            return;
        }

        int hd = unit.Progression.CharacterLevel;
        int count = Math.Min(9, hd / 2);

        for (int i = 0; i < count && i < m_Features.Length; i++) {
            var feat = m_Features[i] == null ? null : m_Features[i].Get();
            if (feat != null) {
                unit.Descriptor.Progression.Features.AddFeature(feat, null);
            }
        }

        // 快速医疗档位：4-5 项 -> 1，6 -> 2，7 -> 3，8 -> 5，9 -> 10
        int fmIndex = count >= 9 ? 4 : count >= 8 ? 3 : count >= 7 ? 2 : count >= 6 ? 1 : count >= 4 ? 0 : -1;
        if (fmIndex >= 0 && fmIndex < m_FastHealing.Length) {
            var buff = m_FastHealing[fmIndex] == null ? null : m_FastHealing[fmIndex].Get();
            if (buff != null) {
                var tiers = m_FastHealing.Select(r => r?.Get()).ToArray();
                var active = unit.Descriptor.Buffs.Enumerable.Where(b => Array.IndexOf(tiers, b.Blueprint) >= 0).ToArray();
                int highest = HighestTier(fmIndex,active.Select(b=>Array.IndexOf(tiers,b.Blueprint)));
                var retained = active.FirstOrDefault(b => b.Blueprint == tiers[highest]);
                foreach (var old in active)
                    if (old != retained) old.Remove();
                if (retained == null) unit.Descriptor.Buffs.AddBuff(tiers[highest], null, null);
            }
        }

        Main.Log?.Log("[忏悔匣] " + unit.CharacterName + " 的 HD=" + hd
            + "，获得 " + count + " 项能力" + (fmIndex >= 0 ? "，快速医疗档位 " + fmIndex : ""));
    }
}
