using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers.Mechanics.Buffs;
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
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM3 {
    internal const string Crystal = "crystal-shard", Ray = "energy-ray", Screen = "force-screen",
        Thrust = "mind-thrust", Feedback = "biofeedback", Burst = "burst", Destiny = "destiny-dissonance";
    internal const string CrystalBp = "7c87b14879564148ac56b45832563a40", RayBp = "46811ab33c6a474181a6d627ae514a39",
        ScreenBp = "c46fb65e3eec4e9cab5eed6d056c7680", ThrustBp = "b17343e3411f44539807de901d528bbb",
        FeedbackBp = "39cd2a10051949689edd7bae728ca0d5", BurstBp = "341b74e126cb4f6eaffa468f9d93cab2",
        DestinyBp = "5468a031f0444199837eabebb5adc1d6", DismissBp = "42f0eccc5c2a48c6bb61d16fdbb1bfa3";
    internal const string ScreenBuff = "5e7431fe4c9c4043a2db56670130cfdf", FeedbackBuff = "8d1037634d2d45728fe90d877f0f5111",
        BurstBuff = "9f2618e1c7254b0e95b5b25c4029a37b", DestinyBuff = "ea7b058c378944a5b5a77157a60514c2";
    private const string RayProjectile = "8cc159ce94d29fe46a94b80ce549161f";
    private const string RayWeapon = "f6ef95b1f7bb52b408a5b345a330ffe8";
    private const string TouchWeapon = "bb337517547de1a4189518d404ec49d4";

    private static readonly (string Guid, PsionEnergy Energy, string En, string Zh, SpellDescriptor Descriptor)[] RayVariants = {
        ("e35abb986e7741378aac12a1003d461e", PsionEnergy.Cold, "Cold", "寒冷", SpellDescriptor.Cold),
        ("b97c7e8627234ee0aae7e23d8e50574f", PsionEnergy.Electricity, "Electricity", "电击", SpellDescriptor.Electricity),
        ("1aee834661014d4eace63c7631f01094", PsionEnergy.Fire, "Fire", "火焰", SpellDescriptor.Fire),
        ("35e41556050b459bb8278c4517e6909f", PsionEnergy.Sonic, "Sonic", "音波", SpellDescriptor.Sonic),
    };
    internal static bool Ready { get; private set; }

    public static void Configure() {
        if (Ready) return;
        Register(Crystal, 1, false, false, 1, true);
        Register(Ray, 1, true, false, 1, true);
        Register(Screen, 1, false, true, 4, false);
        Register(Thrust, 1, true, false, 1, true, 2);
        Register(Feedback, 3, false, true, 3, false);
        Register(Burst, 1, false, true, 0, false);
        Register(Destiny, 1, true, true, 0, false);

        var crystal = PsionPowers.RequireIcon("icon_crystal_shard.png");
        var ray = PsionPowers.RequireIcon("icon_energy_ray.png");
        var screen = PsionPowers.RequireIcon("icon_force_screen.png");
        var thrust = PsionPowers.RequireIcon("icon_mind_thrust.png");
        var feedback = PsionPowers.RequireIcon("icon_biofeedback.png");
        var burst = PsionPowers.RequireIcon("icon_burst.png");
        var destiny = PsionPowers.RequireIcon("icon_destiny_dissonance.png");

        Buff(Screen, ScreenBuff, "Force Screen", "力场屏障", screen,
            new AddContextStatBonus { Descriptor = ModifierDescriptor.Shield, Stat = StatType.AC, Value = Rank() },
            new ForceScreenAgainstIncorporeal());
        Buff(Feedback, FeedbackBuff, "Biofeedback", "生物反馈", feedback,
            new AddDamageResistancePhysical { Value = Rank(), UsePool = false });
        Buff(Burst, BurstBuff, "Burst", "速度爆发", burst,
            new AddContextStatBonus { Descriptor = ModifierDescriptor.Enhancement, Stat = StatType.Speed, Value = 10 });
        Buff(Destiny, DestinyBuff, "Destiny Dissonance", "体验命运", destiny,
            new AddCondition { Condition = UnitCondition.Sickened });

        Ability(Crystal, CrystalBp, "Crystal Shard", "水晶碎片",
            "Close-range ranged touch: 1d6 piercing, plus 1d6 per extra PP. No save.",
            "近距远程接触；命中造成 1d6 穿刺伤害，每额外投入 1 PP 加 1d6。无豁免。", crystal, AbilityRange.Close)
            .SetCanTargetEnemies(true).AddComponent(Mark(Crystal)).AddComponent(RangedTouch())
            .AddComponent(Effect()).Configure();

        foreach (var e in RayVariants) {
            Ability(Ray + "." + e.En, e.Guid, "Energy Ray — " + e.En, "能量射线·" + e.Zh,
                "Ranged touch, 1d6 per PP. Cold/fire +1 per die, sonic −1 per die; electricity +2 to resistance checks and +3 to hit metal-armored targets. No save.",
                "远程接触。每投入 1 PP 造成 1d6；寒冷／火焰每骰 +1，音波每骰 −1，电击穿透 +2、对穿金属甲的目标命中 +3。无豁免。", ray, AbilityRange.Close, true)
                .SetCanTargetEnemies(true).AddComponent(new SpellDescriptorComponent { Descriptor = e.Descriptor })
                .OnConfigure(bp => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(RayBp))
                .AddComponent(Mark(Ray, e.Energy)).AddComponent(RangedTouch()).AddComponent(Effect()).Configure();
        }
        Ability(Ray, RayBp, "Energy Ray", "能量射线", "Choose cold, electricity, fire or sonic.",
            "选择寒冷、电击、火焰或音波，再指定目标。", ray, AbilityRange.Close)
            .SetCanTargetEnemies(true).OnConfigure(bp => bp.SpellResistance = true)
            .AddComponent(new AbilityVariants { m_Variants = RayVariants.Select(e => BlueprintTool.GetRef<BlueprintAbilityReference>(e.Guid)).ToArray() })
            .Configure();

        Self(Screen, ScreenBp, "Force Screen", "力场屏障", "+4 shield AC for 1 minute/ML; +1 per 4 extra PP.",
            "每显能等级持续 1 分钟，AC 获得 +4 盾牌加值，每额外投入 4 PP 再 +1。对虚体接触攻击也有效。", screen);
        Ability(Thrust, ThrustBp, "Mind Thrust", "心灵戳刺", "1d10 per PP. Will negates; +1 DC per 2 extra PP. Mind-affecting.",
            "每投入 1 PP 造成 1d10 伤害；意志通过则无效。每额外投入 2 PP，DC +1。影响心灵。", thrust, AbilityRange.Close, true)
            .SetCanTargetEnemies(true).AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting })
            .AddComponent(Mark(Thrust)).AddComponent(Effect(SavingThrowType.Will)).Configure();
        Self(Feedback, FeedbackBp, "Biofeedback", "生物反馈", "DR 2/– for 1 minute/ML; +1 per 3 extra PP. Dismissible.",
            "每显能等级持续 1 分钟，获得伤害减免 2／－，每额外投入 3 PP 再 +1。可主动解消。", feedback);
        Ability("dismiss-biofeedback", DismissBp, "Dismiss Biofeedback", "解消生物反馈",
            "End Biofeedback without spending PP.", "结束自己的生物反馈，不消耗灵能点。", feedback, AbilityRange.Personal)
            .SetType(AbilityType.Special).SetCanTargetSelf(true).AddComponent(new BiofeedbackDismissRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] {
                new ContextActionRemoveBuff { m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(FeedbackBuff), OnlyFromCaster = true },
            } } }).Configure();
        Self(Burst, BurstBp, "Burst", "速度爆发", "Swift: +10 ft enhancement to land speed for 1 round.",
            "迅捷动作；陆地速度获得 +10 英尺增强加值，持续 1 轮。灵旅者专精。", burst, UnitCommand.CommandType.Swift);
        Ability(Destiny, DestinyBp, "Destiny Dissonance", "体验命运",
            "Melee touch. Sickened for 1 round/ML, no save.",
            "近战接触；命中使目标陷入反胃（Sickened），每显能等级持续 1 轮。无豁免。洞察者专精。", destiny, AbilityRange.Touch, true)
            .SetCanTargetEnemies(true).AddComponent(Mark(Destiny))
            .AddComponent(new AbilityDeliverTouch { m_TouchWeapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(TouchWeapon) })
            .AddComponent(Effect()).Configure();
        Ready = true;
    }

    private static void Register(string id, int pp, bool pr, bool dispel, int step, bool dice, int dcEvery = 0) {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, pp, pr, dispel, (int extra, out PsionicEffect effect) => {
            effect = new PsionicEffect(dice ? 1 + extra : 0, 1, 0, dcEvery == 0 ? 0 : extra / dcEvery, id);
            return extra >= 0 && (step == 0 ? extra == 0 : extra % step == 0);
        }));
    }

    private static Sprite Icon(string guid) => BlueprintTool.Get<BlueprintAbility>(guid).Icon;
    private static ContextValue Rank() => new() { ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus };
    private static PsionicAbilityComponent Mark(string id, PsionEnergy energy = PsionEnergy.None)
        => new() { SourceId = PsionClass.Source, PowerId = id, Dynamic = true, Energy = energy };
    private static AbilityEffectRunAction Effect(SavingThrowType save = SavingThrowType.Unknown)
        => new() { SavingThrowType = save, Actions = new ActionList { Actions = new GameAction[] { new PsionM3Effect() } } };
    private static AbilityDeliverProjectile RangedTouch() => new() {
        m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(RayProjectile) },
        m_Weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(RayWeapon),
        Type = AbilityProjectileType.Simple, NeedAttackRoll = true,
    };
    private static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enDesc, string zhDesc,
        Sprite icon, AbilityRange range, bool pr = false) => AbilityConfigurator.New("QqyxPsionM3." + key, guid)
        .SetDisplayName(PsionClass.L(key + ".Name", en, zh)).SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
        .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard)
        .OnConfigure(bp => { bp.SpellResistance = pr; bp.m_AutoUseIsForbidden = true; });
    private static void Self(string key, string guid, string en, string zh, string enDesc, string zhDesc, Sprite icon,
        UnitCommand.CommandType action = UnitCommand.CommandType.Standard) =>
        Ability(key, guid, en, zh, enDesc, zhDesc, icon, AbilityRange.Personal)
            .SetActionType(action).SetCanTargetSelf(true).AddComponent(Mark(key)).AddComponent(Effect()).Configure();
    private static void Buff(string key, string id, string en, string zh, Sprite icon, params BlueprintComponent[] effects) {
        var builder = BuffConfigurator.New("QqyxPsionM3Buff." + key, id).SetDisplayName(PsionClass.L(key + ".Name", en, zh))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace);
        foreach (var effect in effects) builder.AddComponent(effect);
        builder.Configure();
    }

    internal static bool IsClose(string id) => id is Crystal or Ray or Thrust;
    internal static bool RequiresLivingTarget(string id) => IsClose(id) || id == Destiny;
}

public sealed class PsionM3DisciplineGrant : UnitFactComponentDelegate {
    public override void OnActivate() => PsionLearning.RefreshFacts(Owner);
}
public sealed class BiofeedbackDismissRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(Kingmaker.UnitLogic.Abilities.AbilityData ability) =>
        ability?.Caster?.Unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionM3.FeedbackBuff)) != null;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No active Biofeedback.", "当前没有生物反馈。");
}

public sealed class ForceScreenAgainstIncorporeal : UnitFactComponentDelegate,
    ITargetRulebookHandler<RuleCalculateAC>, IRulebookHandler<RuleCalculateAC>, ISubscriber, ITargetRulebookSubscriber {
    private const string Incorporeal = "c4a7f98d743bc784c9d4cf2105852c39";
    public void OnEventAboutToTrigger(RuleCalculateAC evt) {
        if (!evt.AttackType.IsTouch() || !evt.Initiator.HasFact(BlueprintTool.Get<BlueprintFeature>(Incorporeal))) return;
        int value = Fact.MaybeContext?[AbilitySharedValue.StatBonus] ?? 0;
        if (value > 0) evt.AddModifier(value, Fact, ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleCalculateAC evt) { }
}

[HarmonyPatch(typeof(RuleCalculateAttackBonus), nameof(RuleCalculateAttackBonus.OnTrigger))]
internal static class PsionElectricRayArmor {
    // WotR has armor type blueprints but no material property. Recognize stock metal armor types;
    // effects without a metal type and shields alone do not qualify.
    private static readonly HashSet<string> MetalArmor = new(StringComparer.Ordinal) {
        "da1b160cd13f16a429499b96636f6ed9", "d326c3c61a84c6f40977c84fab41503d", "fc833429a7064e499b5177e04a032a72",
        "bdcce0ac4c930b84a849f935a4bdd93e", "cd4a47c5bacbff3498e960eec3a83485", "7b9bb0bc92bb7414d8ba44bcdd55ece6",
        "7467b0ab8641d8f43af7fc46f2108a1a", "55a6ac3d3ed31fc4d8a7f26f509999a8", "afd9065539b3ac5499eddca923654c4b",
        "a59bf41f441456a4e8b04b09cb889af8", "9511d62bcfc57c245bf64350a5933470", "abefac7d8f98aeb40a167e0f5978d9c7",
        "f95c21c70a5677346b75e447c7225ba6",
    };
    private static void Prefix(RuleCalculateAttackBonus __instance) {
        if (Rulebook.CurrentContext?.PreviousEvent is not RuleAttackRoll roll) return;
        var ability = roll.Reason.Context?.SourceAbilityContext?.Ability;
        var marker = PsionicAbilityAdapter.Mark(ability);
        if (marker?.PowerId != PsionM3.Ray || marker.Energy != PsionEnergy.Electricity || ability.Fact == null) return;
        var type = __instance.Target?.Body.Armor.MaybeArmor?.Blueprint.Type;
        if (type != null && MetalArmor.Contains(type.AssetGuid.ToString()))
            __instance.AddModifier(3, ability.Fact, ModifierDescriptor.UntypedStackable);
    }
}

public sealed class PsionM3Effect : ContextAction {
    public override string GetCaption() => "Apply first-wave psionic power";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        if (context == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        int extra = plan.Cost - plan.Power.BaseCost;
        int ml = plan.Source.ManifesterLevel;
        switch (plan.Power.Id) {
            case PsionM3.Crystal:
                Damage(plan.Effect.DamageDice, DiceType.D6, 0, new DamageTypeDescription {
                    Type = DamageType.Physical, Physical = new DamageTypeDescription.PhysicalData { Form = PhysicalDamageForm.Piercing },
                });
                break;
            case PsionM3.Ray:
                var energy = PsionicAbilityAdapter.Mark(context.Ability)?.Energy ?? PsionEnergy.None;
                var type = energy switch {
                    PsionEnergy.Cold => DamageEnergyType.Cold, PsionEnergy.Electricity => DamageEnergyType.Electricity,
                    PsionEnergy.Fire => DamageEnergyType.Fire, PsionEnergy.Sonic => DamageEnergyType.Sonic, _ => (DamageEnergyType?)null,
                };
                if (type == null) break;
                int bonusPerDie = energy is PsionEnergy.Cold or PsionEnergy.Fire ? 1 : energy == PsionEnergy.Sonic ? -1 : 0;
                Damage(plan.Effect.DamageDice, DiceType.D6, bonusPerDie * plan.Effect.DamageDice,
                    new DamageTypeDescription { Type = DamageType.Energy, Energy = type.Value });
                break;
            case PsionM3.Screen: Apply(PsionM3.ScreenBuff, 60 * ml, 4 + extra / 4, plan); break;
            case PsionM3.Thrust:
                if (Context.SavingThrow is { IsPassed: false })
                    Damage(plan.Effect.DamageDice, DiceType.D10, 0, new DamageTypeDescription { Type = DamageType.Direct });
                break;
            case PsionM3.Feedback: Apply(PsionM3.FeedbackBuff, 60 * ml, 2 + extra / 3, plan); break;
            case PsionM3.Burst: Apply(PsionM3.BurstBuff, 6, 0, plan); break;
            case PsionM3.Destiny: Apply(PsionM3.DestinyBuff, 6 * ml, 0, plan); break;
        }
    }
    private static void Damage(int dice, DiceType type, int bonus, DamageTypeDescription damage) =>
        new ContextActionDealDamage {
            DamageType = damage,
            Value = new ContextDiceValue { DiceType = type, DiceCountValue = dice, BonusValue = bonus },
        }.RunAction();
    private void Apply(string id, int seconds, int rank, ManifestPlan plan) {
        Context[AbilitySharedValue.StatBonus] = rank;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(id), UseDurationSeconds = true, DurationSeconds = seconds,
        }, plan.Power).RunAction();
    }
}
