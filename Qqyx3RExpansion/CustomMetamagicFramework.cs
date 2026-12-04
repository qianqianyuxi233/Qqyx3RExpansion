using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Kingmaker.Blueprints.Classes;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UI.Common;
using Kingmaker.UI.MVVM._VM.ServiceWindows.Spellbook.Metamagic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.FactLogic;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 自定义超魔框架。
///
/// <para>
/// 游戏原版 <c>Metamagic</c> 是 <c>[Flags]</c> 枚举，12 个位（1 ~ 2048）全被占用。
/// 但枚举是 int，**高位仍然是空闲的**，TTT-Core 就是靠这个实现的：
/// <c>MetamagicExtention.RegisterMetamagic</c> 把自定义超魔映射到 4096 以上的位，
/// 再用 Harmony 补丁接管「收集 / 环数 / 图标 / UI 文本」几个入口。
/// </para>
///
/// <para>
/// 这里是一个**自包含**的简化版（不依赖 TTT），只保留让自定义超魔「能用」的最小补丁集：
/// <list type="bullet">
/// <item><c>RuleCollectMetamagic.AddMetamagic</c>：把带 <c>AddMetamagicFeat</c> 的专长收进可选列表；</item>
/// <item><c>MetamagicHelper.DefaultCost</c>：返回我们注册的环数；</item>
/// <item><c>MetamagicHelper.SpellIcon</c>：返回我们注册的图标；</item>
/// <item><c>UIUtilityTexts.GetMetamagicList/GetMetamagicName</c>：UI 上能显示出名字；</item>
/// <item><c>SpellbookMetamagicSelectorVM.GetCost</c>：法术书超魔选择器里显示的环数正确。</item>
/// </list>
/// </para>
///
/// <para>
/// ⚠ 位分配：TTT-Core 占用了 4096 / 8192 / 65536 / 131072 / 262144 / 524288 /
/// 1048576 / 2097152 / 4194304 / 8388608 / 16777216 / 33554432 / 67108864。
/// 本 mod 从 <b>2^27 = 134217728</b> 开始用，避免和 TTT 冲突。
/// </para>
/// </summary>
internal static class CustomMetamagicFramework {

    /// <summary>「衰败吸取」（Fell Drain）：+2 环</summary>
    internal static readonly Metamagic FellDrain = (Metamagic)134217728;

    private sealed class Data {
        public string Name;
        public Sprite Icon;
        public int Cost;
    }

    private static readonly Dictionary<Metamagic, Data> s_Registered = new Dictionary<Metamagic, Data>();

    internal static void Register(Metamagic metamagic, string name, Sprite icon, int cost) {
        if (s_Registered.ContainsKey(metamagic)) {
            Main.Log?.Error("[超魔框架] 已注册过: " + metamagic);
            return;
        }

        s_Registered[metamagic] = new Data { Name = name, Icon = icon, Cost = cost };
        Main.Log?.Log("[超魔框架] 注册自定义超魔 " + name + "（位 " + (int)metamagic + "，+" + cost + " 环）");
    }

    private static bool TryGet(Metamagic metamagic, out Data data) {
        return s_Registered.TryGetValue(metamagic, out data);
    }

    internal static string GetName(Metamagic metamagic) {
        return TryGet(metamagic, out var data) ? data.Name : string.Empty;
    }

    internal static Sprite GetIcon(Metamagic metamagic) {
        return TryGet(metamagic, out var data) ? data.Icon : null;
    }

    internal static int GetCost(Metamagic metamagic) {
        return TryGet(metamagic, out var data) ? data.Cost : 0;
    }

    internal static bool IsRegistered(Metamagic metamagic) {
        return s_Registered.ContainsKey(metamagic);
    }

    // ==================== Harmony 补丁 ====================

    /// <summary>让带自定义超魔的专长能被 RuleCollectMetamagic 收集。</summary>
    [HarmonyPatch(typeof(RuleCollectMetamagic), "AddMetamagic")]
    internal static class CollectPatch {
        [HarmonyPostfix]
        public static void Postfix(RuleCollectMetamagic __instance, Feature metamagicFeature) {
            if (!__instance.KnownMetamagics.Contains(metamagicFeature)) {
                return;
            }

            var component = metamagicFeature.GetComponent<AddMetamagicFeat>();
            if (component == null) {
                return;
            }

            var metamagic = component.Metamagic;
            if (!IsRegistered(metamagic)) {
                return;
            }

            var spellLevel = __instance.m_SpellLevel;
            if (spellLevel < 0 || spellLevel >= 10) {
                return;
            }

            if (spellLevel + GetCost(metamagic) > 10) {
                return;
            }

            if (__instance.Spell != null
                && !__instance.SpellMetamagics.Contains(metamagicFeature)
                && (__instance.Spell.AvailableMetamagic & metamagic) == metamagic) {
                __instance.SpellMetamagics.Add(metamagicFeature);
            }
        }
    }

    /// <summary>默认环数。</summary>
    [HarmonyPatch(typeof(MetamagicHelper), "DefaultCost")]
    internal static class DefaultCostPatch {
        [HarmonyPrefix]
        public static bool Prefix(ref int __result, Metamagic metamagic) {
            if (IsRegistered(metamagic)) {
                __result = GetCost(metamagic);
                return false;
            }
            return true;
        }
    }

    /// <summary>图标。</summary>
    [HarmonyPatch(typeof(MetamagicHelper), "SpellIcon")]
    internal static class SpellIconPatch {
        [HarmonyPrefix]
        public static bool Prefix(ref Sprite __result, Metamagic metamagic) {
            var icon = GetIcon(metamagic);
            if (icon != null) {
                __result = icon;
                return false;
            }
            return true;
        }
    }

    /// <summary>UI：超魔列表文本。</summary>
    [HarmonyPatch(typeof(UIUtilityTexts), "GetMetamagicList")]
    internal static class MetamagicListPatch {
        [HarmonyPostfix]
        public static void Postfix(ref string __result, Metamagic mask) {
            var builder = new StringBuilder(__result);
            bool addComma = !string.IsNullOrEmpty(__result);
            foreach (var pair in s_Registered) {
                if ((mask & pair.Key) != pair.Key) {
                    continue;
                }
                if (addComma) {
                    builder.Append(", ");
                }
                builder.Append(pair.Value.Name);
                addComma = true;
            }
            __result = builder.ToString();
        }
    }

    /// <summary>UI：单个超魔名。</summary>
    [HarmonyPatch(typeof(UIUtilityTexts), "GetMetamagicName")]
    internal static class MetamagicNamePatch {
        [HarmonyPostfix]
        public static void Postfix(ref string __result, Metamagic metamagic) {
            if (!string.IsNullOrEmpty(__result)) {
                return;
            }
            if (IsRegistered(metamagic)) {
                __result = GetName(metamagic);
            }
        }
    }

    /// <summary>法术书超魔选择器的环数显示。</summary>
    [HarmonyPatch(typeof(SpellbookMetamagicSelectorVM), "GetCost")]
    internal static class SelectorCostPatch {
        [HarmonyPostfix]
        public static void Postfix(ref int __result, Metamagic metamagic) {
            if (IsRegistered(metamagic)) {
                __result = GetCost(metamagic);
            }
        }
    }
}
