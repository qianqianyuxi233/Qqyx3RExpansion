using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL1Charm {
    internal const string Id = "psionic-charm";
    internal const string Blueprint = "d90763c10f3d491583672ff098d7aa3f";
    internal const string Buff = "9401954c6d5849bb87eedc7a41e08bf1";
    // The native Owlcat Charm buff uses NeutralToFaction targeting this very faction.
    private const string PlayerFaction = "72f240260881111468db610b6c37c099";
    private const string OozeFaction = "24a215bb66e34153b4d648829c088ae6", OozeDlcFaction = "85e3fd9173cb404997c6f9bc1742e117";

    private static BlueprintFeature[] moreTypes, widestTypes, neverTypes;
    internal static BlueprintBuff EffectBuff { get; private set; }

    internal static void Configure() {
        if (EffectBuff != null) return;
        moreTypes = Resolve(FeatureRefs.AnimalType.ToString(), FeatureRefs.FeyType.ToString(), FeatureRefs.GiantSubtype.ToString(),
            FeatureRefs.MagicalBeastType.ToString(), FeatureRefs.MonstrousHumanoidType.ToString());
        widestTypes = Resolve(FeatureRefs.AberrationType.ToString(), FeatureRefs.DragonType.ToString(), FeatureRefs.SubtypeElemental.ToString(),
            FeatureRefs.OutsiderType.ToString());
        neverTypes = Resolve(FeatureRefs.ConstructType.ToString(), FeatureRefs.UndeadType.ToString(), FeatureRefs.PlantType.ToString(),
            "b0efed5c0c814e3486fb8c8932af3bcc", FeatureRefs.VerminType.ToString());
        var icon = PsionPowers.RequireIcon("icon_psionic_charm.png");
        EffectBuff = BuffConfigurator.New("QqyxPsionL1.CharmBuff", Buff)
            .SetDisplayName(PsionClass.L(Id + ".BuffName", "Psionic Charm", "灵能魅惑术"))
            .SetDescription(PsionClass.L(Id + ".BuffDescription",
                "Temporarily non-hostile toward the caster's party; does not grant control. Hostile action from the party breaks the charm.",
                "暂时不再敌视显能者所属队伍，不受其操控。该队伍的敌对行动会解除魅惑。"))
            .SetIcon(icon)
            .OnConfigure(b => b.Stacking = StackingType.Stack)
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting | SpellDescriptor.Charm })
            .AddComponent(new NeutralToFaction { m_Faction = BlueprintTool.GetRef<BlueprintFactionReference>(PlayerFaction) })
            .AddComponent(new PsionL1CharmBreak()).Configure();

        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 1, true, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, extra / 2, Id);
                return extra >= 0 && extra <= 8 && extra % 2 == 0;
            }));
        AbilityConfigurator.New("QqyxPsionL1.Charm", Blueprint)
            .SetDisplayName(PsionClass.L(Id + ".Name", "Psionic Charm", "灵能魅惑术"))
            .SetDescription(PsionLearning.Description(Id,
                "Will negates. A humanoid stops acting hostile to your party for 1 hour per ML. A creature already threatened by the party gets +5 on its save. Hostile action breaks the charm. +2 PP opens animal, fey, giant, magical beast and monstrous humanoid targets; +4 PP also opens aberrations, dragons, elementals and outsiders. Separately, +4 PP extends to 1 day per ML. Each 2 extra PP raises DC by 1. Combat attitude only: no orders, dialogue or quest effects.",
                "意志通过无效。令一个类人生物暂时不再敌视你的队伍，持续每 ML 1 小时。已受到队伍威胁的目标豁免 +5；队伍的敌对行动会解除魅惑。+2 PP 可额外影响动物、精类、巨人、魔法兽和人形怪物；+4 PP 还可影响异怪、龙类、元素和异界生物。可独立再加 4 PP，延长至每 ML 1 日。每额外支付 2 PP，DC +1。只影响敌对态度，不接受指令，不改变对话或任务。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Close)
            .SetLocalizedSavingThrow(SavingThrow.WillNegates)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetEnemies(true)
            .OnConfigure(bp => { bp.SpellResistance = true; bp.m_AutoUseIsForbidden = true; bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful; })
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.MindAffecting | SpellDescriptor.Charm })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new PsionL1CharmRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] {
                new PsionL1CharmAction(),
            } } }).Configure();
    }

    private static BlueprintFeature[] Resolve(params string[] refs) =>
        refs.Select(r => BlueprintTool.Get<BlueprintFeature>(r)).ToArray();

    internal static bool ValidTarget(ManifestPlan plan, TargetWrapper target, UnitEntityData caster) =>
        plan != null && ValidTarget(plan.MenuOption, target?.Unit, caster);

    internal static bool ValidTarget(int menu, UnitEntityData target, UnitEntityData caster, bool twinCopy = false) {
        if (menu < 0 || menu > 5 || caster == null || !caster.IsPlayerFaction || target == null
            || !target.IsInGame || target.State.IsDead || target == caster
            || (!caster.IsEnemy(target) && (!twinCopy || target.Buffs.GetBuff(EffectBuff) is not { } preceding
                || !CasterSide(caster, preceding.Context.MaybeCaster))) || neverTypes.Any(f => f != null && target.HasFact(f))
            || target.Faction?.AssetGuid.ToString() is OozeFaction or OozeDlcFaction
            || target.Blueprint.Type?.name.StartsWith("Ooze", StringComparison.OrdinalIgnoreCase) == true)
            return false;
        // WotR has the major nonhumanoid categories as facts, not a general humanoid fact.
        // Its Hold Person classifies humanoids by excluding those categories.
        int tier = menu % 3;
        if (widestTypes.Any(f => f != null && target.HasFact(f))) return tier >= 2;
        if (moreTypes.Any(f => f != null && target.HasFact(f))) return tier >= 1;
        return true;
    }

    internal static bool CasterSide(UnitEntityData caster, UnitEntityData actor) =>
        caster != null && actor != null && (caster == actor || (caster.IsPlayerFaction && actor.IsPlayerFaction)
            || (caster.Group != null && caster.Group == actor.Group));

    internal static bool Threatened(UnitEntityData caster, UnitEntityData target) {
        if (target.CombatState.EngagedBy.Any(a => CasterSide(caster, a))
            || target.CombatState.EngagedUnits.Any(a => CasterSide(caster, a))) return true;
        bool Attacking(UnitEntityData actor) {
            if (actor?.Commands.Attack?.Target == target) return true;
            var command = actor?.Commands.UnitUseAbility;
            return command?.Target?.Unit == target && command.Ability?.Blueprint.EffectOnEnemy == AbilityEffectOnUnit.Harmful
                && PsionicAbilityAdapter.Mark(command.Ability)?.PowerId != Id;
        }
        return Attacking(caster) || (caster.Group != null && caster.Group.Any(Attacking));
    }
}

public sealed class PsionL1CharmRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        var choice = PsionicHarmonyPatches.TryGetFrozenChoice(caster, PsionL1Charm.Id, out var frozen)
            ? frozen : PsionAugmentMenu.Selection(caster, PsionL1Charm.Id);
        return PsionL1Charm.ValidTarget(choice.MenuOption, target?.Unit, caster);
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose a hostile creature covered by the selected charm tier.",
            "请选择当前魅惑增幅档允许的敌对生物。");
}

public sealed class PsionL1CharmAction : ContextAction {
    public override string GetCaption() => "Apply native player-faction charm with source-aware Will save";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        var target = Target?.Unit;
        if (cast == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || !PsionL1Charm.ValidTarget(plan.MenuOption, target, caster, plan.Twinned && cast.IsDuplicateSpellApplied)) return;
        var save = new RuleSavingThrow(target, SavingThrowType.Will, plan.DifficultyClass);
        if (PsionL1Charm.Threatened(caster, target))
            save.AddModifier(5, cast.Ability.Fact, ModifierDescriptor.UntypedStackable);
        if (Context.TriggerRule(save).IsPassed) return;
        if (!plan.Twinned || !cast.IsDuplicateSpellApplied)
            foreach (var previous in target.Buffs.Enumerable.Where(b => b.Blueprint == PsionL1Charm.EffectBuff).ToArray())
                previous.Remove();
        float seconds = (plan.MenuOption >= 3 ? 86400f : 3600f) * plan.Source.ManifesterLevel;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(PsionL1Charm.Buff), UseDurationSeconds = true,
            DurationSeconds = seconds,
        }, plan.Power).RunAction();
    }
}

public sealed class PsionL1CharmBreak : UnitFactComponentDelegate,
    ITargetRulebookHandler<RuleAttackRoll>, ITargetRulebookHandler<RuleDealDamage>,
    IRulebookHandler<RuleAttackRoll>, IRulebookHandler<RuleDealDamage>, ISubscriber, ITargetRulebookSubscriber {
    private void Break(UnitEntityData attacker) {
        if (Fact is Buff buff && PsionL1Charm.CasterSide(buff.Context.MaybeCaster, attacker))
            buff.Remove();
    }

    // Break even on a missed weapon attack. Damage catches harmful splash and other non-attack effects.
    public void OnEventAboutToTrigger(RuleAttackRoll evt) { }
    public void OnEventDidTrigger(RuleAttackRoll evt) { if (!evt.IsFake) Break(evt.Initiator); }
    public void OnEventAboutToTrigger(RuleDealDamage evt) { }
    public void OnEventDidTrigger(RuleDealDamage evt) { if (!evt.IsFake && evt.Result > 0) Break(evt.Initiator); }
}

[HarmonyPatch(typeof(RuleCastSpell), nameof(RuleCastSpell.OnTrigger))]
internal static class PsionL1CharmHostileAbility {
    private static void Postfix(RuleCastSpell __instance) {
        var bp = PsionL1Charm.EffectBuff;
        if (bp == null || !__instance.Success || __instance.IsCutscene
            || __instance.Spell?.Blueprint.EffectOnEnemy != AbilityEffectOnUnit.Harmful
            || PsionicAbilityAdapter.Mark(__instance.Spell)?.PowerId == PsionL1Charm.Id) return;
        var affected = __instance.SpellTarget?.Unit;
        if (affected == null) return;
        foreach (var buff in affected.Buffs.Enumerable.Where(b => b.Blueprint == bp).ToArray())
            if (PsionL1Charm.CasterSide(buff.Context.MaybeCaster, __instance.Spell.Caster?.Unit)) buff.Remove();
    }
}

// The native component owns one reversible faction change, not a reference count.
// Move the saved ownership flag to a surviving twin before this instance turns off.
[HarmonyPatch(typeof(NeutralToFaction), "OnTurnOff")]
internal static class PsionL1CharmHoldNeutral {
    private static readonly System.Reflection.MethodInfo FactGetter =
        AccessTools.PropertyGetter(typeof(UnitFactComponentDelegate<NeutralToFaction.ComponentData>), "Fact");
    private static readonly System.Reflection.MethodInfo DataGetter =
        AccessTools.PropertyGetter(typeof(EntityFactComponentDelegate<UnitEntityData, NeutralToFaction.ComponentData>), "Data");

    private static bool Prefix(NeutralToFaction __instance) {
        if (!ReferenceEquals(__instance, PsionL1Charm.EffectBuff?.GetComponent<NeutralToFaction>())
            || FactGetter?.Invoke(__instance, null) is not Buff current
            || DataGetter?.Invoke(__instance, null) is not NeutralToFaction.ComponentData { FactionRemoved: true } data)
            return true;
        foreach (var surviving in current.Owner?.Unit is UnitEntityData bearer ? bearer.Buffs.Enumerable : Enumerable.Empty<Buff>()) {
            if (ReferenceEquals(current, surviving) || !surviving.IsActive || !surviving.IsEnabled
                || surviving.Blueprint != current.Blueprint) continue;
            var runtime = surviving.Components.OfType<EntityFactComponentDelegate<UnitEntityData, NeutralToFaction.ComponentData>.ComponentRuntime>()
                .FirstOrDefault(c => ReferenceEquals(c.SourceBlueprintComponent, __instance));
            if (runtime == null) continue;
            runtime.Data.FactionRemoved = true;
            data.FactionRemoved = false;
            return false;
        }
        return true;
    }
}