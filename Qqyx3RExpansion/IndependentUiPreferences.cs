using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>Display preferences for this mod's own UI, independent of per-character gameplay settings.</summary>
internal static class IndependentUiPreferences {
    internal const int MaxTransparencyPercent = 75;
    internal static bool Visible => Main.ModSettings?.ShowIndependentUi ?? true;
    internal static float Opacity => OpacityFromTransparency(Main.ModSettings?.IndependentUiTransparencyPercent ?? 0);
    internal static int ClampTransparency(int percent) => Math.Max(0, Math.Min(MaxTransparencyPercent, percent));
    internal static float OpacityFromTransparency(int percent) => (100 - ClampTransparency(percent)) / 100f;

    internal static void ApplyOpacity(CanvasGroup group) {
        if (group == null) return;
        float opacity = Opacity;
        if (group.alpha != opacity) group.alpha = opacity;
    }

    internal static void DrawSettings(Settings settings) {
        string L(string en, string zh) => Psionics.PsionClass.Text(en, zh);
        GUILayout.Space(8);
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(L("Independent UI settings", "独立 UI 设置"));
        settings.ShowIndependentUi = GUILayout.Toggle(settings.ShowIndependentUi,
            L("Show independent UI", "显示独立 UI"));
        float current = ClampTransparency(settings.IndependentUiTransparencyPercent);
        GUILayout.BeginHorizontal();
        GUILayout.Label(L($"Independent UI transparency: {current:0}%", $"独立 UI 透明度：{current:0}%"), GUILayout.Width(220f));
        settings.IndependentUiTransparencyPercent = ClampTransparency(Mathf.RoundToInt(
            GUILayout.HorizontalSlider(current, 0, MaxTransparencyPercent, GUILayout.Width(160f))));
        GUILayout.EndHorizontal();
        GUILayout.Label(L(
            "Hold the left mouse button on the floating tab's grip or a window's title bar, then drag to move it.",
            "提示：鼠标左键长按悬浮条左侧握把或窗口标题栏，拖拽即可调整位置。"));
        GUILayout.EndVertical();
    }
}

