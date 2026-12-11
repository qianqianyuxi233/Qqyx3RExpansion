using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private float DrawL4Options(Transform parent, PsionLearning.Power p, float y) {
        var owner = unit;
        float used = 0f;
        int rowIndex = 0;
        void Row(Func<PsionicCastOptions, string> label) {
            int axis = rowIndex++;
            var row = PsionNativeSkin.Frame(parent, p.Id + " aug " + axis, 10, y + used, InnerW, 32,
                PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
            var message = skin.Text(row, "", 12, 0, InnerW - 116, 32, 13, PsionNativeSkin.White, fullLine: true);
            Button Make(int d, float x) => skin.Button(row, d < 0 ? "−" : "+", x, 3, 42, 26, () => {
                if (!OwnsCurrentPage(owner)) return;
                PsionAugmentMenu.NudgeL4(unit, pool, p, axis, d);
                Refresh();
            }, PsionNativeSkin.Card, 15, PsionNativeSkin.CopperSoft);
            var minus = Make(-1, InnerW - 96);
            var plus = Make(1, InnerW - 48);
            refreshRows.Add(() => {
                message.text = label(PsionAugmentMenu.Selection(unit, p.Id));
                minus.interactable = PsionAugmentMenu.CanNudgeL4(unit, pool, p, axis, -1);
                plus.interactable = PsionAugmentMenu.CanNudgeL4(unit, pool, p, axis, 1);
            });
            used += 36f;
        }

        switch (p.Id) {
            case "time-hop-mass":
                Row(c => L("Hours: ", "小时数：") + (1 + c.MenuOption));
                break;
            case PsionL5Buffer.Id:
                Row(c => L("Radius (ft): ", "半径（英尺）：") + PsionL5Buffer.Radius(c.MenuOption));
                Row(c => L("Size steps above Large: ", "超过大型的级数：") + (c.Extra - (PsionL5Buffer.HasPush(c.MenuOption) ? 4 : 0)) / 4);
                Row(c => PsionL5Buffer.HasPush(c.MenuOption) ? L("Push enabled", "已解锁推离") : L("No push", "不含推离"));
                break;
            case PsionL5Current.Id:
                Row(c => L("Primary damage dice: ", "主目标伤害骰：") + (9 + c.Extra - 4 * c.MenuOption) + "d6");
                Row(c => L("Secondary targets: ", "次目标数：") + (1 + c.MenuOption));
                break;
            case PsionL5Feedback.Id:
                Row(c => L("Boost: ", "提升：") + PsionL5Feedback.Short[PsionL5Feedback.Chosen(c.MenuOption)] + " +" + PsionL5Feedback.Total(c.MenuOption));
                for (int i = 0; i < 5; i++) {
                    int stat = i;
                    Row(c => L("Burn: ", "燃烧：") + PsionL5Feedback.Short[PsionL5Feedback.Other(c.MenuOption, stat)] + " −" + PsionL5Feedback.Points(c.MenuOption, stat));
                }
                break;
            case PsionL4Choices.Door:
                Row(c => c.MenuOption == 0 ? L("Passengers: self only", "乘客：仅自身") : L("Passengers: nearby party", "乘客：附近队友"));
                Row(c => c.Extra == 0 ? L("Standard · 7 PP", "标准动作 · 7 PP") : L("Move · 13 PP", "移动动作 · 13 PP"));
                break;
            case PsionL4Choices.Morph:
#if QQYX_3R_112
                var box = PsionNativeSkin.Frame(parent, p.Id + " forms", 10, y, InnerW, 34f + PsionL4Utility.FormCount * 33f,
                    PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
                var head = skin.Text(box, "", 12, 3, InnerW - 24, 26, 13, PsionNativeSkin.Gold, true, fullLine: true);
                refreshRows.Add(() => {
                    int selected = PsionAugmentMenu.Selection(unit, p.Id).MenuOption;
                    string titleText = selected < 0 ? L("Choose a form before manifesting", "显能前请选择形态")
                        : PsionL4Utility.FormUnlocked(unit, selected) ? L("Selected form", "当前已选择形态")
                        : L("Selected form is locked; choose another", "原选形态已锁定，请重新选择");
                    head.text = titleText + " · " + L("HD cap ", "HD 上限 ") + PsionL4Utility.FormCap(unit);
                });
                used += 30f;
                for (int i = 0; i < PsionL4Utility.FormCount; i++) {
                    int form = i;
                    if (!PsionL4Utility.FormVisible(owner,form)) continue;
                    var option = skin.Button(box, PsionL4Utility.FormOptionText(form), 8, used, InnerW - 16, 29, () => {
                        if (!OwnsCurrentPage(owner)) return;
                        PsionAugmentMenu.ChooseMetamorphosisForm(unit, pool, form);
                        Refresh();
                    }, PsionNativeSkin.Card, 13);
                    refreshRows.Add(() => {
                        bool unlocked = PsionL4Utility.FormUnlocked(unit, form);
                        bool selected = PsionAugmentMenu.Selection(unit, p.Id).MenuOption == form;
                        option.interactable = unlocked;
                        var label = option.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                        if (label != null) {
                            label.text = (selected ? "✓ " : "") + PsionL4Utility.FormOptionText(form) + (unlocked ? "" : " · " + L("Locked", "未解锁"));
                            label.color = selected ? PsionNativeSkin.Gold : unlocked ? PsionNativeSkin.White : PsionNativeSkin.Muted;
                        }
                        PsionNativeSkin.SetButtonStyle(option, selected ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card,
                            selected ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
                    });
                    used += 33f;
                }
                used += 4f;
                box.sizeDelta = new Vector2(InnerW, used);
                return used + 6f;
#else
                Row(c => PsionL4Utility.FormOptionText(c.MenuOption));
                break;
#endif
            case PsionL4Choices.Planar:
                Row(c => c.MenuOption == 0 ? L("Celestial", "天界化身") : L("Fiendish", "炼狱化身"));
                Row(c => c.Extra == 0 ? L("1 round / ML", "1 轮／ML") : L("10 min / ML (+6 PP)", "10 分钟／ML（+6 PP）"));
                break;
            case PsionL4Choices.Mindwipe:
                Row(c => L("Negative levels: ", "负向等级：") + (2 + c.MenuOption));
                Row(c => L("Save DC increase: ", "豁免 DC 增加：") + ((c.Extra - 3 * c.MenuOption) / 2));
                break;
            case PsionL4Choices.Dominate:
                Row(c => L("Creature types: ", "目标类型：") + ((c.MenuOption % 3) switch { 1 => L("Expanded", "扩展"), 2 => L("Greater", "高等"), _ => L("Humanoid", "类人生物") }));
                Row(c => L("Duration: ", "持续：") + ((c.MenuOption / 3) switch { 1 => L("1 hour", "1 小时"), 2 => L("1 day", "1 天"), 3 => L("1 day / ML", "1 天／ML"), _ => L("Concentration", "专注") }));
                Row(c => L("Targets: ", "目标数：") + PsionL4Choices.DominateCount(c.Extra, c.MenuOption));
                break;
            case PsionL4Choices.Vampire:
                Row(c => L("Delivery / secondary ability: ", "施展方式／备选属性：") + (c.MenuOption < 3 ? L("Touch", "接触") : L("Natural weapon", "天生武器")) + " / "
                    + ((c.MenuOption % 3) switch { 1 => L("WIS", "感知"), 2 => L("CHA", "魅力"), _ => L("INT", "智力") }));
                break;
            case PsionL4Choices.Crystal:
                Row(c => L("Slashing: ", "挥砍伤害：") + (2 + c.Extra - c.MenuOption) + "d4");
                Row(c => L("CON damage: ", "体质伤害：") + "1d4 + " + c.MenuOption / 2);
                break;
            case PsionL4Choices.Bonds:
            case PsionL4Choices.Twist:
                bool bonds = p.Id == PsionL4Choices.Bonds;
                Row(c => L("Size steps above Medium: ", "高于中型的体型级数：") + PsionL4Choices.Size(c.MenuOption));
                Row(c => (bonds ? L("Save / escape DC: +", "豁免／挣脱 DC：+") : L("Extra displacement (ft): ", "额外位移（英尺）："))
                    + (bonds ? PsionL4Choices.Second(c.MenuOption) : 5 * PsionL4Choices.Second(c.MenuOption)));
                Row(c => (bonds ? L("Ongoing damage: ", "每轮伤害：") : L("Damage: ", "伤害："))
                    + ((bonds ? 1 : 5) + c.Extra / 2 - PsionL4Choices.Size(c.MenuOption) - PsionL4Choices.Second(c.MenuOption)) + "d6");
                break;
            case PsionL4Choices.Breath:
                Row(c => ((c.Extra / 2) switch {
                    1 => L("Shaking sonic cone", "战栗音波锥"),
                    2 => L("Force line", "力场直线"),
                    3 => L("Deafening sonic cone", "耳聋音波锥"),
                    4 => L("Desiccation cone", "脱水锥"),
                    _ => L("Blinding cone", "致盲锥")
                }) + " · " + (7 + c.Extra) + " PP");
                break;
        }
        return used + 4f;
    }
}
