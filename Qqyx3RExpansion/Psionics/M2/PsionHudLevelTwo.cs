using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private static bool UsesSecondRankOptions(string id) =>
        PsionL2Choices.Split(id) || id is PsionL2Choices.Animal or PsionL2Choices.EnergyAdaptation;

    private void UpdateSecondRankCost(PsionLearning.Power p, TextMeshProUGUI text, string baseLine) {
        var c = PsionAugmentMenu.Selection(unit, p.Id);
        int pp = p.Cost + c.Extra, budget = PsionAugmentMenu.Budget(unit, pool, p.Id);
        bool shortPp = pp > budget;
        string warning = shortPp ? L(" · unavailable", " · PP／ML 不足") : "";
        text.text = p.Id switch {
            PsionL2Choices.EnergyAdaptation => L("Rank 2 · Standard 3 PP · Swift 7 PP", "二环 · 标准 3 PP · 迅捷 7 PP"),
            PsionL2Choices.Animal => L($"Rank 2 · {pp} PP · {PsionL2Choices.BitCount(c.MenuOption)} scores",
                $"二环 · {pp} PP · {PsionL2Choices.BitCount(c.MenuOption)} 项属性") + warning,
            PsionL2Choices.Concussion => L($"{pp} PP · {1 + c.Extra / 2 - c.MenuOption}d6 · {1 + c.MenuOption} targets",
                $"{pp} PP · {1 + c.Extra / 2 - c.MenuOption}d6 · {1 + c.MenuOption} 个目标") + warning,
            PsionL3Choices.TimeHop => L($"{pp} PP · +{c.Extra / 2 - c.MenuOption} size steps · {1 + c.MenuOption} targets",
                $"{pp} PP · 体型放宽 {c.Extra / 2 - c.MenuOption} 级 · {1 + c.MenuOption} 个目标") + warning,
            PsionL2Choices.Mental => L($"{pp} PP · DC +{c.Extra / 2 - c.MenuOption} · {PsionL2Choices.MentalRadius(c.MenuOption)} ft",
                $"{pp} PP · DC +{c.Extra / 2 - c.MenuOption} · {PsionL2Choices.MentalRadius(c.MenuOption)} 尺") + warning,
            _ => baseLine,
        };
        text.color = shortPp ? PsionNativeSkin.Crimson : PsionNativeSkin.Muted;
    }

    private float DrawSecondRankOptions(Transform parent, PsionLearning.Power p, float y) {
        var owner = unit;
        bool split = PsionL2Choices.Split(p.Id);
        var row = PsionNativeSkin.Frame(parent, p.Id + " alternate options", 10, y, InnerW, split ? 56 : 40,
            PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
        if (split) {
            bool mental = p.Id == PsionL2Choices.Mental;
            bool hop = p.Id == PsionL3Choices.TimeHop;
            skin.Text(row, mental ? L("Save DC", "豁免 DC") : hop ? L("Allowed size", "体型上限") : L("Damage dice", "伤害骰"),
                12, 4, 150, 26, 14, PsionNativeSkin.Gold, true, fullLine: true);
            skin.Text(row, mental ? L("Radius", "半径") : L("Target count", "目标数"),
                332, 4, 150, 26, 14, PsionNativeSkin.Gold, true, fullLine: true);

            void Button(bool second, int dir, float x) {
                var button = skin.Button(row, dir < 0 ? "−" : "+2 PP", x, 4, dir < 0 ? 38 : 64, 26, () => {
                    if (OwnsCurrentPage(owner)) PsionAugmentMenu.AdjustSplit(unit, pool, p, second, dir);
                    Refresh();
                }, PsionNativeSkin.Card, 13, PsionNativeSkin.CopperSoft);
                refreshRows.Add(() => button.interactable = PsionAugmentMenu.CanAdjustSplit(unit, pool, p, second, dir));
            }
            Button(false, -1, 174); Button(false, 1, 218);
            PsionNativeSkin.Plate(row, "Split Mid", 316, 7, 1, 20, PsionNativeSkin.Stroke);
            Button(true, -1, 496); Button(true, 1, 540);
            skin.Text(row, mental ? L("Click a selected creature again to confirm.", "逐个点选生物；再点一个已选目标确认。")
                : L("Pick each target on the battlefield; the last pick confirms.", "在战场逐个点选，最后一个目标会确认显能。"),
                12, 31, InnerW - 24, 22, 12, PsionNativeSkin.Muted, fullLine: true);
            return 62f;
        }

        bool animal = p.Id == PsionL2Choices.Animal;
        string[] labels = animal
            ? new[] { L("Strength", "力量"), L("Dexterity", "敏捷"), L("Constitution", "体质"), L("Intelligence", "智力"), L("Wisdom", "感知"), L("Charisma", "魅力") }
            : new[] { L("Acid", "强酸"), L("Cold", "寒冷"), L("Electric", "电击"), L("Fire", "火焰"), L("Sonic", "音波") };
        float gap = 6f;
        float btnW = (InnerW - 16f - gap * (labels.Length - 1)) / labels.Length;
        for (int j = 0; j < labels.Length; j++) {
            int i = j;
            int Option(int prior) {
                if (!animal) return i + 1;
                int bit = 1 << i;
                int next = prior ^ bit;
                if (next == 0) return prior;
                return PsionAugmentMenu.CanChooseMenu(unit, pool, p, next) ? next : bit;
            }
            var button = skin.Button(row, labels[j], 8 + (btnW + gap) * j, 6, btnW, 28, () => {
                if (OwnsCurrentPage(owner)) PsionAugmentMenu.ChooseMenu(unit, pool, p, Option(PsionAugmentMenu.Selection(unit, p.Id).MenuOption));
                Refresh();
            }, PsionNativeSkin.Card, 13, pill: true);
            refreshRows.Add(() => {
                int prior = PsionAugmentMenu.Selection(unit, p.Id).MenuOption;
                bool active = animal ? (prior & (1 << i)) != 0 : prior == i + 1;
                PsionNativeSkin.SetButtonStyle(button, active ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card,
                    active ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
            });
        }
        return 46f;
    }
}
