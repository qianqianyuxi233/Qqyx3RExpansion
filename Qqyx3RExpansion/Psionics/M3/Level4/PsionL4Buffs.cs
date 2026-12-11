using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Controllers.Units;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;
#if QQYX_3R_112
using Qqyx3RExpansion.Reactions;
#endif

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4Buffs {
    internal const string Freedom = "freedom-of-movement-psionic", Energy = "energy-adaptation",
        Inertial = "inertial-barrier", Planar = "planar-apotheosis", Fortress = "intellect-fortress";
    private const string Prefix = "d00ab494f1fe4469a5a120cb2c70";
    internal const string FreedomBlueprint = Prefix + "0401", EnergyBlueprint = Prefix + "0402",
        InertialBlueprint = Prefix + "0403", PlanarBlueprint = Prefix + "0404",
        FortressBlueprint = Prefix + "0405", EnergyStandard = Prefix + "0406", EnergySwift = Prefix + "0407";
    internal const string SmiteBlueprint = Prefix + "0408", GlowAbility = Prefix + "0409", GlowBuff = Prefix + "0423";
    internal const string FreedomBuff = Prefix + "0411", InertialBuff = Prefix + "0412", FortressBuff = Prefix + "0413",
        CelestialBuff = Prefix + "0414", FiendishBuff = Prefix + "0415", SmiteArmed = Prefix + "0416",
        Energy10 = Prefix + "0420", Energy20 = Prefix + "0421", Energy30 = Prefix + "0422";
    private const string StockFreedom = "1533e782fca42b84ea370fc1dcbf4fc1";
    private static readonly DamageEnergyType[] Energies = {
        DamageEnergyType.Acid, DamageEnergyType.Cold, DamageEnergyType.Electricity,
        DamageEnergyType.Fire, DamageEnergyType.Sonic,
    };
    internal static bool Ready { get; private set; }

    internal static bool ValidPlanar(UnitEntityData unit, int option) {
        if (unit == null || option is < 0 or > 1) return false;
        var alignment = unit.Descriptor.Alignment.ValueRaw;
        return option == 0 ? !alignment.HasComponent(AlignmentComponent.Evil) : !alignment.HasComponent(AlignmentComponent.Good);
    }

    internal static void Configure() {
        if (Ready) return;
        Register(Freedom, extra => extra == 0);
        Register(Energy, extra => extra is 0 or 4);
        Register(Inertial, extra => extra == 0);
        Register(Planar, extra => extra is 0 or 6);
        Register(Fortress, _ => true);

        const string freedomIcon = "icon_freedom_of_movement_psionic.png", energyIcon = "icon_energy_adaptation.png",
            inertialIcon = "icon_inertial_barrier.png", planarIcon = "icon_planar_apotheosis.png", fortressIcon = "icon_intellect_fortress.png";
        BuffConfigurator.New("QqyxPsionL4Buff." + Freedom, FreedomBuff)
            .CopyFrom(StockFreedom, _ => true)
            .SetDisplayName(PsionClass.L("L4.Buff." + Freedom + ".Name", "Psionic Freedom of Movement", "灵能行动自如"))
            .SetIcon(PsionPowers.RequireIcon(freedomIcon))
            .OnConfigure(bp => bp.Stacking = StackingType.Replace).Configure();
        Buff(Inertial, InertialBuff, "Inertial Barrier", "惰性障壁", inertialIcon)
            .AddComponent(new AddDamageResistancePhysical { Value = 5, UsePool = false }).Configure();
        Buff(Fortress, FortressBuff, "Intellect Fortress", "智力堡垒", fortressIcon).Configure();
        foreach (var (rank, guid) in new[] { (10, Energy10), (20, Energy20), (30, Energy30) }) {
            var b = Buff(Energy + "." + rank, guid, "Energy Adaptation " + rank, "能量适应 " + rank, energyIcon)
                .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(GlowAbility) } })
                .AddComponent(new QqyxAbsorbEnergy());
            foreach (var type in Energies) b.AddComponent(new AddDamageResistanceEnergy { Type = type, Value = rank });
            b.Configure();
        }
        Buff(Energy + ".glow", GlowBuff, "Adaptation Glow", "能量适应辉光", energyIcon)
            .AddComponent(new QqyxAdaptationGlowVisual()).Configure();
        foreach (var (good, id) in new[] { (true, CelestialBuff), (false, FiendishBuff) }) {
            var tag = Planar + (good ? ".celestial" : ".fiendish");
            var b = Buff(tag, id, good ? "Celestial Apotheosis" : "Fiendish Apotheosis",
                    good ? "位面化身：天界型" : "位面化身：炼狱型", planarIcon)
                .AddComponent(new AddSpellResistance { Value = Shared() })
                .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(SmiteBlueprint) } })
                .AddComponent(new QqyxPlanarSmite { AgainstEvil = good });
            foreach (var type in good
                ? new[] { DamageEnergyType.Acid, DamageEnergyType.Cold, DamageEnergyType.Electricity }
                : new[] { DamageEnergyType.Fire, DamageEnergyType.Cold })
                b.AddComponent(new AddDamageResistanceEnergy { Type = type, Value = 10 });
            b.Configure();
        }
        Buff(Planar + ".armed", SmiteArmed, "Planar Smite Ready", "位面破斩就绪", planarIcon).Configure();

        Apply(Freedom, Ability(Freedom, FreedomBlueprint, "Psionic Freedom of Movement", "灵能行动自如",
            "Resist magical impediments to movement and grapples as with Freedom of Movement for 10 minutes per ML.",
            "如同受到行动自如影响，免疫妨碍行动的魔法效果与擒抱，持续每 ML 10 分钟。", freedomIcon)).Configure();
        const string eEn = "Gain resistance to acid, cold, electricity, fire and sonic for 10 minutes per ML. Resistance is 10, rising to 20 at ML 9 and 30 at ML 13. Same-element resistance uses the highest value.";
        const string eZh = "同时获得强酸、寒冷、电击、火焰和音波抗力，持续每 ML 10 分钟。基础抗力 10，ML 9 提高至 20，ML 13 提高至 30。同一能量类型的抗力取高。";
        Ability(Energy, EnergyBlueprint, "Energy Adaptation", "能量适应",
            eEn + " 7 PP standard or 11 PP swift on your own turn, not a reaction.",
            eZh + " 7 PP 为标准动作，11 PP 为己方回合内迅捷动作，不可作回合外反应。", energyIcon)
            .AddComponent(new AbilityVariants { m_Variants = new[] {
                BlueprintTool.GetRef<BlueprintAbilityReference>(EnergyStandard),
                BlueprintTool.GetRef<BlueprintAbilityReference>(EnergySwift),
            } }).Configure();
        Apply(Energy, Ability(Energy + ".standard", EnergyStandard, "Energy Adaptation (Standard)", "能量适应（标准）",
            eEn, eZh, energyIcon).OnConfigure(ParentEnergy)).Configure();
        Apply(Energy, Ability(Energy + ".swift", EnergySwift, "Energy Adaptation (Swift)", "能量适应（迅捷）",
            eEn + " 11 PP; only on your own turn.", eZh + " 11 PP，仅可在己方回合使用。", energyIcon)
            .SetActionType(UnitCommand.CommandType.Swift).OnConfigure(ParentEnergy), fixedExtra: 4).Configure();
        Ability("release-adaptation-light", GlowAbility, "Release Absorbed Energy as Light", "将吸收能量化为光",
            "After this power absorbs damage, you can release that energy as harmless light extending 60 feet. It lasts one round per point absorbed and costs 0 PP.",
            "本异能吸收伤害后，可选择将吸收的能量化作延伸 60 英尺的无害光芒。每吸收 1 点持续 1 轮，不消耗 PP。", energyIcon)
            .SetType(AbilityType.Special).SetActionType(UnitCommand.CommandType.Free)
            .AddComponent(new QqyxEnergyGlowRestriction()).AddComponent(Actions(new QqyxEnergyGlowAction())).Configure();
        Apply(Inertial, Ability(Inertial, InertialBlueprint, "Inertial Barrier", "惰性障壁",
            "Gain DR 5/— for 10 minutes per ML. The barrier also halves impact damage from falling into a pit before damage reduction applies.",
            "获得伤害减免 5/—，持续每 ML 10 分钟。跌入陷坑的撞击伤害先减半，再结算伤害减免。", inertialIcon)).Configure();
        Apply(Planar, Ability(Planar, PlanarBlueprint, "Planar Apotheosis", "位面化身",
            "Choose Celestial (not evil) or Fiendish (not good). Both gain spell resistance 5 + ML for 1 round per ML. Celestial resists acid, cold and electricity 10; Fiendish resists fire and cold 10. Arm one melee smite for +ML damage against an opposed-alignment foe. 13 PP extends the form to 10 minutes per ML.",
            "选择天界型（非邪恶）或炼狱型（非善良）。两者均获得 5＋ML 的法术抗力，持续每 ML 1 轮。天界型获酸、寒、电抗力 10；炼狱型获火、寒抗力 10。可为一次近战破斩蓄力，对对应阵营敌人追加 ML 点伤害。13 PP 持续每 ML 10 分钟。",
            planarIcon)).AddComponent(new QqyxPlanarApotheosisRestriction()).Configure();
        Ability("planar-smite", SmiteBlueprint, "Arm Planar Smite", "准备位面破斩",
            "Arm your next melee hit against an opposed-alignment enemy. This costs 0 PP and can be used once per form.",
            "准备一次对对应阵营敌人的近战命中，不消耗 PP；每次化身可用一次。", planarIcon)
            .SetType(AbilityType.Special).SetActionType(UnitCommand.CommandType.Free)
            .AddComponent(new QqyxPlanarSmiteRestriction())
            .AddComponent(Actions(new QqyxArmPlanarSmite())).Configure();
        const string fortressEn = "Psychokinesis. For 1 round, you and allies within 20 feet take half hit point damage and ability score damage from spells and spell-like abilities that allow spell resistance, including equivalent psionic powers. Halve the damage before other reductions. Each extra PP adds 1 round.";
        const string fortressZh = "心灵转化系。持续 1 轮。你和 20 英尺内的盟友受到可被法抗抵抗的法术、类法术或等效灵能造成的生命值伤害和属性伤害减半，先于其他伤害减免结算。每多投入 1 PP，延长 1 轮。";
#if QQYX_3R_112
        string fortressTimingEn = " Use an immediate action; outside your turn it uses your next turn's swift action.";
        string fortressTimingZh = "以立即动作使用；在回合外使用时，占用你下回合的迅捷动作。";
#else
        string fortressTimingEn = " Use a swift action on your own turn.";
        string fortressTimingZh = "以自己回合的迅捷动作使用。";
#endif
        var fortress = Apply(Fortress, Ability(Fortress, FortressBlueprint, "Intellect Fortress", "智力堡垒",
            fortressEn + fortressTimingEn, fortressZh + fortressTimingZh, fortressIcon).SetActionType(UnitCommand.CommandType.Swift));
#if QQYX_3R_112
        fortress.AddComponent(new ReactionAbilityProfile {
            Budget = ReactionActionBudget.Invoke, UsesSwiftDebt = true, AllowOnOwnTurn = true,
            FixedTriggers = true, SupportedTriggers = ReactionTrigger.EnemySpell,
            FixedTriggerText = PsionClass.L("intellect-fortress.reaction.trigger",
                "An enemy's identifiable damaging magic allows spell resistance and would affect you or an ally within 20 feet.",
                "可确认敌方的伤害性魔法允许法抗，且会波及你或你周围 20 英尺内的盟友。"),
        }).AddComponent(new IntellectFortressReactionFilter());
#endif
        fortress.Configure();
        Ready = true;
    }

    private static void Register(string id, Func<int, bool> accepts) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 7, false, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, id);
                return extra >= 0 && accepts(extra);
            }));
    private static ContextValue Shared() => new() { ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus };
    private static AbilityEffectRunAction Actions(GameAction action) => new() { Actions = new() { Actions = new[] { action } } };
    private static void ParentEnergy(BlueprintAbility bp) => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(EnergyBlueprint);

    private static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enDesc, string zhDesc, string icon) =>
        AbilityConfigurator.New("QqyxPsionL4." + key, guid)
            .SetDisplayName(PsionClass.L("L4." + key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(PsionPowers.RequireIcon(icon)).SetType(AbilityType.SpellLike)
            .SetActionType(UnitCommand.CommandType.Standard).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .OnConfigure(bp => { bp.SpellResistance = key == Fortress; bp.m_AutoUseIsForbidden = true; });
    private static AbilityConfigurator Apply(string id, AbilityConfigurator b, int fixedExtra = 0) => b
        .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true, FixedExtraPoints = fixedExtra })
        .AddComponent(Actions(new QqyxApplyL4Support()));
    private static BuffConfigurator Buff(string key, string guid, string en, string zh, string icon) =>
        BuffConfigurator.New("QqyxPsionL4Buff." + key, guid)
            .SetDisplayName(PsionClass.L("L4.Buff." + key + ".Name", en, zh))
            .SetIcon(PsionPowers.RequireIcon(icon)).OnConfigure(bp => bp.Stacking = StackingType.Replace);
    internal static Buff Find(UnitEntityData unit, string guid) => unit?.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(guid));
    internal static bool Has(UnitEntityData unit, string guid) => Find(unit, guid)?.Active == true;
    internal static Buff ActivePlanarForm(UnitEntityData unit) {
        var form = Find(unit, CelestialBuff);
        return form?.Active == true ? form : (Find(unit, FiendishBuff) is { Active: true } fiendish ? fiendish : null);
    }
}

public sealed class QqyxPlanarApotheosisRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        if (ability?.Caster?.Unit == null) return false;
        var choice = PsionicAbilityAdapter.SelectedChoice(ability);
        return PsionL4Buffs.ValidPlanar(ability.Caster.Unit, choice.MenuOption);
    }
    public string GetAbilityRestrictionUIText() => PsionClass.Text("Your alignment does not allow the selected form.", "你的阵营不允许所选形态。");
}

public sealed class QqyxApplyL4Support : ContextAction {
    public override string GetCaption() => "Resolve fourth-level support power";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        if (context == null || caster == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        int ml = plan.Source.ManifesterLevel, extra = plan.Cost - plan.Power.BaseCost;
        string buff;
        int seconds = 600 * ml;
        switch (plan.Power.Id) {
            case PsionL4Buffs.Freedom: buff = PsionL4Buffs.FreedomBuff; break;
            case PsionL4Buffs.Inertial: buff = PsionL4Buffs.InertialBuff; break;
            case PsionL4Buffs.Energy:
                if (extra != (PsionicAbilityAdapter.Mark(context.Ability)?.FixedExtraPoints ?? 0)) return;
                foreach (var old in new[] { PsionL4Buffs.Energy10, PsionL4Buffs.Energy20, PsionL4Buffs.Energy30 }) Remove(old);
                buff = ml >= 13 ? PsionL4Buffs.Energy30 : ml >= 9 ? PsionL4Buffs.Energy20 : PsionL4Buffs.Energy10;
                break;
            case PsionL4Buffs.Planar:
                if (!PsionL4Buffs.ValidPlanar(caster, plan.MenuOption)) return;
                Remove(PsionL4Buffs.CelestialBuff);
                Remove(PsionL4Buffs.FiendishBuff);
                Context[AbilitySharedValue.StatBonus] = 5 + ml;
                seconds = extra == 6 ? 600 * ml : 6 * ml;
                buff = plan.MenuOption == 0 ? PsionL4Buffs.CelestialBuff : PsionL4Buffs.FiendishBuff;
                break;
            case PsionL4Buffs.Fortress:
                buff = PsionL4Buffs.FortressBuff;
                seconds = 6 * (1 + extra);
                Remove(buff);
                break;
            default: return;
        }
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff),
            UseDurationSeconds = true, DurationSeconds = seconds,
        }, plan.Power).RunAction();
    }
    private void Remove(string guid) => new ContextActionRemoveBuff {
        m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(guid), OnlyFromCaster = true,
    }.RunAction();
}

public sealed class QqyxPlanarSmiteRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) {
        var unit = ability?.Caster?.Unit;
        var form = PsionL4Buffs.ActivePlanarForm(unit);
        return form != null && (unit.Get<QqyxPlanarSmiteState>()?.CanArm(form.UniqueId) ?? true);
    }
    public string GetAbilityRestrictionUIText() => PsionClass.Text("The current form must have an available smite.", "当前形态须有未消耗的位面破斩。");
}

public sealed class QqyxPlanarSmiteState : UnitPart {
    // Bind the charge to the manifestation identity, not to active/suppressed transitions.
    [JsonProperty] private string manifestation;
    [JsonProperty] private bool armed;
    public bool CanArm(string id) => !string.Equals(id, manifestation, StringComparison.Ordinal);
    public bool Arm(string id) {
        if (id == null || !CanArm(id)) return false;
        manifestation = id;
        armed = true;
        return true;
    }
    public bool Spend(string id) {
        if (!armed || !string.Equals(id, manifestation, StringComparison.Ordinal)) return false;
        armed = false;
        return true;
    }
}

public sealed class QqyxArmPlanarSmite : ContextAction {
    public override string GetCaption() => "Arm the current Planar Apotheosis smite";
    public override void RunAction() {
        var caster = Context?.MaybeCaster;
        var form = PsionL4Buffs.ActivePlanarForm(caster);
        if (form == null || !caster.Ensure<QqyxPlanarSmiteState>().Arm(form.UniqueId)) return;
        var ready = caster.AddBuff(BlueprintTool.Get<BlueprintBuff>(PsionL4Buffs.SmiteArmed), form.Context);
        if (ready != null) { ready.IsNotDispelable = true; form.StoreFact(ready); }
    }
}

public sealed class QqyxPlanarSmite : UnitFactComponentDelegate, IInitiatorRulebookHandler<RulePrepareDamage>,
    IRulebookHandler<RulePrepareDamage>, ISubscriber, IInitiatorRulebookSubscriber {
    public bool AgainstEvil;
    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        var roll = evt.ParentRule.AttackRoll;
        if (roll?.IsHit != true || roll.Weapon?.Blueprint?.IsMelee != true || evt.Target == null
            || !Owner.IsEnemy(evt.Target)
            || !evt.Target.Descriptor.Alignment.ValueRaw.HasComponent(AgainstEvil ? AlignmentComponent.Evil : AlignmentComponent.Good)
            || evt.DamageBundle.WeaponDamage is not { } meleeDamage) return;
        var context = Fact.MaybeContext;
        int bonus = (context?[AbilitySharedValue.StatBonus] ?? 5) - 5;
        if (bonus <= 0 || Owner.Get<QqyxPlanarSmiteState>()?.Spend(Fact.UniqueId) != true) return;
        PsionL4Buffs.Find(Owner, PsionL4Buffs.SmiteArmed)?.Remove();
        meleeDamage.AddModifier(bonus, Fact);
    }
    public void OnEventDidTrigger(RulePrepareDamage evt) { }
}

// The next native free action is the decision point: no out-of-turn prompts,
// and saving a pending glow has no effect on any mitigation or combat state.
public sealed class QqyxEnergyGlowState : UnitPart {
    [JsonProperty] private int points;
    [JsonProperty] private TimeSpan deadline;
    public int Available => Game.Instance?.TimeController?.GameTime <= deadline ? points : 0;
    public void Remember(int value) {
        points = value;
        deadline = Game.Instance.TimeController.GameTime + TimeSpan.FromSeconds(12);
    }
    public int Consume() {
        int value = Available;
        points = 0;
        return value;
    }
}

public sealed class QqyxAbsorbEnergy : UnitFactComponentDelegate, ITargetRulebookHandler<RuleDealDamage>,
    IRulebookHandler<RuleDealDamage>, ISubscriber, ITargetRulebookSubscriber {
    public override void OnTurnOff() => Owner.Get<QqyxEnergyGlowState>()?.Consume();
    public void OnEventAboutToTrigger(RuleDealDamage evt) { }
    public void OnEventDidTrigger(RuleDealDamage evt) {
        if (evt.ResultList == null || Owner.State.IsDead) return;
        int points = 0;
        foreach (var value in evt.ResultList) {
            if (value.Source is not EnergyDamage) continue;
            int byAdaptation = value.Source.ReductionBecauseResistance.Modifiers.Where(m => m.Fact == Fact).Sum(m => m.Value);
            points += Math.Max(0, Math.Min(byAdaptation, Math.Min(value.Reduction, value.ValueWithoutReduction)));
        }
        if (points > 0) Owner.Ensure<QqyxEnergyGlowState>().Remember(points);
    }
}

public sealed class QqyxEnergyGlowRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        (ability?.Caster?.Unit.Get<QqyxEnergyGlowState>()?.Available ?? 0) > 0;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No recently absorbed energy.", "近期没有可释放的吸收能量。");
}

public sealed class QqyxEnergyGlowAction : ContextAction {
    public override string GetCaption() => "Release absorbed damage as visible light";
    public override void RunAction() {
        int points = Context?.MaybeCaster?.Get<QqyxEnergyGlowState>()?.Consume() ?? 0;
        if (points <= 0) return;
        new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(PsionL4Buffs.GlowBuff),
            UseDurationSeconds = true, DurationSeconds = 6f * points, IsNotDispelable = true,
        }.RunAction();
    }
}

public sealed class QqyxAdaptationGlowVisual : UnitFactComponentDelegate, ITickEachRound, IUnitSubscriber, ISubscriber {
    private sealed class Visual { public GameObject Object; }
    private static readonly ConditionalWeakTable<UnitEntityData, Visual> Visuals = new();
    public override void OnTurnOn() => Refresh();
    public override void OnTurnOff() {
        if (Visuals.TryGetValue(Owner, out var visual) && visual.Object) UnityEngine.Object.Destroy(visual.Object);
        Visuals.Remove(Owner);
    }
    public void OnNewRound() => Refresh();
    private void Refresh() {
        if (Owner.View == null) return;
        var visual = Visuals.GetOrCreateValue(Owner);
        if (visual.Object && visual.Object.transform.parent == Owner.View.transform) return;
        if (visual.Object) UnityEngine.Object.Destroy(visual.Object);
        var go = new GameObject("QqyxPsionicEnergyLight");
        go.transform.SetParent(Owner.View.transform, false);
        go.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 60.Feet().Meters;
        light.intensity = .55f;
        light.color = new Color(.72f, .9f, 1f);
        visual.Object = go;
    }
}

[HarmonyPatch]
internal static class QqyxL4SupportDamage {
    [ThreadStatic] private static int nativePitFallDepth;
    internal static bool WouldProtect(UnitEntityData source, UnitEntityData target) =>
        source is { IsInGame: true } && target is { IsInGame: true }
        && !source.State.IsDead && !target.State.IsDead
        && (source == target || source.IsAlly(target)
            && source.DistanceTo(target) <= 20.Feet().Meters && source.HasLOS(target));

    internal static bool Covered(UnitEntityData target) {
        if (target == null || !target.IsInGame || target.State.IsDead) return false;
        if (PsionL4Buffs.Has(target, PsionL4Buffs.FortressBuff)) return true;
        var units = Game.Instance?.State?.Units;
        return units != null && units.Any(source => source != target && WouldProtect(source, target)
            && PsionL4Buffs.Has(source, PsionL4Buffs.FortressBuff));
    }

    internal static bool AllowsResistance(BlueprintAbility source) =>
        source?.SpellResistance == true && source.Type is AbilityType.Spell or AbilityType.SpellLike;

    private static bool AllowsResistance(RuleReason reason, BlueprintAbility explicitSource = null) {
        if (reason?.Fact is ItemEnchantment && reason.Ability == null) return false;
        // Projectile spell attacks can preserve weapon reason metadata even when their native
        // damage action separately identifies the actual spell. Prefer that explicit source.
        return AllowsResistance(explicitSource ?? reason?.Ability?.Blueprint ?? reason?.Context?.SourceAbility);
    }
    [HarmonyPatch(typeof(RuleCalculateDamage), nameof(RuleCalculateDamage.OnTrigger)), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> ScaleBeforeDr(IEnumerable<CodeInstruction> instructions) {
        var code = instructions.ToList();
        var insert = AccessTools.Method(typeof(List<DamageValue>), nameof(List<DamageValue>.InsertRange));
        int n = code.FindIndex(x => x.Calls(insert));
        if (n < 0 || code.Count(x => x.Calls(insert)) != 1) {
            Main.Log?.Error("[Psionics] Intellect Fortress/Inertial Barrier: damage calculation seam not found.");
            return code;
        }
        code.InsertRange(n + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(typeof(QqyxL4SupportDamage), nameof(ApplyBeforeDr)) });
        return code;
    }

    private static void ApplyBeforeDr(RuleCalculateDamage evt) {
        if (!PsionL4Buffs.Ready) return;
        var parent = evt.ParentRule;
        bool fortress = AllowsResistance(parent.Reason, parent.SourceAbility) && Covered(evt.Target);
        bool fall = nativePitFallDepth > 0 && PsionL4Buffs.Has(evt.Target, PsionL4Buffs.InertialBuff);
        bool crystal = PsionL4Buffs.Has(evt.Target, PsionL5Body.BodyBuff);
        if (!fortress && !fall && !crystal) return;
        var weapon = parent.DamageBundle.WeaponDamage;
        int firstRemainder = 0, fallRemainder = 0;
        for (int i = 0; i < evt.CalculatedDamage.Count; i++) {
            var value = evt.CalculatedDamage[i];
            int before = value.ValueWithoutReduction;
            int amount = before;
            if (fortress && !ReferenceEquals(value.Source, weapon) && value.Source.SourceFact is not ItemEnchantment
                && (!value.Source.Precision || parent.DamageBundle.Weapon == null)) {
                int sum = amount + firstRemainder;
                firstRemainder = sum % 2;
                amount = sum / 2;
            }
            if (fall && value.Source is PhysicalDamage physical && (physical.Form & PhysicalDamageForm.Bludgeoning) != 0) {
                int sum = amount + fallRemainder;
                fallRemainder = sum % 2;
                amount = sum / 2;
            }
            if (crystal && value.Source is EnergyDamage energy && energy.EnergyType is DamageEnergyType.Acid or DamageEnergyType.Cold or DamageEnergyType.Sonic) amount /= 2;
            if (amount != before) evt.CalculatedDamage[i] = new DamageValue(value.Source, amount,
                value.RollAndBonusValue, value.RollResult, value.TacticalCombatDRModifier);
        }
    }

    [HarmonyPatch(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.OnTrigger)), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> ScaleBeforeStatCap(IEnumerable<CodeInstruction> instructions) {
        var code = instructions.ToList();
        var min = AccessTools.Method(typeof(Math), nameof(Math.Min), new[] { typeof(int), typeof(int) });
        var result = AccessTools.PropertySetter(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.Result));
        int n = code.FindIndex(x => x.Calls(result));
        if (n < 2 || !code[n - 1].Calls(min) || code[n - 2].opcode != OpCodes.Conv_I4) {
            Main.Log?.Error("[Psionics] Intellect Fortress: attribute-damage calculation seam not found.");
            return code;
        }
        var load = new CodeInstruction(OpCodes.Ldarg_0);
        load.MoveLabelsFrom(code[n - 2]);
        code.InsertRange(n - 2, new[] { load, CodeInstruction.Call(typeof(QqyxL4SupportDamage), nameof(ScaleAttribute)) });
        return code;
    }
    private static float ScaleAttribute(float value, RuleDealStatDamage evt) =>
        PsionL4Buffs.Ready && !evt.IsDrain && AllowsResistance(evt.Reason) && Covered(evt.Target) ? value * .5f : value;

    [HarmonyPatch(typeof(UnitInPitController), "TickOnUnit"), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> MarkPitFalls(IEnumerable<CodeInstruction> instructions) {
        var code = instructions.ToList();
        var source = AccessTools.Field(typeof(AreaEffectPit), nameof(AreaEffectPit.OnFallAction));
        var run = AccessTools.Method(typeof(ActionList), nameof(ActionList.Run), Type.EmptyTypes);
        var atFall = code.Select((c, i) => (c, i)).Where(x => x.c.LoadsField(source)).Select(x => x.i).ToArray();
        if (atFall.Length != 1 || atFall[0] + 1 >= code.Count || !code[atFall[0] + 1].Calls(run)) {
            Main.Log?.Error("[Psionics] Inertial Barrier: native pit fall action seam not found.");
            return code;
        }
        code[atFall[0] + 1].opcode = OpCodes.Call;
        code[atFall[0] + 1].operand = AccessTools.Method(typeof(QqyxL4SupportDamage), nameof(RunFallAction));
        return code;
    }
    private static void RunFallAction(ActionList actions) {
        nativePitFallDepth++;
        try { actions.Run(); }
        finally { nativePitFallDepth--; }
    }
}
