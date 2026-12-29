#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;
using Qqyx3RExpansion.Reactions;
using UnityEngine;

namespace Qqyx3RExpansion.Counterspells;

internal static class CounterspellContent {
    private const string Prefix = "adaf0a4e1797477db40497e99fb4";
    internal const string DispelMagicGuid = Prefix + "1001", GreaterDispelMagicGuid = Prefix + "1002",
        BattlemagicPerceptionGuid = Prefix + "1003", BattlemagicPerceptionBuffGuid = Prefix + "1004",
        DismissBattlemagicPerceptionGuid = Prefix + "1005", DispelMagicTargetGuid = Prefix + "1011", DispelMagicAreaGuid = Prefix + "1012",
        DispelMagicCounterGuid = Prefix + "1013", GreaterDispelMagicTargetGuid = Prefix + "1021", GreaterDispelMagicAreaGuid = Prefix + "1022",
        GreaterDispelMagicCounterGuid = Prefix + "1023", DispelPsionicsCounterGuid = Prefix + "1031";
    private const string StockDispel = "92681f181b507b34ea87018e8f7a528a", StockGreaterDispel = "f0f761b808dc4b149b08eaf44b99f633";
    internal static bool Ready { get; private set; }
    internal static BlueprintBuff BattlemagicPerceptionBuff { get; private set; }

    internal static bool IsDispelCounterVariant(BlueprintAbility ability) => ability?.AssetGuid.ToString() is
        DispelMagicCounterGuid or GreaterDispelMagicCounterGuid or DispelPsionicsCounterGuid or PsionL10LegendaryDispel.CounterGuid or PsionL10LegendaryDispel.FreeCounterGuid;
    internal static bool TryGetDispelCap(BlueprintAbility ability, out int cap) {
        cap = ability?.AssetGuid.ToString() switch {
            DispelMagicGuid or DispelMagicTargetGuid or DispelMagicAreaGuid or DispelMagicCounterGuid
                or PsionL3Control.DispelBp or PsionL3Control.DispelUnit or PsionL3Control.DispelArea or DispelPsionicsCounterGuid => 10,
            PsionL10LegendaryDispel.Blueprint or PsionL10LegendaryDispel.TargetGuid or PsionL10LegendaryDispel.AreaGuid
                or PsionL10LegendaryDispel.CounterGuid or PsionL10LegendaryDispel.FreeCounterGuid => PsionL10LegendaryDispel.UnlimitedNativeCasterLevel,
            GreaterDispelMagicGuid or GreaterDispelMagicTargetGuid or GreaterDispelMagicAreaGuid or GreaterDispelMagicCounterGuid => 20,
            _ => 0,
        };
        return cap != 0;
    }
    internal static bool IsPsionicDispel(BlueprintAbility ability) => ability?.AssetGuid.ToString() is
        PsionL3Control.DispelBp or PsionL3Control.DispelUnit or PsionL3Control.DispelArea or DispelPsionicsCounterGuid;

    internal static void Configure() {
        if (Ready) return;
        MakeDispel(false);
        MakeDispel(true);
        MakeBattlemagicPerception();
        Ready = true;
    }

    private static void MakeDispel(bool greater) {
        var root = greater ? GreaterDispelMagicGuid : DispelMagicGuid;
        var target = greater ? GreaterDispelMagicTargetGuid : DispelMagicTargetGuid;
        var area = greater ? GreaterDispelMagicAreaGuid : DispelMagicAreaGuid;
        var counter = greater ? GreaterDispelMagicCounterGuid : DispelMagicCounterGuid;
        int cap = greater ? 20 : 10;
        var vanilla = BlueprintTool.Get<BlueprintAbility>(greater ? StockGreaterDispel : StockDispel);
        var icon = greater ? IconLoader.Load("Art2026/greater_dispel_magic_3r.png") : IconLoader.Load("Art2026/dispel_magic_3r.png");
        var en = greater ? "Greater Dispel Magic (3.5)" : "Dispel Magic (3.5)";
        var zh = greater ? "高等解除魔法（3R）" : "解除魔法（3R）";
        var key = greater ? "GreaterDispel" : "Dispel";
        string enDesc = $"Check d20 + caster level (up to +{cap}) against 11 + the effect's caster level. Target: attempt to remove every eligible spell and psionic effect on one creature. Area: attempt to remove up to one effect per creature in a 20-foot radius, starting with the highest caster level, and dispel eligible persistent spells centered there. Counterspell is available in an active counterspell window.";
        string zhDesc = $"解除检定为 d20＋施法者等级（最多 +{cap}），DC 为 11＋效果的施法者等级。目标：尝试解除一个生物身上所有可解除的法术及灵能。区域：在 20 英尺半径内，从施法者等级最高的效果开始尝试，每个生物最多解除一个效果；也可尝试解除起点位于范围内的持续法术。反制法术须在反制时机使用。";
        var desc = PsionClass.L("Counterspell." + key + ".Description", enDesc, zhDesc);
        var parent = Spell(key, root, en, zh, icon, AbilityRange.Medium).SetDescription(desc)
            .AddComponent(new AbilityVariants { m_Variants = new[] { AbilityRef(target), AbilityRef(area), AbilityRef(counter) } });
        Spell(key + ".Target", target, en + ": Target", zh + "：目标", icon, AbilityRange.Medium)
            .SetDescription(desc).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .OnConfigure(bp => bp.m_Parent = AbilityRef(root))
            .AddComponent(Run(new QqyxThreeRDispelAction { Cap = cap })).Configure();
        Spell(key + ".Area", area, en + ": Area", zh + "：区域", icon, AbilityRange.Medium)
            .SetDescription(desc).SetCanTargetPoint(true)
            .OnConfigure(bp => bp.m_Parent = AbilityRef(root))
            .AddComponent(new PsionL3DispelRadius())
            .AddComponent(Run(new QqyxThreeRDispelAction { Cap = cap, Area = true })).Configure();
        Spell(key + ".Counter", counter, "Counterspell", "反制法术", icon, AbilityRange.Medium)
            .SetDescription(CounterDescription).SetCanTargetEnemies(true)
            .OnConfigure(bp => bp.m_Parent = AbilityRef(root))
            .AddComponent(new QqyxCounterspellOnly()).Configure();

        // Keep the original game spells, their spell lists, and enemy scripts intact.
        var lists = new HashSet<BlueprintGuid>();
        foreach (var component in vanilla.GetComponents<SpellListComponent>()) {
            if (component.SpellList is not { } list || !lists.Add(list.AssetGuid)) continue;
            parent.AddToSpellList(component.SpellLevel, BlueprintTool.GetRef<BlueprintSpellListReference>(list.AssetGuid.ToString()));
        }
        parent.Configure();
    }

    internal static Kingmaker.Localization.LocalizedString CounterDescription =>
        PsionClass.L("Counterspell.Dispel.CounterUse", "Use this dispelling ability against the enemy cast currently being countered.",
            "用此解除法术或异能反制当前正在施展的敌方法术。");
    private static void MakeBattlemagicPerception() {
        var icon = IconLoader.Load("Art2026/battlemagic_perception.png");
        const string en = "Battlemagic Perception", zh = "洞察战法";
        var desc = PsionClass.L("Counterspell.Perception.Description",
            "For 10 minutes per caster level, you can attempt one counterspell as a free action when a spell begins within 100 feet and you can reach the caster with the chosen dispelling spell. Using this reaction ends the perception, whether the counterspell succeeds or fails. You must still expend an eligible spell or power. You may dismiss the effect.",
            "持续每施法者等级 10 分钟。当 100 英尺内的敌人开始施法，且其在所选解除法术或异能的有效范围内时，可用自由动作尝试反制一次，仍须消耗可用法术或异能。无论反制成败，使用后感知都会结束。可解除效果。");
        BattlemagicPerceptionBuff = BuffConfigurator.New("QqyxBattlemagicPerceptionBuff", BattlemagicPerceptionBuffGuid)
            .SetDisplayName(PsionClass.L("Counterspell.Perception.Name", en, zh))
            .SetDescription(desc).SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(DismissBattlemagicPerceptionGuid) } })
            .Configure();
        AbilityConfigurator.New("QqyxDismissBattlemagicPerception", DismissBattlemagicPerceptionGuid)
            .SetDisplayName(PsionClass.L("Counterspell.Perception.Dismiss", "Dismiss Battlemagic Perception", "解除洞察战法"))
            .SetDescription(PsionClass.L("Counterspell.Perception.Dismiss.Description", "End your battlemagic perception.", "结束自己的战斗魔法感知。"))
            .SetIcon(icon).SetType(AbilityType.Special).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Standard).OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(Run(new ContextActionRemoveBuff { m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BattlemagicPerceptionBuffGuid) }))
            .Configure();
        Spell("Perception", BattlemagicPerceptionGuid, en, zh, icon, AbilityRange.Personal, SpellSchool.Divination)
            .SetDescription(desc).SetCanTargetSelf(true)
            .AddComponent(new ContextRankConfig {
                m_Type = AbilityRankType.Default, m_BaseValueType = ContextRankBaseValueType.CasterLevel,
                m_Progression = ContextRankProgression.AsIs,
            })
            .AddComponent(Run(new ContextActionApplyBuff {
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(BattlemagicPerceptionBuffGuid),
                IsFromSpell = true, ToCaster = true,
                DurationValue = new ContextDurationValue {
                    Rate = DurationRate.TenMinutes, m_IsExtendable = true,
                    DiceType = DiceType.Zero,
                    DiceCountValue = new ContextValue { ValueType = ContextValueType.Simple, Value = 0 },
                    BonusValue = new ContextValue { ValueType = ContextValueType.Rank, ValueRank = AbilityRankType.Default },
                },
            }))
            .AddToSpellList(3, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.ClericSpellList.ToString()))
            .AddToSpellList(3, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .Configure();
    }

    private static AbilityConfigurator Spell(string key, string guid, string en, string zh, Sprite icon, AbilityRange range,
        SpellSchool school = SpellSchool.Abjuration) => AbilityConfigurator.New("QqyxCounterspell." + key, guid)
        .SetDisplayName(PsionClass.L("Counterspell." + key + ".Name", en, zh))
        .SetIcon(icon).SetType(AbilityType.Spell).SetActionType(UnitCommand.CommandType.Standard).SetRange(range)
        .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; })
        .AddComponent(new SpellComponent { School = school });

    private static BlueprintAbilityReference AbilityRef(string id) => BlueprintTool.GetRef<BlueprintAbilityReference>(id);
    private static AbilityEffectRunAction Run(GameAction action) => new() { Actions = new ActionList { Actions = new[] { action } } };
}

[TypeId("adaf0a4e1797477db40497e99fb42002")]
public sealed class QqyxThreeRDispelAction : ContextAction {
    public int Cap;
    public bool Area;
    public override string GetCaption() => "Dispel eligible effects with a capped caster level check";

    public override void RunAction() {
        if (Context is not AbilityExecutionContext cast || cast.MaybeCaster is not { } caster || Target == null) return;
        if (!Area) {
            if (Target.Unit is { } unit) DispelUnit(cast, caster, unit);
            return;
        }
        var point = Target.Point;
        foreach (var unit in GameHelper.GetTargetsAround(point, 20.Feet(), true, false).ToArray())
            DispelUnit(cast, caster, unit);
        var areas = Game.Instance?.State?.AreaEffects;
        if (areas == null) return;
        var radius = 20.Feet().Meters;
        foreach (var effect in areas.Where(a => a.View != null && a.Context?.SourceAbility is { } source
            && (source.Type == AbilityType.Spell || source.GetComponent<PsionicAbilityComponent>() != null)
            && a.Blueprint.Shape != AreaEffectShape.AllArea
            && Vector3.Distance(a.Position, point) <= radius).ToArray()) {
            cast.TriggerRule(new RuleDispelMagic(caster, effect.Context.MaybeCaster ?? caster, effect,
                RuleDispelMagic.CheckType.CasterLevel, StatType.Unknown) { MaxCasterLevel = Cap });
        }
    }

    private void DispelUnit(AbilityExecutionContext cast, UnitEntityData caster, UnitEntityData unit) {
        foreach (var buff in unit.Buffs.Enumerable.Where(b => b.Active && !b.IsNotDispelable && !b.HiddenInInspector
            && b.Context != null && (b.IsFromSpell || b.Context.SourceAbility?.GetComponent<PsionicAbilityComponent>() != null))
            .OrderBy(b => !Area && PsionL6Support.IsDispellingBuffer(b))
            .ThenByDescending(b => b.Context.Params.CasterLevel).ToArray()) {
            if (!buff.Active) continue;
            if (ReferenceEquals(caster, buff.Context.MaybeCaster)) {
                cast.TriggerRule(new RuleDispelMagic(caster, unit, buff, RuleDispelMagic.CheckType.None,
                    StatType.Unknown, null));
                if (!buff.Active) {
                    if (Area) break;
                    continue;
                }
                // A bespoke buff may disallow automatic removal (e.g. the higher-ML
                // prerequisite on Crystallize); don't bypass that rule by removing it here.
            }
            var rule = cast.TriggerRule(new RuleDispelMagic(caster, unit, buff, RuleDispelMagic.CheckType.CasterLevel,
                StatType.Unknown, null) { MaxCasterLevel = Cap });
            if (rule.Success) {
                if (Area) break;
            } else buff.Blueprint.GetComponent<AddDispelMagicFailedTrigger>()?.OnDispelFailed(cast, buff);
        }
    }
}
#endif

