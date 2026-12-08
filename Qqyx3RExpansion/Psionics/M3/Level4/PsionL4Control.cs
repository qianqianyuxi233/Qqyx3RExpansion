using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL4Control {
    internal const string Dominate = "dominate-psionic", Bonds = "burrowing-bonds",
        Vampire = "psychic-vampire", Agitation = "matter-agitation";
    private const string Key = "e724af9f365b4c138b8cfedb982a";
    internal const string DominateBp = Key + "4001", BondsBp = Key + "4002", VampireBp = Key + "4003", AgitationBp = Key + "4004";
    internal const string VampireTouchBp = Key + "4101", StrEscapeBp = Key + "4102", MobilityEscapeBp = Key + "4103",
        DismissBondsBp = Key + "4104", MaintainBp = Key + "4105", StopBp = Key + "4106";
    private const string DominatedBp = Key + "4201", BoundBp = Key + "4202", ChargeBp = Key + "4203",
        HeatedBp = Key + "4204", ConcentratingBp = Key + "4205";
    internal static BlueprintBuff Dominated, Bound, Charge, Heated, Concentrating;
    private static BlueprintFeature[][] categories;
    internal static readonly SpellDescriptor DominateDescriptor = SpellDescriptor.MindAffecting | SpellDescriptor.Compulsion;
    private static readonly int[] DurationCost = { 0, 1, 2, 4 };
    internal static bool DominateCost(int extra, int option, out int max) {
        max = 0;
        if (option is < 0 or > 11) return false;
        int left = extra - 2 * (option % 3) - DurationCost[option / 3];
        if (left < 0 || left % 2 != 0) return false;
        max = 1 + left / 2;
        return true;
    }
    internal static bool BondsOption(int extra, int option, out int size, out int dc, out int damage) {
        size = option & 15; dc = option >> 4; damage = extra / 2 - size - dc;
        return extra >= 0 && extra <= 13 && extra % 2 == 0 &&
            size <= (int)Size.Colossal - (int)Size.Medium && dc >= 0 && damage >= 0;
    }
    internal static bool Dominatable(UnitEntityData caster, UnitEntityData target, int tier) {
        if (tier is < 0 or > 2 || caster == null || target == null || !target.IsInGame
            || target.State.IsDead || !caster.IsEnemy(target) || categories == null) return false;
        if (categories[0].Any(f => target.HasFact(f)) || target.Blueprint.Type?.name.StartsWith("Ooze", StringComparison.OrdinalIgnoreCase) == true
            || target.Faction?.AssetGuid.ToString() is "24a215bb66e34153b4d648829c088ae6" or "85e3fd9173cb404997c6f9bc1742e117") return false;
        if (categories[2].Any(f => target.HasFact(f))) return tier >= 2;
        if (categories[1].Any(f => target.HasFact(f))) return tier >= 1;
        return true;
    }
    private static BlueprintFeature[] Types(params object[] ids) =>
        ids.Select(id => BlueprintTool.Get<BlueprintFeature>(id.ToString())).Where(f => f != null).ToArray();
    internal static void Configure() {
        if (Concentrating != null) return;
        var dominate = PsionPowers.RequireIcon("icon_dominate_psionic.png");
        var bonds = PsionPowers.RequireIcon("icon_burrowing_bonds.png");
        var vampire = PsionPowers.RequireIcon("icon_psychic_vampire.png");
        var agitation = PsionPowers.RequireIcon("icon_matter_agitation.png");
        categories = new[] {
            Types(FeatureRefs.ConstructType, FeatureRefs.PlantType, FeatureRefs.UndeadType, FeatureRefs.VerminType, "b0efed5c0c814e3486fb8c8932af3bcc"),
            Types(FeatureRefs.AnimalType, FeatureRefs.FeyType, FeatureRefs.GiantSubtype, FeatureRefs.MagicalBeastType, FeatureRefs.MonstrousHumanoidType),
            Types(FeatureRefs.AberrationType, FeatureRefs.DragonType, FeatureRefs.SubtypeElemental, FeatureRefs.OutsiderType),
        };
        Register(Dominate, 7, true, e => e is >= 0 and <= 13);
        Register(Bonds, 7, true, e => e is >= 0 and <= 13 && e % 2 == 0);
        Register(Vampire, 7, true, e => e == 0);
        Register(Agitation, 1, true, e => e == 0);
        const string domEn = "Full-round manifestation. One humanoid fights on your side under AI control on a failed Will save, while you concentrate and for 1 additional round. Spend 2 or 4 PP to expand eligible creature types, 2 PP per additional nearby target, or 1/2/4 PP for 1 hour/1 day/1 day per ML instead. Each extra 2 PP increases DC by 1.";
        const string domZh = "整轮显能。类人生物意志豁免失败后，在你专注期间及结束后1轮内由 AI 操控、为你作战。额外投入2或4 PP 可扩大生物类别，每额外2 PP 可多选一个邻近目标；投入1、2或4 PP 可把持续时间改为1小时、1天或每 ML 1天。每额外投入2 PP，DC＋1。";
        Dominated = Buff(DominatedBp, Dominate, "Dominated", "受支配", dominate,
            new SpellDescriptorComponent { Descriptor = DominateDescriptor },
            new ChangeFaction { m_Type = ChangeFaction.ChangeType.ToCaster, m_AllowDirectControl = false, m_NoFogOfWarOnMainCharacter = true });
        Power(Dominate, DominateBp, "Psionic Dominate", "灵能支配术", domEn, domZh, dominate, AbilityRange.Medium, sr:true)
            .SetCanTargetEnemies(true).SetLocalizedSavingThrow(SavingThrow.WillNegates)
            .OnConfigure(bp => bp.SetIsFullRoundAction(true))
            .AddComponent(new SpellDescriptorComponent { Descriptor = DominateDescriptor })
            .AddComponent(new PsionL4TargetRestriction { Power = Dominate })
            .AddComponent(new PsionL4DominateDelivery()).AddComponent(Action(new PsionL4DominateApply())).Configure();
        ConfigureBonds(bonds);
        ConfigureVampire(vampire);
        ConfigureConcentration(agitation);
    }
    private static void Register(string id, int cost, bool dispel, Func<int,bool> valid) {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, cost, true, dispel, (int extra, out PsionicEffect effect) => {
            effect = new PsionicEffect(0, 1, 0, 0, id);
            return valid(extra);
        }));
    }
    internal static AbilityConfigurator Power(string id, string bp, string en, string zh, string de, string dz, Sprite icon, AbilityRange range, bool sr) =>
        Ability(id, bp, en, zh, de, dz, icon, range, sr, true)
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true });
    internal static AbilityConfigurator Ability(string id, string bp, string en, string zh, string de, string dz, Sprite icon, AbilityRange range, bool sr, bool learning = false) =>
        AbilityConfigurator.New("QqyxPsionL4Control." + id, bp)
            .SetDisplayName(PsionClass.L("L4.Control." + id + ".Name", en, zh))
            .SetDescription(learning ? PsionLearning.Description(id, de, dz) : PsionClass.L("L4.Control." + id + ".Desc", de, dz))
            .SetIcon(icon).SetType(learning || sr ? AbilityType.SpellLike : AbilityType.Special).SetRange(range)
            .SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(a => { a.SpellResistance = sr; a.m_AutoUseIsForbidden = true; a.EffectOnEnemy = AbilityEffectOnUnit.Harmful; });
    internal static BlueprintBuff Buff(string bp, string id, string en, string zh, Sprite icon, params BlueprintComponent[] components) {
        var b = BuffConfigurator.New("QqyxPsionL4Control.Buff." + id, bp)
            .SetDisplayName(PsionClass.L("L4.Control.Buff." + id + ".Name", en, zh))
            .SetIcon(icon).OnConfigure(x => x.Stacking = StackingType.Replace);
        foreach (var c in components) b.AddComponent(c);
        return b.Configure();
    }
    internal static BlueprintUnitFactReference FactRef(string id) => BlueprintTool.GetRef<BlueprintUnitFactReference>(id);
    internal static AbilityEffectRunAction Action(GameAction action) => new() { Actions = new() { Actions = new[] { action } } };
    internal static Buff ApplyBuff(UnitEntityData unit, BlueprintBuff blueprint, MechanicsContext context, TimeSpan? duration, bool dispellable) {
        var buff = unit.Buffs.AddBuff(blueprint, context, duration);
        if (buff != null) { buff.IsNotDispelable = !dispellable; buff.IsFromSpell = dispellable; }
        return buff;
    }
    internal static bool Save(MechanicsContext ctx, UnitEntityData unit, SavingThrowType type, int dc) =>
        ctx.TriggerRule(new RuleSavingThrow(unit, type, dc)).IsPassed;
}

public sealed class PsionL4TargetRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public string Power;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        var unit = target?.Unit;
        if (caster == null || unit?.IsInGame != true || unit.State.IsDead) return false;
        var choice = PsionicHarmonyPatches.TryGetFrozenChoice(caster, Power, out var frozen)
            ? frozen : PsionAugmentMenu.Selection(caster, Power);
        return Power switch {
            PsionL4Control.Dominate => PsionL4Control.Dominatable(caster, unit, choice.MenuOption % 3),
            PsionL4Control.Bonds => (int)unit.Descriptor.State.Size <= (int)Size.Medium + (choice.MenuOption & 15),
            PsionL4Control.Vampire => choice.MenuOption < 3 ? unit == caster || caster.IsEnemy(unit)
                : unit == caster && PsionL4VampireCharge.NaturalWeapon(caster) != null,
            PsionL4Control.Agitation => caster.IsEnemy(unit),
            _ => false,
        };
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) => PsionClass.Text(
        "This target does not fit the power or the selected augmentation.", "此目标不符合异能或所选增幅的要求。");
}

public sealed class PsionL4DominateDelivery : AbilityDeliverEffect {
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext cast, TargetWrapper target) {
        if (!PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || !PsionL4Control.DominateCost(plan.Cost - plan.Power.BaseCost, plan.MenuOption, out int max)) yield break;
        var units = PsionL2Targeting.Targets(cast);
        if (max == 1 && units.Count == 0 && target.Unit != null) units = new[] { target.Unit };
        if (units.Count != max) yield break;
        foreach (var unit in units)
            if (PsionL4Control.Dominatable(cast.MaybeCaster, unit, plan.MenuOption % 3))
                yield return new AbilityDeliveryTarget(new TargetWrapper(unit));
    }
}

public sealed class PsionL4DominateApply : ContextAction {
    public override string GetCaption() => "Apply native domination to the independently selected target";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        var unit = Target?.Unit;
        var caster = cast?.MaybeCaster;
        if (unit == null || caster == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || PsionL4Control.Save(Context, unit, SavingThrowType.Will, plan.DifficultyClass)) return;
        int duration = plan.MenuOption / 3;
        var time = duration switch {
            1 => TimeSpan.FromHours(1), 2 => TimeSpan.FromDays(1), 3 => TimeSpan.FromDays(plan.Source.ManifesterLevel),
            _ => TimeSpan.FromSeconds(6),
        };
        var buff = PsionL4Control.ApplyBuff(unit, PsionL4Control.Dominated, Context, time, true);
        if (duration == 0 && buff is { IsSuppressed: false })
            caster.Parts.Ensure<PsionL4Concentration>().Track(cast, unit, buff, false, int.MaxValue);
    }
}

