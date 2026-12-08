using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3Buffs {
    internal const string Adjustment = "body-adjustment", Purification = "body-purification",
        Keen = "keen-edge-psionic", Conceal = "concealing-amorpha-greater", Barrier = "mental-barrier";
    private const string Prefix = "5c373588a18b49dc9fb7680c8ea8";
    internal const string AdjustmentBlueprint = Prefix + "0301", PurificationBlueprint = Prefix + "0302",
        KeenBlueprint = Prefix + "0303", ConcealBlueprint = Prefix + "0304",
        BarrierBlueprint = Prefix + "0305", DismissConcealBlueprint = Prefix + "0306";
    internal const string ConcealBuff = Prefix + "0311", BarrierBuff = Prefix + "0312";
    private const string NativeKeen = "102a9c8c9b7a75e4fb5844e79deaf4c0";
    internal static bool Ready { get; private set; }

    private static readonly StatType[] Attributes = {
        StatType.Strength, StatType.Dexterity, StatType.Constitution,
        StatType.Intelligence, StatType.Wisdom, StatType.Charisma,
    };

    internal static bool ValidPurification(int choice) => choice is >= 1 and <= 6;
    internal static bool ValidBarrier(int choice, int extra) => choice is 0 or 1 && extra >= choice * 4;

    internal static void Configure() {
        if (Ready) return;
        Register(Adjustment, n => n % 2 == 0);
        Register(Purification, _ => true);
        Register(Keen, n => n == 0, pr: true, dispel: true);
        Register(Conceal, n => n == 0, dispel: true);
        Register(Barrier, _ => true, dispel: true);
        var concealIcon = PsionPowers.RequireIcon("icon_concealing_amorpha_greater.png");
        BuffConfigurator.New("QqyxPsionL3Buff.GreaterAmorpha", ConcealBuff)
            .SetDisplayName(PsionClass.L("L3.GreaterAmorpha.Buff", "Greater Concealing Amorpha", "高等隐蔽膜"))
            .SetIcon(concealIcon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddConcealment {
                Concealment = Concealment.Total, Descriptor = ConcealmentDescriptor.Fog, OnlyForAttacks = false,
            }).Configure();

        BuffConfigurator.New("QqyxPsionL3Buff.MentalBarrier", BarrierBuff)
            .SetDisplayName(PsionClass.L("L3.Barrier.Buff", "Mental Barrier", "精神障壁"))
            .SetIcon(PsionPowers.RequireIcon("icon_mental_barrier.png"))
            .OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddContextStatBonus {
                Stat = StatType.AC, Descriptor = ModifierDescriptor.Deflection,
                Value = new ContextValue { ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus },
            }).Configure();

        Apply(Adjustment, Ability(Adjustment, AdjustmentBlueprint, "Body Adjustment", "身体调节",
            "Restore 1d12 HP to yourself. Every extra 2 PP adds 1d12. Full-round action.",
            "恢复自身 1d12 生命值，每额外投入 2 PP 增加 1d12。需要整轮动作。",
            "icon_body_adjustment.png").OnConfigure(bp => bp.SetIsFullRoundAction(true))).Configure();

        Apply(Purification, Ability(Purification, PurificationBlueprint, "Body Purification", "身体净化",
            "Choose one ability score and heal 2 points of its ability damage, plus 1 per additional PP. Does not heal ability drain or negative levels. Full-round action.",
            "选一项属性，恢复其 2 点属性伤害，每额外投入 1 PP 多恢复 1 点。不恢复属性吸取或负向等级。需要整轮动作。",
            "icon_body_purification.png").OnConfigure(bp => bp.SetIsFullRoundAction(true))).Configure();

        Apply(Keen, Ability(Keen, KeenBlueprint, "Keen Edge, Psionic", "锐锋术",
            "Grant the keen property to one eligible manufactured slashing or piercing main-hand melee weapon held by yourself or a willing ally for 10 minutes per ML. The enchantment remains on that weapon when equipment is changed; does not stack with equivalent critical range effects. No ammunition targeting.",
            "让自己或自愿盟友主手所持的一把符合条件的挥砍或穿刺的人造近战武器获得锐锋附魔，持续每 ML 10 分钟。换装后附魔仍留在那把武器，不与同类重击范围扩大效果叠加。不选取弹药。",
            "icon_keen_edge_psionic.png", AbilityRange.Close)
            .SetCanTargetFriends(true)
            .OnConfigure(bp => { bp.SpellResistance = true; bp.IgnoreSpellResistanceForAlly = false; })
            .AddComponent(new QqyxKeenEdgeTarget())).Configure();

        Apply(Conceal, Ability(Conceal, ConcealBlueprint, "Greater Concealing Amorpha", "高等隐蔽膜",
            "Gain total physical concealment (50% attack miss chance) for 1 round per ML. Attacking does not break the concealment. Dismissible.",
            "获得实体全隐蔽（攻击有 50% 失手率），持续每 ML 1 轮。发起攻击不会解除隐蔽。可解消。",
            "icon_concealing_amorpha_greater.png")).Configure();
        Ability("dismiss-concealing-amorpha-greater", DismissConcealBlueprint, "Dismiss Greater Concealing Amorpha", "解除高等隐蔽膜",
            "End your Greater Concealing Amorpha as a standard action, for 0 PP.",
            "以标准动作解除自己的高等隐蔽膜，不消耗 PP。", "icon_concealing_amorpha_greater.png")
            .SetType(AbilityType.Special).AddComponent(new QqyxDismissGreaterConcealRestriction())
            .AddComponent(Actions(Remove(ConcealBuff))).Configure();

        Apply(Barrier, Ability(Barrier, BarrierBlueprint, "Mental Barrier", "精神障壁",
            "Gain +4 deflection AC for 1 round. Each additional PP allocated to duration adds a round; allocate 4 PP separately to raise the bonus to +5. Use a swift action on your own turn, not a reaction.",
            "获得 +4 偏斜 AC，持续 1 轮。每投入 1 PP 延长 1 轮；可另投入 4 PP 将加值提高至 +5。只能在自己的回合以迅捷动作使用。",
            "icon_mental_barrier.png").SetActionType(UnitCommand.CommandType.Swift)).Configure();
        Ready = true;
    }

    private static void Register(string id, Func<int, bool> accepts, bool pr = false, bool dispel = false) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 5, pr, dispel,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, id);
                return extra >= 0 && accepts(extra);
            }));

    private static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enDesc,
        string zhDesc, string icon, AbilityRange range = AbilityRange.Personal) =>
        AbilityConfigurator.New("QqyxPsionL3." + key, guid)
            .SetDisplayName(PsionClass.L("L3." + key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(PsionPowers.RequireIcon(icon)).SetType(AbilityType.SpellLike)
            .SetActionType(UnitCommand.CommandType.Standard).SetRange(range).SetCanTargetSelf(true)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; });

    private static AbilityEffectRunAction Actions(GameAction action) =>
        new() { Actions = new() { Actions = new[] { action } } };
    private static AbilityConfigurator Apply(string id, AbilityConfigurator b) => b
          .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true })
          .AddComponent(Actions(new QqyxApplyL3Support()));

    internal static ContextActionRemoveBuff Remove(string buff) =>
        new() { m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff), OnlyFromCaster = true };

    internal static ItemEntityWeapon EligibleKeenWeapon(UnitEntityData caster, UnitEntityData target) {
        if (caster == null || target == null || target.State.IsDead || (target != caster && !caster.IsAlly(target))) return null;
        var weapon = target.Body.PrimaryHand.MaybeWeapon;
        var bp = weapon?.Blueprint;
        if (bp == null || bp.IsNatural || bp.IsUnarmed || bp.IsRanged || !bp.DamageType.IsPhysical) return null;
        return (bp.DamageType.Physical.Form & (PhysicalDamageForm.Slashing | PhysicalDamageForm.Piercing)) != 0 ? weapon : null;
    }

    internal static void ApplyKeen(ItemEntityWeapon weapon, MechanicsContext context, int ml) {
        var keen = BlueprintTool.Get<BlueprintWeaponEnchantment>(NativeKeen);
        var existing = weapon.Enchantments.FirstOrDefault(e => e.Blueprint == keen);
        if (existing != null) {
            if (!existing.IsTemporary) return;
            if (existing.Context?.SourceAbility?.AssetGuid != BlueprintGuid.Parse(KeenBlueprint)) return;
            weapon.RemoveEnchantment(existing);
        }
        weapon.AddEnchantment(keen, context, new Rounds(100 * ml)).RemoveOnUnequipItem = false;
    }

    internal static StatType PurificationStat(int option) => Attributes[option - 1];
}

public sealed class QqyxKeenEdgeTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        PsionL3Buffs.EligibleKeenWeapon(caster, target?.Unit) != null;
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose yourself or an ally wielding an eligible main-hand slashing or piercing weapon.",
            "请选择主手持有适用挥砍或穿刺武器的自己或盟友。");
}

public sealed class QqyxDismissGreaterConcealRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ability?.Caster?.Unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionL3Buffs.ConcealBuff)) != null;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No active Greater Concealing Amorpha.", "当前没有高等隐蔽膜。");
}

public sealed class QqyxApplyL3Support : ContextAction {
    public override string GetCaption() => "Resolve third-level support power";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        if (context == null || caster == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        int ml = plan.Source.ManifesterLevel, extra = plan.Cost - plan.Power.BaseCost;
        switch (plan.Power.Id) {
            case PsionL3Buffs.Adjustment:
                Context.TriggerRule(new RuleHealDamage(caster, caster, new DiceFormula(1 + extra / 2, DiceType.D12), 0));
                break;
            case PsionL3Buffs.Purification:
                if (PsionL3Buffs.ValidPurification(plan.MenuOption))
                    Context.TriggerRule(new RuleHealStatDamage(caster, caster, PsionL3Buffs.PurificationStat(plan.MenuOption), 2 + extra));
                break;
            case PsionL3Buffs.Keen:
                var weapon = PsionL3Buffs.EligibleKeenWeapon(caster, Target?.Unit);
                if (weapon != null) PsionL3Buffs.ApplyKeen(weapon, Context, ml);
                break;
            case PsionL3Buffs.Conceal:
                ApplyBuff(PsionL3Buffs.ConcealBuff, ml, plan, refresh: false);
                break;
            case PsionL3Buffs.Barrier:
                if (!PsionL3Buffs.ValidBarrier(plan.MenuOption, extra)) return;
                Context[AbilitySharedValue.StatBonus] = 4 + plan.MenuOption;
                ApplyBuff(PsionL3Buffs.BarrierBuff, 1 + extra - plan.MenuOption * 4, plan, refresh: true);
                break;
        }
    }
    private void ApplyBuff(string buff, int rounds, ManifestPlan plan, bool refresh) {
        if (refresh) PsionL3Buffs.Remove(buff).RunAction();
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff), UseDurationSeconds = true,
            DurationSeconds = 6 * rounds,
        }, plan.Power).RunAction();
    }
}

