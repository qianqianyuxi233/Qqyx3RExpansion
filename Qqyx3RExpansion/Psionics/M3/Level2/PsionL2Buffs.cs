using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Buffs {
    internal const string Conceal = "concealing-amorpha", Energy = "energy-adaptation-specified",
        Animal = "animal-affinity", Foresee = "foresee-danger";
    private const string Prefix = "418e95ad60524103ac60cbc812ab";
    internal const string ConcealBp = Prefix + "c101", EnergyBp = Prefix + "c102",
        AnimalBp = Prefix + "c103", ForeseeBp = Prefix + "c104", EnergySwiftBp = Prefix + "c105", EnergyStandardBp = Prefix + "c106";
    internal const string DismissConcealBp = Prefix + "c107";
    internal const string ConcealBuff = Prefix + "c201", ForeseeBuff = Prefix + "c204";
    internal static bool Ready { get; private set; }

    private static readonly (StatType Stat, string En, string Zh)[] Attributes = {
        (StatType.Strength, "STR", "力量"), (StatType.Dexterity, "DEX", "敏捷"),
        (StatType.Constitution, "CON", "体质"), (StatType.Intelligence, "INT", "智力"),
        (StatType.Wisdom, "WIS", "感知"), (StatType.Charisma, "CHA", "魅力"),
    };
    private static readonly (DamageEnergyType Type, string En, string Zh)[] Elements = {
        (DamageEnergyType.Acid, "Acid", "强酸"), (DamageEnergyType.Cold, "Cold", "寒冷"),
        (DamageEnergyType.Electricity, "Electricity", "电击"), (DamageEnergyType.Fire, "Fire", "火焰"),
        (DamageEnergyType.Sonic, "Sonic", "音波"),
    };
    internal static int CountAnimalAttributes(int mask) {
        if (mask <= 0 || mask > 63) return 0;
        int count = 0;
        for (int i = 0; i < Attributes.Length; i++) if ((mask & (1 << i)) != 0) count++;
        return count;
    }
    internal static bool ValidAnimal(int mask, int extra) =>
        CountAnimalAttributes(mask) > 0 && extra == (CountAnimalAttributes(mask) - 1) * 5;
    internal static bool ValidEnergy(int option) => option >= 1 && option <= Elements.Length;
    internal static string AnimalBuff(int mask) => Prefix + (0xd000 + mask).ToString("x4");
    internal static string EnergyBuff(int energy, int tier) => Prefix + (0xe000 + (energy * 16) + tier).ToString("x4");

    internal static void Configure() {
        if (Ready) return;
        Register(Conceal, extra => extra == 0);
        Register(Energy, extra => extra is 0 or 4);
        Register(Animal, extra => extra >= 0 && extra <= 25 && extra % 5 == 0);
        Register(Foresee, extra => extra >= 0);
        var concealIcon = PsionPowers.RequireIcon("icon_concealing_amorpha.png");
        var energyIcon = PsionPowers.RequireIcon("icon_energy_adaptation_specified.png");
        var animalIcon = PsionPowers.RequireIcon("icon_animal_affinity.png");
        var foreseeIcon = PsionPowers.RequireIcon("icon_foresee_danger.png");

        Buff(Conceal, ConcealBuff, "Concealing Amorpha", "隐蔽膜", concealIcon,
            new AddConcealment { Concealment = Concealment.Partial, Descriptor = ConcealmentDescriptor.Fog, OnlyForAttacks = true });
        Buff(Foresee, ForeseeBuff, "Foresee Danger", "预见危机", foreseeIcon);
        for (int mask = 1; mask < 64; mask++) {
            var selected = Attributes.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
            Buff(Animal + "." + mask, AnimalBuff(mask),
                "Animal Affinity: " + string.Join("/", selected.Select(s => s.En)),
                "仿生术：" + string.Join("／", selected.Select(s => s.Zh)), animalIcon,
                selected.Select(s => new AddStatBonus { Stat = s.Stat, Descriptor = ModifierDescriptor.Enhancement, Value = 4 }).ToArray());
        }
        for (int i = 0; i < Elements.Length; i++) {
            for (int tier = 1; tier <= 3; tier++) {
                var element = Elements[i];
                Buff(Energy + "." + i + "." + tier, EnergyBuff(i + 1, tier),
                    $"Specified Energy Adaptation: {element.En} {tier * 10}",
                    $"特定能量适应：{element.Zh} {tier * 10}", energyIcon,
                    new AddDamageResistanceEnergy { Type = element.Type, Value = tier * 10 });
            }
        }

        Ability(Conceal, ConcealBp, "Concealing Amorpha", "隐蔽膜",
            "An ectoplasmic membrane gives 20% physical concealment against attacks for 1 minute per manifester level. Dismissible.",
            "星质薄膜提供 20% 对攻击的实体隐蔽，持续每显能者等级 1 分钟，可主动解除。", concealIcon);
        AbilityBuilder("dismiss-concealing-amorpha", DismissConcealBp, "Dismiss Concealing Amorpha", "解除隐蔽膜",
            "End your Concealing Amorpha as a standard action, for 0 PP.", "以标准动作解除自己的隐蔽膜，不消耗 PP。", concealIcon)
            .SetType(AbilityType.Special).SetActionType(UnitCommand.CommandType.Standard)
            .AddComponent(new QqyxDismissConcealRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions = new() { Actions = new[] { new ContextActionRemoveBuff {
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(ConcealBuff), OnlyFromCaster = true,
            } } } }).Configure();
        const string eEn = "Choose acid, cold, electricity, fire or sonic. Gain resistance 10 (20 at ML 9; 30 at ML 13) against that element for 10 minutes per ML. Does not stack with other resistance to the same element.";
        const string eZh = "选择强酸、寒冷、电击、火焰或音波之一，获得该类能量抗力 10（ML 9 时为 20，ML 13 时为 30），持续每显能者等级 10 分钟。同类抗力取高。";
        AbilityBuilder(Energy, EnergyBp, "Specified Energy Adaptation", "特定能量适应",
            eEn + " 3 PP for a standard action; 7 PP for an own-turn swift action (not an out-of-turn immediate action).",
            eZh + " 3 PP 为标准动作；7 PP 为自己回合内的迅捷动作，不能在回合外使用。", energyIcon)
            .AddComponent(new AbilityVariants { m_Variants = new[] {
                BlueprintTool.GetRef<BlueprintAbilityReference>(EnergyStandardBp),
                BlueprintTool.GetRef<BlueprintAbilityReference>(EnergySwiftBp),
            } }).Configure();
        Ability(Energy, EnergyStandardBp, "Specified Energy Adaptation (Standard)", "特定能量适应（标准）",
            eEn, eZh, energyIcon, variant: ".standard");
        Ability(Energy, EnergySwiftBp, "Specified Energy Adaptation (Swift)", "特定能量适应（迅捷）",
            "7 PP. Uses a swift action on your turn, not a reaction. " + eEn,
            "7 PP。仅可在自己的回合内使用迅捷动作，并非回合外反应。" + eZh, energyIcon, proposedSwift: true, variant: ".swift");
        Ability(Animal, AnimalBp, "Animal Affinity", "仿生术",
            "Gain a +4 enhancement bonus to one chosen ability score for 1 minute per ML. Each additional 5 PP adds one distinct score, without increasing save DC. Recasting replaces your previous choices.",
            "选择一项属性，获得 +4 增强加值，持续每显能者等级 1 分钟。每额外投入 5 PP 可多选一项不同属性，不增加豁免 DC。重施替换上次选择。", animalIcon);
        Ability(Foresee, ForeseeBp, "Foresee Danger", "预见危机",
            "For 1 minute per ML, gain a +4 insight bonus to your next qualifying saving throw. Each additional PP increases the bonus by 1. A save on which an equal or higher insight bonus applies does not expend the effect.",
            "持续每显能者等级 1 分钟；下一次实际获得此效果加值的豁免获得 +4 洞察加值。每额外投入 1 PP，加值提高 1。已有同等或更高洞察加值的豁免不会消耗本效果。", foreseeIcon);
        Ready = true;
    }
    private static void Register(string id, Func<int, bool> accepts) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 3, false, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, id);
                return accepts(extra);
            }));
    private static void Ability(string id, string guid, string en, string zh, string enDesc, string zhDesc,
        Sprite icon, bool proposedSwift = false, string variant = "") {
        AbilityBuilder(id + variant, guid, en, zh, enDesc, zhDesc, icon)
            .SetActionType(proposedSwift ? UnitCommand.CommandType.Swift : UnitCommand.CommandType.Standard)
            .OnConfigure(bp => { if (variant.Length > 0) bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(EnergyBp); })
            .AddComponent(new PsionicAbilityComponent {
                SourceId = PsionClass.Source, PowerId = id, Dynamic = true, FixedExtraPoints = proposedSwift ? 4 : 0,
            })
            .AddComponent(new AbilityEffectRunAction { Actions = new() { Actions = new[] { new QqyxApplyL2Buff() } } })
            .Configure();
    }

    private static AbilityConfigurator AbilityBuilder(string key, string guid, string en, string zh, string enDesc, string zhDesc, Sprite icon)
        => AbilityConfigurator.New("QqyxPsionL2." + key, guid)
            .SetDisplayName(PsionClass.L("L2." + key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; });

    private static void Buff(string id, string guid, string en, string zh, Sprite icon, params BlueprintComponent[] components) {
        var builder = BuffConfigurator.New("QqyxPsionL2Buff." + id, guid)
            .SetDisplayName(PsionClass.L("L2.Buff." + id + ".Name", en, zh)).SetIcon(icon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace);
        foreach (var component in components) builder.AddComponent(component);
        builder.Configure();
    }
}

public sealed class QqyxApplyL2Buff : ContextAction {
    public override string GetCaption() => "Apply second-level manifested defense";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        if (context == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        if (context.MaybeCaster == null) return;
        int extra = plan.Cost - plan.Power.BaseCost;
        string buff;
        int seconds = 60;
        switch (plan.Power.Id) {
            case PsionL2Buffs.Conceal:
                buff = PsionL2Buffs.ConcealBuff;
                break;
            case PsionL2Buffs.Energy:
                if (!PsionL2Buffs.ValidEnergy(plan.MenuOption)) return;
                // A standard cast may never accidentally carry the withheld timing augmentation.
                if (extra != (PsionicAbilityAdapter.Mark(context.Ability)?.FixedExtraPoints ?? 0)) return;
                int tier = plan.Source.ManifesterLevel >= 13 ? 3 : plan.Source.ManifesterLevel >= 9 ? 2 : 1;
                buff = PsionL2Buffs.EnergyBuff(plan.MenuOption, tier);
                seconds = 600;
                for (int energy = 1; energy <= 5; energy++)
                    for (int t = 1; t <= 3; t++) RemoveOld(PsionL2Buffs.EnergyBuff(energy, t), buff);
                break;
            case PsionL2Buffs.Animal:
                if (!PsionL2Buffs.ValidAnimal(plan.MenuOption, extra)) return;
                buff = PsionL2Buffs.AnimalBuff(plan.MenuOption);
                for (int mask = 1; mask < 64; mask++) RemoveOld(PsionL2Buffs.AnimalBuff(mask), buff);
                break;
            case PsionL2Buffs.Foresee:
                buff = PsionL2Buffs.ForeseeBuff;
                Context[AbilitySharedValue.StatBonus] = 4 + extra;
                break;
            default: return;
        }
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff),
            UseDurationSeconds = true,
            DurationSeconds = seconds * plan.Source.ManifesterLevel,
        }, plan.Power).RunAction();
    }
    private void RemoveOld(string old, string actual) {
        if (old == actual) return;
        new ContextActionRemoveBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(old), OnlyFromCaster = true,
        }.RunAction();
    }
}

public sealed class QqyxDismissConcealRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(Kingmaker.UnitLogic.Abilities.AbilityData ability) =>
        ability?.Caster?.Unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionL2Buffs.ConcealBuff)) != null;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No active Concealing Amorpha.", "当前没有隐蔽膜。");
}

[HarmonyPatch]
internal static class QqyxForeseeDangerSavingThrow {
    private sealed class Roll {
        public Buff Buff;
        public int Unassisted;
        public bool Applied;
    }
    private static readonly ConditionalWeakTable<RuleSavingThrow, Roll> Active = new();
    private static readonly BlueprintGuid BuffGuid = BlueprintGuid.Parse(PsionL2Buffs.ForeseeBuff);

    // Only OnTrigger is an actual save; native Calculate also calls SetStatValueFromThrow
    // when evaluating previews and must not receive the bonus or use up a charge.
    [HarmonyPatch(typeof(RuleSavingThrow), nameof(RuleSavingThrow.OnTrigger)), HarmonyPrefix]
    private static void OnTriggerBegin(RuleSavingThrow __instance) {
        if (__instance.Initiator.State.IsDead || __instance.AutoPass) return;
        var buff = __instance.Initiator.Buffs.Enumerable.FirstOrDefault(b => b.Blueprint.AssetGuid == BuffGuid && b.Active);
        if (buff != null) Active.Add(__instance, new Roll { Buff = buff });
    }

    [HarmonyPatch(typeof(RuleSavingThrow), "SetStatValueFromThrow"), HarmonyPrefix]
    private static void Apply(RuleSavingThrow __instance, ModifiableValue stat) {
        if (!Active.TryGetValue(__instance, out var roll) || __instance.AutoPass || !roll.Buff.Active) return;
        var bonus = roll.Buff.MaybeContext?[AbilitySharedValue.StatBonus] ?? 0;
        if (bonus <= 0) return;
        // Resolve the same native modifier list as the base game, including other rulebook
        // subscribers and a substituted saving throw stat. Equal Insight stays unspent.
        using (stat.GetTemporaryModifiersScope(__instance.AllBonuses)) roll.Unassisted = stat.ModifiedValue;
        __instance.AddModifier(bonus, roll.Buff, ModifierDescriptor.Insight);
        roll.Applied = true;
    }

    [HarmonyPatch(typeof(RuleSavingThrow), nameof(RuleSavingThrow.OnTrigger)), HarmonyFinalizer]
    private static void OnTriggerFinished(RuleSavingThrow __instance, Exception __exception) {
        if (!Active.TryGetValue(__instance, out var roll)) return;
        Active.Remove(__instance);
        if (__exception == null && roll.Applied && __instance.StatValue > roll.Unassisted)
            roll.Buff.Remove();
    }
}

