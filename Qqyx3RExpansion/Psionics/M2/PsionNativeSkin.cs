using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Qqyx3RExpansion.Psionics;

internal sealed class PsionNativeSkin {
    internal static readonly Color Ink = new Color32(19, 20, 31, 255);
    internal static readonly Color Deep = new Color32(26, 27, 43, 255);
    internal static readonly Color Card = new Color32(38, 38, 56, 255);
    internal static readonly Color CardAlt = new Color32(34, 34, 51, 255);
    internal static readonly Color Stroke = new Color32(92, 76, 110, 255);
    internal static readonly Color Gold = new Color32(229, 196, 132, 255);
    internal static readonly Color Violet = new Color32(176, 156, 241, 255);
    internal static readonly Color White = new Color32(244, 236, 225, 255);
    internal static readonly Color Muted = new Color32(181, 175, 194, 255);
    internal static readonly Color ButtonBase = new Color32(56, 48, 76, 255);
    internal static readonly Color ButtonActive = new Color32(86, 64, 116, 255);
    internal static readonly Color Confirm = new Color32(112, 74, 49, 255);
    private readonly TMP_FontAsset font;

    internal PsionNativeSkin(TMP_FontAsset font) => this.font = font;

    internal static RectTransform Node(Transform parent, string name) {
        var item = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)item.transform;
        if (parent != null) rect.SetParent(parent, false);
        rect.localScale = Vector3.one;
        return rect;
    }

    internal static RectTransform Box(Transform parent, string name, float x, float top, float w, float h) {
        var rect = Node(parent, name);
        At(rect, x, top, w, h);
        return rect;
    }

    internal static void At(RectTransform rect, float x, float top, float w, float h) {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -top);
        rect.sizeDelta = new Vector2(w, h);
    }

    internal static void Fill(RectTransform rect, float padding = 0) {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * padding;
        rect.offsetMax = -Vector2.one * padding;
    }

    internal static Image Paint(RectTransform rect, Color color, bool hit = false) {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = hit;
        return image;
    }

    internal static Image Plate(Transform parent, string name, float x, float y, float w, float h, Color color) =>
        Paint(Box(parent, name, x, y, w, h), color);

    internal TextMeshProUGUI Text(Transform parent, string value, float x, float y, float w, float h,
        float size, Color color, bool bold = false, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
        bool fullLine = false) {
        var box = Box(parent, "Text", x, y, w, h);
        var graphic = box.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) graphic.font = font;
        graphic.text = value;
        graphic.fontSize = size;
        graphic.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        graphic.color = color;
        graphic.alignment = align;
        graphic.enableWordWrapping = false;
        // Some localized font assets report a line height larger than the visible glyphs.
        // A tight, single-line heading must not be dropped by the ellipsis path.
        graphic.overflowMode = fullLine ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
        if (fullLine) {
            graphic.enableAutoSizing = true;
            graphic.fontSizeMin = 11;
            graphic.fontSizeMax = size;
        }
        graphic.richText = false;
        graphic.raycastTarget = false;
        return graphic;
    }

    internal Button Button(Transform parent, string title, float x, float y, float w, float h,
        Action press, Color? color = null, float fontSize = 15) {
        var rect = Box(parent, title, x, y, w, h);
        var image = Paint(rect, color ?? ButtonBase, true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = ColorBlock.defaultColorBlock;
        colors.highlightedColor = new Color32(255, 230, 252, 255);
        colors.pressedColor = new Color32(182, 163, 214, 255);
        colors.disabledColor = new Color32(135, 130, 139, 170);
        colors.fadeDuration = 0.09f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        Text(rect, title, 3, 0, w - 6, h, fontSize, White, true, TextAlignmentOptions.Center);
        if (press != null) button.onClick.AddListener(() => press());
        return button;
    }
}

internal sealed class PsionNativeDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler {
    internal Func<PointerEventData, bool> Begin;
    internal Action<PointerEventData> Move;
    internal Action End;
    private bool active;
    public void OnBeginDrag(PointerEventData e) {
        active = e.button == PointerEventData.InputButton.Left && Begin?.Invoke(e) == true;
    }
    public void OnDrag(PointerEventData e) { if (active) Move?.Invoke(e); }
    public void OnEndDrag(PointerEventData e) => Finish();
    private void OnDisable() => Finish();
    private void Finish() {
        if (!active) return;
        active = false;
        End?.Invoke();
    }
}
