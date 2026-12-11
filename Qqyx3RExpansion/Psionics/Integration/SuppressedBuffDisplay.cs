#if QQYX_3R_112
using System.Collections.Generic;
using HarmonyLib;
using Kingmaker.UI._ConsoleUI.TurnBasedMode;
using Kingmaker.UI.MVVM._PCView.Other;
using Kingmaker.UI.MVVM._VM.Tooltip.Bricks;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UnitLogic.Buffs;
using Owlcat.Runtime.UI.Tooltips;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

// Pure presentation. The original buff stays in the stock list, with its original
// remaining timer and tooltip. Read the native suppression bit, not field geometry.
internal static class SuppressedBuffDisplay {
    private static void Bind(Image icon, Buff buff) {
        if (!icon || buff == null) return;
        var display = icon.GetComponent<SuppressedBuffStamp>();
        if (!display) display = icon.gameObject.AddComponent<SuppressedBuffStamp>();
        display.Bind(icon, buff);
    }

    private static void Unbind(Image icon) {
        if (icon) icon.GetComponent<SuppressedBuffStamp>()?.Clear();
    }

    [HarmonyPatch(typeof(BuffPCView), "BindViewImplementation")]
    private static class PartyIcon {
        private static void Postfix(BuffPCView __instance, Image ___m_Icon) =>
            Bind(___m_Icon, __instance.ViewModel?.Buff);
    }

    [HarmonyPatch(typeof(BuffPCView), "DestroyViewImplementation")]
    private static class PartyIconUnbind {
        private static void Prefix(Image ___m_Icon) => Unbind(___m_Icon);
    }

    [HarmonyPatch(typeof(InitiativeTrackerBuffView), "BindViewImplementation")]
    private static class InitiativeIcon {
        private static void Postfix(InitiativeTrackerBuffView __instance, Image ___m_Icon) =>
            Bind(___m_Icon, __instance.ViewModel?.Buff);
    }

    [HarmonyPatch(typeof(InitiativeTrackerBuffView), "DestroyViewImplementation")]
    private static class InitiativeIconUnbind {
        private static void Prefix(Image ___m_Icon) => Unbind(___m_Icon);
    }

    [HarmonyPatch(typeof(TooltipTemplateBuff), nameof(TooltipTemplateBuff.GetBody))]
    private static class SuppressionHint {
        private static void Postfix(TooltipTemplateBuff __instance, ref IEnumerable<ITooltipBrick> __result) {
            if (__instance.Buff?.IsSuppressed == true)
                __result = WithSuppressionNotice(__result);
        }
    }

    private static IEnumerable<ITooltipBrick> WithSuppressionNotice(IEnumerable<ITooltipBrick> body) {
        yield return new TooltipBrickText(PsionClass.Text(
            "Suppressed: this effect is temporarily inactive. Its duration still counts down.",
            "被压制：效果暂时失效，持续时间照常流逝。"), TooltipTextType.Simple);
        foreach (var brick in body) yield return brick;
    }
}

internal sealed class SuppressedBuffStamp : MonoBehaviour {
    private Image icon;
    private Buff buff;
    private RectTransform mark;
    private Color originalColor;
    private bool shown;

    internal void Bind(Image target, Buff value) {
        Clear();
        icon = target;
        buff = value;
        Refresh();
    }

    internal void Clear() {
        SetShown(false);
        buff = null;
        icon = null;
    }

    private void LateUpdate() => Refresh();

    private void OnDisable() => SetShown(false);

    private void Refresh() => SetShown(buff?.IsSuppressed == true);

    private void SetShown(bool desired) {
        if (!icon || desired == shown) return;
        if (desired) {
            originalColor = icon.color;
            icon.color = new Color(originalColor.r * .48f, originalColor.g * .48f,
                originalColor.b * .48f, originalColor.a);
            if (!mark) mark = CreateMark(icon.rectTransform);
            mark.gameObject.SetActive(true);
        } else {
            icon.color = originalColor;
            if (mark) mark.gameObject.SetActive(false);
        }
        shown = desired;
    }

    private static RectTransform CreateMark(RectTransform parent) {
        var go = new GameObject("QQYX Suppressed", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(.08f, .5f);
        rect.anchorMax = new Vector2(.92f, .5f);
        rect.sizeDelta = new Vector2(0f, 1.6f);
        rect.anchoredPosition = Vector2.zero;
        rect.localRotation = Quaternion.Euler(0f, 0f, -42f);
        var line = go.GetComponent<Image>();
        line.color = new Color(.90f, .82f, .67f, .97f);
        line.raycastTarget = false;
        return rect;
    }
}
#endif
