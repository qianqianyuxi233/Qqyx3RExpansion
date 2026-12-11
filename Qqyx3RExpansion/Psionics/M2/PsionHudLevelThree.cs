using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private static bool UsesThirdRankOptions(string id) => PsionL3Choices.EnergyMenu(id)
        || id is PsionL3Choices.Purification or PsionL3Choices.Barrier or PsionL3Choices.Transfer;

    private float DrawThirdRankOptions(Transform parent, PsionLearning.Power p, float y) {
        var owner = unit;
        var box = PsionNativeSkin.Frame(parent, p.Id + " menu", 10, y, InnerW, 40, PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
        PsionicCastOptions Selected() => PsionAugmentMenu.Selection(unit, p.Id);

        void Button(string label, float x, float w, Func<int, int> onClick, Func<int, bool> active, bool pill = true) {
            var b = skin.Button(box, label, x, 6, w, 28, () => {
                if (!OwnsCurrentPage(owner)) return;
                PsionAugmentMenu.ChooseMenu(unit, pool, p, onClick(Selected().MenuOption));
                Refresh();
            }, PsionNativeSkin.Card, 13, pill: pill);
            refreshRows.Add(() => {
                int m = Selected().MenuOption;
                b.interactable = PsionAugmentMenu.CanChooseMenu(unit, pool, p, onClick(m));
                bool isOn = active(m);
                PsionNativeSkin.SetButtonStyle(b, isOn ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card,
                    isOn ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
            });
        }

        if (p.Id == PsionL3Choices.Barrier) {
            Button(L("+4 AC", "+4 防御"), 10, 140, _ => 0, m => m == 0);
            Button(L("+5 AC (+4 PP)", "+5 防御（另加 4 PP）"), 158, 212, _ => 1, m => m == 1);
            var info = skin.Text(box, "", 382, 0, InnerW - 394, 40, 13, PsionNativeSkin.Gold, true, TextAlignmentOptions.MidlineRight, fullLine: true);
            refreshRows.Add(() => {
                var c = Selected();
                info.text = L($"{1 + c.Extra - 4 * c.MenuOption} rounds · Swift", $"{1 + c.Extra - 4 * c.MenuOption} 轮 · 迅捷");
            });
        } else if (p.Id == PsionL3Choices.Transfer) {
            Button(L("Auto", "自动"), 8, 72, _ => 0, m => m == 0);
            Button("-10", 86, 54, m => Math.Max(0, m - 10), _ => false, false);
            Button("-1", 146, 50, m => Math.Max(0, m - 1), _ => false, false);
            Button("+1", 202, 50, m => Math.Min(90, m + 1), _ => false, false);
            Button("+10", 258, 56, m => Math.Min(90, m + 10), _ => false, false);
            var info = skin.Text(box, "", 322, 0, InnerW - 332, 40, 13, PsionNativeSkin.Muted, false, TextAlignmentOptions.MidlineRight, fullLine: true);
            refreshRows.Add(() => {
                var c = Selected();
                string amount = c.MenuOption == 0 ? L("Auto", "自动") : c.MenuOption.ToString();
                info.text = L($"{amount} HP · touch {5 + c.Extra} / area {11 + c.Extra} PP",
                    $"{amount} HP · 接触 {5 + c.Extra}／扩散 {11 + c.Extra} PP");
            });
        } else {
            string[] names = p.Id == PsionL3Choices.Purification
                ? new[] { L("Strength", "力量"), L("Dexterity", "敏捷"), L("Constitution", "体质"), L("Intelligence", "智力"), L("Wisdom", "感知"), L("Charisma", "魅力") }
                : new[] { L("Cold", "寒冷"), L("Electricity", "电击"), L("Fire", "火焰"), L("Sonic", "音波") };
            float gap = 6f;
            float w = (InnerW - 16f - gap * (names.Length - 1)) / names.Length;
            for (int j = 0; j < names.Length; j++) {
                int i = j + 1;
                Button(names[j], 8 + (w + gap) * j, w, _ => i, m => m == i);
            }
        }
        return 46f;
    }
}
