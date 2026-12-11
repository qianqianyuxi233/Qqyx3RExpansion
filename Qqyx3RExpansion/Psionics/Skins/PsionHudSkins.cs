using Kingmaker;
using Kingmaker.Blueprints.Items;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UI.MVVM._VM.Tooltip.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private bool skinsPage;
    private string skinNotice;

    private void OpenSkinsPage() {
        if (skinsPage || unit == null || !OwnsCurrentPage(unit)) return;
        skinsPage = true; skinNotice = null;
        ResetRows(true);
        Refresh();
    }

    private void UpdateSkinTabs(bool showSkins) {
        bool hasPowers = pool != null;
        learnTab.gameObject.SetActive(hasPowers);
        augmentTab.gameObject.SetActive(hasPowers);
        float tabY = NavigationHeight > 0 ? 9f : 49f;
        PsionNativeSkin.At((RectTransform)skinsTab.transform, hasPowers ? 260 : 16, tabY, 96, 30);
        PsionNativeSkin.SetButtonStyle(skinsTab, showSkins ? PsionNativeSkin.ButtonActive : PsionNativeSkin.ButtonBase,
            showSkins ? PsionNativeSkin.Copper : PsionNativeSkin.Stroke);
        if (!showSkins) return;
        PsionNativeSkin.SetButtonStyle(learnTab, PsionNativeSkin.ButtonBase, PsionNativeSkin.Stroke);
        PsionNativeSkin.SetButtonStyle(augmentTab, PsionNativeSkin.ButtonBase, PsionNativeSkin.Stroke);
        bool hasClass = hasPowers && PsionClass.Level(unit) > 0;
        learnTab.interactable = hasClass;
        augmentTab.interactable = hasPowers;
    }

    private void RefreshSkinPage() {
        var owner = unit;
        UpdateSkinTabs(true);
        if (title != null) title.text = owner.CharacterName.ToString();
        var equipped = PsionSkins.Equipped(owner);
        var stock = PsionSkins.Items?.Where(item => item != null && PsionSkins.InPack(owner, item) > 0).ToArray()
            ?? Array.Empty<BlueprintItem>();
        counter.text = equipped == null ? L("Skin slot: 0/1", "灵皮槽：0/1") : L("Skin slot: 1/1", "灵皮槽：1/1");
        footer.text = skinNotice ?? (Game.Instance.Player.IsInCombat || owner.IsInCombat
            ? L("Implant and remove skins outside combat.", "灵皮仅可在战斗外植入或移除。")
            : L("Use active skin abilities from the native action bar.", "主动灵皮能力请从游戏动作栏使用。"));
        string key = "Skin:" + equipped?.AssetGuid.ToString() + ":" + string.Join(",", stock.Select(item => item.AssetGuid.ToString()));
        if (rowKey != key) {
            rowKey = key;
            DrawSkinRows(owner, equipped, stock);
        }
        foreach (var apply in refreshRows) apply();
    }

    private void DrawSkinRows(UnitEntityData owner, BlueprintItem equipped, BlueprintItem[] stock) {
        refreshRows.Clear();
        for (int i = content.childCount - 1; i >= 0; i--) {
            var child = content.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }

        bool OwnsSkinPage() => skinsPage && expanded && OwnsCurrentPage(owner);
        bool CanChange() => OwnsSkinPage() && PsionSkins.CanChange(owner)
            && ReferenceEquals(PsionSkins.Equipped(owner), equipped);

        void Details(BlueprintItem item) {
            if (!OwnsSkinPage()) return;
            var template = new TooltipTemplateItem(item);
            requestedDetail = template;
            try { TooltipHelper.ShowInfo(template, null); }
            finally { requestedDetail = null; }
        }

        float y = 8f;
        y += skin.SectionBar(content, L("EQUIPPED SKIN", "当前灵皮"), 8, y, CardW, PsionNativeSkin.Gold) + 4f;
        var slot = PsionNativeSkin.Frame(content, "Psionic skin slot", 8, y, CardW, 76,
            PsionNativeSkin.Card, equipped != null ? PsionNativeSkin.Copper : PsionNativeSkin.Stroke);
        PsionNativeSkin.Plate(slot, "Slot Accent", 1, 6, 3, 64,
            equipped != null ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);

        if (equipped == null) {
            skin.Text(slot, L("Slot empty · Select a psionic skin below to implant", "未植入灵皮 · 可在下方背包清单中选择植入"),
                18, 0, CardW - 36, 76, 15, PsionNativeSkin.Muted, fullLine: true);
        } else {
            PsionNativeSkin.IconSlot(slot, equipped.Icon, 14, 15, 46, PsionNativeSkin.Gold);
            skin.Text(slot, equipped.Name, 72, 13, 360, 24, 16, PsionNativeSkin.White, true, fullLine: true);
            var uses = skin.PillBadge(slot, "", 72, 41, 180, 22, PsionNativeSkin.Deep, PsionNativeSkin.Stroke, PsionNativeSkin.Violet, 12);
            skin.Button(slot, L("Details", "详情"), CardW - 190, 22, 78, 32, () => Details(equipped),
                PsionNativeSkin.Deep, 13, PsionNativeSkin.CopperSoft);
            var remove = skin.Button(slot, L("Remove", "移除"), CardW - 104, 22, 92, 32, () => {
                if (!CanChange()) return;
                skinNotice = PsionSkins.Remove(owner)
                    ? L("Skin returned to the backpack.", "已移除灵皮并放回背包。")
                    : L("Could not remove the skin.", "未能移除灵皮。");
                Refresh();
            }, PsionNativeSkin.Confirm, 13, PsionNativeSkin.Gold);
            refreshRows.Add(() => {
                int limit = PsionSkins.RestUseLimit(equipped), left = PsionSkins.UsesRemaining(owner, equipped);
                uses.text = limit > 0 ? L($"Uses left: {left}/{limit}", $"剩余次数：{left}/{limit}")
                    : L("No use limit", "无次数限制");
                uses.color = limit > 0 && left == 0 ? PsionNativeSkin.Crimson : PsionNativeSkin.Violet;
                remove.interactable = CanChange();
            });
        }
        y += 84f;

        y += skin.SectionBar(content, L("IN BACKPACK", "背包里的灵皮"), 8, y, CardW, PsionNativeSkin.Violet) + 4f;
        if (stock.Length == 0) {
            var empty = PsionNativeSkin.Frame(content, "Empty Backpack Skins", 8, y, CardW, 60, PsionNativeSkin.CardAlt, PsionNativeSkin.Stroke);
            skin.Text(empty, L("No psionic skins in the shared backpack.", "共享背包里没有灵皮。"), 18, 0, CardW - 36, 60, 15, PsionNativeSkin.Muted, fullLine: true);
            y += 68f;
        }
        foreach (var item in stock) {
            var row = PsionNativeSkin.Frame(content, "Available psionic skin", 8, y, CardW, 64,
                PsionNativeSkin.CardAlt, PsionNativeSkin.Stroke);
            PsionNativeSkin.IconSlot(row, item.Icon, 12, 11, 42, PsionNativeSkin.CopperSoft);
            skin.Text(row, item.Name, 66, 9, 366, 24, 16, PsionNativeSkin.White, true, fullLine: true);
            var count = skin.Text(row, "", 66, 34, 366, 20, 13, PsionNativeSkin.Muted, fullLine: true);
            skin.Button(row, L("Details", "详情"), CardW - 190, 16, 78, 32, () => Details(item),
                PsionNativeSkin.Deep, 13, PsionNativeSkin.CopperSoft);
            var add = skin.Button(row, L("Implant", "植入"), CardW - 104, 16, 92, 32, () => {
                if (!CanChange() || equipped != null || PsionSkins.InPack(owner, item) <= 0) return;
                skinNotice = PsionSkins.Implant(owner, item)
                    ? L("Skin implanted.", "已植入灵皮。")
                    : L("Could not implant the skin.", "未能植入灵皮。");
                Refresh();
            }, PsionNativeSkin.Confirm, 13, PsionNativeSkin.Gold);
            refreshRows.Add(() => {
                int copies = PsionSkins.InPack(owner, item);
                count.text = equipped != null
                    ? L($"In backpack: {copies} · Remove equipped skin first", $"背包：{copies} 件 · 请先移除当前灵皮")
                    : L($"In backpack: {copies}", $"背包：{copies} 件");
                add.interactable = equipped == null && copies > 0 && CanChange();
            });
            y += 70f;
        }

        content.sizeDelta = new Vector2(ScrollW, y + 6f);
        float maximum = Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height);
        content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y, 0, maximum));
    }
}
