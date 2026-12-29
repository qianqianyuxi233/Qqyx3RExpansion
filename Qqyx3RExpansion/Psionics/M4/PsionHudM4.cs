using Kingmaker.EntitySystem.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private bool studyExpandedKnowledge;
    private string openFeatsFor;

    private int NextExpandedSlot(UnitEntityData owner) {
        int slots = PsionM4Expanded.Slots(owner);
        var picks = PsionM4Expanded.Choices(owner);
        for (int i = 1; i <= slots; i++) if (!picks.ContainsKey(i)) return i;
        return 0;
    }

    private bool StudyExtra => learning && studyExpandedKnowledge && PsionM4Expanded.Slots(unit) > 0;

    private float DrawM4StudySwitcher(float y) {
        if (!learning || PsionM4Expanded.Slots(unit) <= 0) return 0f;
        var who = unit;
        var line = PsionNativeSkin.Frame(content, "M4 learning source", 8, y, CardW, 40, PsionNativeSkin.CardAlt, PsionNativeSkin.Stroke);
        float halfW = (CardW - 24f) * 0.5f;
        skin.Button(line, L("Class picks", "职业名额"), 8, 5, halfW, 30, () => {
            if (!OwnsCurrentPage(who)) return;
            studyExpandedKnowledge = false; pending = learnNotice = variantsFor = null; Refresh();
        }, StudyExtra ? PsionNativeSkin.Deep : PsionNativeSkin.ButtonActive, 13,
            StudyExtra ? PsionNativeSkin.Stroke : PsionNativeSkin.Gold, pill: true);
        skin.Button(line, L("Expanded Knowledge", "扩展知识"), 16 + halfW, 5, halfW, 30, () => {
            if (!OwnsCurrentPage(who)) return;
            studyExpandedKnowledge = true; pending = learnNotice = variantsFor = null; Refresh();
        }, StudyExtra ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Deep, 13,
            StudyExtra ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke, pill: true);
        return 46f;
    }

    private float DrawM4Casting(Transform parent, PsionLearning.Power power, float y) {
        var owner = unit;
        int max = PsionM4Overchannel.Max(owner);
        bool canEmpower = PsionM4Feats.HasEmpower(owner) && PsionM4Empower.Supports(power.Id);
        bool canDelay = PsionM4Feats.HasDelay(owner) && PsionM4Delay.Supports(power.Id);
        bool canMax = PsionM4Metapsionics.Has(owner, PsionM4Metapsionics.Maximize) && PsionM4Metapsionics.MaximizeSupports(power.Id);
        bool canQuick = PsionM4Metapsionics.Has(owner, PsionM4Metapsionics.Quicken) && PsionM4Metapsionics.QuickenSupports(power.Id)
            && power.Ability?.ActionType == Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Standard;
        bool canTwin = PsionM4Metapsionics.Has(owner, PsionM4Metapsionics.Twin) && PsionM4Metapsionics.TwinSupports(power.Id);
        bool canBolster = PsionM4Metapsionics.Has(owner, PsionM4Bolster.Feature) && PsionM4Bolster.Supports(power.Id);
        bool hasFeats = canBolster || max > 0 || canEmpower || canDelay || canMax || canQuick || canTwin;
        if (!hasFeats && pool.Implants == 0) return 0f;

        bool isOpen = hasFeats && openFeatsFor == power.Id;
        var line = PsionNativeSkin.Frame(parent, power.Id + " feat settings", 10, y, InnerW, 34,
            PsionNativeSkin.Deep, PsionNativeSkin.Stroke);
        var caption = skin.Text(line, "", 12, 0, InnerW - 144, 34, 13, PsionNativeSkin.Muted, fullLine: true);
        if (hasFeats) {
            skin.Button(line, isOpen ? L("Cast feats ▴", "显能专长 ▴") : L("Cast feats ▾", "显能专长 ▾"),
                InnerW - 126, 4, 118, 26, () => {
                    if (!OwnsCurrentPage(owner)) return;
                    openFeatsFor = openFeatsFor == power.Id ? null : power.Id; Refresh();
                }, isOpen ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card, 13,
                isOpen ? PsionNativeSkin.Gold : PsionNativeSkin.CopperSoft, pill: true);
        }
        refreshRows.Add(() => {
            var c = PsionM4CastSettings.Read(owner, power.Id);
            string tags = (c.Overchannel > 0 ? $" · ML +{c.Overchannel}" : "") +
                (c.Empowered ? L(" · Empower", " · 强效") : "") +
                (c.Extended ? L(" · Extend", " · 延时") : "") +
                (c.Maximized ? L(" · Maximize", " · 极效") : "") +
                (c.Quickened ? L(" · Quicken", " · 瞬发") : "") +
                (c.Twinned ? L(" · Twin", " · 双发") : "") +
                (c.Bolstered ? L(" · Bolster", " · 增效") : "");
            int extra = PsionAugmentMenu.Extra(owner, power.Id);
            int link = PsionicManifesting.LinkCredit(extra, pool.AvailableLinks);
            int price = power.Cost + extra + c.MetaCost - link;
            caption.text = L("Cost ", "本次预算 ") + price + " PP" + tags
                + (link > 0 ? L($" · Link +{link}", $" · 梦晶增幅 +{link}") : "");
        });
        if (!isOpen) return 40f;

        var body = PsionNativeSkin.Frame(parent, power.Id + " feat controls", 10, y + 36f, InnerW, canBolster ? 148 : 112,
            PsionNativeSkin.Deep, PsionNativeSkin.CopperSoft);
        var msg = skin.Text(body, "", 12, canBolster ? 116 : 80, InnerW - 24, 26, 13, PsionNativeSkin.Gold, fullLine: true);
        void Change(int choice) {
            if (!OwnsCurrentPage(owner)) return;
            var current = PsionM4CastSettings.Read(owner, power.Id);
            var next = choice switch {
                0 when max > 0 => current with { Overchannel = (current.Overchannel + 1) % (max + 1) },
                1 when canEmpower => current with { Empowered = !current.Empowered },
                2 when canDelay => current with { Extended = !current.Extended },
                3 when canMax => current with { Maximized = !current.Maximized },
                4 when canQuick => current with { Quickened = !current.Quickened },
                5 when canTwin => current with { Twinned = !current.Twinned },
                6 when canBolster => current with { Bolstered = !current.Bolstered },
                _ => current,
            };
            if (next.MetaCount > PsionM4Metapsionics.Capacity(owner)) {
                msg.text = L("Turn off another metapsionic feat first.", "请先关闭另一项超能专长。");
                msg.color = PsionNativeSkin.Crimson;
                return;
            }
            PsionM4CastSettings.Set(owner, power.Id, next);
            Refresh();
        }

        float btnW = (InnerW - 32f) / 3f;
        Button over = max > 0 ? skin.Button(body, L("Overchannel", "超限显能"), 8, 8, btnW, 30, () => Change(0), PsionNativeSkin.Card, 12) : null;
        Button empower = canEmpower ? skin.Button(body, L("Empower", "强效"), 16 + btnW, 8, btnW, 30, () => Change(1), PsionNativeSkin.Card, 13) : null;
        Button delay = canDelay ? skin.Button(body, L("Extend", "延时"), 24 + btnW * 2, 8, btnW, 30, () => Change(2), PsionNativeSkin.Card, 13) : null;
        Button maxed = canMax ? skin.Button(body, L("Maximize", "极效"), 8, 44, btnW, 30, () => Change(3), PsionNativeSkin.Card, 13) : null;
        Button quick = canQuick ? skin.Button(body, L("Quicken", "瞬发"), 16 + btnW, 44, btnW, 30, () => Change(4), PsionNativeSkin.Card, 13) : null;
        Button twin = canTwin ? skin.Button(body, L("Twin", "双发"), 24 + btnW * 2, 44, btnW, 30, () => Change(5), PsionNativeSkin.Card, 13) : null;

        Button bolster = canBolster ? skin.Button(body, L("Bolster", "增效"), 8, 80, btnW, 30, () => Change(6), PsionNativeSkin.Card, 13) : null;

        refreshRows.Add(() => {
            var c = PsionM4CastSettings.Read(owner, power.Id);
            int selfDamage = PsionM4Overchannel.DamageDice(owner, c.Overchannel);
            void PaintToggle(Button b, string txt, bool active) {
                if (b == null) return;
                var lbl = b.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                if (lbl != null) lbl.text = txt;
                PsionNativeSkin.SetButtonStyle(b, active ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card,
                    active ? PsionNativeSkin.Gold : PsionNativeSkin.Stroke);
            }
            PaintToggle(over, L("Overchannel", "超限显能") + (c.Overchannel == 0 ? " · " + L("Off", "关闭")
                : $" +{c.Overchannel} / " + (selfDamage == 0 ? L("no damage", "无伤害") : $"{selfDamage}d8")), c.Overchannel > 0);
            PaintToggle(empower, L("Empower", "强效") + (c.Empowered ? " +2 PP" : " · " + L("Off", "关闭")), c.Empowered);
            PaintToggle(delay, L("Extend", "延时") + (c.Extended ? " +2 PP" : " · " + L("Off", "关闭")), c.Extended);

            string State(bool enabled, int cost) => enabled ? " +" + cost + " PP" : " · " + L("Off", "关闭");
            PaintToggle(maxed, L("Maximize", "极效") + State(c.Maximized, 4), c.Maximized);
            PaintToggle(quick, L("Quicken", "瞬发") + State(c.Quickened, 6), c.Quickened);
            PaintToggle(twin, L("Twin", "双发") + State(c.Twinned, 6), c.Twinned);
            PaintToggle(bolster, L("Bolster", "增效") + State(c.Bolstered, 2), c.Bolstered);
            msg.color = PsionNativeSkin.Muted;
            msg.text = L($"Metapsionic feats: {c.MetaCount}/{PsionM4Metapsionics.Capacity(owner)}",
                $"超能专长：{c.MetaCount}/{PsionM4Metapsionics.Capacity(owner)}");
        });
        return canBolster ? 190f : 154f;
    }
}
