using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed class PsionNativeSkin {
    // Palette: WotR obsidian parchment dark, antique bronze/gold trim, psionic amethyst highlights.
    internal static readonly Color Obsidian = new Color32(13, 14, 22, 250);
    internal static readonly Color Ink = new Color32(20, 21, 33, 248);
    internal static readonly Color Deep = new Color32(26, 28, 43, 246);
    internal static readonly Color Card = new Color32(36, 38, 57, 246);
    internal static readonly Color CardAlt = new Color32(31, 33, 50, 246);
    internal static readonly Color Elevated = new Color32(46, 48, 72, 250);
    internal static readonly Color Stroke = new Color32(82, 74, 112, 255);
    internal static readonly Color Copper = new Color32(166, 130, 88, 255);
    internal static readonly Color CopperSoft = new Color32(108, 86, 62, 255);
    internal static readonly Color Gold = new Color32(238, 208, 145, 255);
    internal static readonly Color Violet = new Color32(182, 160, 250, 255);
    internal static readonly Color VioletDeep = new Color32(82, 62, 126, 255);
    internal static readonly Color Emerald = new Color32(72, 174, 128, 255);
    internal static readonly Color EmeraldDeep = new Color32(32, 76, 58, 255);
    internal static readonly Color Amber = new Color32(226, 164, 76, 255);
    internal static readonly Color AmberDeep = new Color32(94, 64, 28, 255);
    internal static readonly Color Azure = new Color32(114, 184, 232, 255);
    internal static readonly Color AzureDeep = new Color32(38, 68, 96, 255);
    internal static readonly Color Crimson = new Color32(224, 108, 116, 255);
    internal static readonly Color CrimsonDeep = new Color32(92, 36, 44, 255);
    internal static readonly Color White = new Color32(246, 240, 230, 255);
    internal static readonly Color Muted = new Color32(174, 169, 192, 255);
    internal static readonly Color ButtonBase = new Color32(50, 47, 72, 255);
    internal static readonly Color ButtonActive = new Color32(92, 68, 134, 255);
    internal static readonly Color Confirm = new Color32(138, 88, 46, 255);

    private static Sprite fillRectSprite, outlineRectSprite, pillFillSprite, pillOutlineSprite, topSheenSprite;
    private readonly TMP_FontAsset font;

    internal PsionNativeSkin(TMP_FontAsset font) {
        this.font = font;
        EnsureSprites();
    }

    internal static void EnsureSprites() {
        if (fillRectSprite != null) return;
        fillRectSprite = BuildRoundedSprite(32, 5, false);
        outlineRectSprite = BuildRoundedSprite(32, 5, true);
        pillFillSprite = BuildRoundedSprite(24, 10, false);
        pillOutlineSprite = BuildRoundedSprite(24, 10, true);
        topSheenSprite = BuildVerticalGradientSprite(4, 32, new Color(1f, 0.96f, 0.88f, 0.08f), new Color(1f, 1f, 1f, 0f));
    }

    private static Sprite BuildRoundedSprite(int size, int radius, bool outlineOnly) {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        float half = (size - 1) * 0.5f;
        float r = radius;
        float innerHalf = half - r;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++) {
            float dy = Mathf.Max(0f, Mathf.Abs(y - half) - innerHalf);
            for (int x = 0; x < size; x++) {
                float dx = Mathf.Max(0f, Mathf.Abs(x - half) - innerHalf);
                float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float alpha;
                if (outlineOnly) {
                    float outer = Mathf.Clamp01(0.5f - dist);
                    float inner = Mathf.Clamp01(0.5f - (dist + 1.35f));
                    alpha = Mathf.Clamp01(outer - inner);
                } else {
                    alpha = Mathf.Clamp01(0.5f - dist);
                }
                byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        int b = Mathf.Min(size / 2 - 1, radius + 2);
        var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static Sprite BuildVerticalGradientSprite(int w, int h, Color top, Color bottom) {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        var pixels = new Color[w * h];
        for (int y = 0; y < h; y++) {
            float t = (float)y / Mathf.Max(1, h - 1);
            Color c = Color.Lerp(bottom, top, t);
            for (int x = 0; x < w; x++) pixels[y * w + x] = c;
        }
        tex.SetPixels(pixels);
        tex.Apply(false, true);
        var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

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

    internal static Image PaintRounded(RectTransform rect, Color color, bool hit = false, bool pill = false) {
        EnsureSprites();
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = pill ? pillFillSprite : fillRectSprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = hit;
        return image;
    }

    internal static Image Border(RectTransform parent, Color color, bool pill = false, string name = "Border") {
        EnsureSprites();
        var node = Node(parent, name);
        Fill(node);
        var image = node.gameObject.AddComponent<Image>();
        image.sprite = pill ? pillOutlineSprite : outlineRectSprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    internal static Image TopSheen(Transform parent, float x, float y, float w, float h) {
        EnsureSprites();
        var node = Box(parent, "Sheen", x, y, w, h);
        var image = node.gameObject.AddComponent<Image>();
        image.sprite = topSheenSprite;
        image.color = Color.white;
        image.raycastTarget = false;
        return image;
    }

    internal static Image Plate(Transform parent, string name, float x, float y, float w, float h, Color color) =>
        Paint(Box(parent, name, x, y, w, h), color);

    internal static RectTransform Frame(Transform parent, string name, float x, float y, float w, float h,
        Color fill, Color border, bool hit = false, bool pill = false) {
        var rect = Box(parent, name, x, y, w, h);
        PaintRounded(rect, fill, hit, pill);
        Border(rect, border, pill);
        return rect;
    }

    internal static void GripDots(Transform parent, float x, float y, int rows = 3, Color? color = null) {
        var c = color ?? Copper;
        for (int r = 0; r < rows; r++) {
            Plate(parent, "Grip L", x, y + r * 5, 3, 2, c);
            Plate(parent, "Grip R", x + 5, y + r * 5, 3, 2, c);
        }
    }

    internal static Image IconSlot(Transform parent, Sprite sprite, float x, float y, float size, Color? borderColor = null) {
        var slot = Frame(parent, "Icon Slot", x, y, size, size, Obsidian, borderColor ?? CopperSoft);
        var icon = Plate(slot, "Icon", 2, 2, size - 4, size - 4, sprite != null ? Color.white : Deep);
        icon.sprite = sprite;
        icon.preserveAspect = true;
        return icon;
    }

    internal TextMeshProUGUI PillBadge(Transform parent, string value, float x, float y, float w, float h,
        Color fill, Color border, Color textColor, float fontSize = 12, bool bold = true) {
        var pill = Frame(parent, "Badge", x, y, w, h, fill, border, false, true);
        return Text(pill, value, 6, 0, Mathf.Max(8, w - 12), h, fontSize, textColor, bold, TextAlignmentOptions.Center, fullLine: true);
    }

    internal float SectionBar(Transform parent, string label, float x, float y, float w, Color? accent = null) {
        var row = Box(parent, "Section", x, y, w, 24);
        var c = accent ?? Gold;
        Plate(row, "Accent", 0, 5, 3, 14, c);
        Text(row, label, 10, 0, Mathf.Max(20, w - 16), 24, 13, c, true, TextAlignmentOptions.MidlineLeft, fullLine: true);
        Plate(row, "Rule", 0, 23, w, 1, new Color(Stroke.r, Stroke.g, Stroke.b, 0.55f));
        return 28;
    }

    internal static void SetButtonStyle(Button button, Color fill, Color? border = null) {
        if (button == null) return;
        if (button.targetGraphic != null) button.targetGraphic.color = fill;
        if (border.HasValue) {
            var b = button.transform.Find("Border")?.GetComponent<Image>();
            if (b != null) b.color = border.Value;
        }
    }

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
        graphic.overflowMode = fullLine ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
        if (fullLine) {
            graphic.enableAutoSizing = true;
            graphic.fontSizeMin = 10;
            graphic.fontSizeMax = size;
        }
        graphic.richText = false;
        graphic.raycastTarget = false;
        return graphic;
    }

    internal Button Button(Transform parent, string title, float x, float y, float w, float h,
        Action press, Color? color = null, float fontSize = 14, Color? borderColor = null,
        Color? textColor = null, bool pill = false) {
        var rect = Box(parent, string.IsNullOrEmpty(title) ? "Button" : title, x, y, w, h);
        var image = PaintRounded(rect, color ?? ButtonBase, true, pill);
        Border(rect, borderColor ?? new Color(Stroke.r, Stroke.g, Stroke.b, 0.85f), pill);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color32(255, 240, 224, 255);
        colors.pressedColor = new Color32(204, 190, 226, 255);
        colors.disabledColor = new Color32(138, 134, 148, 130);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        if (!string.IsNullOrEmpty(title)) {
            Text(rect, title, 6, 0, Mathf.Max(8, w - 12), h, fontSize, textColor ?? White, true,
                TextAlignmentOptions.Center, fullLine: true);
        }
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
