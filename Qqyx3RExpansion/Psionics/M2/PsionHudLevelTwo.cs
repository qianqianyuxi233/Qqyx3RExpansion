using TMPro;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private static bool UsesSecondRankOptions(string id) =>
        PsionL2Choices.Split(id) || id is PsionL2Choices.Animal or PsionL2Choices.EnergyAdaptation;
    private void UpdateSecondRankCost(PsionLearning.Power p, TextMeshProUGUI text, string baseLine) {
        var c = PsionAugmentMenu.Selection(unit, p.Id);
        int pp = p.Cost + c.Extra, budget = PsionAugmentMenu.Budget(unit, pool,p.Id);
        string warning = pp > budget ? L(" · unavailable", " · PP／ML 不足") : "";
        text.text = p.Id switch {
            PsionL2Choices.EnergyAdaptation => L("Rank 2 · Standard 3 PP · Swift 7 PP", "二环 · 标准 3 PP · 迅捷 7 PP"),
            PsionL2Choices.Animal => L($"Rank 2 · {pp} PP · {PsionL2Choices.BitCount(c.MenuOption)} scores", $"二环 · {pp} PP · {PsionL2Choices.BitCount(c.MenuOption)} 项属性") + warning,
            PsionL2Choices.Concussion => L($"{pp} PP · {1 + c.Extra / 2 - c.MenuOption}d6 · {1 + c.MenuOption} targets", $"{pp} PP · {1 + c.Extra / 2 - c.MenuOption}d6 · {1 + c.MenuOption} 个目标") + warning,
            PsionL3Choices.TimeHop => L($"{pp} PP · +{c.Extra/2-c.MenuOption} size steps · {1+c.MenuOption} targets",
                $"{pp} PP · 体型放宽 {c.Extra/2-c.MenuOption} 级 · {1+c.MenuOption} 个目标") + warning,
            PsionL2Choices.Mental => L($"{pp} PP · DC +{c.Extra / 2 - c.MenuOption} · {PsionL2Choices.MentalRadius(c.MenuOption)} ft",
                $"{pp} PP · DC +{c.Extra / 2 - c.MenuOption} · {PsionL2Choices.MentalRadius(c.MenuOption)} 尺") + warning,
            _ => baseLine,
        };
    }

    private float DrawSecondRankOptions(PsionLearning.Power p, float y) {
        bool split = PsionL2Choices.Split(p.Id);
        var row = PsionNativeSkin.Box(content, p.Id + " alternate options", 4, y, Width - 45, split ? 52 : 40);
        PsionNativeSkin.Paint(row, PsionNativeSkin.ButtonBase);
        if (split) {
            bool mental = p.Id == PsionL2Choices.Mental;
            bool hop = p.Id == PsionL3Choices.TimeHop;
            skin.Text(row, mental ? L("Save DC", "豁免 DC") : hop ? L("Allowed size", "体型上限") : L("Damage dice", "伤害骰"), 9, 0, 130, 27, 14, PsionNativeSkin.Gold);
            skin.Text(row, mental ? L("Radius", "半径") : L("Target count", "目标数"), 267, 0, 130, 27, 14, PsionNativeSkin.Gold);
            void Button(bool second, int dir, int x) {
                var button = skin.Button(row, dir < 0 ? "−" : "+2 PP", x, 2, dir < 0 ? 35 : 56, 24, () => {
                    if (InPlay(Kingmaker.Game.Instance)) PsionAugmentMenu.AdjustSplit(unit,pool,p,second,dir);
                    Refresh();
                }, PsionNativeSkin.Card, 13);
                refreshRows.Add(() => button.interactable = PsionAugmentMenu.CanAdjustSplit(unit,pool,p,second,dir));
            }
            Button(false,-1,143);Button(false,1,181);Button(true,-1,404);Button(true,1,443);
            skin.Text(row, mental ? L("Click a selected creature again to confirm.", "逐个点选生物；再点一个已选目标确认。")
                : L("Pick each target on the battlefield; the last pick confirms.", "在战场逐个点选，最后一个目标会确认显能。"),
                9, 27, 510, 23, 12, PsionNativeSkin.Muted);
            return 55;
        }
        bool animal = p.Id == PsionL2Choices.Animal;
        string[] labels = animal ? new[] { L("Strength","力量"), L("Dexterity","敏捷"), L("Constitution","体质"),
            L("Intelligence","智力"), L("Wisdom","感知"), L("Charisma","魅力") }
            : new[] { L("Acid","强酸"), L("Cold","寒冷"), L("Electric","电击"), L("Fire","火焰"), L("Sonic","音波") };
        for (int j = 0; j < labels.Length; j++) {
            int i = j;
            int Option(int prior) {
                if (!animal) return i+1;
                int bit = 1 << i;
                int next = prior ^ bit;
                if (next == 0) return prior;
                return PsionAugmentMenu.CanChooseMenu(unit,pool,p,next) ? next : bit;
            }
            var button = skin.Button(row, labels[j], 8 + (animal ? 87 : 104)*j, 5, animal ? 83 : 99, 29, () => {
                if (InPlay(Kingmaker.Game.Instance)) PsionAugmentMenu.ChooseMenu(unit,pool,p,Option(PsionAugmentMenu.Selection(unit,p.Id).MenuOption));
                Refresh();
            }, PsionNativeSkin.Card, 14);
            refreshRows.Add(() => {
                int prior = PsionAugmentMenu.Selection(unit,p.Id).MenuOption;
                bool active = animal ? (prior & (1 << i)) != 0 : prior == i+1;
                ((Image)button.targetGraphic).color = active ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card;
            });
        }
        return 43;
    }
}
