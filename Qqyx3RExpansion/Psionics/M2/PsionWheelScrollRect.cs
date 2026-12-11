using Kingmaker;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityModManagerNet;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Native list wheel with a fallback for input modules that do not forward wheel events.</summary>
internal sealed class PsionWheelScrollRect : ScrollRect {
    private RectTransform rail;
    private int handledFrame = -1;
    private readonly List<RaycastResult> hits = new();

    internal void SetWheelRail(RectTransform thumbRail) {
        rail = thumbRail;
        var relay = thumbRail.gameObject.AddComponent<PsionWheelRail>();
        relay.Target = this;
    }

    private static bool InputAvailable() => IndependentUiPreferences.Visible && Application.isFocused
        && Game.Instance?.IsControllerMouse == true && UnityModManager.UI.Instance?.Opened != true;

    public override void OnScroll(PointerEventData data) {
        if (data == null || data.scrollDelta.y == 0 || !IsActive() || !InputAvailable()) return;
        if (handledFrame != Time.frameCount) {
            handledFrame = Time.frameCount;
            base.OnScroll(data);
        }
        data.Use();
    }

    internal static bool NeedsWheelFallback(int handled, int current, float delta) =>
        handled != current && !float.IsNaN(delta) && !float.IsInfinity(delta) && Math.Abs(delta) > .001f;

    protected override void LateUpdate() {
        // EventSystem.Update has already had the first chance. Rewired/legacy input
        // may leave scrollDelta empty even when the physical wheel has moved.
        float wheel = Input.mouseScrollDelta.y;
        if (NeedsWheelFallback(handledFrame, Time.frameCount, wheel) && IsActive() &&
            content != null && viewport != null && InputAvailable() && EventSystem.current is { } es) {
            Vector2 mouse = Input.mousePosition;
            var pointer = new PointerEventData(es) { position = mouse, scrollDelta = new Vector2(0f, wheel) };
            if (OwnsWheel(pointer, es)) OnScroll(pointer);
        }
        base.LateUpdate();
    }

    private bool OwnsWheel(PointerEventData pointer, EventSystem es) {
        if (!RectTransformUtility.RectangleContainsScreenPoint(viewport, pointer.position)
            && !(rail != null && RectTransformUtility.RectangleContainsScreenPoint(rail, pointer.position))) return false;
        hits.Clear();
        es.RaycastAll(pointer, hits);
        foreach (var hit in hits) {
            if (hit.gameObject == null) continue;
            var node = hit.gameObject.transform;
            // A native overlay on top gets its input. Do not scroll behind it.
            return node == viewport || node.IsChildOf(viewport) || (rail != null && (node == rail || node.IsChildOf(rail)));
        }
        return false;
    }
}

internal sealed class PsionWheelRail : MonoBehaviour, IScrollHandler {
    internal PsionWheelScrollRect Target;
    public void OnScroll(PointerEventData data) {
        if (Target != null) Target.OnScroll(data);
    }
}

