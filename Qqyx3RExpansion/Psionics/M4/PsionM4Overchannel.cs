using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using Kingmaker.Blueprints.Classes;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Overchannel {
    internal const string Guid = "478b72099a314ca69849d1a123f358a5";
    internal static BlueprintFeature Feature { get; private set; }
    private sealed class Charge { internal int Paid; }
    private static readonly ConditionalWeakTable<AbilityExecutionContext,Charge> Charged = new();

    internal static void Configure() {
        if (Feature != null) return;
        Feature = FeatureConfigurator.New("QqyxM4.Overchannel", Guid).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4.Overchannel.Name", "Overchannel", "超限显能"))
            .SetDescription(PsionClass.L("M4.Overchannel.Description",
                "Choose a boost for each manifestation. At character level 1, you can increase effective ML by 1 and take 1d8 damage; at level 8 you may instead choose +2 and 3d8; at level 15 you may instead choose +3 and 5d8. The higher ML affects this manifestation's PP spending limit, caster/manifester level, duration, damage, range and resistance check. It does not alter your SML, powers known, learning prerequisites or maximum PP.",
                "每次显能可自行决定是否超限。角色 1 级可使本次有效 ML＋1，承受 1d8 伤害；8 级起可改选 ML＋2，承受 3d8；15 级起可改选 ML＋3，承受 5d8。仅影响本次 PP 投入上限、施法／显能等级、持续时间、伤害、距离和穿透检定，不改变 SML、已知异能、学习前置或 PP 上限。"))
            .SetIcon(IconLoader.Load(Path.Combine("Psionics","icon_overchannel.png"))
                ?? PsionPowers.RequireIcon("icon_mind_thrust.png"))
            .SetGroups(FeatureGroup.Feat)
            .Configure();
    }

    internal static int MaxAtLevel(int characterLevel) =>
        characterLevel >= 15 ? 3 : characterLevel >= 8 ? 2 : characterLevel >= 1 ? 1 : 0;

    internal static int Max(UnitEntityData unit) =>
        Feature != null && unit?.Descriptor.HasFact(Feature) == true
            ? MaxAtLevel(unit.Progression.CharacterLevel, PsionMythicFeats.HasOverchannel(unit)) : 0;

    internal static int MaxAtLevel(int characterLevel, bool mythic) {
        int standard = MaxAtLevel(characterLevel);
        return standard > 0 && mythic ? standard + 1 : standard;
    }

    internal static int DamageDice(UnitEntityData unit, int boost) =>
        DamageDice(boost, unit != null && PsionMythicFeats.HasOverchannel(unit));

    internal static int DamageDice(int boost, bool mythic = false) =>
        (mythic ? boost - 1 : boost) switch { 1 => 1, 2 => 3, 3 => 5, _ => 0 };

    internal static void Pay(AbilityExecutionContext context, ManifestPlan plan) {
        if (context?.MaybeCaster is not { } caster || plan == null) return;
        int dice = plan.OverchannelDamageDice >= 0
            ? plan.OverchannelDamageDice : DamageDice(caster, plan.Overchannel);
        if (dice == 0 || Interlocked.Exchange(ref Charged.GetValue(context, _ => new Charge()).Paid,1) != 0) return;

        // This is damage from the feat, not from the spell that it improves. Deliberately
        // do not inherit the manifestation context, target, descriptors, SR, or spell dice modifiers.
        var fact = Feature == null ? null : caster.Descriptor.GetFact(Feature);
        var damage = new DirectDamage(new DiceFormula(dice,DiceType.D8)) { SourceFact = fact };
        Rulebook.Trigger(new RuleDealDamage(caster,caster,damage) {
            Reason = fact != null ? new RuleReason(fact) : new RuleReason(caster),
            IgnoreDamageReduction = true,
            DisablePrecisionDamage = true,
            DisableSneakDamage = true,
        });
    }
}

