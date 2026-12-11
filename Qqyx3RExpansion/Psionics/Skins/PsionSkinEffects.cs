using System;
using System.Linq;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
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
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionSkinEffects {
    private const string Prefix = "ec992a58887446e2aa317fa8c945";
    internal const string ArmorId = Prefix + "0101", CelestialId = Prefix + "0102", FiendId = Prefix + "0103",
        DefenderId = Prefix + "0104", CelestialSmiteId = Prefix + "0111", FiendSmiteId = Prefix + "0112";
    internal static BlueprintBuff Armor { get; private set; }
    internal static BlueprintBuff Celestial { get; private set; }
    internal static BlueprintBuff Fiend { get; private set; }
    internal static BlueprintBuff Defender { get; private set; }
    internal static BlueprintAbility CelestialSmite { get; private set; }
    internal static BlueprintAbility FiendSmite { get; private set; }

    internal static void Configure() {
        if (Defender != null) return;

        var armor = Buff("Armor", ArmorId, "Skin of Ectoplasmic Armor", "星质护甲灵皮",
            "Gain a +8 armor bonus to AC (does not stack with other armor bonuses). Maximum Dexterity bonus to AC +2, armor check penalty –6, arcane spell failure chance 25%.",
            "获得 +8 护甲 AC，不与其他护甲加值叠加。AC 的敏捷加值最高 +2，护甲检定减值 −6，奥术失败率 25%。",
            "icon_skin_armor.png")
            .AddComponent(new QqyxEctoplasmicArmorBonuses())
            .AddComponent(new ArcaneSpellFailureIncrease { Bonus = 25, Universal = true });
        foreach (var skill in new[] { StatType.SkillAthletics, StatType.SkillMobility, StatType.SkillStealth, StatType.SkillThievery })
            armor.AddComponent(new AddStatBonus { Stat = skill, Descriptor = ModifierDescriptor.UntypedStackable, Value = -6 });
        Armor = armor.Configure();

        CelestialSmite = Smite(true);
        FiendSmite = Smite(false);
        Celestial = Form(true, CelestialSmite);
        Fiend = Form(false, FiendSmite);
        Defender = Buff("Defender", DefenderId, "Skin of the Defender", "防御者外皮",
            "Gain a +4 enhancement bonus to natural armor.", "获得 +4 天生护甲增强加值。", "icon_skin_defender.png")
            .OnConfigure(bp => bp.m_Flags |= BlueprintBuff.Flags.StayOnDeath)
            .AddComponent(new AddStatBonus { Stat = StatType.AC, Descriptor = ModifierDescriptor.NaturalArmorEnhancement, Value = 4 })
            .Configure();
    }

    private static BlueprintBuff Form(bool celestial, BlueprintAbility smite) {
        var buff = Buff(celestial ? "Celestial" : "Fiend", celestial ? CelestialId : FiendId,
            celestial ? "Skin of the Celestial" : "Skin of the Fiend", celestial ? "天界灵皮" : "炼狱外皮",
            celestial
                ? "For 7 rounds, gain DR 5/magic, acid, cold and electricity resistance 10, and spell resistance 15 (use the highest). You can ready one melee smite against evil. Darkvision 60 ft. is a tabletop trait and does not affect combat here."
                : "For 15 rounds, gain DR 5/magic, cold and fire resistance 10, and spell resistance 15 (use the highest). You can ready one melee smite against good. Darkvision 60 ft. is a tabletop trait and does not affect combat here.",
            celestial
                ? "持续 7 轮。获得 5/魔法伤害减免、强酸／寒冷／电击抗力 10 以及法术抗力 15（取最高值）。可准备一次近战斩邪。原规则的 60 英尺黑暗视觉在本作中没有战斗效果。"
                : "持续 15 轮。获得 5/魔法伤害减免、寒冷／火焰抗力 10 以及法术抗力 15（取最高值）。可准备一次近战斩善。原规则的 60 英尺黑暗视觉在本作中没有战斗效果。",
            celestial ? "icon_skin_celestial.png" : "icon_skin_fiend.png")
            .OnConfigure(bp => bp.IsClassFeature = true) // Do not rebuild a spent smite buff during respec.
            .AddComponent(new AddDamageResistancePhysical { Value = 5, BypassedByMagic = true })
            .AddComponent(new AddSpellResistance { Value = 15 })
            .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(smite.AssetGuid.ToString()) } })
            .AddComponent(new QqyxSkinSmiteCharge { AgainstEvil = celestial });
        foreach (var energy in celestial
            ? new[] { DamageEnergyType.Acid, DamageEnergyType.Cold, DamageEnergyType.Electricity }
            : new[] { DamageEnergyType.Cold, DamageEnergyType.Fire })
            buff.AddComponent(new AddDamageResistanceEnergy { Type = energy, Value = 10 });
        return buff.Configure();
    }

    private static BuffConfigurator Buff(string key, string id, string en, string zh, string enDesc, string zhDesc, string icon)
        => BuffConfigurator.New("QqyxPsionSkin.Buff." + key, id)
            .SetDisplayName(PsionClass.L("Skin.Buff." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("Skin.Buff." + key + ".Description", enDesc, zhDesc))
            .SetIcon(PsionPowers.RequireIcon(icon)).OnConfigure(bp => bp.Stacking = StackingType.Replace);

    private static BlueprintAbility Smite(bool celestial) {
        var key = celestial ? "CelestialSmite" : "FiendSmite";
        return AbilityConfigurator.New("QqyxPsionSkin." + key, celestial ? CelestialSmiteId : FiendSmiteId)
            .SetDisplayName(PsionClass.L("Skin." + key + ".Name", celestial ? "Ready Smite Evil" : "Ready Smite Good", celestial ? "准备斩邪" : "准备斩善"))
            .SetDescription(PsionClass.L("Skin." + key + ".Description",
                celestial ? "Ready your next normal melee attack. It deals +10 damage if it hits an evil creature. A miss or a target of another alignment still uses up the smite."
                          : "Ready your next normal melee attack. It deals +10 damage if it hits a good creature. A miss or a target of another alignment still uses up the smite.",
                celestial ? "准备下一次普通近战攻击：命中邪恶生物时额外造成 10 点伤害。未命中或目标并非邪恶也会消耗本次斩击。"
                          : "准备下一次普通近战攻击：命中善良生物时额外造成 10 点伤害。未命中或目标并非善良也会消耗本次斩击。"))
            .SetIcon(PsionPowers.RequireIcon(celestial ? "icon_skin_celestial_smite.png" : "icon_skin_fiend_smite.png"))
            .SetType(AbilityType.Special).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Free)
            .AddComponent(new QqyxSkinSmiteRestriction { AgainstEvil = celestial })
            .AddComponent(new AbilityEffectRunAction {
                Actions = new ActionList { Actions = new GameAction[] { new QqyxSkinSmiteArm { AgainstEvil = celestial } } }
            }).Configure();
    }

    internal static bool CanArm(UnitEntityData owner, bool againstEvil, bool arm = false) {
        bool allowed = false;
        var form = againstEvil ? Celestial : Fiend;
        var buff = form == null ? null : owner?.Buffs.GetBuff(form);
        if (buff == null || !buff.Active) return false;
        buff.CallComponents<QqyxSkinSmiteCharge>(component => allowed = component.TryArm(arm));
        return allowed;
    }
}

[TypeId("ec992a58887446e2aa317fa8c9450201")]
public sealed class QqyxEctoplasmicArmorBonuses : UnitFactComponentDelegate<QqyxEctoplasmicArmorBonuses.State> {
    // Native armor, shield, and encumbrance each have their own cap; keep the skin independent.
    private const ModifiableValueArmorClass.DexBonusLimiter.SourceType SkinLimiter =
        (ModifiableValueArmorClass.DexBonusLimiter.SourceType)0x29ad10;
    public sealed class State {
        [JsonProperty] public ModifiableValueArmorClass.DexBonusLimiter Limiter;
    }

    public override void OnTurnOn() => Attach();
    public override void OnPostLoad() {
        if (Fact.Active) Attach();
    }
    public override void OnTurnOff() {
        var ac = Owner.Stats.AC;
        ac.OnChanged -= UpdateArmor;
        ac.RemoveModifiersFrom(Runtime);
        Data.Limiter?.Remove();
        Data.Limiter = null;
    }
    private void Attach() {
        var ac = Owner.Stats.AC;
        if (Data.Limiter?.AppliedTo != ac) Data.Limiter = ac.AddDexBonusLimiter(2, SkinLimiter);
        ac.OnChanged -= UpdateArmor;
        ac.OnChanged += UpdateArmor;
        Refresh(ac);
    }

    private void UpdateArmor(ModifiableValue ac, int oldValue) {
        // Stat callbacks are not called in the delegate's entity/fact context.
        var source = ac.Owner?.Buffs.GetBuff(PsionSkinEffects.Armor);
        if (source?.Active != true) return;
        source.CallComponents<QqyxEctoplasmicArmorBonuses>(component => component.Refresh(ac));
    }

    [ThreadStatic] private static bool refreshing;
    private void Refresh(ModifiableValue ac) {
        if (refreshing) return;
        refreshing = true;
        try {
            // Owlcat tracks the enhancement of worn armor independently of base armor.
            // Discount it here so +8 competes against the total worn Armor bonus, not its base only.
            // The native stat returns null when the descriptor has no modifiers.
            int enhancement = ac.GetModifiers(ModifierDescriptor.ArmorEnhancement)
                ?.Select(m => m.ModValue).DefaultIfEmpty().Max() ?? 0;
            int desired = Math.Max(0, 8 - Math.Max(0, enhancement));
            int currently = ac.GetModifiers(ModifierDescriptor.Armor)
                ?.Where(m => m.Source == Fact).Select(m => m.ModValue).DefaultIfEmpty().Max() ?? 0;
            if (desired == currently) return;
            ac.RemoveModifiersFrom(Runtime);
            if (desired > 0) ac.AddModifierUnique(desired, Runtime, ModifierDescriptor.Armor);
        } finally { refreshing = false; }
    }
}

[TypeId("ec992a58887446e2aa317fa8c9450202")]
public sealed class QqyxSkinSmiteCharge : UnitFactComponentDelegate<QqyxSkinSmiteCharge.State>,
    IInitiatorRulebookHandler<RuleAttackRoll>, IInitiatorRulebookHandler<RulePrepareDamage>,
    IRulebookHandler<RuleAttackRoll>, IRulebookHandler<RulePrepareDamage>, ISubscriber, IInitiatorRulebookSubscriber {
    public bool AgainstEvil;
    public sealed class State {
        // 0 available, 1 primed, 2 spent. State is per applied form and persists in saves.
        [JsonProperty] public int Charge;
        [JsonIgnore] internal readonly ConditionalWeakTable<RuleAttackRoll, object> MatchedAttempts = new();
    }

    internal bool TryArm(bool arm) {
        if (Data.Charge != 0) return false;
        if (arm) Data.Charge = 1;
        return true;
    }
    public void OnEventAboutToTrigger(RuleAttackRoll evt) {
        var attack = evt.RuleAttackWithWeapon;
        if (Data.Charge != 1 || attack == null || attack.IsAttackOfOpportunity || attack.IsRend
            || evt.AttackType != AttackType.Melee || evt.Weapon?.Blueprint?.IsMelee != true) return;
        Data.Charge = 2;
        Data.MatchedAttempts.Add(evt, new object());
    }
    public void OnEventDidTrigger(RuleAttackRoll evt) { }
    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        var roll = evt.ParentRule.AttackRoll;
        if (roll?.IsHit != true || evt.DamageBundle.WeaponDamage is not { } damage || !Data.MatchedAttempts.Remove(roll)) return;
        if (evt.Target?.Descriptor.Alignment.ValueRaw.HasComponent(AgainstEvil ? AlignmentComponent.Evil : AlignmentComponent.Good) == true)
            damage.AddModifier(10, Fact);
    }
    public void OnEventDidTrigger(RulePrepareDamage evt) { }
}

[TypeId("ec992a58887446e2aa317fa8c9450203")]
public sealed class QqyxSkinSmiteRestriction : BlueprintComponent, IAbilityRestriction {
    public bool AgainstEvil;
    public bool IsAbilityRestrictionPassed(AbilityData ability) => PsionSkinEffects.CanArm(ability?.Caster?.Unit, AgainstEvil);
    public string GetAbilityRestrictionUIText() =>
        PsionClass.Text("The active skin must have a smite available.", "当前外皮必须还有未准备的斩击。");
}

[TypeId("ec992a58887446e2aa317fa8c9450204")]
public sealed class QqyxSkinSmiteArm : ContextAction {
    public bool AgainstEvil;
    public override string GetCaption() => "Ready an active skin's next melee smite";
    public override void RunAction() => PsionSkinEffects.CanArm(Context?.MaybeCaster, AgainstEvil, true);
}
