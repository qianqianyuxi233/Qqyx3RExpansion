#if QQYX_3R_112
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Clicks;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.MVVM._PCView.InGame;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.View;
using Qqyx3RExpansion.Psionics;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Reactions;

internal sealed class ReactionHud : MonoBehaviour {
    private static ReactionHud instance;
    private RectTransform canvasRoot, panel, veil, pointer;
    private CanvasGroup presentation;
    private const string PromptX = "Qqyx.Reaction.PromptX", PromptY = "Qqyx.Reaction.PromptY";
    private Vector2 promptPosition, dragOrigin, dragPointer;
    private Vector2 designSize, fittedCanvas;
    private bool dragging;
    private int dragReleasedFrame = -1;
    private RectTransform settingsHost, settingsBody, settingsContent;
    private PsionWheelScrollRect settingsScroll;
    private float savedSettingsScroll;
    private PsionNativeSkin skin, settingsSkin;
    private InGamePCView view;
    private UnitEntityData selected;
    private bool settingsVisible, choosing, modalDirty = true, settingsDirty = true;
    private int modalPage, settingsPage, promptFrame;
    private float nextRoster;
    private AbilityData[] promptOptions = Array.Empty<AbilityData>(), plannedOptions = Array.Empty<AbilityData>();
    private ReactionOption[] known = Array.Empty<ReactionOption>();
    private string planningKey;
    private ReactionRuntime.Window shown;
    private ReactionRuntime.Offer offer;
    private ReactionRuntime.Stage stage;
    private string error;
    private static string L(string en, string zh) => ReactionSpells.L(en, zh);

    internal static void Attach(InGamePCView host) {
        if (!host || instance != null && instance.view == host) return;
        if (instance != null) Destroy(instance.gameObject);
        var obj = new GameObject("3R Reaction Prompt", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        instance = obj.AddComponent<ReactionHud>();
        instance.Build(host);
    }

    internal static bool HasExecutionWindow => ReactionRuntime.Current != null;

    internal static void SetSettingsPage(RectTransform host, PsionNativeSkin look, UnitEntityData actor, bool visible) {
        var hud = instance;
        if (hud == null) return;
        if (hud.settingsHost == host && hud.selected == actor && hud.settingsVisible == visible) return;
        if (hud.settingsHost != host || hud.selected != actor) {
            hud.known = Array.Empty<ReactionOption>();
            hud.choosing = false;
            hud.planningKey = null;
            hud.settingsPage = 0;
            hud.savedSettingsScroll = 0f;
        }
        hud.settingsHost = host;
        hud.settingsSkin = look;
        hud.selected = actor;
        hud.settingsVisible = visible;
        hud.nextRoster = 0;
        hud.settingsDirty = true;
    }

    private void Build(InGamePCView host) {
        view = host;
        canvasRoot = (RectTransform)transform;
        presentation = gameObject.AddComponent<CanvasGroup>();
        IndependentUiPreferences.ApplyOpacity(presentation);
        promptPosition = new Vector2(PlayerPrefs.GetFloat(PromptX, .5f), PlayerPrefs.GetFloat(PromptY, .08f));
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32020;
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        var fonts = host.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).Where(f => f != null).Distinct().ToArray();
        var font = L("en", "zh") == "zh" ? fonts.FirstOrDefault(f => f.HasCharacter('反', true)) : fonts.FirstOrDefault();
        skin = new PsionNativeSkin(font ?? fonts.FirstOrDefault() ?? TMP_Settings.defaultFontAsset);
        pointer = PsionNativeSkin.Node(canvasRoot, "Reaction Cursor");
        pointer.sizeDelta = new Vector2(30, 30);
        pointer.pivot = new Vector2(0, 1);
        pointer.gameObject.AddComponent<PsionHudCursor>().raycastTarget = false;
        pointer.gameObject.SetActive(false);
    }

    private static bool Hit(RectTransform r) => r != null && r.gameObject.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint(r, Input.mousePosition);

    internal static bool CanPrompt => IndependentUiPreferences.Visible && CanContinue;

    internal static bool CanContinue => instance != null && instance.isActiveAndEnabled && instance.view != null &&
        instance.view.gameObject.activeInHierarchy && Game.Instance?.IsControllerMouse == true && EventSystem.current != null;

    // The prompt owns all clicks, but a player-controlled reaction must leave the
    // existing action bar, battlefield, camera and movement pointer in charge.
    private static bool Blocks() {
        if (instance == null || !instance.isActiveAndEnabled || ReactionRuntime.Current is not { } w) return false;
        if (w.Stage is ReactionRuntime.Stage.Control or ReactionRuntime.Stage.Running)
            return Hit(instance.panel) || instance.dragging || instance.dragReleasedFrame == Time.frameCount
                || instance.shown != w || instance.stage != w.Stage
                || Time.frameCount <= instance.promptFrame + 1;
        return true;
    }

    private static void Drop(ref RectTransform node) {
        if (node == null) return;
        node.gameObject.SetActive(false);
        Destroy(node.gameObject);
        node = null;
    }

    private void OnDestroy() {
        Drop(ref settingsBody);
        if (instance == this) { instance = null; ReactionRuntime.Skip(); }
    }

    private void Update() {
        if (!view) { Destroy(gameObject); return; }
        IndependentUiPreferences.ApplyOpacity(presentation);
        // Decline only offers that have not started. Committed casts/controlled actions
        // keep their visible controls and finish normally, rather than freezing combat.
        if (!IndependentUiPreferences.Visible && ReactionRuntime.Current is { } pending &&
            ShouldDeclineHiddenPrompt(pending.Stage))
            ReactionRuntime.Skip();
        ReactionRuntime.Tick();
        if (settingsVisible && settingsHost != null && settingsHost.gameObject.activeInHierarchy &&
            ReactionRuntime.Current == null && Time.unscaledTime >= nextRoster) {
            nextRoster = Time.unscaledTime + .35f;
            var roster = ReactionRuntime.Available(selected);
            if (!known.Select(o => (o.Key, o.Armed)).SequenceEqual(roster.Select(o => (o.Key, o.Armed)))) {
                settingsDirty = true;
                if (choosing && roster.All(o => o.Key != planningKey)) {
                    choosing = false; planningKey = null; settingsPage = 0;
                }
            }
            known = roster;
        }
        if (settingsDirty) {
            settingsDirty = false;
            if (settingsContent != null) savedSettingsScroll = settingsContent.anchoredPosition.y;
            settingsContent = null;
            settingsScroll = null;
            Drop(ref settingsBody);
            if (settingsVisible && settingsHost != null && settingsSkin != null)
                DrawSettings(PsionNativeSkin.Box(settingsHost, "Reaction Settings", 0, 0, PsionHud.Width, PsionHud.Height));
        }

        bool active = view.gameObject.activeInHierarchy && ReactionSpells.Ready;
        var w = active ? ReactionRuntime.Current : null;
        if (shown != w || w != null && (stage != w.Stage || offer != w.Selected || error != w.Error)) {
            if (shown != w || stage != w.Stage || offer != w.Selected) {
                promptFrame = Time.frameCount;
                modalPage = 0;
                promptOptions = w?.Stage == ReactionRuntime.Stage.Pick
                    ? ReactionRuntime.Standard(w.Selected.Reactor) : Array.Empty<AbilityData>();
            }
            shown = w;
            if (w != null) { stage = w.Stage; offer = w.Selected; error = w.Error; }
            modalDirty = true;
        }
        if (modalDirty) { modalDirty = false; Rebuild(w); }
        if (panel != null && fittedCanvas != canvasRoot.rect.size) PlacePrompt();
        if (w != null && Time.frameCount > promptFrame + 1 && w.Stage != ReactionRuntime.Stage.Running) {
            if (Input.GetKeyDown(KeyCode.Escape)) ReactionRuntime.Skip();
            else if (w.Stage == ReactionRuntime.Stage.Aim && Input.GetMouseButtonUp(0) && !Hit(panel)
                && !dragging && dragReleasedFrame != Time.frameCount) MapTarget();
        }

        bool showPointer = !Cursor.visible && Cursor.lockState != CursorLockMode.Locked &&
            Game.Instance?.IsControllerMouse == true && Blocks();
        pointer.gameObject.SetActive(showPointer);
        if (showPointer && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRoot, Input.mousePosition, null, out var p)) {
            pointer.localPosition = p;
            pointer.SetAsLastSibling();
        }
    }

    internal static bool ShouldDeclineHiddenPrompt(ReactionRuntime.Stage stage) =>
        stage is ReactionRuntime.Stage.Prompt or ReactionRuntime.Stage.Pick or ReactionRuntime.Stage.Aim;

    private void MapTarget() {
        var controller = Game.Instance.DefaultPointerController;
        if (controller == null) return;
        controller.SelectClickObject(Input.mousePosition, out var hit, out var point, out var handler);
        var active = ReactionRuntime.Current;
        if (active?.Selected?.Source.Rules.GroundTargetOnly == true) {
            if (hit == null || !PointerController.IsGround(hit)) return;
            ReactionRuntime.SelectTarget(null, point);
            return;
        }
        if (hit == null || handler == null) return;
        var unit = hit.GetComponentInParent<UnitEntityView>()?.Data;
        ReactionRuntime.SelectTarget(unit, unit?.Position ?? point);
    }

    private static string BudgetLabel(ReactionActionBudget budget) => budget switch {
        ReactionActionBudget.Move => L("ONE MOVE", "一次移动"),
        ReactionActionBudget.Standard => L("ONE STANDARD ACTION", "一次标准动作"),
        _ => L("DIRECT CAST", "直接施放")
    };

    private static (Color Fill, Color Border, Color Text) BudgetColors(string badge, ReactionActionBudget budget, bool freeCounter, bool immediate) {
        if (freeCounter) return (PsionNativeSkin.EmeraldDeep, PsionNativeSkin.Emerald, PsionNativeSkin.White);
        if (immediate) return (PsionNativeSkin.AmberDeep, PsionNativeSkin.Amber, PsionNativeSkin.Gold);
        return budget switch {
            ReactionActionBudget.Move => (PsionNativeSkin.AzureDeep, PsionNativeSkin.Azure, PsionNativeSkin.White),
            ReactionActionBudget.Standard => (PsionNativeSkin.VioletDeep, PsionNativeSkin.Violet, PsionNativeSkin.White),
            _ => (PsionNativeSkin.Deep, PsionNativeSkin.Copper, PsionNativeSkin.Gold),
        };
    }

    private void Rebuild(ReactionRuntime.Window w) {
        Drop(ref panel);
        Drop(ref veil);
        dragging = false;
        if (w == null) return;

        if (w.Stage == ReactionRuntime.Stage.Control || w.Stage == ReactionRuntime.Stage.Running) {
            bool running = w.Stage == ReactionRuntime.Stage.Running;
            var counters = running ? Array.Empty<AbilityData>() : ReactionRuntime.CelerityCounters(w);
            const int counterPageSize = 3;
            modalPage = Math.Min(modalPage, Math.Max(0, (counters.Length - 1) / counterPageSize));
            var counterRows = counters.Skip(modalPage * counterPageSize).Take(counterPageSize).ToArray();
            int panelW = running ? 486 : 566;
            int panelH = running ? 76 : (counterRows.Length == 0 ? 86 : 94 + counterRows.Length * 38 + (counters.Length > counterPageSize ? 36 : 0));

            string subtitle = running ? L("The enemy resumes afterward.", "结算后继续原行动。") :
                w.Selected.Source.Budget == ReactionActionBudget.Move
                   ? L("Click reachable ground. No other action is granted.", "点击可达的地面。这次反应只给移动动作。")
                   : counters.Length > 0 && w.Original is UnitUseAbility pending
                     ? L("Counter: ", "反制目标：") + pending.Executor.CharacterName + " · " + pending.Ability.Name
                     : L("Use the action bar for an available standard action.", "仍可从动作栏使用可用的标准动作。");
            var h = Header(running ? L("Resolving reaction", "反应执行中")
                : L("Reaction turn", "反应回合") + " · " + w.Selected.Reactor.CharacterName,
                w.Error ?? subtitle, panelW, panelH, compact: true, isError: w.Error != null);
            if (!running) {
                var budgetTxt = BudgetLabel(w.Selected.Source.Budget);
                var bc = BudgetColors(budgetTxt, w.Selected.Source.Budget, false, false);
                skin.PillBadge(h, budgetTxt, panelW - 260, 10, 134, 24, bc.Fill, bc.Border, bc.Text, 11);
                skin.Button(h, L("End reaction", "结束反应"), panelW - 118, 8, 106, 28,
                    ReactionRuntime.Skip, PsionNativeSkin.Card, 13, PsionNativeSkin.CopperSoft);
            }
            for (int i = 0; i < counterRows.Length; i++) {
                var a = counterRows[i];
                var name = a.ConvertedFrom?.Name ?? a.Name;
                string book = a.Spellbook?.Blueprint?.DisplayName;
                int rowY = 82 + i * 38;
                skin.Button(h, "", 14, rowY, panelW - 28, 32,
                    () => ReactionRuntime.QueueCelerityCounter(w, a), PsionNativeSkin.Card, 13, PsionNativeSkin.Copper);
                PsionNativeSkin.IconSlot(h, a.Icon, 20, rowY + 4, 24, PsionNativeSkin.CopperSoft);
                skin.Text(h, L("Counter with ", "使用「") + name + L("", "」反制"), 52, rowY, panelW - 230, 32, 13, PsionNativeSkin.White, true, fullLine: true);
                if (!string.IsNullOrEmpty(book)) {
                    skin.PillBadge(h, book, panelW - 172, rowY + 5, 146, 22, PsionNativeSkin.Deep, PsionNativeSkin.Stroke, PsionNativeSkin.Gold, 11);
                }
            }
            if (counters.Length > counterPageSize) Pager(skin, h, counters.Length, counterPageSize, 84 + counterRows.Length * 38, true);
            return;
        }

        if (w.Stage == ReactionRuntime.Stage.Aim) {
            bool ground = w.Selected?.Source.Rules.GroundTargetOnly == true;
            var h = Header(ground ? L("Choose a destination", "选择落点") : L("Choose a reaction target", "选择反应目标"),
                w.Error ?? w.Selected?.Source.Rules.TargetingText?.ToString() ??
                L("Click a legal target in range.", "在地图上点击范围内的目标。"), 560, 88, compact: true, isError: w.Error != null);
            skin.Button(h, L("End reaction", "结束反应"), 442, 8, 106, 28,
                ReactionRuntime.Skip, PsionNativeSkin.Card, 13, PsionNativeSkin.CopperSoft);
            return;
        }

        if (w.Stage == ReactionRuntime.Stage.Pick) {
            var h = Header(L("Take one standard action", "执行一次标准动作"), w.Selected.Reactor.CharacterName, 600, 444);
            DrawChoices(skin, h, promptOptions, modalPage, a => ReactionRuntime.Aim(a),
                ReactionRuntime.MayAttack(w.Selected.Reactor) ? ReactionRuntime.AimAttack : null, true, 600, 444);
            skin.Button(h, L("End reaction", "结束反应"), 430, 398, 150, 32, ReactionRuntime.Skip, PsionNativeSkin.Confirm, 14, PsionNativeSkin.Gold);
            return;
        }

        const int count = 5;
        int rows = Math.Min(count, w.Offers.Count);
        var heading = w.Original is UnitAttack ? L("Enemy attack pending", "敌人的攻击尚未开始") :
            L("Enemy ability pending", "敌人的能力即将发动");
        if (w.Original is UnitUseAbility spell && w.Offers.Any(o => o.FreeCounter ||
            PsionL10LegendaryDispel.IsCounter(o.Source.Ability) || ReactionSpellBattleRing.IsCounter(o.Source.Ability)))
            heading = spell.Ability.Name;

        const int promptW = 624;
        int promptH = 140 + rows * 58;
        var prompt = Header(L("Reaction opportunity", "反应机会"),
            w.Error ?? (w.Original.Executor.CharacterName + "  ·  " + heading), promptW, promptH, isError: w.Error != null);
        var pageOffers = w.Offers.Skip(modalPage * count).Take(count).ToArray();
        for (int i = 0; i < pageOffers.Length; i++) {
            var item = pageOffers[i];
            int y = 84 + i * 58;
            bool immediate = PsionL10LegendaryDispel.IsCounter(item.Source.Ability) || ReactionSpellBattleRing.IsCounter(item.Source.Ability);
            bool free = item.FreeCounter || item.LegendaryFree;
            var budget = free ? L("FREE ACTION", "自由动作")
                : immediate ? L("IMMEDIATE", "直觉动作")
                : BudgetLabel(item.Source.Budget);
            var bc = BudgetColors(budget, item.Source.Budget, free, immediate);

            skin.Button(prompt, "", 16, y, promptW - 32, 50, () => ReactionRuntime.Accept(item),
                PsionNativeSkin.Card, 15, free ? PsionNativeSkin.Emerald : PsionNativeSkin.CopperSoft);
            DrawIcon(prompt, item.Source, 24, y + 6, 38);
            skin.Text(prompt, ReactionRuntime.CounterOfferName(item), 72, y + 5, promptW - 242, 22, 15,
                PsionNativeSkin.White, true, fullLine: true);

            string costNote = free ? L("No action cost", "不消耗动作")
                : item.Source.Armed ? L("Readied release", "已预备释放")
                : item.Source.Rules.UsesSwiftDebt ? L("Uses next swift", "占用下轮迅捷")
                : L("No swift debt", "不欠迅捷");
            skin.Text(prompt, item.Reactor.CharacterName + " · " + costNote, 72, y + 27, promptW - 242, 18, 12,
                PsionNativeSkin.Muted, fullLine: true);

            skin.PillBadge(prompt, budget, promptW - 166, y + 12, 138, 26, bc.Fill, bc.Border, bc.Text, 12);
        }

        int footerY = 92 + rows * 58;
        PsionNativeSkin.Plate(prompt, "Footer Rule", 16, footerY - 7, promptW - 32, 1, PsionNativeSkin.Stroke);
        if (w.Offers.Count > count) Pager(skin, prompt, w.Offers.Count, count, footerY, true);
        else skin.Text(prompt, L("ESC / Pass", "ESC / 不反应"), 20, footerY, 200, 32, 12, PsionNativeSkin.Muted);
        skin.Button(prompt, L("Pass · no cost", "不反应 · 不消耗"), promptW - 186, footerY, 170, 32,
            ReactionRuntime.Skip, PsionNativeSkin.Obsidian, 14, PsionNativeSkin.Copper);
    }

    private void DrawSettings(RectTransform x) {
        settingsBody = x;
        var look = settingsSkin;
        float w = PsionHud.Width, h = PsionHud.Height;
        PsionNativeSkin.Plate(x, "Paper", 2, 0, w - 4, h - 2, PsionNativeSkin.Ink);
        PsionNativeSkin.Plate(x, "Page Field", 2, 0, w - 4, 52, PsionNativeSkin.Deep);
        PsionNativeSkin.Plate(x, "Page Rule", 14, 51, w - 28, 1, PsionNativeSkin.Stroke);

        var p = selected != null ? ReactionRuntime.For(selected) : null;
        var planned = choosing ? known.FirstOrDefault(o => o.Key == planningKey) : null;
        string heading = planned != null ? L("Plan a standard action", "预备标准动作") : L("Reaction triggers", "反应触发条件");
        look.Text(x, heading, 18, 6, 260, 24, 17, PsionNativeSkin.Gold, true, fullLine: true);
        look.Text(x, planned?.Title ?? L("Choose when to be prompted, or turn off a fixed reaction.", "按能力设置触发条件；固定触发的反应也可以一键关闭。"),
            18, 28, w - 190, 20, 12, PsionNativeSkin.Muted, fullLine: true);
        look.PillBadge(x, L($"{known.Length} ready · TBM", $"可用 {known.Length} 项 · 回合制"),
            w - 166, 13, 150, 24, PsionNativeSkin.Obsidian, PsionNativeSkin.Stroke, PsionNativeSkin.Violet, 12);

        if (planned != null) {
            var s = p.For(planned.Key);
            DrawChoices(look, x, plannedOptions, settingsPage, a => {
                s.PlanAttack = false; s.Planned = a; EndPlanning();
            }, ReactionRuntime.MayAttack(selected) ? () => {
                s.PlanAttack = true; s.Planned = null; EndPlanning();
            } : null, false, (int)w, (int)h, topOffset: 62);
            look.Button(x, L("Back", "返回"), w - 168, h - 46, 150, 32, EndPlanning, PsionNativeSkin.Card, 14, PsionNativeSkin.CopperSoft);
            return;
        }

        if (p == null || known.Length == 0) {
            var empty = PsionNativeSkin.Frame(x, "Empty State", 18, 74, w - 36, 110, PsionNativeSkin.Card, PsionNativeSkin.CopperSoft);
            PsionNativeSkin.Plate(empty, "Empty Accent", 1, 10, 3, 90, PsionNativeSkin.Copper);
            look.Text(empty, L("No usable reactions", "当前角色没有可用反应"), 18, 18, w - 76, 30, 18, PsionNativeSkin.White, true, fullLine: true);
            look.Text(empty, L("Only ready abilities and available spell slots or PP appear here.",
                "学会并准备好相关法术、佩戴可用物品或拥有足够灵能点后，对应反应才会列在这里。"),
                18, 54, w - 76, 40, 14, PsionNativeSkin.Muted, fullLine: true);
            return;
        }

        float scrollTop = 60f, footerH = 34f, scrollH = h - scrollTop - footerH - 4f;
        var scroller = PsionNativeSkin.Frame(x, "Reaction Scroller", 14, scrollTop, PsionHud.ScrollW, scrollH,
            PsionNativeSkin.Obsidian, new Color(PsionNativeSkin.Stroke.r, PsionNativeSkin.Stroke.g, PsionNativeSkin.Stroke.b, 0.55f), hit: true);
        scroller.gameObject.AddComponent<RectMask2D>();
        settingsScroll = scroller.gameObject.AddComponent<PsionWheelScrollRect>();
        settingsScroll.horizontal = false;
        settingsScroll.movementType = ScrollRect.MovementType.Clamped;
        settingsScroll.scrollSensitivity = 34;
        settingsScroll.viewport = scroller;
        settingsContent = PsionNativeSkin.Box(scroller, "Reaction Rows", 0, 0, PsionHud.ScrollW, 0);
        settingsScroll.content = settingsContent;

        var bar = PsionNativeSkin.Box(x, "Reaction Rail", w - 25, scrollTop + 5, 7, scrollH - 10);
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
        settingsScroll.verticalScrollbar = slide;
        settingsScroll.SetWheelRail(bar);
        settingsScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        float y = 8f;
        float cardW = PsionHud.CardW;
        foreach (var o in known) {
            var s = p.For(o.Key);
            int cardH = (o.Rules.FixedTriggers ? 136 : 98) + (o.Rules.RequiresPreparation ? 42 : 0);
            var card = PsionNativeSkin.Frame(settingsContent, "Reaction Card", 8, y, cardW, cardH,
                PsionNativeSkin.Card, o.Armed ? PsionNativeSkin.Amber : PsionNativeSkin.Stroke);
            PsionNativeSkin.Plate(card, "Card Accent", 1, 6, 3, cardH - 12,
                o.Armed ? PsionNativeSkin.Amber : o.Rules.FixedTriggers ? PsionNativeSkin.Copper : PsionNativeSkin.Violet);

            DrawIcon(card, o, 14, 10, 38);
            look.Text(card, o.SettingsTitle, 62, 10, 360, 28, 16, PsionNativeSkin.White, true, fullLine: true);

            string state = o.Armed ? L("ARMED", "已预备") : o.Rules.FixedTriggers ? L("FIXED TRIGGER", "固定触发") : BudgetLabel(o.Budget);
            if (o.Rules.RequiresEquippedItem && o.Ability?.SourceItem is { IsSpendCharges: true } item)
                state += L($" · {item.Charges} LEFT", $" · 剩余 {item.Charges} 次");
            var pillFill = o.Armed || o.Rules.FixedTriggers ? PsionNativeSkin.AmberDeep : PsionNativeSkin.Deep;
            var pillBorder = o.Armed || o.Rules.FixedTriggers ? PsionNativeSkin.Amber : PsionNativeSkin.Violet;
            var pillText = o.Armed || o.Rules.FixedTriggers ? PsionNativeSkin.Gold : PsionNativeSkin.Violet;
            look.PillBadge(card, state, cardW - 230, 14, 216, 24, pillFill, pillBorder, pillText, 12);

            if (o.Rules.FixedTriggers) {
                var rule = o.Rules.FixedTriggerText?.ToString();
                if (string.IsNullOrWhiteSpace(rule)) {
                    var parts = new List<string>();
                    if ((o.Rules.SupportedTriggers & ReactionTrigger.TargetedAttack) != 0)
                        parts.Add(L("You are about to be attacked", "自己即将被攻击"));
                    if ((o.Rules.SupportedTriggers & ReactionTrigger.AllyTargetedAttack) != 0)
                        parts.Add(L("An ally is about to be attacked", "队友即将被攻击"));
                    if ((o.Rules.SupportedTriggers & ReactionTrigger.EnemySpell) != 0)
                        parts.Add(L("An enemy uses magic", "敌人施展法术／类法术／超自然能力"));
                    rule = parts.Count == 0 ? L("See ability description", "详见能力描述") : string.Join("  ·  ", parts);
                }
                var locked = PsionNativeSkin.Frame(card, "Locked Trigger", 14, 54, cardW - 28, 32, PsionNativeSkin.Obsidian, PsionNativeSkin.Stroke);
                look.Text(locked, rule, 12, 0, cardW - 52, 32, 13, PsionNativeSkin.Muted, fullLine: true);
                DrawFixedPromptChoices(look, card, p, o.SettingsKey, 94);
            } else {
                if ((o.Rules.SupportedTriggers & ReactionTrigger.TargetedAttack) != 0)
                    AddToggle(look, card, s, ReactionTrigger.TargetedAttack, L("Attack on you", "自己即将被攻击"), 14, 54, 192, o.Armed);
                if ((o.Rules.SupportedTriggers & ReactionTrigger.AllyTargetedAttack) != 0)
                    AddToggle(look, card, s, ReactionTrigger.AllyTargetedAttack, L("Attack on ally", "队友即将被攻击"), 214, 54, 192, o.Armed);
                if ((o.Rules.SupportedTriggers & ReactionTrigger.EnemySpell) != 0)
                    AddToggle(look, card, s, ReactionTrigger.EnemySpell, L("Enemy spell / SLA / Su", "敌人施法／类法术／超自然"), 414, 54, 238, o.Armed);
            }

            if (o.Rules.RequiresPreparation) {
                int planY = o.Rules.FixedTriggers ? 132 : 94;
                var row = look.Button(card, L("Planned: ", "预备：") +
                    (s.PlanAttack ? L("Single attack", "普通攻击") : s.Planned?.Name ?? L("choose an ability", "选择能力")),
                    14, planY, cardW - 28, 32, () => {
                        planningKey = o.Key;
                        plannedOptions = ReactionRuntime.Standard(selected);
                        choosing = true; settingsPage = 0; settingsDirty = true;
                    }, PsionNativeSkin.Deep, 13, o.Armed ? PsionNativeSkin.Amber : PsionNativeSkin.CopperSoft);
                row.interactable = !o.Armed;
            }
            y += cardH + 8f;
        }

        settingsContent.sizeDelta = new Vector2(PsionHud.ScrollW, y + 4f);
        float maxScroll = Mathf.Max(0f, settingsContent.sizeDelta.y - scrollH);
        settingsContent.anchoredPosition = new Vector2(0, Mathf.Clamp(savedSettingsScroll, 0f, maxScroll));

        PsionNativeSkin.Plate(x, "Footer Bar", 2, h - footerH, w - 4, footerH - 2, PsionNativeSkin.Obsidian);
        PsionNativeSkin.Plate(x, "Footer Rule", 14, h - footerH, w - 28, 1, PsionNativeSkin.Stroke);
        look.Text(x, L("Per-character session settings · Turn-based combat only", "会话内按角色隔离 · 仅回合制战斗生效"),
            18, h - footerH + 4, w - 36, 26, 12, PsionNativeSkin.Muted, fullLine: true);
    }

    private void EndPlanning() {
        choosing = false; planningKey = null; settingsPage = 0; settingsDirty = true;
    }

    private void DrawFixedPromptChoices(PsionNativeSkin look, RectTransform root, ReactionPreferences p, string key, int y) {
        bool enabled = p.IsFixedPromptEnabled(key);
        look.Button(root, L("Ask when triggered", "触发时询问"), 14, y, 192, 32, () => {
            p.SetFixedPrompt(key, true); settingsDirty = true;
        }, enabled ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Deep, 13,
            enabled ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke, pill: true);
        look.Button(root, L("Do not react", "不反应"), 214, y, 192, 32, () => {
            p.SetFixedPrompt(key, false); settingsDirty = true;
        }, enabled ? PsionNativeSkin.Deep : PsionNativeSkin.CrimsonDeep, 13,
            enabled ? PsionNativeSkin.Stroke : PsionNativeSkin.Crimson, pill: true);
        look.Text(root, L("Fixed condition", "触发条件不变"), 416, y, 236, 32, 12,
            PsionNativeSkin.Muted, align: TextAlignmentOptions.MidlineRight, fullLine: true);
    }

    private void AddToggle(PsionNativeSkin look, RectTransform root, ReactionSettings p, ReactionTrigger trigger,
        string label, int x, int y, int width, bool armed) {
        bool enabled = (p.Triggers & trigger) != 0;
        var button = look.Button(root, (enabled ? "✓  " : "○  ") + label, x, y, width, 32, () => {
            p.Triggers ^= trigger; settingsDirty = true;
        }, enabled ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Deep, 13,
            enabled ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke, pill: true);
        button.interactable = !armed;
    }

    private void DrawChoices(PsionNativeSkin look, RectTransform root, AbilityData[] data, int page,
        Action<AbilityData> onPick, Action onAttack, bool modal, int width = 600, int height = 444, int topOffset = 88) {
        int footerY = height - 46;
        if (onAttack != null) look.Button(root, L("Single attack", "普通攻击"), 230, footerY, 176, 32, onAttack,
            PsionNativeSkin.Card, 14, PsionNativeSkin.Copper);
        if (data.Length == 0 && onAttack == null) look.Text(root,
            L("No eligible standard action is ready.", "没有可执行的标准动作。"), 24, topOffset + 12, width - 48, 36, 15, PsionNativeSkin.Muted);
        var current = data.Skip(page * 7).Take(7).ToArray();
        for (int i = 0; i < current.Length; i++) {
            var a = current[i];
            int rowY = topOffset + i * 42;
            look.Button(root, "", 20, rowY, width - 40, 36, () => onPick(a), PsionNativeSkin.Card, 14, PsionNativeSkin.Stroke);
            PsionNativeSkin.IconSlot(root, a.Icon, 28, rowY + 5, 26, PsionNativeSkin.CopperSoft);
            look.Text(root, a.Name, 64, rowY, width - 104, 36, 15, PsionNativeSkin.White, true, fullLine: true);
        }
        if (data.Length > 7) Pager(look, root, data.Length, 7, footerY, modal);
    }

    private void Pager(PsionNativeSkin look, RectTransform root, int count, int size, int y, bool modal) {
        int page = modal ? modalPage : settingsPage;
        void Move(int delta) {
            if (modal) { modalPage += delta; modalDirty = true; }
            else { settingsPage += delta; settingsDirty = true; }
        }
        var previous = look.Button(root, "‹", 20, y, 42, 32, () => Move(-1), PsionNativeSkin.Card, 16, PsionNativeSkin.CopperSoft);
        previous.interactable = page > 0;
        look.Text(root, $"{page + 1}/{(count + size - 1) / size}", 66, y, 52, 32, 13, PsionNativeSkin.Muted, true, TextAlignmentOptions.Center);
        var next = look.Button(root, "›", 122, y, 42, 32, () => Move(1), PsionNativeSkin.Card, 16, PsionNativeSkin.CopperSoft);
        next.interactable = (page + 1) * size < count;
    }

    private static void DrawIcon(RectTransform root, ReactionOption option, int x, int y, int size) {
        var sprite = option?.Ability?.Blueprint?.Icon;
        if (sprite == null) return;
        PsionNativeSkin.IconSlot(root, sprite, x, y, size, PsionNativeSkin.Copper);
    }

    private (float scale, float travelX, float travelY) PromptDimensions() {
        var r = canvasRoot.rect;
        const float gutter = 16f;
        float keepBelow = Mathf.Clamp(r.height * .20f, 88f, 196f);
        float scale = Mathf.Clamp(Mathf.Min((r.width - 2 * gutter) / designSize.x,
            (r.height - 2 * gutter - keepBelow) / designSize.y), .35f, 1f);
        return (scale, Mathf.Max(1f, r.width - 2 * gutter - designSize.x * scale),
            Mathf.Max(1f, r.height - 2 * gutter - keepBelow - designSize.y * scale));
    }

    private void PlacePrompt() {
        const float margin = 16;
        var (scale, dx, dy) = PromptDimensions();
        PsionNativeSkin.At(panel, margin + dx * Mathf.Clamp01(promptPosition.x),
            margin + dy * Mathf.Clamp01(promptPosition.y), designSize.x, designSize.y);
        panel.localScale = new Vector3(scale, scale, 1f);
        fittedCanvas = canvasRoot.rect.size;
    }

    private void WirePromptDrag(RectTransform handle) {
        var drag = handle.gameObject.AddComponent<PsionNativeDrag>();
        drag.Begin = e => {
            if (panel == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRoot, e.pressPosition, e.pressEventCamera, out dragPointer)) return false;
            dragOrigin = promptPosition;
            dragging = true;
            return true;
        };
        drag.Move = e => {
            if (!dragging || panel == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRoot, e.position, e.pressEventCamera, out var cursor)) return;
            var (_, dx, dy) = PromptDimensions();
            var delta = cursor - dragPointer;
            promptPosition = new Vector2(Mathf.Clamp01(dragOrigin.x + delta.x / dx),
                Mathf.Clamp01(dragOrigin.y - delta.y / dy));
            PlacePrompt();
        };
        drag.End = () => {
            if (!dragging) return;
            dragging = false;
            dragReleasedFrame = Time.frameCount;
            PlayerPrefs.SetFloat(PromptX, promptPosition.x);
            PlayerPrefs.SetFloat(PromptY, promptPosition.y);
            PlayerPrefs.Save();
        };
    }

    private RectTransform Header(string title, string subtitle, int width, int height, bool compact = false, bool isError = false) {
        if (!compact) {
            veil = PsionNativeSkin.Node(canvasRoot, "Reaction Input Shield");
            PsionNativeSkin.Fill(veil);
            PsionNativeSkin.Paint(veil, new Color32(10, 11, 20, 48), true);
        }
        panel = PsionNativeSkin.Frame(canvasRoot, "Reaction Window", 0, 0, width, height, PsionNativeSkin.Ink, PsionNativeSkin.Copper, true);
        designSize = new Vector2(width, height);
        PlacePrompt();

        int headerH = compact ? 44 : 74;
        PsionNativeSkin.Plate(panel, "Header", 2, 2, width - 4, headerH - 2, PsionNativeSkin.Obsidian);
        PsionNativeSkin.TopSheen(panel, 2, 2, width - 4, 24);
        PsionNativeSkin.Plate(panel, "Gold Edge", 6, 1, width - 12, 2, PsionNativeSkin.Gold);
        PsionNativeSkin.Plate(panel, "Rule", 14, headerH - 1, width - 28, 1, PsionNativeSkin.CopperSoft);

        var grip = PsionNativeSkin.Box(panel, "Drag Reaction Header", 6, 4, compact ? width - 270 : width - 12, compact ? 36 : 40);
        PsionNativeSkin.Paint(grip, new Color(1, 1, 1, .015f), true);
        WirePromptDrag(grip);
        PsionNativeSkin.GripDots(grip, 6, 11, 3, PsionNativeSkin.Copper);

        skin.Text(panel, title, 30, compact ? 6 : 8, width - (compact ? 280 : 48), compact ? 32 : 34,
            compact ? 17 : 21, PsionNativeSkin.Gold, true, fullLine: true);
        skin.Text(panel, subtitle, 18, compact ? 48 : 45, width - 36, 24, 13,
            isError ? PsionNativeSkin.Crimson : PsionNativeSkin.Muted, isError, fullLine: true);
        return panel;
    }

    [HarmonyPatch(typeof(InGamePCView), "BindViewImplementation")]
    private static class Hook {
        private static void Postfix(InGamePCView __instance) => Attach(__instance);
    }

    [HarmonyPatch(typeof(PointerController), "Tick")]
    private static class PointerFeed {
        private static bool Prefix() => !Blocks();
    }
}
#endif
