using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using TMPro;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    // Use the same planner as casting; this does not create facts, pay PP, or roll dice.
    private float DrawAugmentPreview(Transform parent, PsionLearning.Power power, BlueprintAbility blueprint, UnitEntityData owner, float y) {
        var box = PsionNativeSkin.Frame(parent, power.Id + " effect preview", 10, y, InnerW, 44,
            PsionNativeSkin.Obsidian, new Color(PsionNativeSkin.CopperSoft.r, PsionNativeSkin.CopperSoft.g, PsionNativeSkin.CopperSoft.b, 0.7f));
        PsionNativeSkin.Plate(box, "Preview Accent", 1, 5, 2, 34, PsionNativeSkin.Gold);
        var label = skin.Text(box, "", 12, 3, InnerW - 22, 38, 12, PsionNativeSkin.Gold);
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Ellipsis;
        var rootAbility = owner.Abilities.GetAbility(blueprint)?.Data;
        var leaves = Variants(blueprint);
        var options = rootAbility == null ? Array.Empty<AbilityData>() : leaves.Length == 0 ? new[] { rootAbility }
            : leaves.Select(v => new AbilityData(rootAbility, v))
                .OrderBy(x => PsionicAbilityAdapter.Mark(x)?.FixedExtraPoints ?? int.MaxValue).ToArray();
        var hint = RuleSummary(blueprint.Description);
        object previous = null;
        refreshRows.Add(() => {
            var choice = PsionAugmentMenu.Selection(owner, power.Id);
            var state = (choice, PsionM4CastSettings.Read(owner, power.Id), PsionClass.EffectiveManifestingLevel(owner),
                Psiotheurgist.PowerML(owner,power.Id), owner.Stats.Intelligence.ModifiedValue, pool.Available, pool.AvailableLinks);
            if (object.Equals(previous, state)) return;
            previous = state;
            var picked = options.FirstOrDefault(data => PsionicAbilityAdapter.TryPlan(data, out _, PsionicAbilityAdapter.SelectedChoice(data)));
            if (picked == null || !PsionicAbilityAdapter.TryPlan(picked, out var plan, PsionicAbilityAdapter.SelectedChoice(picked))) {
                label.text = L("Rules: ", "效果：") + hint;
                label.color = PsionNativeSkin.Muted;
                return;
            }
            var value = PreviewValue(plan, picked);
            var marks = new List<string>();
            if (plan.Quickened) marks.Add(L("swift", "迅捷动作"));
            if (plan.Extended) marks.Add(L("duration ×2", "持续×2"));
            if (plan.Twinned) marks.Add(L("two applications", "双发结算两次"));
            if (plan.Maximized && plan.Empowered) marks.Add(L("max + half normal roll", "最大值＋另掷一次取一半"));
            else if (plan.Maximized) marks.Add(L("maximized", "极效取最大值"));
            else if (plan.Empowered) marks.Add(L("empowered", "强效叠加一半"));
            if (plan.Bolstered) marks.Add(L("Bolster: +2 per damage die", "增效：每伤害骰 +2"));
            marks.Add($"{plan.TotalCost} PP");
            bool shortPp = plan.TotalCost > pool.Available;
            if (shortPp) marks.Add(L("insufficient PP", "PP 不足"));
            label.color = shortPp ? PsionNativeSkin.Crimson : PsionNativeSkin.Gold;
            label.text = (leaves.Any(v => v.GetComponent<PsionicAbilityComponent>()?.FixedExtraPoints > 0)
                ? L("Standard variant: ", "普通档：") : L("Selected: ", "当前：")) + (value ?? hint) + "  ·  " + string.Join(" · ", marks);
        });
        return 50f;
    }

    private static string RuleSummary(string description) {
        var raw = System.Text.RegularExpressions.Regex.Replace(description ?? "", "<[^>]*>|\\{[^}]*\\}", "");
        var sections = raw.Replace("\\n", "\n").Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        var text = sections.FirstOrDefault(x => x.Trim().Length > 12)?.Trim() ?? raw.Trim();
        if (text.Length <= 88) return text;
        int stop = text.IndexOfAny(new[] { '。', '；' }, 44);
        return stop > 0 && stop < 88 ? text.Substring(0, stop + 1) : text.Substring(0, 88) + "…";
    }

    private string PreviewValue(ManifestPlan p, AbilityData data) {
        int ml = p.Source.ManifesterLevel, e = p.Cost - p.Power.BaseCost, m = p.MenuOption;
        string N(string en, string cn, int n) => L(en, cn) + n;
        string R(int n) => L($"{n} rounds", $"{n} 轮");
        string M(int n) => L($"{n} min", $"{n} 分钟");
        string H(int n) => L($"{n} h", $"{n} 小时");
        string Roll(int n, int sides = 6) => $"{n}d{sides}" + (p.Bolstered ? $" + {2 * Math.Max(0,n)}" : "");
        string D(int n, int sides = 6) => L("base ", "基础 ") + Roll(n,sides);
        string DC() => " · DC " + p.DifficultyClass;
        return p.Power.Id switch {
            PsionAzataMythicBook.Strike or PsionAzataMythicBook.Heart => N("Rerolls, keep highest: ", "累计重骰取高：", PsionAzataMythicBook.Rerolls(e)) + " / " + R(ml),
            PsionAzataMythicBook.Swerve => N("Enemy rerolls, keep lowest: ", "敌方累计重骰取低：", PsionAzataMythicBook.Rerolls(e)) + " / " + R(ml),
            PsionAzataMythicBook.Dance => N("BAB target: ", "基本攻击加值：", data.Caster.Progression.CharacterLevel + e / 2) + " / " + R(ml),
            PsionAzataMythicBook.Time => N("Extra standard actions / round: ", "每轮额外标准动作：", PsionAzataTimeActions.ExtraActions(e)) + " / " + R(ml),
            PsionAzataMythicBook.Prism => N("All six ability scores: +", "六项属性神秘加值 +", 6 + e / 2) + " / " + R(ml),
            PsionL10.Iron => (Main.ExpandedPsionicsEnabled
                ? L($"Fast healing 12; mystic AC, saves and SR +{PsionL10.DefenseBonus(e)}", $"快速治疗 12；AC、豁免及法抗神秘加值 +{PsionL10.DefenseBonus(e)}")
                : L($"Fast healing 12; AC, saves and SR +{PsionL10.DefenseBonus(e)}", $"快速治疗 12；AC、豁免及法抗 +{PsionL10.DefenseBonus(e)}")) + " / " + R(ml),
            PsionL10.Destruction => D(p.Effect.DamageDice) + L(" in 20 ft; includes allies", "；20 英尺内含友军") +
                (Main.ExpandedPsionicsEnabled ? L("; 5 damage types", "；5 种伤害类型") : ""),
            PsionL10.Slash => (Main.ExpandedPsionicsEnabled
                ? L("Will failure: death; success: ", "意志失败：死亡；成功：") + D(p.Effect.DamageDice) + L(" slashing", " 挥砍")
                : D(p.Effect.DamageDice) + L(" slashing; stun 1 round", " 挥砍；眩晕 1 轮")) + DC(),
#if QQYX_3R_112
            PsionL10LegendaryDispel.Id => N("Dispel and counter: d20 + ", "解除及反制：d20＋",
                PsionL10LegendaryDispel.CheckBonus(ml, e)) + (Main.ExpandedPsionicsEnabled ? L("; first counter per round free action", "；每轮首次反制为自由动作") : ""),
#endif
            "vigor" => N("Temporary HP ", "临时生命 ", 5 * p.Cost) + " · " + M(ml),
            "inertial-armor" => N("Armor AC +", "护甲 AC +", 4 + e / 2 + PsionMythicAbilities.ArmorBonus(data.Caster.Unit, data.Caster.Unit, false)) + " · " + H(ml),
            "force-screen" => N("Shield AC +", "盾牌 AC +", 4 + e / 4) + " · " + M(ml),
            "biofeedback" => N("DR ", "伤害减免 ", 2 + e / 3) + "/— · " + M(ml),
            "defensive-precognition" => N("AC and saves +", "AC 和豁免 +", 1 + (e - (data.Blueprint.ActionType == Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Swift ? 6 : 0)) / 3) + " · " + M(ml),
            "thicken-skin" => N("Natural armor enhancement +", "天生护甲增强 +", 1 + (e - (data.Blueprint.ActionType == Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Swift ? 6 : 0)) / 3) + " · " + M(10 * ml),
            "offensive-precognition" => N("Attack bonus +", "攻击检定 +", 1 + (e - (data.Blueprint.ActionType == Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Swift ? 6 : 0)) / 3) + " · " + M(ml),
            "psionic-charm" => (m >= 3 ? L($"{ml} days", $"{ml} 天") : H(ml)) + DC(),
            "astral-construct" => N("Construct tier ", "构装体阶级 ", (p.Cost + 1) / 2) + " · " + R(ml),
            "entangling-ectoplasm" => L($"+{e / 2} size steps", $"体型上限提高 {e / 2} 级") + " · " + R(5),
            "deceleration" => L($"+{e / 2} size steps; half speed", $"体型上限提高 {e / 2} 级；速度减半") + " · " + M(ml) + DC(),
            "demoralize" => N("Radius (ft) ", "半径（尺）", 30 + 5 * (e / 2)) + DC(),
            "brain-lock" => L($"Target tier {1 + e / 2} · concentrate", $"目标类型档 {1 + e / 2} · 需维持专注") + DC(),
            "animal-affinity" => L($"Selected scores: {PsionL2Choices.BitCount(m)} × +4", $"所选属性：{PsionL2Choices.BitCount(m)} 项各 +4") + " · " + M(ml),
            "dimension-swap" => L($"+{e / 2} size steps", $"体型上限提高 {e / 2} 级"),
            "dimension-door-psionic" => e >= 6 ? L("Move action", "移动动作") : L("Standard action", "标准动作"),
            "planar-apotheosis" => N("Spell resistance ", "法术抗力 ", 5 + ml) + " · " + (e >= 6 ? M(10 * ml) : R(ml)),
            "energy-current" => D(9 + e - 4 * m) + L($" · {1 + m} secondary targets", $" · {1 + m} 个次目标") + DC(),
            "time-hop-mass" => H(1 + m),
            "temporal-reiteration" => L("Extends eligible effects by one round", "符合条件的效果延长 1 轮"),
            "empathic-transfer-hostile" => N("Maximum transferred HP ", "转移生命上限 ", m > 0 ? Math.Min(m, Math.Min(90, 50 + 10 * (e >= 6 ? e - 6 : e))) : Math.Min(90, 50 + 10 * (e >= 6 ? e - 6 : e))),
            "crystal-shard" => D(1 + e),
            "control-object" => D(1) + $" + {p.Source.KeyModifier}",
            "matter-agitation" => L($"1 fixed / {Roll(1,4)} / {Roll(1)} each later round", $"首轮固定1 / 次轮 {Roll(1,4)} / 此后每轮 {Roll(1)}"),
            "burrowing-bonds" => PsionL4Control.BondsOption(e,m,out _,out _,out int ongoing) ? D(3)+L($"; {Roll(ongoing+1)} per round",$"；之后每轮 {Roll(ongoing+1)}") : null,
            "gemstone-breath" => D(2+2*(e/2)) + L(" per release"," / 每次释放"),
            "recall-death" => L($"On successful save {Roll(5)}; otherwise death",$"豁免成功 {Roll(5)}；否则死亡"),
            "assimilate" => D(20),
            "energy-ray" => D(1 + e) + L(" before element modifiers", "（能量类型修正前）"),
            "mind-thrust" => D(1 + e, 10) + DC(),
            "energy-missile" => D(3 + e) + L(" per target; element modifies", " /每目标，元素修正另计"),
            "recall-agony" => D(2 + e) + DC(),
            "swarm-of-crystals" => D(3 + e, 4),
            "ego-whip" => D(1 + e / 4, 4) + L(" CHA damage", " 魅力伤害") + DC(),
            "energy-stun" => D(1 + e) + L(" before element modifiers", "（能量类型修正前）"),
            "concussion-blast" => D(1 + e / 2 - m) + L($" · {1 + m} targets", $" · {1 + m} 个目标"),
            "inflict-pain" => L($"Up to {1 + e / 2} targets", $"最多 {1 + e / 2} 个目标") + DC(),
            "mental-disruption" => N("Radius (ft) ", "半径（尺）", 10 + 5 * m) + DC(),
            "foresee-danger" => N("Next save +", "下一次豁免 +", 4 + e),
            "psionic-repair-damage" => D(3 + e / 2, 8) + $" + {ml} HP",
            "amethyst-burst" => D(2 + e / 2) + DC(),
            "crystalstorm" => D(2 + e - m, 4) + L($" · CON 1d4 + {m / 2}", $" · 体质 1d4 + {m / 2}"),
            "energy-push" => D(2 + e / 2) + L(" on hit or collision", "（命中或撞击）"),
            "body-adjustment" => D(1 + e / 2, 12) + " HP",
            "body-purification" => N("Ability damage healed ", "恢复属性伤害 ", 2 + e),
            "dispel-psionics" => N("Dispel check: d20 + ", "解除检定：d20 + ", Math.Min(ml, 10) + 2 * e),
            "energy-bolt" or "energy-burst" or "energy-cone" => D(5 + e) + L(" before element modifiers", "（能量类型修正前）"),
            "energy-retort" => D(4) + " · " + M(ml + e),
            "energy-wall" => R(ml) + L($" · {Roll(2)} ongoing, energy modifiers additional", $" · 每轮 {Roll(2)}，元素加值另计"),
            "mental-barrier" => N("Deflection AC +", "偏斜 AC +", 4 + m) + " · " + R(1 + e - 4 * m),
            "psionic-blast" => L("Stun ", "震慑 ") + R(1 + e / 2) + DC(),
            "touchsight" => N("Range (ft) ", "范围（尺）", 60 + 10 * (e / 2)) + " · " + M(ml),
            "time-hop" => L($"{1 + m} targets", $"{1 + m} 个目标") + " · " + R(ml) + DC(),
            "energy-ball" => D(7 + e) + L(" before element modifiers", "（能量类型修正前）"),
            "energy-flash" => D(5 + e) + L(" before element modifiers", "（能量类型修正前）"),
            "empathic-feedback" => N("Retaliation cap ", "单次反伤上限 ", 5 + e) + " · " + M(10 * ml),
            "death-urge" => R(1 + e / 4) + DC(),
            "intellect-fortress" => R(1 + e) + L(" · halves eligible damage", " · 适用伤害减半"),
            "hail-of-crystals" => D(9 + e, 4) + L($" burst; direct hit additionally {Roll(5,4)}", $" 爆发；直接命中另加 {Roll(5,4)}"),
            "baleful-teleport" => D(9 + e) + DC() + L($" · penetration +{e / 2}", $" · 穿抗 +{e / 2}"),
            "celestial-conduit" => D(9 + e) + L($" (constructs {Roll(5+e)})", $"（构装体 {Roll(5+e)}）") + DC(),
            "power-resistance" => N("Spell resistance ", "法术抗力 ", 12 + ml) + " · " + M(ml),
            "tower-of-iron-will" => N("Mind-affecting SR ", "影响心灵法抗 ", 19 + e) + " · " + R(1 + e),
            "psychotic-break" => R(ml) + DC(),
            "psychic-crush" => D(3 + e / 2) + L(" on successful save", " 豁免成功时"),
            "cranial-deluge" => D(18) + DC(),
            "disintegrate-psionic" => D(22 + 2 * e) + L($"; {Roll(5)} on successful save", $"；豁免成功 {Roll(5)}") + DC(),
            "energy-barrage" => D(5 + e / 4) + L(" per burst ×3", " /每处，共 3 处") + DC(),
            "stygian-bolt" => L($"{1 + e / 4}d4 negative levels", $"{1 + e / 4}d4 个负向等级") + DC(),
            "energy-trap" => D(5 + e) + L(" initial burst before element modifiers", " 初爆，元素修正前"),
            "inconstant-location" => R(10 + e),
            "psionic-banishment" => N("Maximum total HD ", "总生命骰上限 ", 2 * ml) + DC(),
            "temporal-acceleration" => N("Extra turns ", "额外回合 ", 1 + e / 4),
            "oak-body" => M(ml + e),
            "ultrablast" => D(13 + e) + DC(),
            "tornado-blast" => D(Math.Min(24, 17 + e)) + L($" burst; direct hit additionally {Roll(8)}", $" 爆发；直接命中另加 {Roll(8)}") + DC(),
            "microcosm" => L($"HP limits: {100 + 10 * e} single / {30 + 10 * e} each / {300 + 10 * e} total", $"HP 上限：单体 {100 + 10 * e} / 群体每个 {30 + 10 * e} / 合计 {300 + 10 * e}"),
            "stygian-conflagration" => L($"1d4 + {e / 2} negative levels", $"1d4＋{e / 2} 个负向等级"),
            _ => null,
        };
    }
}
