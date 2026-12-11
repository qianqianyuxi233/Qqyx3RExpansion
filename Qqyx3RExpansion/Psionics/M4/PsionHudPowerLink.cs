using TMPro;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private bool confirmImplant;

    private float DrawPowerLink(float y) {
        var owner = unit;
        var ledger = pool;
        if (PsionPowerLink.Item == null || !PsionKalashtarRace.IsKalashtar(owner)) return 0f;
        float totalH = confirmImplant ? 138f : 96f;
        var box = PsionNativeSkin.Frame(content, "Power Link implants", 8, y, CardW, totalH, PsionNativeSkin.CardAlt, PsionNativeSkin.Copper);
        PsionNativeSkin.Plate(box, "Link Accent", 1, 6, 3, totalH - 12f, PsionNativeSkin.Gold);

        PsionNativeSkin.IconSlot(box, PsionPowerLink.Item.Icon, 12, 8, 40, PsionNativeSkin.Copper);
        skin.Text(box, L("Power Link", "能量纽带"), 60, 6, 360, 22, 16, PsionNativeSkin.Gold, true, fullLine: true);
        var stored = skin.Text(box, "", 60, 29, 430, 20, 13, PsionNativeSkin.Muted, fullLine: true);

        var implant = skin.Button(box, L("Implant", "植入"), CardW - 134, 11, 120, 30, () => {
            if (!OwnsCurrentPage(owner) || !PsionPowerLink.CanImplant(owner)) return;
            confirmImplant = !confirmImplant;
            Refresh();
        }, PsionNativeSkin.Confirm, 13, PsionNativeSkin.Gold);

        var budget = skin.Text(box, "", 14, 56, 390, 28, 13, PsionNativeSkin.White, fullLine: true);
        void Choose(int delta) {
            if (!OwnsCurrentPage(owner)) return;
            ledger.SetArmedLinks(delta == 0 ? 0 : delta == int.MaxValue ? ledger.ChargedLinks : ledger.ArmedLinks + delta);
            Refresh();
        }
        var minus = skin.Button(box, "−", CardW - 236, 56, 44, 28, () => Choose(-1), PsionNativeSkin.Deep, 15, PsionNativeSkin.Stroke);
        var plus = skin.Button(box, "+", CardW - 186, 56, 44, 28, () => Choose(1), PsionNativeSkin.Deep, 15, PsionNativeSkin.Stroke);
        var all = skin.Button(box, L("All", "全部"), CardW - 136, 56, 58, 28, () => Choose(int.MaxValue), PsionNativeSkin.Card, 12, PsionNativeSkin.CopperSoft);
        var clear = skin.Button(box, L("Clear", "清空"), CardW - 72, 56, 58, 28, () => Choose(0), PsionNativeSkin.Card, 12, PsionNativeSkin.Stroke);

        var implantLabel = implant.GetComponentInChildren<TextMeshProUGUI>();
        refreshRows.Add(() => {
            int inPack = PsionPowerLink.InPack(owner), armed = ledger.ArmedLinks;
            int ml = ledger.LinkCapacity, implanted = ledger.Implants, charged = ledger.ChargedLinks;
            int uses = ledger.LinkUses;
            long maxUses = (long)PsionPowerLink.DailyUses * implanted;
            stored.text = L($"Implanted {implanted}/{ml} (ML) · Uses {uses}/{maxUses} · Pack {inPack}",
                $"已植入 {implanted}/{ml}（ML） · 次数 {uses}/{maxUses} · 背包 {inPack}");
            budget.text = ledger.LinkPending ? L("Committed to current cast", "梦晶已为当前显能预留")
                : L($"Armed {armed}/{charged} · Up to +{2L * armed} PP",
                    $"已预备 {armed}/{charged} 颗 · 增幅最多 +{2L * armed} PP");
            implant.interactable = PsionPowerLink.CanImplant(owner);
            if (implantLabel != null) {
                implantLabel.text = owner.IsInCombat ? L("Out of combat", "仅限战斗外")
                    : implanted >= ml ? L("At ML limit", "已达 ML 上限")
                    : owner.Stats.HitPoints.PermanentValue <= 1 ? L("Max HP too low", "最大 HP 不足")
                    : L("Implant", "植入");
            }
            bool allow = PsionPowerLink.CanOperate(owner) && !ledger.LinkPending;
            minus.interactable = clear.interactable = allow && armed > 0;
            plus.interactable = all.interactable = allow && armed < charged;
        });

        if (!confirmImplant) return 104f;
        var extra = PsionNativeSkin.Frame(box, "Confirm Power Link", 12, 92, CardW - 24, 38, PsionNativeSkin.Deep, PsionNativeSkin.Gold);
        skin.Text(extra, L("Permanently lose 1 max HP. The shard cannot be removed.", "最大 HP 永久 −1。梦晶无法移除。"),
            12, 0, CardW - 234, 38, 13, PsionNativeSkin.Gold, true, fullLine: true);
        skin.Button(extra, L("Cancel", "取消"), CardW - 210, 5, 80, 28, () => {
            if (OwnsCurrentPage(owner)) { confirmImplant = false; Refresh(); }
        }, PsionNativeSkin.Card, 13);
        var go = skin.Button(extra, L("Confirm", "确认植入"), CardW - 122, 5, 92, 28, () => {
            if (!OwnsCurrentPage(owner)) return;
            if (PsionPowerLink.Implant(owner)) confirmImplant = false;
            Refresh();
        }, PsionNativeSkin.Confirm, 13, PsionNativeSkin.Gold);
        refreshRows.Add(() => go.interactable = PsionPowerLink.CanImplant(owner));
        return 146f;
    }
}
