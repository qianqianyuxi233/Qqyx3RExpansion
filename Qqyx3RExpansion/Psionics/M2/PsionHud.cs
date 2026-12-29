using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UI.MVVM._PCView.InGame;
using Kingmaker.UI.MVVM._VM.Tooltip;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UI.MVVM._VM.Tooltip.Utils;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud : MonoBehaviour {
    internal const float Width = 716f, Height = 528f, BadgeW = 368f, BadgeH = 48f, Padding = 16f;
    internal const float ScrollW = Width - 28f, CardW = ScrollW - 22f, InnerW = CardW - 20f;
#if QQYX_3R_112
    private const float NavigationHeight = 50f;
    private const float LedgerHeaderHeight = 48f;
#else
    private const float NavigationHeight = 0f;
    private const float LedgerHeaderHeight = 86f;
#endif
    private const float WindowHeight = Height + NavigationHeight;
    private const string PositionX = "Qqyx.Psion.Native.X", PositionY = "Qqyx.Psion.Native.Y";
    private const string PanelX = "Qqyx.Psion.Native.PanelX", PanelY = "Qqyx.Psion.Native.PanelY";
    private static PsionHud instance;
    private InGamePCView view;

    private object requestedDetail;
    private TooltipContextVM detailOwner;

    internal static void DetailOpened(TooltipContextVM owner, object template) {
        if (instance != null && instance.requestedDetail != null
            && ReferenceEquals(instance.requestedDetail, template)) {
            instance.detailOwner = owner;
            if (instance.root != null) instance.root.gameObject.SetActive(false);
        }
    }

    internal static void DetailClosed(TooltipContextVM owner) {
        if (instance != null && ReferenceEquals(instance.detailOwner, owner)) {
            instance.detailOwner = null;
            instance.nextTick = 0;
        }
    }

    private GraphicRaycaster raycaster;
    private CanvasGroup presentation;
    private RectTransform canvasRect, root, badge, panel, content, gauge, ppTrack;
    private TextMeshProUGUI title, counter, badgeTitle, badgeLabel, badgeArrow, smlText, mlText, footer;
    private GameObject smlPill, mlPill;
    private Button openButton, augmentTab, learnTab, skinsTab;
    private PsionWheelScrollRect scroll;
    private PsionNativeSkin skin;
    private UnitEntityData unit;
    private UnitPartPsionicPool pool;
    private bool expanded, learning;
#if QQYX_3R_112
    private bool onReactionPage;
    private Button psionPageButton, reactionPageButton;
    private Image psionUnderline, reactionUnderline;
    private TextMeshProUGUI shellUnit, shellPp;
    private RectTransform ledgerPage, reactionPage;
#endif
    private string variantsFor, pending, rowKey, learnNotice;
    private bool constructMenuOpen;
    private float nextTick;
    private Vector2 normalized, panelPosition, dragPress, dragStart;
    private RectTransform dragWindow;
    private bool hasPanelPosition;
    private int badgeDragReleaseFrame = -1;
    private readonly List<Action> refreshRows = new();

    internal static void Install() {
        if (instance != null) return;
        var host = new GameObject("Qqyx Psionic Interface");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<PsionHud>();
    }

    internal static void ViewBound(InGamePCView source) {
        if (instance != null && instance.view != source) {
            instance.view = source;
            instance.nextTick = 0;
        }
    }

    private void Awake() {
        normalized = new Vector2(PlayerPrefs.GetFloat(PositionX, .5f), PlayerPrefs.GetFloat(PositionY, 0f));
        hasPanelPosition = PlayerPrefs.HasKey(PanelX) && PlayerPrefs.HasKey(PanelY);
        panelPosition = new Vector2(PlayerPrefs.GetFloat(PanelX, .5f), PlayerPrefs.GetFloat(PanelY, 0f));
    }

    private static string L(string en, string zh) => PsionClass.Text(en, zh);
    private static bool InPlay(Game game) => game?.Player != null && game.CurrentlyLoadedArea != null && !game.IsLoadingSave
        && (game.CurrentMode == GameModeType.Default || game.CurrentMode == GameModeType.Pause);

    private static UnitEntityData SelectedLedgerUnit(Game game) {
        var selected = game?.SelectionCharacter?.FirstSelectedUnit;
        return selected != null && selected.IsInGame && game.Player.PartyAndPets.Contains(selected)
            && (HasPsionLedger(selected) || selected.IsDirectlyControllable) ? selected : null;
    }

    private static bool HasPsionLedger(UnitEntityData owner) => owner != null
        && (PsionClass.Level(owner) > 0 || PsionKalashtarRace.IsKalashtar(owner));

    private bool OwnsCurrentPage(UnitEntityData owner) => InPlay(Game.Instance)
        && ReferenceEquals(owner, unit) && ReferenceEquals(owner, SelectedLedgerUnit(Game.Instance));

    private void Update() {
        IndependentUiPreferences.ApplyOpacity(presentation);
        if (!IndependentUiPreferences.Visible) {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            ClearCapture();
            nextTick = 0;
            return;
        }
        var game = Game.Instance;
        if (game == null || game.IsLoadingSave || game.CurrentlyLoadedArea == null) detailOwner = null;
        if (!InPlay(game) || detailOwner != null) {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            ClearCapture();
            return;
        }

        var selected = SelectedLedgerUnit(game);
        if (!ReferenceEquals(selected, unit)) {
            ClearCapture();
            unit = selected;
            pool = HasPsionLedger(unit) ? unit.Parts.Ensure<UnitPartPsionicPool>() : null;
            pool?.Initialize();
            if (pool != null) PsionLearning.RefreshFacts(unit);
            confirmImplant = false;
            skinsPage = unit != null && pool == null;
            skinNotice = null;
            learning = pool != null && PsionClass.Level(unit) > 0 && pool.KnownFor(unit).Count == 0;
            ResetRows(true);
            nextTick = 0;
        }
        if (unit == null) {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            return;
        }
        if (Time.unscaledTime < nextTick) return;
        nextTick = Time.unscaledTime + .15f;
        if (view == null || !view.isActiveAndEnabled) view = FindObjectOfType<InGamePCView>();
        if (view == null || !view.isActiveAndEnabled) {
            if (root != null) root.gameObject.SetActive(false);
            return;
        }
        if (root == null) Mount();
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        Refresh();
    }

    private void Mount() {
        if (root != null) {
            root.gameObject.SetActive(false);
            Destroy(root.gameObject);
        }
        if (canvasRect != null) Destroy(canvasRect.gameObject);
        var host = new GameObject("3R Expansion Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        DontDestroyOnLoad(host);
        canvasRect = (RectTransform)host.transform;
        var canvas = host.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = host.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        raycaster = host.GetComponent<GraphicRaycaster>();
        raycaster.blockingObjects = GraphicRaycaster.BlockingObjects.None;
        Main.Log?.Log("[PsionNativeUI] Mounted independent input overlay, using the game's EventSystem.");

        var fonts = view.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).Where(f => f != null).Distinct().ToArray();
        var nativeFont = L("en", "zh") == "zh" ? fonts.FirstOrDefault(f => f.HasCharacter('灵', true)) : fonts.FirstOrDefault();
        nativeFont ??= fonts.FirstOrDefault();
        skin = new PsionNativeSkin(nativeFont ?? TMP_Settings.defaultFontAsset);

        root = PsionNativeSkin.Node(canvasRect, "3R Expansion");
        root.SetAsLastSibling();
        presentation = root.gameObject.AddComponent<CanvasGroup>();
        IndependentUiPreferences.ApplyOpacity(presentation);
        PsionNativeSkin.Fill(root);

        // Floating Entry Capsule
        badge = PsionNativeSkin.Frame(root, "3R Expansion Entry", 0, 0, BadgeW, BadgeH, PsionNativeSkin.Obsidian, PsionNativeSkin.Copper, true);
        PsionNativeSkin.TopSheen(badge, 2, 2, BadgeW - 4, 18);
        PsionNativeSkin.Plate(badge, "Badge Gold Rim", 8, 1, BadgeW - 16, 1, PsionNativeSkin.Gold);

        var grip = PsionNativeSkin.Box(badge, "Drag to Move", 4, 5, 22, BadgeH - 10);
        PsionNativeSkin.PaintRounded(grip, PsionNativeSkin.Deep, true);
        PsionNativeSkin.GripDots(grip, 7, 13, 3, PsionNativeSkin.Copper);
        AddDragTarget(grip, badge);

        var seal = PsionNativeSkin.Frame(badge, "3R Seal", 29, 10, 30, 28, PsionNativeSkin.VioletDeep, PsionNativeSkin.Copper);
        skin.Text(seal, "3R", 0, 0, 30, 28, 12, PsionNativeSkin.Gold, true, TextAlignmentOptions.Center, fullLine: true);

        openButton = skin.Button(badge, "", 62, 3, BadgeW - 66, BadgeH - 6, () => {
            if (dragWindow != badge && badgeDragReleaseFrame != Time.frameCount) Toggle();
        }, new Color(0, 0, 0, 0), borderColor: new Color(0, 0, 0, 0));
        AddDragTarget((RectTransform)openButton.transform, badge);

        float btnW = BadgeW - 66f;
        badgeTitle = skin.Text(openButton.transform, L("3R EXPANSION", "3R 扩展"), 4, 2, 160, 20, 14, PsionNativeSkin.Gold, true, fullLine: true);
        smlText = skin.PillBadge(openButton.transform, "SML 0", 168, 3, 66, 18, PsionNativeSkin.Deep, PsionNativeSkin.Stroke, PsionNativeSkin.Violet, 11);
        smlPill = smlText.transform.parent.gameObject;
        mlText = skin.PillBadge(openButton.transform, "ML 0", 238, 3, 58, 18, PsionNativeSkin.Deep, PsionNativeSkin.Stroke, PsionNativeSkin.Gold, 11);
        mlPill = mlText.transform.parent.gameObject;
        badgeArrow = skin.Text(openButton.transform, "▾", btnW - 22, 2, 18, 20, 14, PsionNativeSkin.Copper, true, TextAlignmentOptions.Center);

        ppTrack = PsionNativeSkin.Frame(openButton.transform, "Charge Track", 4, 28, 186, 8, PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
        gauge = (RectTransform)PsionNativeSkin.Plate(ppTrack, "Charge", 1, 1, 0, 6, PsionNativeSkin.Violet).transform;
        badgeLabel = skin.Text(openButton.transform, "", 196, 22, btnW - 202, 19, 12, PsionNativeSkin.White, true, TextAlignmentOptions.MidlineRight, fullLine: true);

        // Main Window Shell
        panel = PsionNativeSkin.Frame(root, "3R Expansion Panel", 0, 0, Width, WindowHeight, PsionNativeSkin.Ink, PsionNativeSkin.Copper, true);
        RectTransform body = panel;
#if QQYX_3R_112
        PsionNativeSkin.Plate(panel, "Navigation", 2, 2, Width - 4, NavigationHeight - 2, PsionNativeSkin.Obsidian);
        PsionNativeSkin.TopSheen(panel, 2, 2, Width - 4, 24);
        PsionNativeSkin.Plate(panel, "Top Gold Edge", 6, 1, Width - 12, 2, PsionNativeSkin.Gold);
        PsionNativeSkin.Plate(panel, "Navigation Rule", 2, NavigationHeight - 1, Width - 4, 1, PsionNativeSkin.CopperSoft);

        var windowDrag = PsionNativeSkin.Box(panel, "Drag 3R Expansion", 4, 4, Width - 52, NavigationHeight - 8);
        PsionNativeSkin.Paint(windowDrag, new Color(1f, 1f, 1f, .01f), true);
        AddDragTarget(windowDrag, panel);
        PsionNativeSkin.GripDots(panel, 12, 18, 3, PsionNativeSkin.Copper);

        var topSeal = PsionNativeSkin.Frame(panel, "3R Seal", 27, 11, 32, 28, PsionNativeSkin.VioletDeep, PsionNativeSkin.Gold);
        skin.Text(topSeal, "3R", 0, 0, 32, 28, 13, PsionNativeSkin.Gold, true, TextAlignmentOptions.Center, fullLine: true);
        skin.Text(panel, L("3R EXPANSION", "3R 扩展"), 67, 10, 104, 30, 16, PsionNativeSkin.White, true, fullLine: true);
        PsionNativeSkin.Plate(panel, "Header Divider", 174, 13, 1, 24, PsionNativeSkin.CopperSoft);

        psionPageButton = skin.Button(panel, L("Psionics", "灵能"), 188, 9, 104, 32, () => ShowReactionPage(false), PsionNativeSkin.ButtonActive, 14, PsionNativeSkin.Copper, pill: true);
        reactionPageButton = skin.Button(panel, L("Reactions", "反应"), 300, 9, 104, 32, () => ShowReactionPage(true), PsionNativeSkin.Deep, 14, PsionNativeSkin.Stroke, pill: true);
        psionUnderline = PsionNativeSkin.Plate(panel, "Active Psionics", 212, NavigationHeight - 3, 56, 2, PsionNativeSkin.Gold);
        reactionUnderline = PsionNativeSkin.Plate(panel, "Active Reactions", 324, NavigationHeight - 3, 56, 2, PsionNativeSkin.Gold);

        shellUnit = skin.Text(panel, "", 416, 10, 164, 30, 14, PsionNativeSkin.Gold, true, TextAlignmentOptions.MidlineRight, fullLine: true);
        shellPp = skin.PillBadge(panel, "", 586, 13, 76, 24, PsionNativeSkin.Deep, PsionNativeSkin.Stroke, PsionNativeSkin.Violet, 12);
        skin.Button(panel, "×", Width - 42, 10, 30, 30, Toggle, PsionNativeSkin.Card, 17, PsionNativeSkin.CopperSoft);

        ledgerPage = PsionNativeSkin.Box(panel, "Psionics Page", 0, NavigationHeight, Width, Height);
        reactionPage = PsionNativeSkin.Box(panel, "Reactions Page", 0, NavigationHeight, Width, Height);
        PsionNativeSkin.Paint(reactionPage, PsionNativeSkin.Ink, true);
        body = ledgerPage;
#endif

        PsionNativeSkin.Plate(body, "Paper", 2, 0, Width - 4, Height - 2, PsionNativeSkin.Ink);
        PsionNativeSkin.Plate(body, "Header Field", 2, 0, Width - 4, LedgerHeaderHeight, PsionNativeSkin.Deep);
        PsionNativeSkin.Plate(body, "Header Rule", 14, LedgerHeaderHeight - 1, Width - 28, 1, PsionNativeSkin.Stroke);

        float tabY = 9f;
#if !QQYX_3R_112
        PsionNativeSkin.TopSheen(body, 2, 2, Width - 4, 24);
        PsionNativeSkin.Plate(body, "Gold Edge", 6, 1, Width - 12, 2, PsionNativeSkin.Gold);
        var headerGrip = PsionNativeSkin.Box(body, "Drag Ledger", 6, 4, Width - 56, 38);
        PsionNativeSkin.Paint(headerGrip, new Color(1f, 1f, 1f, .01f), true);
        AddDragTarget(headerGrip, panel);
        PsionNativeSkin.GripDots(body, 12, 14, 3, PsionNativeSkin.Copper);
        skin.Text(body, L("PSIONIC LEDGER", "灵能典籍"), 28, 6, 200, 34, 18, PsionNativeSkin.Gold, true, fullLine: true);
        title = skin.Text(body, "", 240, 8, 424, 30, 15, PsionNativeSkin.White, true, TextAlignmentOptions.MidlineRight, fullLine: true);
        skin.Button(body, "×", Width - 42, 8, 30, 30, Toggle, PsionNativeSkin.Card, 17, PsionNativeSkin.CopperSoft);
        PsionNativeSkin.Plate(body, "Top Split", 14, 43, Width - 28, 1, PsionNativeSkin.CopperSoft);
        tabY = 49f;
#else
        title = null;
#endif

        learnTab = skin.Button(body, L("Learn", "学习异能"), 16, tabY, 114, 30, () => Tab(true), pill: true);
        augmentTab = skin.Button(body, L("Augment", "异能增幅"), 138, tabY, 114, 30, () => Tab(false), pill: true);
        skinsTab = skin.Button(body, L("Psionic Skins", "灵皮"), 260, tabY, 96, 30, OpenSkinsPage, pill: true);
        counter = skin.PillBadge(body, "", 366, tabY + 2, Width - 382, 26, PsionNativeSkin.Obsidian, PsionNativeSkin.Stroke, PsionNativeSkin.Violet, 12);

        float scrollTop = LedgerHeaderHeight + 8f;
        float footerH = 34f;
        float scrollH = Height - scrollTop - footerH - 4f;
        var scroller = PsionNativeSkin.Frame(body, "Power Catalog", 14, scrollTop, ScrollW, scrollH, PsionNativeSkin.Obsidian, new Color(PsionNativeSkin.Stroke.r, PsionNativeSkin.Stroke.g, PsionNativeSkin.Stroke.b, 0.55f), hit: true);
        scroller.gameObject.AddComponent<RectMask2D>();
        scroll = scroller.gameObject.AddComponent<PsionWheelScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 34;
        scroll.viewport = scroller;
        content = PsionNativeSkin.Box(scroller, "Rows", 0, 0, ScrollW, 0);
        scroll.content = content;

        var bar = PsionNativeSkin.Box(body, "Scroll Rail", Width - 25, scrollTop + 5, 7, scrollH - 10);
        PsionNativeSkin.PaintRounded(bar, PsionNativeSkin.Deep, true, true);
        var slide = bar.gameObject.AddComponent<Scrollbar>();
        var lane = PsionNativeSkin.Node(bar, "Sliding Area");
        PsionNativeSkin.Fill(lane);
        var handle = PsionNativeSkin.Node(lane, "Thumb");
        PsionNativeSkin.Fill(handle);
        slide.targetGraphic = PsionNativeSkin.PaintRounded(handle, PsionNativeSkin.Copper, true, true);
        slide.handleRect = handle;
        slide.direction = Scrollbar.Direction.BottomToTop;
        slide.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = slide;
        scroll.SetWheelRail(bar);
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        PsionNativeSkin.Plate(body, "Footer Bar", 2, Height - footerH, Width - 4, footerH - 2, PsionNativeSkin.Obsidian);
        PsionNativeSkin.Plate(body, "Footer Rule", 14, Height - footerH, Width - 28, 1, PsionNativeSkin.Stroke);
        footer = skin.Text(body, "", 18, Height - footerH + 4, Width - 36, 26, 13, PsionNativeSkin.Muted, fullLine: true);

        panel.gameObject.SetActive(expanded);
        ResetRows(false);
        Layout();
    }

    private float Scale {
        get {
            float bottomReserve = Mathf.Clamp(root.rect.height * 0.14f, 82f, 152f);
            return Mathf.Clamp(Mathf.Min(
                (root.rect.width - Padding * 2f) / Width,
                (root.rect.height - bottomReserve - Padding * 2f) / WindowHeight), .42f, 1f);
        }
    }

    private void Layout() {
        float scale = Scale;
        float w = root.rect.width, h = root.rect.height;
        float bottomReserve = Mathf.Clamp(h * 0.14f, 82f, 152f);
        float safeMaxY = Mathf.Max(Padding, h - bottomReserve - WindowHeight * scale);
        float left = Padding + (w - BadgeW * scale - Padding * 2f) * Mathf.Clamp01(normalized.x);
        float top = Padding + (h - BadgeH * scale - Padding * 2f) * Mathf.Clamp01(normalized.y);
        float below = top + BadgeH * scale + 8f;
        float popY = below + WindowHeight * scale <= h - bottomReserve
            ? below
            : Mathf.Max(Padding, top - 8f - WindowHeight * scale);
        if (popY > safeMaxY) popY = Mathf.Clamp((h - bottomReserve - WindowHeight * scale) * 0.5f, Padding, safeMaxY);
        float popX = left + (BadgeW - Width) * scale * 0.5f;
        if (hasPanelPosition) {
            popX = Padding + Mathf.Max(0f, w - Width * scale - 2f * Padding) * Mathf.Clamp01(panelPosition.x);
            popY = Padding + Mathf.Max(0f, h - WindowHeight * scale - 2f * Padding) * Mathf.Clamp01(panelPosition.y);
        }
        PsionNativeSkin.At(badge, left, top, BadgeW, BadgeH);
        PsionNativeSkin.At(panel, Mathf.Clamp(popX, Padding, Mathf.Max(Padding, w - Width * scale - Padding)),
            Mathf.Clamp(popY, Padding, Mathf.Max(Padding, h - WindowHeight * scale - Padding)), Width, WindowHeight);
        badge.localScale = panel.localScale = new Vector3(scale, scale, 1);
    }

    private void AddDragTarget(RectTransform hit, RectTransform window) {
        var drag = hit.gameObject.AddComponent<PsionNativeDrag>();
        drag.Begin = e => BeginDrag(window, e);
        drag.Move = MoveDrag;
        drag.End = EndDrag;
    }

    private bool BeginDrag(RectTransform window, PointerEventData e) {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, e.pressPosition, e.pressEventCamera, out dragPress))
            return false;
        dragWindow = window;
        dragStart = window.anchoredPosition;
        return true;
    }

    private void MoveDrag(PointerEventData e) {
        if (dragWindow == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, e.position, e.pressEventCamera, out var local))
            return;
        Vector2 desired = dragStart + local - dragPress;
        var rect = root.rect;
        float s = Scale;
        bool movingPanel = dragWindow == panel;
        float travelX = Mathf.Max(1, rect.width - (movingPanel ? Width : BadgeW) * s - 2 * Padding);
        float travelY = Mathf.Max(1, rect.height - (movingPanel ? WindowHeight : BadgeH) * s - 2 * Padding);
        var position = new Vector2(Mathf.Clamp01((desired.x - Padding) / travelX), Mathf.Clamp01((-desired.y - Padding) / travelY));
        if (movingPanel) { hasPanelPosition = true; panelPosition = position; }
        else normalized = position;
        Layout();
    }

    private void EndDrag() {
        if (dragWindow == panel && hasPanelPosition) {
            PlayerPrefs.SetFloat(PanelX, panelPosition.x);
            PlayerPrefs.SetFloat(PanelY, panelPosition.y);
        } else if (dragWindow == badge) {
            badgeDragReleaseFrame = Time.frameCount;
            PlayerPrefs.SetFloat(PositionX, normalized.x);
            PlayerPrefs.SetFloat(PositionY, normalized.y);
        }
        PlayerPrefs.Save();
        dragWindow = null;
    }

    private void Toggle() {
        expanded = !expanded;
        panel.gameObject.SetActive(expanded);
        if (!expanded) { variantsFor = pending = null; constructMenuOpen = false; rowKey = null; }
        Refresh();
    }

    private void Tab(bool learn) {
        if (pool == null || (!skinsPage && learning == learn)) return;
        skinsPage = false; skinNotice = null;
        learning = learn;
        ResetRows(true);
        Refresh();
    }

    private void ResetRows(bool resetScroll) {
        pending = variantsFor = rowKey = learnNotice = openFeatsFor = null;
        studyExpandedKnowledge = false;
        constructMenuOpen = false;
        if (scroll != null && resetScroll) { scroll.StopMovement(); content.anchoredPosition = Vector2.zero; }
    }

#if QQYX_3R_112
    private void ShowReactionPage(bool enabled) {
        if (onReactionPage == enabled) return;
        ClearCapture();
        onReactionPage = enabled;
        Refresh();
    }
#endif

    private void Refresh() {
        if (unit == null || root == null) return;
        Layout();
        string charName = unit.CharacterName.ToString();
        if (badgeArrow != null) badgeArrow.text = expanded ? "▴" : "▾";
#if QQYX_3R_112
        bool hiddenByReaction = Reactions.ReactionHud.HasExecutionWindow;
        panel.gameObject.SetActive(expanded && !hiddenByReaction);
        ledgerPage.gameObject.SetActive(!onReactionPage);
        reactionPage.gameObject.SetActive(onReactionPage);
        PsionNativeSkin.SetButtonStyle(psionPageButton, onReactionPage ? PsionNativeSkin.Deep : PsionNativeSkin.ButtonActive,
            onReactionPage ? PsionNativeSkin.Stroke : PsionNativeSkin.Copper);
        PsionNativeSkin.SetButtonStyle(reactionPageButton, onReactionPage ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Deep,
            onReactionPage ? PsionNativeSkin.Copper : PsionNativeSkin.Stroke);
        psionUnderline.gameObject.SetActive(!onReactionPage);
        reactionUnderline.gameObject.SetActive(onReactionPage);
        if (shellUnit != null) shellUnit.text = charName;
        Reactions.ReactionHud.SetSettingsPage(reactionPage, skin, unit, expanded && onReactionPage && !hiddenByReaction);
#endif
        if (pool == null) {
            badgeTitle.text = charName;
            smlPill.SetActive(false);
            mlPill.SetActive(false);
            ppTrack.gameObject.SetActive(false);
            gauge.sizeDelta = new Vector2(0, 6);
#if QQYX_3R_112
            badgeLabel.text = L("Skins · Reactions", "灵皮 · 反应");
            badgeLabel.color = PsionNativeSkin.Muted;
            if (shellPp != null) shellPp.transform.parent.gameObject.SetActive(false);
            if (onReactionPage) return;
#else
            badgeLabel.text = L("Psionic Skins", "灵皮");
            badgeLabel.color = PsionNativeSkin.Muted;
#endif
            if (expanded) RefreshSkinPage();
            return;
        }

        var known = pool.KnownFor(unit);
        int sml = PsionClass.EffectiveManifestingLevel(unit);
        int ml = PsionClass.ManifestingLevel(unit, sml);
        int capacity = PsionClass.KnownCapacity(sml);
        int normalKnown = PsionLearning.NormalKnownCount(unit, pool);
        int free = Math.Max(0, capacity - normalKnown);
        int bonusSlot = StudyExtra ? NextExpandedSlot(unit) : 0;
        int available = pool.Available, maximum = pool.Maximum;

        badgeTitle.text = charName;
        smlPill.SetActive(true);
        mlPill.SetActive(true);
        ppTrack.gameObject.SetActive(true);
        smlText.text = $"SML {sml}";
        mlText.text = $"ML {ml}";
        badgeLabel.text = $"PP {available}/{maximum}";
        badgeLabel.color = available > 0 ? PsionNativeSkin.Violet : PsionNativeSkin.Crimson;
        gauge.sizeDelta = new Vector2(maximum > 0 ? 184f * Mathf.Clamp01((float)available / maximum) : 0f, 6f);
#if QQYX_3R_112
        if (shellPp != null) {
            shellPp.transform.parent.gameObject.SetActive(true);
            shellPp.text = $"PP {available}/{maximum}";
        }
        if (!expanded || onReactionPage) return;
#else
        if (!expanded) return;
#endif
        if (skinsPage) { RefreshSkinPage(); return; }
        UpdateSkinTabs(false);

        if (title != null) title.text = charName;
        bool hasClass = PsionClass.Level(unit) > 0;
        if (!hasClass) learning = false;
        learnTab.interactable = augmentTab.interactable = hasClass;
        counter.text = L($"Known {normalKnown}/{capacity} · Max {PsionClass.MaximumLevel(sml)} · SML {sml}/ML {ml}",
            $"已知 {normalKnown}/{capacity} · 最高 {PsionClass.MaximumLevel(sml)} 环 · SML {sml}/ML {ml}");
        PsionNativeSkin.SetButtonStyle(learnTab, learning ? PsionNativeSkin.ButtonActive : PsionNativeSkin.ButtonBase,
            learning ? PsionNativeSkin.Copper : PsionNativeSkin.Stroke);
        PsionNativeSkin.SetButtonStyle(augmentTab, learning ? PsionNativeSkin.ButtonBase : PsionNativeSkin.ButtonActive,
            learning ? PsionNativeSkin.Stroke : PsionNativeSkin.Copper);
        footer.text = learning
            ? learnNotice ?? L($"Unspent selections: {free} · Details never spends a pick", $"剩余名额 {free} · 查看详情不消耗名额")
            : L("Set augmentation before choosing a target", "先分配增幅，再从动作栏选择显能目标");

        if (!hasClass) footer.text = L("Natural Psionics gives PP but does not grant powers.", "天赋灵能提供 PP，不会自动习得异能。");

        var eligible = new List<(PsionLearning.Power Power, int Slot, BlueprintAbility Ability)>();
        if (StudyExtra) {
            if (bonusSlot > 0) foreach (var power in PsionM4Expanded.Candidates(unit, bonusSlot))
                if (power.TryAbility(out var ability)) eligible.Add((power, bonusSlot, ability));
            footer.text = learnNotice ?? L($"Expanded Knowledge: {PsionM4Expanded.Choices(unit).Count}/{PsionM4Expanded.Slots(unit)}",
                $"扩展知识 {PsionM4Expanded.Choices(unit).Count}/{PsionM4Expanded.Slots(unit)}");
        } else foreach (var power in learning ? PsionLearning.Catalog : PsionLearning.AllPowers) {
            int slot = learning ? PsionLearning.LearningSlot(unit, pool, power, known) : 0;
            if ((learning ? slot > 0 : known.ContainsKey(power.Id)) && power.TryAbility(out var ability))
                eligible.Add((power, slot, ability));
        }
        var rows = eligible.OrderBy(row => row.Power.Rank).ToArray();
        if (learning && pending != null && !rows.Any(r => r.Power.Id == pending)) pending = null;
        if (variantsFor != null && !rows.Any(r => r.Power.Id == variantsFor)) variantsFor = null;
        string key = $"{learning}:{StudyExtra}:{bonusSlot}:{PsionM4Expanded.Slots(unit)}:{free}:{pending}:{variantsFor}:{openFeatsFor}:" + string.Join(",", rows.Select(row => row.Power.Id + row.Slot));
        key += $":Link:{hasClass}:{PsionKalashtarRace.IsKalashtar(unit)}:{pool.Implants}:{confirmImplant}:Merge:{PsionAzataMerge.Bonus(unit)}";
        if (!learning && rows.Any(x => x.Power.Id == PsionLevelOneChoices.Construct)) {
            var c = PsionAugmentMenu.Selection(unit, PsionLevelOneChoices.Construct);
            key += $":Astral:{constructMenuOpen}:{c.Extra}:{c.MenuOption}";
        }
        if (rowKey != key) {
            rowKey = key;
            DrawRows(rows, StudyExtra ? (bonusSlot > 0 ? 1 : 0) : free);
        }
        foreach (var apply in refreshRows) apply();
    }

    private string RankSectionLabel(int rank) => L($"Level {rank} Powers", rank switch {
        1 => "一环异能", 2 => "二环异能", 3 => "三环异能", 4 => "四环异能", 5 => "五环异能",
        6 => "六环异能", 7 => "七环异能", 8 => "八环异能", 9 => "九环异能", _ => $"{rank} 环异能"
    });

    private void DrawRows((PsionLearning.Power Power, int Slot, BlueprintAbility Ability)[] rows, int free) {
        var pageOwner = unit;
        var pagePool = pool;
        refreshRows.Clear();
        for (int i = content.childCount - 1; i >= 0; i--) {
            var child = content.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }

        float y = 8f;
        int merge = PsionAzataMerge.Bonus(pageOwner);
        if (merge > 0) {
            var row = PsionNativeSkin.Frame(content, "Merged Psionic Progression", 8, y, CardW, 34, PsionNativeSkin.CardAlt, PsionNativeSkin.CopperSoft);
            PsionNativeSkin.Plate(row, "Merge Accent", 1, 4, 3, 26, PsionNativeSkin.Gold);
            skin.Text(row, L($"Azata merge · MR {merge} adds +{merge} SML", $"灵使合书 · MR {merge} 为 SML +{merge}"),
                14, 0, CardW - 24, 34, 14, PsionNativeSkin.Gold, true, fullLine: true);
            y += 40f;
        }
        y += DrawPowerLink(y);
        y += DrawM4StudySwitcher(y);

        int lastRank = -1;
        int index = 0;
        foreach (var row in rows) {
            var power = row.Power;
            if (power.Rank != lastRank) {
                lastRank = power.Rank;
                y += skin.SectionBar(content, RankSectionLabel(lastRank), 8, y + 2f, CardW, PsionNativeSkin.Gold) + 4f;
            }

            bool even = (index++ & 1) == 0;
            var card = PsionNativeSkin.Frame(content, power.Id, 8, y, CardW, 60,
                even ? PsionNativeSkin.Card : PsionNativeSkin.CardAlt,
                pending == power.Id ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
            var accent = PsionNativeSkin.Plate(card, "Accent", 1, 6, 3, 48,
                learning ? PsionNativeSkin.Copper : PsionNativeSkin.Violet);

            PsionNativeSkin.IconSlot(card, row.Ability.Icon, 12, 9, 40, PsionNativeSkin.CopperSoft);
            skin.Text(card, power.Name, 62, 7, 382, 24, 16, PsionNativeSkin.White, true, fullLine: true);
            var baseLine = PsionLearning.BaseLine(power.Rank, power.Cost);
            var caption = skin.Text(card, baseLine, 62, 31, 382, 20, 13, PsionNativeSkin.Muted, fullLine: true);

            skin.Button(card, L("Details", "详情"), CardW - 180, 14, 68, 30, () => {
                if (OwnsCurrentPage(pageOwner)) Details(power, row.Ability);
            }, PsionNativeSkin.Deep, 13, PsionNativeSkin.CopperSoft);

            if (learning) {
                if (StudyExtra) caption.text += " · " + L("Expanded Knowledge", "扩展知识");
                else caption.text += L($" · Lv {PsionLearning.EarnedAt(row.Slot)} pick", $" · {PsionLearning.EarnedAt(row.Slot)} 级名额");
                skin.Button(card, L("Choose", "选择"), CardW - 104, 14, 92, 30, () => {
                    if (!OwnsCurrentPage(pageOwner)) return;
                    learnNotice = null;
                    pending = pending == power.Id ? null : power.Id;
                    Refresh();
                }, pending == power.Id ? PsionNativeSkin.Confirm : PsionNativeSkin.ButtonActive, 13,
                    pending == power.Id ? PsionNativeSkin.Gold : PsionNativeSkin.Copper);
            } else if (PsionL4Choices.HasPanel(power.Id)) {
                refreshRows.Add(() => caption.text = baseLine + " · " + (power.Cost + PsionAugmentMenu.Extra(unit, power.Id)) + " PP");
            } else if (power.Id == "energy-adaptation") {
                caption.text = baseLine + L(" · Swift variant: 11 PP", " · 迅捷版本：11 PP");
            } else if (UsesSecondRankOptions(power.Id)) {
                refreshRows.Add(() => UpdateSecondRankCost(power, caption, baseLine));
            } else if (power.Step > 0) {
                var minus = skin.Button(card, "−", CardW - 104, 14, 42, 30, () => { if (OwnsCurrentPage(pageOwner)) Adjust(power, -1); }, PsionNativeSkin.Deep, 16, PsionNativeSkin.Stroke);
                var plus = skin.Button(card, "+", CardW - 56, 14, 42, 30, () => { if (OwnsCurrentPage(pageOwner)) Adjust(power, 1); }, PsionNativeSkin.Deep, 16, PsionNativeSkin.Stroke);
                refreshRows.Add(() => {
                    int extra = PsionAugmentMenu.Extra(unit, power.Id);
                    UpdateRankOneCost(power, caption, baseLine, extra);
                    minus.interactable = PsionAugmentMenu.CanAdjust(unit, pool, power, -1);
                    plus.interactable = PsionAugmentMenu.CanAdjust(unit, pool, power, 1);
                });
            } else if (power.Id == PsionLevelOneChoices.Charm) {
                refreshRows.Add(() => UpdateRankOneCost(power, caption, baseLine, PsionAugmentMenu.Extra(unit, power.Id)));
            } else caption.text += L(" · No augment", " · 不可增幅");

            float subY = 58f;
            if (!learning && PsionLevelOneChoices.UsesMenu(power.Id)) subY += DrawRankOneOptions(card, power, subY);
            if (!learning && UsesSecondRankOptions(power.Id)) subY += DrawSecondRankOptions(card, power, subY);
            if (!learning && UsesThirdRankOptions(power.Id)) subY += DrawThirdRankOptions(card, power, subY);
            if (!learning && PsionL4Choices.HasPanel(power.Id)) subY += DrawL4Options(card, power, subY);
            if (!learning) subY += DrawM4Casting(card, power, subY);
            if (!learning) subY += DrawAugmentPreview(card, power, row.Ability, pageOwner, subY);
            if (variantsFor == power.Id) subY += DrawVariants(card, row.Ability, subY);
            if (learning && pending == power.Id) {
                var confirm = PsionNativeSkin.Frame(card, "Confirm Pick", 10, subY, InnerW, 40, PsionNativeSkin.Deep, PsionNativeSkin.Gold);
                skin.Text(confirm, L("Spend one known-power selection?", "花一个名额学习这项异能？"), 12, 0, InnerW - 196, 40, 14, PsionNativeSkin.Gold, true, fullLine: true);
                skin.Button(confirm, L("Cancel", "取消"), InnerW - 178, 5, 76, 30, () => { pending = null; Refresh(); }, PsionNativeSkin.Card, 13);
                skin.Button(confirm, L("Learn", "确认学习"), InnerW - 96, 5, 88, 30, () => {
                    if (!OwnsCurrentPage(pageOwner)) return;
                    bool granted = StudyExtra ? PsionM4Expanded.TryLearn(pageOwner, row.Slot, power.Id)
                        : PsionLearning.Learn(pageOwner, pagePool, power);
                    learnNotice = granted ? L($"Learned: {power.Name}", $"已学会：{power.Name}")
                        : L("Not learned. No selection was spent.", "未学会这项异能，未占用名额。");
                    pending = null;
                    Refresh();
                }, PsionNativeSkin.Confirm, 13, PsionNativeSkin.Gold);
                subY += 46f;
            }

            float cardH = subY + 4f;
            card.sizeDelta = new Vector2(CardW, cardH);
            accent.rectTransform.sizeDelta = new Vector2(3, cardH - 12);
            y += cardH + 8f;
        }

        if (rows.Length == 0) {
            var empty = PsionNativeSkin.Frame(content, "Empty Powers", 8, y + 6, CardW, 84, PsionNativeSkin.Card, PsionNativeSkin.CopperSoft);
            var msg = PsionClass.Level(unit) <= 0
                ? L("No manifesting class.", "当前角色没有显能职业。")
                : learning
                ? free == 0 ? L("No unspent selections at this level.", "当前等级的名额已用完。")
                    : L("No new powers meet your requirements. Unspent selections are kept.", "没有满足学习条件的新异能，未用的名额会保留。")
                : L("No known powers. Choose some under Learn.", "还没有已知异能，先到「学习异能」选择。");
            skin.Text(empty, msg, 18, 12, CardW - 36, 60, 15, PsionNativeSkin.Muted, fullLine: true);
            y += 98f;
        }

        content.sizeDelta = new Vector2(ScrollW, y + 4f);
        float maximum = Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height);
        content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y, 0, maximum));
    }

    private void Adjust(PsionLearning.Power power, int delta) {
        if (InPlay(Game.Instance)) PsionAugmentMenu.Adjust(unit, pool, power, delta);
        Refresh();
    }

    private static BlueprintAbility[] Variants(BlueprintAbility bp) =>
        bp.GetComponent<AbilityVariants>()?.Variants.ToArray() ?? Array.Empty<BlueprintAbility>();

    private void Details(PsionLearning.Power power, BlueprintAbility blueprint) {
        if (Variants(blueprint).Length == 0) { ShowDetails(blueprint); return; }
        variantsFor = variantsFor == power.Id ? null : power.Id;
        Refresh();
    }

    private float DrawVariants(Transform parent, BlueprintAbility ability, float y) {
        var items = new[] { ability }.Concat(Variants(ability)).ToArray();
        int cols = 5;
        float gap = 6f;
        float btnW = (InnerW - 16f - gap * (cols - 1)) / cols;
        float height = 10f + 34f * ((items.Length + cols - 1) / cols);
        var box = PsionNativeSkin.Frame(parent, "Variant Details", 10, y, InnerW, height, PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
        for (int i = 0; i < items.Length; i++) {
            var choice = items[i];
            string name = i == 0 ? L("Overview", "概览") : choice.Name.ToString();
            int delim = name.LastIndexOfAny(new[] { '·', '—' });
            if (delim >= 0) name = name.Substring(delim + 1).Trim();
            var captured = choice;
            skin.Button(box, name, 8 + (btnW + gap) * (i % cols), 6 + 34 * (i / cols), btnW, 28,
                () => ShowDetails(captured), PsionNativeSkin.Card, 13, PsionNativeSkin.CopperSoft);
        }
        return height + 6f;
    }

    private void ShowDetails(BlueprintAbility blueprint) {
        var data = unit?.Abilities.GetAbility(blueprint)?.Data;
        var template = data != null ? new TooltipTemplateAbility(data) : new TooltipTemplateAbility(blueprint);
        requestedDetail = template;
        try { TooltipHelper.ShowInfo(template, null); }
        finally { requestedDetail = null; }
    }
}

[HarmonyPatch(typeof(InGamePCView), "BindViewImplementation")]
internal static class PsionNativeViewBinding {
    private static void Postfix(InGamePCView __instance) => PsionHud.ViewBound(__instance);
}

[HarmonyPatch(typeof(TooltipContextVM), "HandleInfoRequest")]
internal static class PsionNativeDetailOpened {
    private static void Postfix(TooltipContextVM __instance, object __0) => PsionHud.DetailOpened(__instance, __0);
}

[HarmonyPatch(typeof(TooltipContextVM), "DisposeInfoWindow")]
internal static class PsionNativeDetailClosed {
    private static void Postfix(TooltipContextVM __instance) => PsionHud.DetailClosed(__instance);
}
