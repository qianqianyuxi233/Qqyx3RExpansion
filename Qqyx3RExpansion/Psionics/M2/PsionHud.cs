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
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud : MonoBehaviour {
    private const float Width = 586, Height = 482, BadgeW = 330, BadgeH = 42, Padding = 15;
    private const string PositionX = "Qqyx.Psion.Native.X", PositionY = "Qqyx.Psion.Native.Y";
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
    private RectTransform canvasRect, root, badge, panel, content, gauge;
    private TextMeshProUGUI title, counter, badgeLabel, footer;
    private Button openButton, augmentTab, learnTab, skinsTab;
    private ScrollRect scroll;
    private PsionNativeSkin skin;
    private UnitEntityData unit;
    private UnitPartPsionicPool pool;
    private bool expanded, learning;
    private string variantsFor, pending, rowKey, learnNotice;
    private bool constructMenuOpen;
    private float nextTick;
    private Vector2 normalized, panelPosition, dragPress, dragStart;
    private RectTransform dragWindow;
    private bool hasPanelPosition;
    private int badgeDragReleaseFrame = -1;
    private const string PanelX = "Qqyx.Psion.Native.PanelX", PanelY = "Qqyx.Psion.Native.PanelY";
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
        // Match the native inspection/action panel's *first actual selection*. Do not
        // search for a psion inside the selection or fall back to any other party member.
        var selected = game?.SelectionCharacter?.FirstSelectedUnit;
        return selected != null && selected.IsInGame && game.Player.PartyAndPets.Contains(selected)
            && (HasPsionLedger(selected) || selected.IsDirectlyControllable) ? selected : null;
    }

    private static bool HasPsionLedger(UnitEntityData owner) => owner != null
        && (PsionClass.Level(owner)>0 || PsionKalashtarRace.IsKalashtar(owner));

    private bool OwnsCurrentPage(UnitEntityData owner) => InPlay(Game.Instance)
        && ReferenceEquals(owner, unit) && ReferenceEquals(owner, SelectedLedgerUnit(Game.Instance));

    private void Update() {
        var game = Game.Instance;
        if (game == null || game.IsLoadingSave || game.CurrentlyLoadedArea == null) detailOwner = null;
        if (!InPlay(game) || detailOwner != null) {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            ClearCapture();
            return;
        }

        // Selection changes bypass the status polling interval. In particular, the
        // previous character's page shouldn't remain clickable during a handoff.
        var selected = SelectedLedgerUnit(game);
        if (!ReferenceEquals(selected, unit)) {
            ClearCapture();
            unit = selected;
            pool = HasPsionLedger(unit) ? unit.Parts.Ensure<UnitPartPsionicPool>() : null;
            pool?.Initialize();
            if (pool != null) PsionLearning.RefreshFacts(unit);
            confirmImplant=false;
            skinsPage=unit!=null && pool==null;
            skinNotice=null;
            learning = pool != null && PsionClass.Level(unit)>0 && pool.KnownFor(unit).Count == 0;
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
        // An in-game HUD may render under a CanvasGroup that suppresses hits or
        // behind a full-screen input catcher. Host these widgets on a separate
        // overlay, while still using the game's EventSystem and native details.
        if (canvasRect != null) Destroy(canvasRect.gameObject);
        var host = new GameObject("Psionic Ledger Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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
        root = PsionNativeSkin.Node(canvasRect, "Psionic Ledger");
        root.SetAsLastSibling();
        PsionNativeSkin.Fill(root);
        badge = PsionNativeSkin.Node(root, "Psionic Power Points");
        PsionNativeSkin.Paint(badge, PsionNativeSkin.Stroke, true);
        var inner = PsionNativeSkin.Plate(badge, "Dark Plate", 1, 1, BadgeW - 2, BadgeH - 2, PsionNativeSkin.Deep);
        PsionNativeSkin.Plate(inner.transform, "Charge Track", 35, 35, BadgeW - 81, 3, PsionNativeSkin.Stroke);
        gauge = (RectTransform)PsionNativeSkin.Plate(inner.transform, "Charge", 35, 35, 0, 3, PsionNativeSkin.Violet).transform;
        openButton = skin.Button(badge, "", 27, 4, BadgeW - 33, 32, () => {
            if (dragWindow != badge && badgeDragReleaseFrame != Time.frameCount) Toggle();
        }, PsionNativeSkin.Deep);
        AddDragTarget((RectTransform)openButton.transform, badge);
        badgeLabel = skin.Text(openButton.transform, "", 8, 0, BadgeW - 56, 30, 15, PsionNativeSkin.Gold, true);
        var grip = PsionNativeSkin.Box(badge, "Drag to Move", 4, 4, 23, 34);
        PsionNativeSkin.Paint(grip, PsionNativeSkin.ButtonBase, true);
        for (int i = 0; i < 3; i++)
            PsionNativeSkin.Plate(grip, "Grip Bar", 6, 11 + 5 * i, 11, 1, PsionNativeSkin.Muted);
        AddDragTarget(grip, badge);

        panel = PsionNativeSkin.Node(root, "Ledger Panel");
        PsionNativeSkin.Paint(panel, PsionNativeSkin.Stroke, true);
        PsionNativeSkin.Plate(panel, "Paper", 1, 1, Width - 2, Height - 2, PsionNativeSkin.Ink);
        PsionNativeSkin.Plate(panel, "Header Field", 1, 1, Width - 2, 91, PsionNativeSkin.Deep);
        PsionNativeSkin.Plate(panel, "Violet Edge", 2, 2, Width - 4, 2, PsionNativeSkin.Violet);
        PsionNativeSkin.Plate(panel, "Header Rule", 16, 49, Width - 32, 1, PsionNativeSkin.Stroke);
        var headerGrip = PsionNativeSkin.Box(panel, "Drag Ledger", 6, 5, Width - 55, 44);
        PsionNativeSkin.Paint(headerGrip, new Color(1f, 1f, 1f, .015f), true);
        AddDragTarget(headerGrip, panel);
        skin.Text(panel, L("PSIONIC LEDGER", "灵能典籍"), 17, 5, 184, 40, 20, PsionNativeSkin.Gold, fullLine: true);
        title = skin.Text(panel, "", 202, 10, 330, 30, 15, PsionNativeSkin.Muted, false, TextAlignmentOptions.MidlineRight);
        skin.Button(panel, "×", Width - 42, 12, 29, 27, Toggle, PsionNativeSkin.Card, 18);
        learnTab = skin.Button(panel, L("Learn", "学习异能"), 16, 58, 118, 25, () => Tab(true));
        augmentTab = skin.Button(panel, L("Augment", "异能增幅"), 141, 58, 118, 25, () => Tab(false));
        skinsTab = skin.Button(panel, L("Psionic Skins", "灵皮"), 266, 58, 104, 25, OpenSkinsPage);
        counter = skin.Text(panel, "", 389, 56, 179, 30, 14, PsionNativeSkin.Violet, true, TextAlignmentOptions.MidlineRight, fullLine:true);

        var scroller = PsionNativeSkin.Box(panel, "Power Catalog", 14, 103, Width - 28, Height - 153);
        PsionNativeSkin.Paint(scroller, PsionNativeSkin.Deep, true);
        scroller.gameObject.AddComponent<RectMask2D>();
        scroll = scroller.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 29;
        scroll.viewport = scroller;
        content = PsionNativeSkin.Box(scroller, "Rows", 0, 0, Width - 28, 0);
        scroll.content = content;
        var bar = PsionNativeSkin.Box(panel, "Scroll Rail", Width - 23, 107, 6, Height - 161);
        PsionNativeSkin.Paint(bar, PsionNativeSkin.Deep, true);
        var slide = bar.gameObject.AddComponent<Scrollbar>();
        var lane = PsionNativeSkin.Node(bar, "Sliding Area");
        PsionNativeSkin.Fill(lane);
        var handle = PsionNativeSkin.Node(lane, "Thumb");
        PsionNativeSkin.Fill(handle);
        slide.targetGraphic = PsionNativeSkin.Paint(handle, PsionNativeSkin.Stroke, true);
        slide.handleRect = handle;
        slide.direction = Scrollbar.Direction.BottomToTop;
        slide.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = slide;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        PsionNativeSkin.Plate(panel, "Footer Rule", 16, Height - 42, Width - 32, 1, PsionNativeSkin.Stroke);
        footer = skin.Text(panel, "", 18, Height - 37, Width - 36, 25, 13, PsionNativeSkin.Muted);
        panel.gameObject.SetActive(expanded);
        ResetRows(false);
        Layout();
    }

    private float Scale => Mathf.Clamp(Mathf.Min((root.rect.width - Padding * 2) / Width,
        (root.rect.height - BadgeH - 2 * Padding) / (Height + 12)), .35f, 1f);

    private void Layout() {
        float scale = Scale;
        float w = root.rect.width, h = root.rect.height;
        float left = Padding + (w - BadgeW * scale - Padding * 2) * Mathf.Clamp01(normalized.x);
        float top = Padding + (h - BadgeH * scale - Padding * 2) * Mathf.Clamp01(normalized.y);
        float below = top + BadgeH * scale + 6;
        float popY = below + Height * scale + Padding <= h ? below : top - 6 - Height * scale;
        float popX = left + (BadgeW - Width) * scale / 2;
        if (hasPanelPosition) {
            popX = Padding + Mathf.Max(0, w - Width * scale - 2 * Padding) * Mathf.Clamp01(panelPosition.x);
            popY = Padding + Mathf.Max(0, h - Height * scale - 2 * Padding) * Mathf.Clamp01(panelPosition.y);
        }
        PsionNativeSkin.At(badge, left, top, BadgeW, BadgeH);
        PsionNativeSkin.At(panel, Mathf.Clamp(popX, Padding, Mathf.Max(Padding, w - Width * scale - Padding)),
            Mathf.Clamp(popY, Padding, Mathf.Max(Padding, h - Height * scale - Padding)), Width, Height);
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
        float travelY = Mathf.Max(1, rect.height - (movingPanel ? Height : BadgeH) * s - 2 * Padding);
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
        skinsPage=false; skinNotice=null;
        learning = learn;
        ResetRows(true);
        Refresh();
    }
    private void ResetRows(bool resetScroll) {
        pending = variantsFor = rowKey = learnNotice = openFeatsFor = null;
        studyExpandedKnowledge=false;
        constructMenuOpen = false;
        if (scroll != null && resetScroll) { scroll.StopMovement(); content.anchoredPosition = Vector2.zero; }
    }

    private void Refresh() {
        if (unit == null || root == null) return;
        Layout();
        if (pool == null) {
            badgeLabel.text = L("Psionic Skins", "灵皮");
            gauge.sizeDelta = new Vector2(0,3);
            if(expanded) RefreshSkinPage();
            return;
        }
        var known = pool.KnownFor(unit);
        int sml = PsionClass.EffectiveManifestingLevel(unit);
        int ml = PsionClass.ManifestingLevel(unit, sml);
        int capacity = PsionClass.KnownCapacity(sml);
        int normalKnown=PsionLearning.NormalKnownCount(unit,pool);
        int free=Math.Max(0,capacity-normalKnown);
        int bonusSlot=StudyExtra?NextExpandedSlot(unit):0;
        int available = pool.Available, maximum = pool.Maximum;
        badgeLabel.text = $"PP {available}/{maximum}  ·  SML {sml}  ·  ML {ml}";
        gauge.sizeDelta = new Vector2(maximum > 0 ? (BadgeW - 81) * Mathf.Clamp01((float)available / maximum) : 0, 3);
        if (!expanded) return;
        if (skinsPage) { RefreshSkinPage(); return; }
        UpdateSkinTabs(false);

        title.text = unit.CharacterName.ToString();
        bool hasClass=PsionClass.Level(unit)>0;
        if(!hasClass)learning=false;
        learnTab.interactable=augmentTab.interactable=hasClass;
        counter.text = L($"Known {normalKnown}/{capacity}  ·  Max rank {PsionClass.MaximumLevel(sml)}",
            $"已知 {normalKnown}/{capacity}   ·   最高 {PsionClass.MaximumLevel(sml)} 环");
        ((Image)learnTab.targetGraphic).color = learning ? PsionNativeSkin.ButtonActive : PsionNativeSkin.ButtonBase;
        ((Image)augmentTab.targetGraphic).color = learning ? PsionNativeSkin.ButtonBase : PsionNativeSkin.ButtonActive;
        footer.text = learning
            ? learnNotice ?? L($"Unspent selections: {free}   ·   Details never spends a pick", $"剩余名额 {free}   ·   查看详情不消耗名额")
            : L("Set augmentation before choosing a target", "先分配增幅，再选择显能目标");

        if(!hasClass)footer.text=L("Natural Psionics gives PP but does not grant powers.","天赋灵能提供 PP，不会自动习得异能。");

        var eligible = new List<(PsionLearning.Power Power, int Slot, BlueprintAbility Ability)>();
        if(StudyExtra) {
            if(bonusSlot>0)foreach(var power in PsionM4Expanded.Candidates(unit,bonusSlot))
                if(power.TryAbility(out var ability))eligible.Add((power,bonusSlot,ability));
            footer.text=learnNotice??L($"Expanded Knowledge: {PsionM4Expanded.Choices(unit).Count}/{PsionM4Expanded.Slots(unit)}",
                $"扩展知识 {PsionM4Expanded.Choices(unit).Count}/{PsionM4Expanded.Slots(unit)}");
        } else foreach (var power in PsionLearning.Catalog) {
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
            DrawRows(rows, StudyExtra?(bonusSlot>0?1:0):free);
        }
        foreach (var apply in refreshRows) apply();
    }

    private void DrawRows((PsionLearning.Power Power, int Slot, BlueprintAbility Ability)[] rows, int free) {
        var pageOwner = unit;
        var pagePool = pool;
        refreshRows.Clear();
        for (int i = content.childCount - 1; i >= 0; i--) {
            var child = content.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }
        float y = 4;
        int merge=PsionAzataMerge.Bonus(pageOwner);
        if(merge>0) {
            var row=PsionNativeSkin.Box(content,"Merged Psionic Progression",4,y,Width-45,34);
            PsionNativeSkin.Paint(row,PsionNativeSkin.CardAlt);
            skin.Text(row,L($"Azata merge  ·  MR {merge} adds +{merge} SML",$"灵使合书  ·  MR {merge} 为 SML +{merge}"),
                10,1,515,31,14,PsionNativeSkin.Gold,fullLine:true);
            y+=39;
        }
        y+=DrawPowerLink(y);
        y+=DrawM4StudySwitcher(y);
        int index = 0;
        foreach (var row in rows) {
            var power = row.Power;
            var box = PsionNativeSkin.Box(content, power.Id, 4, y, Width - 45, 51);
            PsionNativeSkin.Paint(box, (index++ & 1) == 0 ? PsionNativeSkin.Card : PsionNativeSkin.CardAlt);
            var symbol = PsionNativeSkin.Plate(box, "Power Icon", 7, 7, 36, 36, Color.white);
            symbol.sprite = row.Ability.Icon;
            symbol.preserveAspect = true;
            if (symbol.sprite == null) symbol.color = PsionNativeSkin.Deep;
            skin.Text(box, power.Name, 54, 0, 331, 28, 16, PsionNativeSkin.White, fullLine: true);
            var baseLine = PsionLearning.BaseLine(power.Rank, power.Cost);
            var caption = skin.Text(box, baseLine, 54, 26, 330, 20, 13, PsionNativeSkin.Muted);
            skin.Button(box, L("Details", "详情"), 394, 10, 55, 30, () => { if (OwnsCurrentPage(pageOwner)) Details(power, row.Ability); });
            if (learning) {
                if(StudyExtra)caption.text+=" · "+L("Expanded Knowledge","扩展知识");
                else caption.text += L($"  ·  Lv {PsionLearning.EarnedAt(row.Slot)} pick", $"  ·  {PsionLearning.EarnedAt(row.Slot)} 级名额");
                skin.Button(box, L("Choose", "选择"), 457, 10, 75, 30, () => {
                    if (!OwnsCurrentPage(pageOwner)) return;
                    learnNotice = null;
                    pending = pending == power.Id ? null : power.Id;
                    Refresh();
                }, PsionNativeSkin.ButtonActive);
            } else if (PsionL4Choices.HasPanel(power.Id)) {
                refreshRows.Add(()=>caption.text=baseLine+"  ·  "+(power.Cost+PsionAugmentMenu.Extra(unit,power.Id))+" PP");
            } else if (power.Id=="energy-adaptation") {
                caption.text=baseLine+L("  ·  Swift variant: 11 PP","  ·  迅捷版本：11 PP");
            } else if (UsesSecondRankOptions(power.Id)) {
                refreshRows.Add(() => UpdateSecondRankCost(power, caption, baseLine));
            } else if (power.Step > 0) {
                var minus = skin.Button(box, "−", 457, 10, 34, 30, () => { if (OwnsCurrentPage(pageOwner)) Adjust(power, -1); });
                var plus = skin.Button(box, "+", 498, 10, 34, 30, () => { if (OwnsCurrentPage(pageOwner)) Adjust(power, 1); });
                refreshRows.Add(() => {
                    int extra = PsionAugmentMenu.Extra(unit, power.Id);
                    UpdateRankOneCost(power, caption, baseLine, extra);
                    minus.interactable = PsionAugmentMenu.CanAdjust(unit, pool, power, -1);
                    plus.interactable = PsionAugmentMenu.CanAdjust(unit, pool, power, 1);
                });
            } else if (power.Id == PsionLevelOneChoices.Charm) {
                refreshRows.Add(() => UpdateRankOneCost(power, caption, baseLine, PsionAugmentMenu.Extra(unit, power.Id)));
            } else caption.text += L("  ·  No augment", "  ·  不可增幅");
            y += 55;
            if (!learning && PsionLevelOneChoices.UsesMenu(power.Id)) y += DrawRankOneOptions(power, y);
            if (!learning && UsesSecondRankOptions(power.Id)) y += DrawSecondRankOptions(power, y);
            if (!learning && UsesThirdRankOptions(power.Id)) y += DrawThirdRankOptions(power, y);
            if (!learning && PsionL4Choices.HasPanel(power.Id)) y += DrawL4Options(power,y);

            if (!learning) y+=DrawM4Casting(power,y);
            if (!learning) y+=DrawAugmentPreview(power,row.Ability,pageOwner,y);
            if (variantsFor == power.Id) y += DrawVariants(row.Ability, y);
            if (learning && pending == power.Id) {
                var confirm = PsionNativeSkin.Box(content, "Confirm Pick", 4, y, Width - 45, 40);
                PsionNativeSkin.Paint(confirm, PsionNativeSkin.ButtonBase);
                skin.Text(confirm, L("Spend one known-power selection?", "花一个名额学习这项异能？"), 10, 0, 330, 40, 15, PsionNativeSkin.Gold);
                skin.Button(confirm, L("Cancel", "取消"), 364, 5, 70, 29, () => { pending = null; Refresh(); });
                skin.Button(confirm, L("Learn", "确认学习"), 442, 5, 90, 29, () => {
                    if (!OwnsCurrentPage(pageOwner)) return;
                    bool granted = StudyExtra?PsionM4Expanded.TryLearn(pageOwner,row.Slot,power.Id):
                        PsionLearning.Learn(pageOwner, pagePool, power);
                    learnNotice = granted ? L($"Learned: {power.Name}", $"已学会：{power.Name}")
                        : L("Not learned. No selection was spent.", "未学会这项异能，未占用名额。");
                    pending = null;
                    Refresh();
                }, PsionNativeSkin.Confirm);
                y += 44;
            }
        }
        if (rows.Length == 0) {
            var msg = PsionClass.Level(unit)<=0
                ? L("No manifesting class.", "当前角色没有显能职业。")
                : learning
                ? free == 0 ? L("No unspent selections at this level.", "当前等级的名额已用完。")
                    : L("No new powers meet your requirements. Unspent selections are kept.", "没有满足学习条件的新异能，未用的名额会保留。")
                : L("No known powers. Choose some under Learn.", "还没有已知异能，先到「学习异能」选择。");
            skin.Text(content, msg, 16, y+8, Width - 61, 35, 16, PsionNativeSkin.Muted);
            y += 51;
        }
        content.sizeDelta = new Vector2(Width - 28, y + 2);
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

    private float DrawVariants(BlueprintAbility ability, float y) {
        var items = new[] { ability }.Concat(Variants(ability)).ToArray();
        int index = 0;
        float height = 6 + 36 * ((items.Length + 4) / 5);
        var box = PsionNativeSkin.Box(content, "Variant Details", 4, y, Width - 45, height);
        PsionNativeSkin.Paint(box, PsionNativeSkin.ButtonBase);
        for (int i = 0; i < items.Length; i++) {
            var choice = items[i];
            // Variants share the parent name, with an elemental suffix.
            string name = i == 0 ? L("Overview", "概览") : choice.Name.ToString();
            int delim = name.LastIndexOfAny(new[] { '·', '—' });
            if (delim >= 0) name = name.Substring(delim + 1).Trim();
            var captured = choice;
            skin.Button(box, name, 8 + 104 * (index % 5), 6 + 36 * (index / 5), 97, 30, () => ShowDetails(captured),
                PsionNativeSkin.Card, 14);
            index++;
        }
        return height + 4;
    }

    private void ShowDetails(BlueprintAbility blueprint) {
        // No synthetic ability and no fact changes when previewing an unlearned power.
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
