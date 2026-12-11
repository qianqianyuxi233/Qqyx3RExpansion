using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private void UpdateRankOneCost(PsionLearning.Power power, TextMeshProUGUI caption, string baseLine, int extra) {
        int total = power.Cost + extra;
        int budget = PsionAugmentMenu.Budget(unit, pool, power.Id);
        bool shortPp = total > budget;
        string warning = shortPp ? L(" · Unavailable", " · PP/ML 不足") : "";
        if (PsionLevelOneChoices.UsesTiming(power.Id)) {
            int swift = total + PsionLevelOneChoices.SwiftSurcharge;
            shortPp = swift > budget;
            warning = shortPp ? L(" (unavailable)", "（不足）") : "";
            caption.text = L($"Base {power.Cost} PP · Std {total} · Swift {swift}{warning}",
                $"基础 {power.Cost} PP · 标准 {total} · 迅捷 {swift}{warning}");
        } else if (power.Id == PsionLevelOneChoices.Construct) {
            int tier = 1 + extra / 2;
            caption.text = L($"{total} PP · Tier {tier}/9{warning}", $"{total} PP · 构装体 {tier}/9 级{warning}");
        } else {
            caption.text = baseLine + L($" · Total {total} PP", $" · 总计 {total} PP") + warning;
        }
        caption.color = shortPp ? PsionNativeSkin.Crimson : PsionNativeSkin.Muted;
    }

    private float DrawRankOneOptions(Transform parent, PsionLearning.Power power, float y) {
        if (power.Id == PsionLevelOneChoices.Construct) return DrawConstructOptions(parent, power, y);
        var owner = unit;
        var box = PsionNativeSkin.Frame(parent, power.Id + " options", 10, y, InnerW, 38, PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
        void Option(string label, float x, float w, Func<int, int> compute, Func<int, bool> active) {
            var button = skin.Button(box, label, x, 5, w, 28, () => {
                if (OwnsCurrentPage(owner)) {
                    var prior = PsionAugmentMenu.Selection(unit, power.Id).MenuOption;
                    PsionAugmentMenu.ChooseMenu(unit, pool, power, compute(prior));
                    Refresh();
                }
            }, PsionNativeSkin.Card, 13, pill: true);
            refreshRows.Add(() => {
                int selected = PsionAugmentMenu.Selection(unit, power.Id).MenuOption;
                button.interactable = PsionAugmentMenu.CanChooseMenu(unit, pool, power, compute(selected));
                bool isOn = active(selected);
                PsionNativeSkin.SetButtonStyle(button, isOn ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card,
                    isOn ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
            });
        }

        for (int t = 0; t < 3; t++) {
            int tier = t;
            string label = t switch {
                0 => L("Humanoid", "类人生物"),
                1 => L("Broaden +2", "扩展 +2"),
                _ => L("Expanded +4", "完整扩展 +4"),
            };
            Option(label, 8 + t * 124, 118, a => a / 3 * 3 + tier, a => a % 3 == tier);
        }
        PsionNativeSkin.Plate(box, "Option Split", 386, 8, 1, 22, PsionNativeSkin.Stroke);
        Option(L("Hours", "小时"), 396, 112, a => a % 3, a => a < 3);
        Option(L("Days +4", "天数 +4"), 516, 122, a => a % 3 + 3, a => a >= 3);
        return 44f;
    }

    private float DrawConstructOptions(Transform parent, PsionLearning.Power power, float y) {
        var owner = unit;
        var selection = PsionAugmentMenu.Selection(unit, power.Id);
        int tier = PsionAstralMenu.Tier(selection.Extra + 1);
        int budget = PsionAstralMenu.Budget(tier);
        int[] picks = PsionAstralMenu.Choices(selection.MenuOption);
        int ranks = PsionAstralArchetype.BoostRank(unit);
        bool swift = PsionAstralMenu.Swift(selection.MenuOption);
        bool showModes = PsionAstralArchetype.CanCastSwift(unit);
        bool ready = PsionAstralMenu.Accepts(tier, selection.MenuOption, ranks) && (!swift || showModes);
        PsionAstralMenu.TryBudget(tier, picks, ranks, false, out int spent, out int boosted);

        string Title(int i) {
            var e = PsionAstralMenu.Entries[i];
            return L(e.English, e.Chinese);
        }
        void Set(int token) {
            if (OwnsCurrentPage(owner)) PsionAugmentMenu.ChooseMenu(unit, pool, power, token);
            Refresh();
        }

        float modeH = showModes ? 30f : 0f;
        float head = (constructMenuOpen ? 76f : picks.Length > 0 ? 58f : 38f) + modeH;
        var status = PsionNativeSkin.Frame(parent, "Construct Loadout", 10, y, InnerW, head, PsionNativeSkin.Deep,
            ready ? PsionNativeSkin.Emerald : PsionNativeSkin.Amber);

        string tally = ranks > 0
            ? L($"Base {spent}/{budget} · Boost {boosted}/{ranks}", $"基础选择点 {spent}/{budget} · 增强 {boosted}/{ranks}")
            : L($"Choices {spent}/{budget}", $"选择点 {spent}/{budget}");
        skin.Text(status, tally, 12, 4, 300, 28, 13, PsionNativeSkin.White, true, fullLine: true);

        skin.PillBadge(status, ready ? L("Ready", "已就绪") : L("Incomplete · cannot manifest", "未完成 · 无法显能"),
            318, 6, 184, 24,
            ready ? PsionNativeSkin.EmeraldDeep : PsionNativeSkin.AmberDeep,
            ready ? PsionNativeSkin.Emerald : PsionNativeSkin.Amber,
            ready ? PsionNativeSkin.White : PsionNativeSkin.Gold, 12);

        skin.Button(status, constructMenuOpen ? L("Fold", "折叠选单") : L("Choose abilities", "选择能力"),
            InnerW - 134, 4, 124, 28, () => {
                if (!OwnsCurrentPage(owner)) return;
                constructMenuOpen = !constructMenuOpen;
                Refresh();
            }, PsionNativeSkin.ButtonBase, 13, PsionNativeSkin.CopperSoft);

        if (showModes) {
            skin.Button(status, L("Full-round action", "整轮动作"), 12, 35, 168, 24,
                () => Set(PsionAstralMenu.WithSwift(selection.MenuOption, false)),
                !swift ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card, 12,
                !swift ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke, pill: true);
            skin.Button(status, L("Swift action", "迅捷动作"), 188, 35, 168, 24,
                () => Set(PsionAstralMenu.WithSwift(selection.MenuOption, true)),
                swift ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card, 12,
                swift ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke, pill: true);
        }

        if (constructMenuOpen) {
            skin.Text(status, L("A = 1, B = 2, C = 4. Boost draws from menus already chosen.",
                "A 花 1 点，B 花 2 点，C 花 4 点。增强只能从已选的选单再选。"),
                12, 34f + modeH, 424, 22, 12, PsionNativeSkin.Muted, fullLine: true);
            skin.Button(status, L("Clear", "清除"), InnerW - 196, 46f + modeH - 12f, 82, 24,
                () => Set(PsionAstralMenu.WithSwift(PsionAstralMenu.Encode(Array.Empty<int>()), swift)),
                PsionNativeSkin.Card, 12);
            skin.Button(status, L("Default", "恢复默认"), InnerW - 108, 46f + modeH - 12f, 98, 24,
                () => Set(PsionAstralMenu.WithSwift(PsionAstralMenu.Default(tier), swift)),
                PsionNativeSkin.Card, 12, PsionNativeSkin.CopperSoft);
        } else if (picks.Length != 0) {
            skin.Text(status, string.Join(" · ", picks.Select(Title)), 12, 34f + modeH, InnerW - 24, 20, 12,
                PsionNativeSkin.Gold, fullLine: true);
            return head + 6f;
        }

        if (!constructMenuOpen) return head + 6f;

        float offset = head + 6f;
        foreach (int weight in new[] { 4, 2, 1 }) {
            if (weight > PsionAstralMenu.Top(tier)) continue;
            int[] entries = Enumerable.Range(0, PsionAstralMenu.Entries.Length)
                .Where(i => PsionAstralMenu.Entries[i].Weight == weight).ToArray();
            float height = 34f + ((entries.Length + 1) / 2) * 48f;
            var group = PsionNativeSkin.Frame(parent, "Construct Menu " + weight, 10, y + offset, InnerW, height,
                PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
            string column = weight == 4 ? "C" : weight == 2 ? "B" : "A";
            skin.Text(group, L($"Menu {column} · {weight}", $"选单 {column} · {weight} 点"),
                12, 4, InnerW - 24, 24, 14, PsionNativeSkin.Gold, true);

            float colW = 308f;
            for (int j = 0; j < entries.Length; j++) {
                int i = entries[j];
                bool active = picks.Contains(i);
                int next = PsionAstralMenu.WithSwift(PsionAstralMenu.Encode(active ? picks.Where(k => k != i) : picks.Concat(new[] { i })), swift);
                float rowY = 30f + (j / 2) * 48f;
                float left = 10f + (j % 2) * (colW + 10f);
                var button = skin.Button(group, (active ? "✓ " : "") + Title(i), left, rowY, colW, 24,
                    () => Set(next), active ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card, 13,
                    active ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
                button.interactable = PsionAstralMenu.Partial(tier, next, ranks);
                var detail = PsionAstralMenu.Entries[i].Detail.Split(new[] { " / " }, StringSplitOptions.None);
                skin.Text(group, L(detail[0], detail[detail.Length - 1]), left + 4, rowY + 25f, colW - 8, 18, 11,
                    PsionNativeSkin.Muted, fullLine: true);
            }
            offset += height + 6f;
        }
        return offset;
    }
}
