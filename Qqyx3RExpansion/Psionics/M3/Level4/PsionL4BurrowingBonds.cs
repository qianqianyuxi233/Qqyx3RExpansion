using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.View;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL4Control {
    internal const string CutBondsBp = Key + "4107";
    private const string CutBondsAccessBp = Key + "4206";
    internal static Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff CutBondsAccess;
    private static void ConfigureBonds(Sprite icon) {
        void Escape(string mode, string bp, string en, string zh, string desc, string dz, int method) {
            Ability(Bonds + "." + mode, bp, en, zh, desc, dz, icon, AbilityRange.Personal, false)
                .SetCanTargetSelf(true).OnConfigure(x => x.SetIsFullRoundAction(true))
                .AddComponent(Action(new PsionL4BondsEscape { Mode = method })).Configure();
        }
        Escape("break", StrEscapeBp, "Break Crystal Bonds", "挣断水晶束缚",
            "Spend a full-round action making a Strength check against DC 20 + the bonds' DC augmentation.",
            "消耗整轮动作，进行力量检定；DC 为20＋束缚的 DC 增幅。", 0);
        Escape("slip", MobilityEscapeBp, "Slip Crystal Bonds", "挣脱水晶束缚",
            "Spend a full-round action making a Mobility check against DC 25 + the bonds' DC augmentation.",
            "消耗整轮动作，进行灵活检定；DC 为25＋束缚的 DC 增幅。", 1);
        Ability(Bonds + ".dismiss", DismissBondsBp, "Dismiss Burrowing Bonds", "解消水晶束缚",
            "Dismiss the Burrowing Bonds you manifested on this creature.", "解消你在该生物身上显现的水晶束缚。", icon, AbilityRange.Medium, false)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(new PsionL4BondsDismissTarget())
            .AddComponent(Action(new PsionL4BondsEscape { Mode = 2 })).Configure();
        Ability(Bonds + ".cut", CutBondsBp, "Strike Crystal Bonds", "击碎水晶束缚",
            "Make one melee weapon strike against an ally's crystal bonds, not against the ally (AC 5, hardness 12, 30 shell HP).",
            "以近战武器击打盟友身上的水晶壳，不伤及盟友。壳体 AC 5、硬度12、生命值30。", icon, AbilityRange.Touch, false)
            .SetCanTargetFriends(true).AddComponent(new PsionL4BondsCutTarget())
            .AddComponent(Action(new PsionL4BondsCutAction())).Configure();
        CutBondsAccess = Buff(CutBondsAccessBp, Bonds + ".cut", "Strike Crystal Bonds", "击碎水晶束缚", icon,
            new AddFacts { m_Facts = new[] { FactRef(CutBondsBp) } });
        Bound = Buff(BoundBp, Bonds, "Burrowing Bonds", "水晶束缚", icon,
            new AddCondition { Condition = UnitCondition.CantMove },
            new AddCondition { Condition = UnitCondition.CanNotAttack },
            new AddFacts { m_Facts = new[] { FactRef(StrEscapeBp), FactRef(MobilityEscapeBp) } },
            new PsionL4BondsState());
        Power(Bonds, BondsBp, "Burrowing Bonds", "水晶束缚",
            "A Medium or smaller creature that fails Reflex is bound for 1 round per ML. Deals 3d6 piercing damage now and 1d6 each following round. Every extra 2 PP buys one larger allowed size, +1 save and escape DC, or +1d6 ongoing damage. Escape with a full-round Strength or Mobility check. Trying to manifest from the bonds requires concentration. Allies can strike the separate crystal shell without hurting the victim.",
            "中型或更小生物反射失败后被束缚，每 ML 持续1轮。初始3d6穿刺伤害，之后每轮1d6。每额外2 PP 可提高一档目标体型、令豁免和逃脱 DC＋1，或令持续伤害＋1d6。受困者可消耗整轮动作通过力量或灵活检定脱身；在束缚内显能需通过专注检定。盟友可近战击碎水晶壳，不伤及受困者。", icon, AbilityRange.Medium, false)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true).SetLocalizedSavingThrow(SavingThrow.ReflexNegates)
            .AddComponent(new PsionL4TargetRestriction { Power = Bonds }).AddComponent(Action(new PsionL4BondsApply())).Configure();
    }
}

public sealed class PsionL4BondsApply : ContextAction {
    public override string GetCaption() => "Bind the target and deal initial piercing damage";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext;
        if (cast?.MaybeCaster == null || Target?.Unit is not { } unit
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || !PsionL4Control.BondsOption(plan.Cost - plan.Power.BaseCost, plan.MenuOption, out int size, out int dc, out int damage)
            || (int)unit.Descriptor.State.Size > (int)Size.Medium + size
            || PsionL4Control.Save(Context, unit, SavingThrowType.Reflex, plan.DifficultyClass)) return;
        var rule = PsionL4BondsState.Pierce(Context, cast.MaybeCaster, unit, 3,plan.Bolstered);
        if (unit.State.IsDead) return;
        var buff = PsionL4Control.ApplyBuff(unit, PsionL4Control.Bound, Context, TimeSpan.FromSeconds(6 * plan.Source.ManifesterLevel), true);
        buff?.CallComponents<PsionL4BondsState>(state => {
            state.Set(dc, damage + 1,plan.Bolstered);
            state.RefreshCutActions();
        });
    }
}
public sealed class PsionL4BondsMemory {
    [JsonProperty] public int DC;
    [JsonProperty] public bool Bolstered;
    [JsonProperty] public int Dice = 1;
    [JsonProperty] public int Last;
    [JsonProperty] public int ShellHP = 30;
}
public sealed class PsionL4BondsState : UnitBuffComponentDelegate<PsionL4BondsMemory>, ITickEachRound {
    internal int Bonus => Data.DC;
    internal int LastDamage => Data.Last;
    internal const int ShellAC = 5, ShellHardness = 12, ShellMaxHP = 30;
    internal void Set(int dc, int dice,bool bolster) { Data.Bolstered=bolster; Data.DC = dc; Data.Dice = dice; Data.Last = 0; Data.ShellHP = ShellMaxHP; }
    internal static bool Ally(UnitEntityData actor, UnitEntityData victim) =>
        actor != null && victim != null && actor != victim && actor.IsInGame && !actor.State.IsDead
        && !actor.IsEnemy(victim) && (actor.Faction == victim.Faction || (actor.Group != null && actor.Group == victim.Group)
            || (actor.IsPlayerFaction && victim.IsPlayerFaction));
    internal void RefreshCutActions() {
        foreach (var actor in Game.Instance.State.Units) {
            if (!Ally(actor, Owner)) continue;
            if (actor.Buffs.GetBuff(PsionL4Control.CutBondsAccess)?.TimeLeft > TimeSpan.FromSeconds(6)) continue;
            PsionL4Control.ApplyBuff(actor, PsionL4Control.CutBondsAccess, Buff.Context, TimeSpan.FromSeconds(12), false);
        }
    }
    public override void OnDeactivate() {
        if (Game.Instance?.State == null || PsionL4Control.CutBondsAccess == null) return;
        var remaining = new List<UnitEntityData>();
        foreach (var unit in Game.Instance.State.Units) {
            var shell = unit?.Buffs.GetBuff(PsionL4Control.Bound);
            if (shell is { IsSuppressed: false } && shell != Buff && unit.IsInGame && !unit.State.IsDead)
                remaining.Add(unit);
        }
        foreach (var ally in Game.Instance.State.Units)
            if (Ally(ally, Owner) && !remaining.Any(v => Ally(ally, v)))
                ally.Buffs.GetBuff(PsionL4Control.CutBondsAccess)?.Remove();
    }
    internal void HitShell(int physicalDamage) {
        int applied = Math.Max(0, physicalDamage - ShellHardness);
        Data.ShellHP = Math.Max(0, Data.ShellHP - applied);
        Main.Log?.Log($"[Psionics] Burrowing Bonds shell: {physicalDamage} damage vs hardness {ShellHardness} -> {applied}; shell HP {Data.ShellHP}/{ShellMaxHP}");
        if (Data.ShellHP == 0) Buff.Remove();
    }
    public void OnNewRound() {
        var caster = Buff.Context.MaybeCaster;
        if (caster == null || Owner.State.IsDead) return;
        Data.Last = Pierce(Buff.Context, caster, Owner, Data.Dice,Data.Bolstered).Result;
        if (Owner.State.IsDead == false) RefreshCutActions();
    }
    internal static RuleDealDamage Pierce(MechanicsContext context, UnitEntityData source, UnitEntityData unit, int dice,bool bolster) {
        var damage = new PhysicalDamage(new ModifiableDiceFormula(new DiceFormula(dice, DiceType.D6)), PsionM4Bolster.Flat(context,bolster,dice), PhysicalDamageForm.Piercing);
        return context.TriggerRule(new RuleDealDamage(source, unit, damage) { SourceAbility = context.SourceAbility });
    }
}
public sealed class PsionL4BondsDismissTarget : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        caster != null && target?.Unit?.Buffs.GetBuff(PsionL4Control.Bound)?.Context?.MaybeCaster == caster;
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Target is not bound by your power.", "目标没有被你束缚。");
}
public sealed class PsionL4BondsEscape : ContextAction {
    public int Mode;
    public override string GetCaption() => "Break or dismiss Burrowing Bonds";
    public override void RunAction() {
        var unit = Target?.Unit;
        var caster = Context?.MaybeCaster;
        var buff = unit?.Buffs.GetBuff(PsionL4Control.Bound);
        if (caster == null || unit == null || buff == null) return;
        if (Mode == 2) {
            if (buff.Context.MaybeCaster == caster) buff.Remove();
            return;
        }
        if (caster != unit) return;
        int bonus = 0;
        buff.CallComponents<PsionL4BondsState>(state => bonus = state.Bonus);
        var check = Mode == 0 ? RuleStatCheck.Create(unit, StatType.Strength, 20 + bonus)
            : new RuleSkillCheck(unit, StatType.SkillMobility, 25 + bonus);
        if (Context.TriggerRule(check).Success) buff.Remove();
    }
}
[HarmonyPatch(typeof(UnitUseAbility), "MakeConcentrationCheckIfCastingIsDifficult")]
internal static class PsionL4BondsConcentration {
    private static void Postfix(UnitUseAbility __instance) {
        if (__instance.Cutscene || __instance.ConcentrationCheckFailed || PsionL4Control.Bound == null
            || __instance.Ability == null || PsionicAbilityAdapter.Mark(__instance.Ability) == null) return;
        var actor = __instance.Executor;
        var buff = actor?.Buffs.GetBuff(PsionL4Control.Bound);
        if (buff is not { IsSuppressed: false }) return;
        int damage = 0;
        buff.CallComponents<PsionL4BondsState>(state => damage = state.LastDamage);
        var rule = Rulebook.Trigger(new RuleCheckConcentration(actor, __instance.Ability) { CustomDC = 20 + damage / 2 });
        if (!rule.Success) __instance.ConcentrationCheckFailed = true;
    }
}


public sealed class PsionL4BondsCutTarget : BlueprintComponent, IAbilityTargetRestriction {
    internal static ItemEntityWeapon Weapon(UnitEntityData actor) {
        var weapon = actor?.GetFirstWeapon();
        return weapon?.Blueprint is { IsRanged: false, HasNoDamage: false } bp && bp.DamageType.IsPhysical ? weapon : null;
    }
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        var victim = target?.Unit;
        return PsionL4BondsState.Ally(caster, victim) && !victim.State.IsDead && Weapon(caster) != null
            && victim.Buffs.GetBuff(PsionL4Control.Bound) is { IsSuppressed: false };
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("A bound ally and a damaging melee weapon are required.", "需要一名被束缚的盟友和一件能造成伤害的近战武器。");
}
public sealed class PsionL4BondsCutAction : ContextAction {
    public override string GetCaption() => "Strike the shell's AC and separate durability, never its occupant";
    public override void RunAction() {
        var ally = Context?.MaybeCaster;
        var victim = Target?.Unit;
        var weapon = PsionL4BondsCutTarget.Weapon(ally);
        if (!PsionL4BondsState.Ally(ally, victim) || weapon == null || !ally.HasLOS(victim)
            || victim.Buffs.GetBuff(PsionL4Control.Bound) is not { IsSuppressed: false } buff) return;
        var shell = buff.GetComponent<PsionL4BondsState>();
        if (shell == null) return;
        var stats = Context.TriggerRule(new RuleCalculateWeaponStats(ally, weapon));
        var attack = Context.TriggerRule(new RuleCalculateAttackBonus(ally, victim, stats, 0));
        int d20 = Context.TriggerRule(new RuleRollD20(ally)).Result;
        if (d20 == 1 || d20 != 20 && d20 + attack.Result < PsionL4BondsState.ShellAC) {
            Main.Log?.Log($"[Psionics] Strike Crystal Bonds missed: {d20}+{attack.Result} vs AC {PsionL4BondsState.ShellAC}");
            return;
        }
        // No RuleAttackWithWeapon or RuleDealDamage is sent to the occupant. Roll only the
        // weapon's physical damage, with native dice/attack/equipment modifiers but no crit or hit procs.
        int damage = 0;
        foreach (var hit in stats.DamageDescription) {
            if (!hit.TypeDescription.IsPhysical) continue;
            int roll = Context.TriggerRule(new RuleRollDice(ally, hit.ModifiedDiceFormula)).Result;
            damage += Math.Max(0, roll + hit.CreateDamage().TotalBonus);
        }
        buff.CallComponents<PsionL4BondsState>(state => state.HitShell(damage));
    }
}
[HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.CanStart), MethodType.Getter)]
internal static class PsionL4BondsPhysicalActions {
    private static void Postfix(UnitUseAbility __instance, ref bool __result) {
        if (!__result || __instance.Cutscene || PsionL4Control.Bound == null
            || __instance.Executor?.Buffs.GetBuff(PsionL4Control.Bound) is not { IsSuppressed: false }) return;
        var ability = __instance.Ability;
        var blueprint = ability?.Blueprint;
        if (blueprint == null || PsionicAbilityAdapter.Mark(ability) != null) return;
        // The engine has no flag identifying purely mental actions generally.
        // Our tagged psionics, deliberate escape, and maintenance/dismissal only.
        __result = blueprint.AssetGuid.ToString() is PsionL4Control.StrEscapeBp or PsionL4Control.MobilityEscapeBp
            or PsionL4Control.DismissBondsBp or PsionL4Control.MaintainBp or PsionL4Control.StopBp
            or PsionL2BrainLock.Maintain or PsionL2BrainLock.Stop;
    }
}