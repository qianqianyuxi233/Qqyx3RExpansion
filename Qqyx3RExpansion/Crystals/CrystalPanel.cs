using System;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Qqyx3RExpansion;
using Qqyx3RExpansion.Spellthief;
using QqyxCore.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ThreeR.Crystals.CrystalRules;

namespace ThreeR.Crystals;

internal static class CrystalPanel {
    internal const string PageId = "qqyx3r.crystals";
    private static IDisposable registration;

    internal static void Attach() {
        registration ??= PanelPages.Register(PageId, L("Crystals", "晶体"), Mount, 240,
            u => u?.IsPlayerFaction == true && IndependentUiPreferences.Visible);
    }

    internal static void Detach() {
        var old = registration;
        registration = null;
        old?.Dispose();
    }

    private static void Mount(PageContext page) {
        if (page?.Unit != null) new View(page).Open();
    }

    private sealed class View {
        private static readonly Color Back = new Color32(17,23,29,255), Ink = new Color32(26,34,41,255),
            Line = new Color32(67,82,90,255), Card = new Color32(34,44,51,255), Active = new Color32(33,66,71,255),
            Paper = new Color32(242,233,210,255), Gold = new Color32(228,193,132,255), Muted = new Color32(176,190,193,255),
            Jade = new Color32(128,219,209,255), Red = new Color32(241,166,147,255);
        private readonly PageContext page;
        private readonly UnitEntityData unit;
        private readonly PanelSkin skin;
        private RectTransform root;
        private ItemEntity selected, choice;
        private string snapshot, notice;
        private bool closed, drawing, showAll;
        private int offset, generation;
        private const int Batch = 3;
        private bool Current => !closed && page.IsCurrent && ReferenceEquals(unit, page.Unit);
        private static float W => PageContext.Width;
        private static float H => PageContext.Height;
        private static ItemEntity Embedded(ItemEntity item) => item?.Get<CrystalSocket>()?.Crystal;

        internal View(PageContext page) {
            this.page = page;
            unit = page.Unit;
            skin = page.Skin;
        }

        internal void Open() {
            page.Closed += Close;
            page.Refresh += Refresh;
            Refresh();
        }

        private void Close() {
            closed = true;
            page.Refresh -= Refresh;
            page.Closed -= Close;
        }

        private static string GemKey(ItemEntity gem) {
            if (gem == null) return "-";
            var def = CrystalApi.Definition(gem);
            return gem.UniqueId + "/" + gem.Count + "/" + (def == null ? "?" : Pool(gem, def));
        }

        private void Refresh() {
            if (!Current || drawing || CrystalTransfer.Busy) return;
            drawing = true;
            try {
                var bag = Game.Instance?.Player?.Inventory;
                var gear = Equipment(unit).Where(i => Embedded(i) != null || CrystalQuality.Read(i).Masterwork).ToArray();
                if (!gear.Contains(selected)) {
                    selected = gear.FirstOrDefault();
                    choice = null;
                    offset = 0;
                }
                var target = selected == null ? 0 : CrystalQuality.Read(selected).Target;
                var gems = bag == null ? Array.Empty<ItemEntity>() : bag.Items.Where(g => Loose(g, bag) &&
                    (showAll || target == 0 || (CrystalApi.Definition(g).Targets & target) != 0)).ToArray();
                if (!gems.Contains(choice)) choice = null;
                offset = gems.Length == 0 ? 0 : Math.Min(offset, (gems.Length - 1) / Batch * Batch);
                string key = string.Join("|", InCombat(unit), unit.IsDirectlyControllable, bag?.IsPushEnable,
                    string.Join(",", gear.Select(i => i.UniqueId + "/" + (i.HoldingSlot == unit.Body.PrimaryHand) + "/" +
                        i.Name + "/" + GemKey(Embedded(i)) + "/" + i.Enchantments.Count)),
                    string.Join(",", gems.Select(GemKey)));
                if (key == snapshot) return;
                if (snapshot != null) notice = null;
                Draw(gear, gems);
                snapshot = key;
            } catch (Exception e) {
                Main.Log?.Warning("[Crystals] Page: " + e.Message);
            } finally { drawing = false; }
        }

        private void Redraw() {
            snapshot = null;
            Refresh();
        }

        private TextMeshProUGUI Text(Transform parent, string value, float x, float y, float width, float height,
                                      float size, Color color, bool bold = false, bool wrap = false) {
            var t = skin.Text(parent, value ?? "", x, y, width, height, size, color, bold, TextAlignmentOptions.MidlineLeft);
            t.enableWordWrapping = wrap;
            t.enableAutoSizing = false;
            t.overflowMode = wrap ? TextOverflowModes.Truncate : TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        private RectTransform Button(Transform parent, string label, float x, float y, float w, float h,
                                     Action click, bool active = false, bool enabled = true) {
            int version = generation;
            var button = skin.Button(parent, label, x, y, w, h, () => {
                if (!Current || drawing || version != generation || CrystalTransfer.Busy) return;
                try {
                    notice = null;
                    click();
                    Redraw();
                } catch (Exception e) { Main.Log?.Error("[Crystals] Page action: " + e); }
            }, active ? Active : Card, 14, active ? Jade : Line, enabled ? active ? Jade : Paper : Muted);
            button.interactable = enabled;
            return (RectTransform)button.transform;
        }

        private void Draw(ItemEntity[] gear, ItemEntity[] gems) {
            generation++;
            if (root) {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = PanelSkin.Box(page.Root, "Augment crystals", 0, 0, W, H);
            PanelSkin.Paint(root, Back, true);
            PanelSkin.Plate(root, "Spine", 0, 0, 3, H, Gold);
            var header = PanelSkin.Box(root, "Header", 3, 0, W-3, 51);
            PanelSkin.Paint(header, Ink);
            PanelSkin.TopSheen(header, 0, 0, W-3, 24);
            PanelSkin.Plate(header, "Marker", 12, 11, 3, 29, Jade);
            Text(header, L("Augment crystals", "增强晶体"), 24, 0, 243, 51, 20, Paper, true);
            bool combat = InCombat(unit);
            Text(header, combat ? L("Combat · read only", "战斗中 · 仅可查看") :
                L("One per item · equip to install or remove", "每件限一枚 · 装备后可镶嵌或拆卸"),
                285, 0, W-305, 51, 15, combat ? Red : Muted, true);

            const float left = 271, right = 295;
            float rw = W-right-12;
            var equipped = PanelSkin.Frame(root, "Equipped", 12, 61, left, H-130, Ink, Line, true);
            Text(equipped, L("Equipped items", "已装备"), 12, 3, left-24, 34, 16, Gold, true);
            if (gear.Length == 0)
                Text(equipped, L("Equip a masterwork or enhanced weapon, armor or shield in the active set.",
                    "当前没有可镶嵌装备。请穿戴精制品或带永久增强的武器、盔甲或盾牌。"),
                    14, 50, left-28, 120, 15, Muted, wrap:true);
            for (int i = 0; i < gear.Length; i++) DrawItem(equipped, gear[i], 40+i*82, left);
            PanelSkin.Plate(equipped, "Divider", 11, 293, left-22, 1, Line);
            Text(equipped, L("Least  MW    Lesser  +1    Great  +3", "低级  精制品     次级  +1     高级  +3"),
                12, 300, left-24, 28, 14, Gold, true);
            Text(equipped, L("Only permanent enhancement counts. Temporary bonuses and equivalent costs do not.",
                "只计永久实际增强。临时增益与等价附魔等级均不计入。"),
                12, 329, left-24, 62, 13, Muted, wrap:true);

            var inventory = PanelSkin.Frame(root, "Inventory", right, 61, rw, 213, Ink, Line, true);
            Text(inventory, L("Inventory", "背包晶体") + "  " + gems.Length, 10, 2, 128, 35, 16, Gold, true);
            Button(inventory, showAll ? L("All", "全部") : L("By type", "同类"),
                rw-245, 5, 78, 29, () => { showAll = !showAll; offset = 0; choice = null; }, !showAll);
            Button(inventory, "‹", rw-149, 5, 36, 29, () => { offset -= Batch; choice = null; }, enabled:offset > 0);
            Text(inventory, (1+offset/Batch) + " / " + Math.Max(1,(gems.Length+Batch-1)/Batch), rw-101, 3, 59, 32, 14, Paper);
            Button(inventory, "›", rw-45, 5, 36, 29, () => { offset += Batch; choice = null; }, enabled:offset+Batch < gems.Length);
            if (gems.Length == 0) Text(inventory, L("No matching crystals in inventory.", "背包中没有符合筛选条件的晶体。"),
                14, 62, rw-28, 68, 15, Muted, wrap:true);
            for (int i = offset; i < Math.Min(gems.Length, offset+Batch); ++i)
                DrawGem(inventory, gems[i], 39+(i-offset)*56, rw);

            var installed = Embedded(selected);
            var preview = choice ?? installed;
            DrawDetails(preview, preview != null && preview == installed, right, rw);
            var footer = PanelSkin.Frame(root, "Actions", 12, H-60, W-24, 50, Ink, Line, true);
            string blocked = Check(unit, selected, installed ?? choice, installed != null);
            string ready = installed == null ? L("Ready to install", "满足镶嵌条件") :
                L("Return to inventory · ", "拆卸后归还背包 · ") + installed.Name;
            Text(footer, notice ?? blocked ?? ready, 12, 0, W-198, 50, 14, blocked != null && notice == null ? Red : Jade, wrap:true);
            var item = selected;
            var gem = installed ?? choice;
            Button(footer, installed != null ? L("Remove", "拆卸晶体") : L("Install", "镶嵌晶体"),
                W-176, 7, 142, 36, () => {
                    if (CrystalTransfer.TryChange(unit, item, gem, installed != null, out notice))
                        choice = installed;
                }, blocked == null, blocked == null);
        }

        private void DrawItem(Transform pane, ItemEntity item, float y, float w) {
            var quality = CrystalQuality.Read(item);
            var row = Button(pane, "", 7, y, w-14, 77, () => {
                selected = item;
                choice = null;
                offset = 0;
            }, selected == item);
            var inside = Embedded(item);
            PanelSkin.IconSlot(row, item.Icon, 7, 8, 39, Line);
            Text(row, item.Name, 54, 1, w-76, 26, 15, Paper, true);
            string slot = item.HoldingSlot == unit.Body.PrimaryHand ? L("Main hand", "主手") :
                item.HoldingSlot == unit.Body.SecondaryHand ? L("Off hand", "副手") : Target(quality.Target);
            string rank = quality.Bonus > 0 ? "+" + quality.Bonus : quality.Masterwork ? L("Masterwork","精制品") : "—";
            Text(row, slot + "  ·  " + rank, 54, 25, w-76, 24, 13, Muted);
            Text(row, inside?.Name ?? L("Empty socket", "空槽"), 9, 49, w-32, 26, 14, inside == null ? Muted : Jade, true);
        }

        private void DrawGem(Transform pane, ItemEntity gem, float y, float w) {
            var def = CrystalApi.Definition(gem);
            var quality = selected == null ? default : CrystalQuality.Read(selected);
            bool fits = quality.Allows(def.Grade) && (quality.Target & def.Targets) != 0;
            var row = Button(pane, "", 7, y, w-14, 52, () => choice = gem, choice == gem);
            PanelSkin.IconSlot(row, gem.Icon, 6, 6, 40, Line);
            Text(row, gem.Name + (gem.Count > 1 ? " ×" + gem.Count : ""), 54, 0, w-76, 26, 15, Paper, true);
            Text(row, Grade(def.Grade) + "  ·  " + Pool(gem, def), 54, 25, w-76, 25, 13, fits ? Jade : Muted);
        }

        private void DrawDetails(ItemEntity gem, bool installed, float x, float width) {
            float h = H-352;
            var frame = PanelSkin.Frame(root, "Details", x, 283, width, h, Ink, Line, true);
            if (gem == null) {
                Text(frame, L("Select a crystal to inspect it. Rest restores its daily allowance.",
                    "选择晶体查看效果与条件。休息会恢复每日额度。"), 14, 10, width-28, h-20, 15, Muted, wrap:true);
                return;
            }
            var def = CrystalApi.Definition(gem);
            var viewport = PanelSkin.Box(frame, "Description viewport", 7, 5, width-14, h-10);
            PanelSkin.Paint(viewport, Ink, true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<SpellthiefPanelWheel>();
            scroll.Current = () => Current;
            scroll.inertia = false;
            scroll.scrollSensitivity = 38;
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var content = PanelSkin.Box(viewport, "Crystal detail", 0, 0, width-14, h-10);
            scroll.content = content;
            float y = 2;
            void LineText(string text, float size, Color color, bool bold = false) {
                if (string.IsNullOrWhiteSpace(text)) return;
                float w = width-30;
                var label = Text(content, text, 7, y, w, 26, size, color, bold, true);
                float height = Mathf.Max(26, label.GetPreferredValues(text, w, 10000).y+5);
                label.rectTransform.sizeDelta = new Vector2(w, height);
                y += height;
            }
            LineText((installed ? L("Installed · ", "已镶嵌 · ") : "") + gem.Name, 16, Gold, true);
            if (def != null) LineText(Target(def.Targets) + "  ·  " + Grade(def.Grade) + "  ·  " + Pool(gem, def), 13, Jade);
            LineText(gem.Description, 15, Paper);
            if (def?.DailyLimit > 0) LineText(L("Rest restores the pool. Removing does not.", "休息恢复额度，拆装不刷新。"), 13, Muted);
            content.sizeDelta = new Vector2(width-14, Mathf.Max(h-10,y+3));
        }
    }
}
