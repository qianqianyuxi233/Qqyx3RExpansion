using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using UnityEngine;
#if QQYX_3R_112
using Qqyx3RExpansion.Reactions;
#endif

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL6Support {
    internal const string Prefix = "a6342d94bcdc483584149548a9a7";
    internal const string Energy = "mind-over-energy", Location = "inconstant-location", Restore = "psionic-restoration",
        Banish = "psionic-banishment", Crystal = "crystallize", Buffer = "dispelling-buffer";
    internal const string EnergyBp = Prefix + "6001", LocationBp = Prefix + "6002", RestoreBp = Prefix + "6003",
        BanishBp = Prefix + "6004", CrystalBp = Prefix + "6005", BufferBp = Prefix + "6006";
    internal const string CrystalBuffId = Prefix + "6105", BufferBuffId = Prefix + "6106";
    private const string Extraplanar = "136fa0343d5b4b348bdaa05d83408db3", NativePetrification = "ea0361160ee769242b6de33b4e82c093";
    private static BlueprintFeature extraplanar;
    internal static BlueprintBuff CrystalBuff, BufferBuff;
    internal static readonly PsionLearning.Power[] Powers = {
        new(Energy, EnergyBp, "Mind over Energy", "免疫能量", 6, 11, 0),
        new(Location, LocationBp, "Inconstant Location", "行踪无定", 6, 11, 1),
        new(Restore, RestoreBp, "Psionic Restoration", "灵能复原术", 6, 11, 0, 3),
        new(Banish, BanishBp, "Psionic Banishment", "灵能放逐术", 6, 11, 2, 4),
        new(Crystal, CrystalBp, "Crystallize", "晶化术", 6, 11, 0, 1),
        new(Buffer, BufferBp, "Dispelling Buffer", "抗解除缓冲", 6, 11, 0, 2),
    };
    internal static readonly StatType[] Attributes = {
        StatType.Strength, StatType.Dexterity, StatType.Constitution, StatType.Intelligence, StatType.Wisdom, StatType.Charisma,
    };
    private static readonly string[] StatEn = { "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" };
    private static readonly string[] StatZh = { "力量", "敏捷", "体质", "智力", "感知", "魅力" };
    internal static Sprite Icon(string id) => PsionPowers.RequireIcon("icon_" + id.Replace('-', '_') + ".png");
    internal static void Configure() {
        extraplanar = BlueprintTool.Get<BlueprintFeature>(Extraplanar);
        foreach (var p in Powers) {
            string id = p.Id;
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 11, id is Banish or Crystal, id != Restore && id != Banish,
                (int extra, out PsionicEffect effect) => {
                    effect = new PsionicEffect(0, 0, id == Location ? 10 + extra : 0,
                        id == Banish ? extra / 2 : 0, id);
                    return extra >= 0 && (id == Location || (id == Banish ? extra % 2 == 0 : extra == 0));
                }));
        }
        ConfigureEnergy();
        ConfigureLocation();
        ConfigureRestore();
        ConfigureBanish();
        var native = BlueprintTool.Get<BlueprintBuff>(NativePetrification);
        CrystalBuff = BuffConfigurator.New("QqyxL6.Crystallize.Buff", CrystalBuffId)
            .SetDisplayName(PsionClass.L("crystallize.status", "Crystallized", "晶化"))
            .SetIcon(Icon(Crystal)).OnConfigure(bp => { bp.Stacking = StackingType.Replace; bp.FxOnStart = native?.FxOnStart; })
            .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.Petrified })
            .AddComponent(new AddCondition { Condition = UnitCondition.Petrified })
            .AddComponent(new AddMechanicsFeature { m_Feature = AddMechanicsFeature.MechanicsFeatureType.IsIgnoredByCombat })
            .Configure();
        Ability(Crystal, "A living enemy that fails Fortitude permanently petrifies without dying. Only a dispelling caster of higher level than the original ML can attempt to remove this.",
                "单个活物敌人强韧失败后永久晶化，不视为死亡。仅等级严格高于原施者 ML 的解除者可尝试解除。",
                AbilityRange.Medium, true)
            .SetCanTargetEnemies(true).SetSpellDescriptor(SpellDescriptor.Petrified)
            .OnConfigure(bp => bp.LocalizedSavingThrow = PsionClass.L("crystallize.save", "Fortitude negates", "强韧无效"))
            .AddComponent(PsionL4Attack.Mark(Crystal)).AddComponent(new PsionL6SupportRestriction { Id = Crystal })
            .AddComponent(PsionL4Attack.Run(new PsionL6SupportAction { Id = Crystal }, SavingThrowType.Fortitude)).Configure();

        BufferBuff = BuffConfigurator.New("QqyxL6.DispellingBuffer.Buff", BufferBuffId)
            .SetDisplayName(PsionClass.L("dispelling-buffer.status", "Dispelling Buffer", "抗解除缓冲"))
            .SetIcon(Icon(Buffer)).OnConfigure(bp => bp.Stacking = StackingType.Replace).Configure();
        Ability(Buffer, "A willing creature gains +5 DC against dispel checks on each of its effects for 1 hour per ML. The buffer protects itself; targeted dispels try it last.",
                "自愿目标身上各效果被解除的 DC +5，每 ML 持续 1 小时。缓冲也保护自身；定向解除最后才尝试缓冲。",
                AbilityRange.Close, false)
            .SetCanTargetSelf(true).SetCanTargetFriends(true).AddComponent(PsionL4Attack.Mark(Buffer))
            .AddComponent(new PsionL6SupportRestriction { Id = Buffer })
            .AddComponent(PsionL4Attack.Run(new PsionL6SupportAction { Id = Buffer })).Configure();
    }

    internal static AbilityConfigurator Ability(string id, string en, string zh, AbilityRange range, bool sr,
        UnitCommand.CommandType action = UnitCommand.CommandType.Standard) {
        var p = Powers.Single(x => x.Id == id);
        return PsionL4Attack.Ability(id, p.Guid, p.En, p.Zh, en, zh, Icon(id), range, sr, action);
    }

    private static void ConfigureEnergy() {
#if QQYX_3R_112
        const string en = "Psychometabolism. Personal; 11 PP. Become immune to cold, electricity, fire or sonic damage for 1 round per ML. Use on your turn or react to identifiable hostile energy magic targeting you or a circular blast that would reach you. An out-of-turn use consumes the next turn's swift action.";
        const string zh = "心灵自塑系；自身；11 PP。选择免疫寒冷、电击、火焰或音波伤害，持续每 ML 1 轮。可在自己回合使用，也可在敌方以能确认能量类型的法术类效果直接指定你为目标、或把你罩进圆形范围时立即反应；回合外使用占用你下回合的迅捷动作。";
#else
        const string en = "Psychometabolism. Personal; 11 PP. Become immune to cold, electricity, fire or sonic damage for 1 round per ML. Use a swift action on your turn.";
        const string zh = "心灵自塑系；自身；11 PP。选择免疫寒冷、电击、火焰或音波伤害，持续每 ML 1 轮。以自己回合的迅捷动作使用。";
#endif
        var ids = new[] { Prefix + "6201", Prefix + "6202", Prefix + "6203", Prefix + "6204" };
        var names = new[] { "Cold", "Electricity", "Fire", "Sonic" };
        var chinese = new[] { "寒冷", "电击", "火焰", "音波" };
        var kinds = new[] { DamageEnergyType.Cold, DamageEnergyType.Electricity, DamageEnergyType.Fire, DamageEnergyType.Sonic };
        var buffs = new[] { Prefix + "6211", Prefix + "6212", Prefix + "6213", Prefix + "6214" };
        var icon = Icon(Energy);
        for (int i = 0; i < ids.Length; i++) {
            string token = Energy + "." + names[i].ToLowerInvariant();
            BuffConfigurator.New("QqyxL6." + token, buffs[i])
                .SetDisplayName(PsionClass.L(token + ".buff", "Immune to " + names[i], "免疫" + chinese[i]))
                .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
                .AddComponent(new AddEnergyImmunity { Type = kinds[i] }).Configure();
            var variant = PsionL4Attack.Ability(token, ids[i], "Mind over Energy · " + names[i], "免疫能量·" + chinese[i],
                    en, zh, icon, AbilityRange.Personal, false, UnitCommand.CommandType.Swift)
                .SetCanTargetSelf(true).OnConfigure(bp => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(EnergyBp))
                .AddComponent(PsionL4Attack.Mark(Energy))
                .AddComponent(PsionL4Attack.Run(new PsionL6SupportAction { Id = Energy, Buff = buffs[i], Remove = buffs }));
#if QQYX_3R_112
            variant.AddComponent(new ReactionAbilityProfile {
                Budget = ReactionActionBudget.Invoke, UsesSwiftDebt = true, FixedTriggers = true,
                SupportedTriggers = ReactionTrigger.EnemySpell, AllowOnOwnTurn = true,
                FixedTriggerText = PsionClass.L("mind-over-energy.reaction.trigger",
                    "Hostile magic of a matching energy directly targets you or includes you in a circular blast.",
                    "敌方使用对应能量的魔法直接指定你，或其圆形范围实际覆盖你。"),
            }).AddComponent(new MindOverEnergyReactionFilter { Energy = kinds[i] });
#else
            variant.AddComponent(new PsionL6SupportAbilityRestriction { Id = Energy });
#endif
            variant.Configure();
        }
        Ability(Energy, en, zh, AbilityRange.Personal, false, UnitCommand.CommandType.Swift).SetCanTargetSelf(true)
            .AddComponent(new AbilityVariants { m_Variants = ids.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray() }).Configure();
    }

    private static void ConfigureRestore() {
        const string en = "Out of combat only. Touch a living ally to remove ordinary ability damage, all drain from one chosen ability, temporary and permanent negative levels, fatigue and exhaustion. No material component.";
        const string zh = "仅战斗外可用。接触一名活物盟友，去除全部普通属性伤害、一个所选属性的全部吸取、临时与永久负向等级、疲劳和力竭。无材料消耗。";
        var ids = Enumerable.Range(0, 6).Select(i => Prefix + (6301 + i).ToString()).ToArray();
        for (int i = 0; i < ids.Length; i++) {
            string key = Restore + "." + StatEn[i].ToLowerInvariant();
            PsionL4Attack.Ability(key, ids[i], "Psionic Restoration · " + StatEn[i], "灵能复原术·" + StatZh[i],
                    en, zh, Icon(Restore), AbilityRange.Touch, false)
                .SetCanTargetSelf(true).SetCanTargetFriends(true).SetIsFullRoundAction(true)
                .OnConfigure(bp => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(RestoreBp))
                .AddComponent(PsionL4Attack.Mark(Restore))
                .AddComponent(new PsionL6SupportAbilityRestriction { Id = Restore })
                .AddComponent(new PsionL6SupportRestriction { Id = Restore })
                .AddComponent(PsionL4Attack.Run(new PsionL6SupportAction { Id = Restore, Stat = Attributes[i] })).Configure();
        }
        Ability(Restore, en, zh, AbilityRange.Touch, false)
            .SetCanTargetSelf(true).SetCanTargetFriends(true).SetIsFullRoundAction(true)
            .AddComponent(new AbilityVariants { m_Variants = ids.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray() }).Configure();
    }

    private static void ConfigureBanish() =>
        Ability(Banish, "Choose hostile extraplanar creatures with total HD no more than twice ML, each within 30 feet of every other. Will negates individually. Every 2 extra PP adds +1 DC and +1 to resistance checks.",
                "手选敌对异界生物，总 HD 不超过 2×ML，任意两者相距不超过 30 英尺。各自意志成功则无效。每额外 2 PP，DC 与穿抗各 +1。",
                AbilityRange.Close, true)
            .SetCanTargetEnemies(true).OnConfigure(bp => bp.LocalizedSavingThrow = PsionClass.L("psionic-banishment.save", "Will negates", "意志无效"))
            .AddComponent(PsionL4Attack.Mark(Banish)).AddComponent(new PsionL6SupportRestriction { Id = Banish })
            .AddComponent(new PsionL6BanishTargets {
                m_Radius = 30.Feet(), m_TargetType = TargetType.Enemy, m_IncludeDead = false,
                m_Condition = new ConditionsChecker { Operation = Operation.And, Conditions = Array.Empty<Condition>() },
                m_SpreadSpeed = 0.Feet(),
            }).AddComponent(PsionL4Attack.Run(new PsionL4DismissFailedSave(), SavingThrowType.Will)).Configure();

    internal static int HD(UnitEntityData unit) => Math.Max(1, unit?.Descriptor.Progression.CharacterLevel ?? 0);
    private static bool Live(UnitEntityData unit) => unit is { IsInGame: true, Destroyed: false, DestroyMark: false }
        && unit.View != null && !unit.State.IsDead;
    private static bool SafeEnemy(UnitEntityData caster, UnitEntityData unit) =>
        Live(unit) && unit != caster && caster.IsEnemy(unit) && !unit.IsPlayerFaction && !unit.IsStoryCompanion()
        && !unit.Descriptor.IsEssentialForGame && !unit.State.Features.Infallible && !GameHelper.IsAttackingGreenNPC(caster, unit)
        && !unit.State.HasCondition(UnitCondition.Petrified);
    internal static bool Target(string id, UnitEntityData caster, UnitEntityData unit) => caster != null && id switch {
        Energy or Location => unit == caster && Live(caster),
        Restore => !caster.IsInCombat && Game.Instance?.Player?.IsInCombat != true && PsionL4Attack.Living(unit) && Live(unit)
            && (unit == caster || caster.IsAlly(unit)),
        Buffer => Live(unit) && (unit == caster || caster.IsAlly(unit)),
        Banish => SafeEnemy(caster, unit) && extraplanar != null && unit.HasFact(extraplanar),
        Crystal => SafeEnemy(caster, unit) && PsionL4Attack.Living(unit),
        _ => true,
    };
    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) =>
        Target(plan.Power.Id, caster, target?.Unit);
    internal static bool ValidBanishmentTargets(ManifestPlan plan, UnitEntityData caster, IReadOnlyList<UnitEntityData> units, bool final) {
        if (caster == null || units == null || units.Count == 0 || units.Distinct().Count() != units.Count) return false;
        int ml = plan.Source.ManifesterLevel;
        float range = (25 + 5 * (ml / 2)).Feet().Meters;
        if (units.Any(u => !Target(Banish, caster, u) || u.HoldingState != caster.HoldingState
            || (u.Position - caster.Position).sqrMagnitude > range * range + .001f || !GameHelper.CheckLOS(caster, u))
            || units.Sum(HD) > 2 * ml) return false;
        float pair = 30.Feet().Meters;
        for (int i = 0; i < units.Count; i++)
            for (int j = 0; j < i; j++)
                if ((units[i].Position - units[j].Position).sqrMagnitude > pair * pair + .001f) return false;
        return true;
    }
}

public sealed class PsionL6SupportRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public string Id;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) => PsionL6Support.Target(Id, caster, target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose an eligible creature for this power.", "请选择异能允许的生物。");
}
public sealed class PsionL6SupportAbilityRestriction : BlueprintComponent, IAbilityRestriction {
    public string Id;
    public bool IsAbilityRestrictionPassed(AbilityData ability) => ability?.Caster?.Unit is { } unit && (Id switch {
        PsionL6Support.Restore => !unit.IsInCombat && Game.Instance?.Player?.IsInCombat != true,
        PsionL6Support.Energy => !unit.IsInCombat || !global::TurnBased.Controllers.CombatController.IsInTurnBasedCombat()
            || Game.Instance?.TurnBasedCombatController?.CurrentTurn?.Rider == unit,
        _ => false,
    });
    public string GetAbilityRestrictionUIText() => Id == PsionL6Support.Restore
        ? PsionClass.Text("Psionic Restoration is for use outside combat.", "灵能复原术只可在战斗外使用。")
        : PsionClass.Text("Use this swift activation on your own turn.", "只能在自己的回合以迅捷动作开启。");
}

public sealed class PsionL6BanishTargets : AbilityTargetsAround {
    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context, TargetWrapper anchor) {
        var frozen = PsionL2Targeting.Targets(context);
        if (!PsionicHarmonyPatches.TryGetPlan(context, out var plan)
            || !PsionL6Support.ValidBanishmentTargets(plan, context.MaybeCaster, frozen, true)) yield break;
        foreach (var unit in frozen) yield return new TargetWrapper(unit);
    }
}

public sealed class PsionL6SupportAction : ContextAction {
    public string Id, Buff;
    public string[] Remove;
    public StatType Stat;
    public override string GetCaption() => "Resolve a sixth-rank psionic support application";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        var caster = cast?.MaybeCaster;
        var target = Target?.Unit;
        if (caster == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || !PsionL6Support.Target(Id, caster, target)) return;
        switch (Id) {
            case PsionL6Support.Energy:
                foreach (var key in Remove ?? Array.Empty<string>())
                    target.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(key))?.Remove();
                Apply(Buff, 6 * plan.Source.ManifesterLevel);
                break;
            case PsionL6Support.Buffer:
                Apply(PsionL6Support.BufferBuffId, 3600 * plan.Source.ManifesterLevel);
                break;
            case PsionL6Support.Crystal when Context.SavingThrow is { IsPassed: false }:
                Apply(PsionL6Support.CrystalBuffId, null);
                if (PsionL6Support.IsCrystallized(target)) {
                    target.Commands.InterruptAll();
                    if (target.IsInCombat) target.LeaveCombat();
                }
                break;
            case PsionL6Support.Restore:
                foreach (var ability in PsionL6Support.Attributes) {
                    var stats = target.Stats.GetStat<ModifiableValueAttributeStat>(ability);
                    if (stats == null) continue;
                    if (stats.Damage > 0) Context.TriggerRule(new RuleHealStatDamage(caster, target, ability, stats.Damage));
                    if (ability == Stat && stats.Drain > 0)
                        Context.TriggerRule(new RuleHealStatDamage(caster, target, ability, stats.Drain) { ShouldHealDrain = true });
                }
                new ContextActionHealEnergyDrain {
                    TemporaryNegativeLevelsHeal = EnergyDrainHealType.All, PermanentNegativeLevelsHeal = EnergyDrainHealType.All,
                }.RunAction();
                foreach (var buff in target.Buffs.Enumerable.Where(b => b.Blueprint.GetComponents<AddCondition>()
                            .Any(c => c.Condition is UnitCondition.Fatigued or UnitCondition.Exhausted)
                        || b.Blueprint.GetComponents<BuffStatusCondition>().Any(c => c.Condition is UnitCondition.Fatigued or UnitCondition.Exhausted)
                        || b.Blueprint.AssetGuid.ToString() is "88f1ab751a9555a40abe9d7743e865fb" or "0d170380c070495b9f55f2a2fe559559").ToArray())
                    buff.Remove();
                break;
        }
    }
    private static void Apply(string id, int? seconds) => new ContextActionApplyBuff {
        m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(id), UseDurationSeconds = seconds.HasValue,
        DurationSeconds = seconds.GetValueOrDefault(), Permanent = !seconds.HasValue, IsFromSpell = true,
    }.RunAction();
}
