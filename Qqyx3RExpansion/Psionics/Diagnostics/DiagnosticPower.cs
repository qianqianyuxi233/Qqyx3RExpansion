#if QQYX_TRAINING_DUMMY
using Kingmaker.UnitLogic;
using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class DiagnosticPower {
    private const string Parent = "2c3de6eec9e045708a9853cf8dea7671";
    private const string First = "dec99376218e415c82bac76322fb1602";
    private const string Third = "ca222ee9806045fa9daf1f6d13fed926";
    private const string Ninth = "e30f004c294c46c1bdb073264dd36f93";
    private const string Tenth = "0d489615077e41b980197fec181f2da4";
    private const string Focus = "9fb1311f89b24a47b99cf79d2b2ee9fa";
    private const string FocusMove = "88a6923ac5b6476da77427b9573858a1";
    private const string GrantGuid = "553a8361c68f447d91f2f80f9714ba56";
    private const string SourceId = "qqyx-m1-diagnostic";
    private const string PowerId = "energy-ray-diagnostic";
    private static readonly IReadOnlyDictionary<string, int> Known = new Dictionary<string, int> { [PowerId] = 1 };
    internal static BlueprintFeature Grant { get; private set; }

    public static void Configure() {
        PsionicAbilityAdapter.RegisterSource(SourceId, unit => Grant != null && unit.Descriptor.HasFact(Grant)
            ? new PsionicSource(SourceId, 9, 9, 11, 12, 9, 5, Known) : null);
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(PowerId, 1, true, false, Augment));

        ConfigureRay(First, 1);
        ConfigureRay(Third, 3);
        ConfigureRay(Ninth, 9);
        ConfigureRay(Tenth, 10);
        AbilityConfigurator.New("M1DiagnosticEnergyRay", Parent)
            .SetDisplayName(LocalizationTool.CreateString("Psionics.DiagnosticRay", "M1 诊断能量射线"))
            .SetDescription(LocalizationTool.CreateString("Psionics.DiagnosticRay.Description", "选择 PP 档位。火焰射线，每投入 1 PP 造成 1d6 伤害。"))
            .SetType(AbilityType.SpellLike)
            .AddComponent(new AbilityVariants {
                m_Variants = new[] { First, Third, Ninth, Tenth }.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray(),
            })
            .Configure();

        ConfigureFocus(Focus, false);
        ConfigureFocus(FocusMove, true);
        Grant = FeatureConfigurator.New("M1PsionicsDiagnosticGrant", GrantGuid)
            .SetDisplayName(LocalizationTool.CreateString("Psionics.Grant", "M1 灵能诊断"))
            .SetDescription(LocalizationTool.CreateString("Psionics.Grant.Description", "开发验证用：ML 9、最大 12 PP。"))
            .AddFacts(new List<Blueprint<BlueprintUnitFactReference>> { Parent })
            .Configure();
    }

    public static void GrantTo(UnitEntityData unit) {
        if (!unit.Descriptor.HasFact(Grant)) unit.AddFact(Grant, null, null);
        unit.Parts.Ensure<UnitPartPsionicPool>().Initialize();
    }

    private static bool Augment(int extra, out PsionicEffect effect) {
        effect = new PsionicEffect(1 + extra, 1, 0, 0, "fire");
        return true;
    }

    private static void ConfigureRay(string id, int cost) {
        AbilityConfigurator.New($"M1DiagnosticRay{cost}", id)
            .SetDisplayName(LocalizationTool.CreateString($"Psionics.DiagnosticRay.{cost}", $"诊断能量射线（{cost} PP）"))
            .SetDescription(LocalizationTool.CreateString($"Psionics.DiagnosticRay.{cost}.Description", $"投入 {cost} PP，命中后造成 {cost}d6 火焰伤害。"))
            .SetType(AbilityType.SpellLike)
            .SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetEnemies(true)
            .SetCanTargetFriends(true)
            .SetCanTargetSelf(true)
            .OnConfigure(bp => {
                bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(Parent);
                bp.SpellResistance = true;
                bp.m_AutoUseIsForbidden = true;
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = SourceId, PowerId = PowerId, ExtraPoints = cost - 1 })
            .AddComponent(new AbilityDeliverProjectile {
                m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>("8cc159ce94d29fe46a94b80ce549161f") },
                Type = AbilityProjectileType.Simple,
                NeedAttackRoll = true,
                m_Weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>("f6ef95b1f7bb52b408a5b345a330ffe8"),
            })
            .AddComponent(Actions(new ContextActionDiagnosticRay()))
            .Configure();
    }

    private static void ConfigureFocus(string id, bool move) {
        AbilityConfigurator.New(move ? "M1PsionicFocusMove" : "M1PsionicFocus", id)
            .SetDisplayName(LocalizationTool.CreateString(move ? "Psionics.FocusMove" : "Psionics.Focus", move ? "灵能专注（移动）" : "灵能专注（整轮）"))
            .SetDescription(LocalizationTool.CreateString("Psionics.Focus.Description", "通过 DC 20 专注检定获得灵能专注。"))
            .SetType(AbilityType.Special)
            .SetRange(AbilityRange.Personal)
            .SetActionType(move ? UnitCommand.CommandType.Move : UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true)
            .OnConfigure(bp => {
                bp.SetIsFullRoundAction(!move);
                bp.m_AutoUseIsForbidden = true;
            })
            .AddComponent(new PsionicFocusActionComponent { MoveAction = move })
            .Configure();
    }

    private static AbilityEffectRunAction Actions(GameAction action) => new() {
        SavingThrowType = SavingThrowType.Unknown,
        Actions = new ActionList { Actions = new[] { action } },
    };
}

public sealed class ContextActionDiagnosticRay : ContextAction {
    public override string GetCaption() => "按投入 PP 计算诊断射线伤害";

    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        if (context == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        Main.Log?.Log($"[Psionics] Ray target={Target.Unit?.UniqueId}, PP={plan.Cost}, dice={plan.Effect.DamageDice}");
        new ContextActionDealDamage {
            DamageType = new DamageTypeDescription { Type = DamageType.Energy, Energy = DamageEnergyType.Fire },
            Value = new ContextDiceValue { DiceType = DiceType.D6, DiceCountValue = plan.Effect.DamageDice, BonusValue = 0 },
        }.RunAction();
    }
}
#endif
