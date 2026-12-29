using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Newtonsoft.Json;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>Stone Dragon strikes reuse the native attack event; only the specifically tagged hit receives their damage or control.</summary>
internal static class StoneDragonContent {
    internal const string Flow = "石龙";
    private sealed class Strike {
        internal int BonusDice;
        internal bool BypassPhysicalReduction;
        internal Action<RuleAttackWithWeapon> Hit;
        internal bool ConstructOnly;
    }
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon, Strike> Tagged = new();
    private static readonly ConditionalWeakTable<RulePrepareDamage, object> Prepared = new();
    private static BlueprintFeature construct;
    private static BlueprintBuff stoneBones, ironBones, adamantineBones, immobilize, noMoveAction, noStandardAction, fracture, prone;

    internal static void Configure() {
        StoneDragonCharge.Configure();
        stoneBones = BoneDefense("SDStoneBones", "b2bc5a434fd14467af0985e5bbc01901", "石铸身躯", 5);
        ironBones = BoneDefense("SDIronBones", "b2bc5a434fd14467af0985e5bbc01902", "铁布衫", 10);
        adamantineBones = BoneDefense("SDAdamantineBones", "b2bc5a434fd14467af0985e5bbc01903", "金钟罩", 20);
        immobilize = Condition("SDStoneVise", "b2bc5a434fd14467af0985e5bbc01904", "石龙钳制",
            "你的移动速度降至 0，仍可执行其他动作。", UnitCondition.CantMove);
        noMoveAction = Buff("SDNoMoveAction", "b2bc5a434fd14467af0985e5bbc01905", "威猛打击", "失去一个移动动作。").Configure();
        noStandardAction = Condition("SDNoStandardAction", "b2bc5a434fd14467af0985e5bbc01906", "山摇",
            "不能执行标准动作，但仍可以执行移动和迅捷动作。", UnitCondition.CantUseStandardActions);
        fracture = Buff("SDFracture", "b2bc5a434fd14467af0985e5bbc01907", "碎骨者", "针对你的重击确认检定获得 +10 加值，直到你恢复至满生命值。").Configure();
        prone = Condition("SDProne", "b2bc5a434fd14467af0985e5bbc01908", "石龙击倒", "你被击倒在地。", UnitCondition.Prone);

        construct = FeatureRefs.ConstructType.Reference.Get();
        Stance("sd-stonefoot", "坚如磐石", 1, 0, "面对比你大的敌人时，防御等级和战技攻防各获得 +2。");
        Stance("sd-roots", "稳如泰山", 3, 0, "获得伤害减免 2/—。抵抗冲撞、闯越、绊摔和擒抱时，战技防御获得 +10。",
            new AddDamageResistancePhysical { Value = 2, UsePool = false });
        Stance("sd-giants-stance", "巨人之势", 5, 2, "近战武器和徒手攻击的伤害骰按高一档体型计算，最高按大型；不会改变你的体型、触及或防御。");
        Stance("sd-strength-of-stone", "大地之力", 8, 3, "免疫重击。", new AddImmunityToCriticalHits());
        NineSwordsContent.Add(Flow, "sd-earthstrike", "地动", 8, 2, false,
            "接触地面时，你震动周围 20 尺内的地面。除你以外，范围内落地的生物须通过反射豁免（DC 18＋力量调整值）以免倒地；正在施展法术者还须通过专注检定（DC 20＋法术环阶），否则施法失败。不区分敌友。",
            UnitCommand.CommandType.Standard, NineSwordsTarget.Self, Earthstrike, Grounded);
        Attack("sd-stone-bones", "石铸身躯", 1, 0, "单次近战攻击，命中后你获得伤害减免 5/精金，持续 1 轮。",
            hit: hit => WhiteRavenRules.Buff(hit.Initiator, stoneBones, hit.Initiator, 1));
        Hammer("sd-mountain-hammer", "巨山破", 2, 0, 2);
        Attack("sd-stone-vise", "大地之握", 2, 0, "单次近战攻击，额外造成 1d6 伤害。若落地的目标未通过强韧豁免（DC 12＋力量调整值），其移动速度在 1 轮内降至 0，其他动作不受影响。",
            dice: 1, hit: hit => Immobilize(hit, 12));
        Attack("sd-bonecrusher", "碎骨者", 3, 0, "单次近战攻击，额外造成 4d6 伤害。强韧豁免（DC 13＋力量调整值）失败时，针对该目标的重击确认检定获得 +10，直到该目标恢复满生命值。免疫重击的目标不会受到该弱化效果。",
            dice: 4, hit: ApplyFracture);
        Attack("sd-dragon-fury", "石龙击", 3, 1, "单次近战攻击，对构装体额外造成 4d6 伤害。",
            dice: 4, constructOnly: true);
        Attack("sd-bonesplitting", "裂骨击", 4, 2, "单次近战攻击，命中后额外造成 2 点体质伤害。",
            hit: hit => Constitution(hit, DiceFormula.Zero, 2));
        Attack("sd-overwhelming-strike", "威猛打击", 4, 0, "单次近战攻击，额外造成 2d6 伤害。在回合制中，落地的目标若未通过强韧豁免（DC 14＋力量调整值），将失去一个移动动作。",
            dice: 2, hit: hit => ActionLoss(hit, 14, noMoveAction));
        Hammer("sd-elder-hammer", "远古巨山破", 5, 2, 6);
        Attack("sd-crushing-vise", "毁灭钳制", 6, 0, "单次近战攻击，额外造成 4d6 伤害。落地的目标移动速度降至 0，持续 1 轮，其他动作不受影响。",
            dice: 4, hit: hit => Immobilize(hit, 0));
        Attack("sd-iron-bones", "铁布衫", 6, 2, "单次近战攻击，命中后你获得伤害减免 10/精金，持续 1 轮。",
            hit: hit => WhiteRavenRules.Buff(hit.Initiator, ironBones, hit.Initiator, 1));
        Attack("sd-irresistible-strike", "山摇", 6, 0, "单次近战攻击，额外造成 4d6 伤害。在回合制中，落地的目标若未通过强韧豁免（DC 16＋力量调整值），将失去标准动作。",
            dice: 4, hit: hit => ActionLoss(hit, 16, noStandardAction));
        Hammer("sd-ancient-hammer", "太古巨山破", 7, 3, 12);
        Attack("sd-colossus-strike", "巨压冲击", 7, 2, "单次近战攻击，额外造成 6d6 伤害。目标若未通过强韧豁免（DC 17＋力量调整值），将被击退 1d4×5 尺并倒地。目标体型较你小时豁免 −2，较你大时 +2。",
            dice: 6, hit: Colossus);
        Attack("sd-adamantine-bones", "金钟罩", 8, 3, "单次近战攻击，命中后你获得伤害减免 20/精金，持续 1 轮。",
            hit: hit => WhiteRavenRules.Buff(hit.Initiator, adamantineBones, hit.Initiator, 1));
        Attack("sd-tombstone", "断龙击", 9, 0, "单次近战攻击，命中后额外造成 2d6 点体质伤害。",
            hit: hit => Constitution(hit, new DiceFormula(2, DiceType.D6), 0));
    }

    private static BuffConfigurator Buff(string key, string id, string name, string description) =>
        BuffConfigurator.New(key, id).SetDisplayName(WhiteRaven.L(key, name)).SetDescription(WhiteRaven.L(key + "Desc", description));
    private static BlueprintBuff BoneDefense(string key, string id, string name, int reduction) =>
        Buff(key, id, name, $"获得伤害减免 {reduction}/精金。")
            .AddComponent(new AddDamageResistancePhysical {
                Value = reduction, BypassedByMaterial = true, Material = PhysicalDamageMaterial.Adamantite, UsePool = false
            }).Configure();
    private static BlueprintBuff Condition(string key, string id, string name, string description, UnitCondition condition) =>
        Buff(key, id, name, description).AddComponent(new AddCondition { Condition = condition }).Configure();

    internal static bool Grounded(UnitEntityData unit) =>
        unit != null && !unit.State.Features.Flying && unit.GetSaddledUnit()?.State.Features.Flying != true;
    private static bool CanStrike(UnitEntityData unit) => Grounded(unit) && (unit.Body.PrimaryHand.Weapon ?? unit.Body.EmptyHandWeapon)?.Blueprint.IsMelee == true;

    private static void Attack(string key, string name, int rank, int prerequisite, string description,
        int dice = 0, Action<RuleAttackWithWeapon> hit = null, bool bypass = false, bool constructOnly = false) {
        var tag = new Strike { BonusDice = dice, BypassPhysicalReduction = bypass, Hit = hit, ConstructOnly = constructOnly };
        NineSwordsContent.Add(Flow, key, name, rank, prerequisite, false, description + " 你必须接触地面。",
            UnitCommand.CommandType.Standard, NineSwordsTarget.Enemy,
            (unit, target, ctx) => Execute(unit, target, ctx, tag), CanStrike);
    }
    private static void Hammer(string key, string name, int rank, int prerequisite, int dice) =>
        Attack(key, name, rank, prerequisite, $"单次近战攻击，额外造成 {dice}d6 伤害。这次攻击的物理伤害无视目标的伤害减免和硬度。",
            dice, bypass: true);

    private static void Stance(string key, string name, int rank, int prerequisite, string description, BlueprintComponent component = null) {
        NineSwordsContent.Add(Flow, key, name, rank, prerequisite, true,
            description + " 必须接触地面；离开启用位置超过 5 尺即结束此步法。",
            UnitCommand.CommandType.Swift, NineSwordsTarget.Self, canUse: Grounded,
            configureStance: blueprint => {
                var cfg = BuffConfigurator.For(blueprint).AddComponent(new StoneDragonAnchor());
                if (component != null) cfg.AddComponent(component);
                cfg.Configure();
            });
    }

    private static Kingmaker.UnitLogic.Buffs.Buff ActiveStance(UnitEntityData unit, string key) {
        var bp = WhiteRaven.Find(key)?.Buff;
        return Grounded(unit) && bp != null && unit.Buffs.GetBuff(bp) is { Active: true, IsSuppressed: false } buff ? buff : null;
    }

    private static void Earthstrike(UnitEntityData unit, TargetWrapper target, MechanicsContext context) {
        if (!Grounded(unit) || context == null) return;
        foreach (var creature in Game.Instance.State.Units.Where(creature => NineSwordsAreaPreview.Earthstrike(unit,creature)).ToArray()) {
            foreach (var command in creature.Commands.Raw.OfType<UnitUseAbility>().Where(command =>
                         command.IsStarted && !command.IsActed && !command.IsFinished && !command.Cutscene &&
                         command.Ability?.Blueprint?.Type == AbilityType.Spell).ToArray()) {
                if (!Rulebook.Trigger(new RuleCheckConcentration(creature, command.Ability) {
                    CustomDC = 20 + command.Ability.CalculateParams().SpellLevel, Reason = context
                }).Success) command.ConcentrationCheckFailed = true;
            }
            if (!context.TriggerRule(new RuleSavingThrow(creature, SavingThrowType.Reflex,
                18 + unit.Stats.Strength.Bonus + MartialStyleFeats.ManeuverSaveBonus(unit)) { Reason = context }).IsPassed)
                WhiteRavenRules.Buff(creature, prone, unit, 1);
        }
    }

    private static bool HasMelee(UnitEntityData unit) =>
        unit!=null && (unit.Body.PrimaryHand.Weapon ?? unit.Body.EmptyHandWeapon)?.Blueprint.IsMelee==true;
    internal static void SingleMelee(UnitEntityData unit,TargetWrapper target,MechanicsContext context,int bonusDice,Action<RuleAttackWithWeapon> hit) =>
        Execute(unit,target,context,new Strike {BonusDice=bonusDice,Hit=hit},needsGround:false);
    internal static void Foehammer(UnitEntityData unit,TargetWrapper target,MechanicsContext context) =>
        Execute(unit,target,context,new Strike {BonusDice=2,BypassPhysicalReduction=true},needsGround:false);
    private static void Execute(UnitEntityData unit, TargetWrapper target, MechanicsContext context, Strike effect, bool needsGround=true) {
        var victim = target?.Unit;
        if ((needsGround ? !CanStrike(unit) : !HasMelee(unit)) || victim?.IsInGame != true || victim.State.IsDead || !unit.IsEnemy(victim)) return;
        var weapon = unit.Body.PrimaryHand.Weapon ?? unit.Body.EmptyHandWeapon;
        var attack = new RuleAttackWithWeapon(unit, victim, weapon, 0);
        Tagged.Add(attack, effect);
        if (context != null) context.TriggerRule(attack);
        else Rulebook.Trigger(attack);
    }

    private static void Constitution(RuleAttackWithWeapon hit, DiceFormula dice, int flat) {
        if (!hit.Target.State.IsDead)
            Rulebook.Trigger(new RuleDealStatDamage(hit.Initiator, hit.Target, StatType.Constitution, dice, flat) { Reason = hit.Reason });
    }
    private static bool Fortitude(RuleAttackWithWeapon hit, int baseDc, int dcAdjustment = 0) =>
        Rulebook.Trigger(new RuleSavingThrow(hit.Target, SavingThrowType.Fortitude,
            baseDc + hit.Initiator.Stats.Strength.Bonus + dcAdjustment + MartialStyleFeats.ManeuverSaveBonus(hit.Initiator)) { Reason = hit.Reason }).IsPassed;
    private static void Immobilize(RuleAttackWithWeapon hit, int save) {
        if (Grounded(hit.Target) && !hit.Target.State.IsDead && (save == 0 || !Fortitude(hit, save)))
            WhiteRavenRules.Buff(hit.Target, immobilize, hit.Initiator, 1);
    }
    private static void ActionLoss(RuleAttackWithWeapon hit, int save, BlueprintBuff debuff) {
        if (WhiteRaven.IsTb && Grounded(hit.Target) && !hit.Target.State.IsDead && !Fortitude(hit, save))
            WhiteRavenRules.Buff(hit.Target, debuff, hit.Initiator, 1);
    }
    private static void ApplyFracture(RuleAttackWithWeapon hit) {
        if (hit.Target.Damage > 0 && !hit.Target.State.IsDead && !hit.AttackRoll.ImmuneToCriticalHit && !Fortitude(hit, 13))
            WhiteRavenRules.Buff(hit.Target, fracture, hit.Initiator, -1);
    }
    private static void Colossus(RuleAttackWithWeapon hit) {
        if (hit.Target.State.IsDead) return;
        int size = ((int)hit.Initiator.State.Size).CompareTo((int)hit.Target.State.Size);
        if (Fortitude(hit, 17, size * 2)) return;
        var dir = hit.Target.Position - hit.Initiator.Position;
        dir.y = 0f;
        if (dir.sqrMagnitude > .001f)
            hit.Target.Ensure<UnitPartForceMove>().Push(dir.normalized, WhiteRavenRules.Ft(5 * RulebookEvent.Dice.D4), false);
        WhiteRavenRules.Buff(hit.Target, prone, hit.Initiator, 1);
    }

    [HarmonyPatch(typeof(RuleCalculateAC), nameof(RuleCalculateAC.OnTrigger))]
    private static class StonefootAC {
        private static void Prefix(RuleCalculateAC __instance) {
            if (__instance.Initiator == null || __instance.Target == null ||
                (int)__instance.Initiator.State.Size <= (int)__instance.Target.State.Size) return;
            if (ActiveStance(__instance.Target, "sd-stonefoot") is { } stance)
                __instance.AddModifier(2, stance, ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateCMB), nameof(RuleCalculateCMB.OnTrigger))]
    private static class StonefootCMB {
        private static void Prefix(RuleCalculateCMB __instance) {
            if (__instance.Initiator == null || __instance.Target == null ||
                (int)__instance.Target.State.Size <= (int)__instance.Initiator.State.Size) return;
            if (ActiveStance(__instance.Initiator, "sd-stonefoot") is { } stance)
                __instance.AddModifier(2, stance, ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateCMD), nameof(RuleCalculateCMD.OnTrigger))]
    private static class StonefootCMD {
        private static void Prefix(RuleCalculateCMD __instance) {
            if (__instance.Initiator == null || __instance.Target == null) return;
            if ((int)__instance.Initiator.State.Size > (int)__instance.Target.State.Size &&
                ActiveStance(__instance.Target, "sd-stonefoot") is { } stonefoot)
                __instance.AddModifier(2, stonefoot, ModifierDescriptor.UntypedStackable);
            if (__instance.Type is CombatManeuver.BullRush or CombatManeuver.Overrun or CombatManeuver.Trip or CombatManeuver.Grapple &&
                ActiveStance(__instance.Target, "sd-roots") is { } roots)
                __instance.AddModifier(10, roots, ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateWeaponStats), nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class GiantDamageDice {
        private static void Prefix(RuleCalculateWeaponStats __instance) {
            if (__instance.Initiator == null || __instance.Weapon?.Blueprint.IsMelee != true ||
                (int)__instance.WeaponSize >= (int)Size.Large || (int)__instance.Initiator.State.Size >= (int)Size.Large) return;
            if (ActiveStance(__instance.Initiator, "sd-giants-stance") != null)
                __instance.IncreaseWeaponSize(1);
        }
    }

    [HarmonyPatch(typeof(RulePrepareDamage), nameof(RulePrepareDamage.OnTrigger))]
    private static class StoneDamage {
        private static void Prefix(RulePrepareDamage __instance) {
            var parent = __instance.ParentRule;
            var weaponAttack = parent.AttackRoll?.RuleAttackWithWeapon;
            if (weaponAttack == null || parent.Reason?.Rule != weaponAttack ||
                parent.AttackRoll?.IsHit != true || __instance.DamageBundle.Weapon != weaponAttack.Weapon ||
                !Tagged.TryGetValue(weaponAttack, out var strike) || Prepared.TryGetValue(__instance, out _)) return;
            Prepared.Add(__instance, new object());
            if (strike.BonusDice > 0 && (!strike.ConstructOnly || construct != null && __instance.Target.HasFact(construct)) && __instance.DamageBundle.FirstOrDefault() is BaseDamage weaponDamage)
                __instance.Add(weaponDamage.CreateTypeDescription().CreateDamage(new DiceFormula(strike.BonusDice, DiceType.D6), 0));
        }
        private static void Postfix(RulePrepareDamage __instance) {
            var weaponAttack = __instance.ParentRule.AttackRoll?.RuleAttackWithWeapon;
            if (weaponAttack == null || !Prepared.TryGetValue(__instance, out _) ||
                !Tagged.TryGetValue(weaponAttack, out var strike) || !strike.BypassPhysicalReduction) return;
            // Mark only the physical portions of this one weapon attack. Native energy resistance and immunity still apply.
            foreach (var damage in __instance.DamageBundle.OfType<PhysicalDamage>())
                damage.IgnoreReduction = true;
        }
    }

    [HarmonyPatch(typeof(RuleAttackWithWeapon), nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class StoneHits {
        private static void Postfix(RuleAttackWithWeapon __instance) {
            if (__instance.AttackRoll?.IsFake == false && __instance.AttackRoll.IsHit && Tagged.TryGetValue(__instance, out var strike))
                strike.Hit?.Invoke(__instance);
        }
    }
    [HarmonyPatch(typeof(RuleAttackRoll), nameof(RuleAttackRoll.OnTrigger))]
    private static class FractureCritical {
        private static void Prefix(RuleAttackRoll __instance) {
            var unit = __instance.Target;
            if (fracture != null && unit?.Damage > 0 && WhiteRavenRules.Has(unit, fracture) && !__instance.ImmuneToCriticalHit)
                __instance.CriticalConfirmationBonus += 10;
        }
    }
    [HarmonyPatch(typeof(RuleHealDamage), nameof(RuleHealDamage.OnTrigger))]
    private static class MendFracture {
        private static void Postfix(RuleHealDamage __instance) {
            if (fracture != null && __instance.Target?.Damage == 0 && WhiteRavenRules.Has(__instance.Target, fracture))
                WhiteRavenRules.Remove(__instance.Target, fracture);
        }
    }
    [HarmonyPatch(typeof(TurnController), nameof(TurnController.Prepare))]
    private static class RemoveMove {
        private static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal)return;
            var unit = __instance.Rider;
            if (noMoveAction == null || !Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance) ||
                !WhiteRavenRules.Has(unit, noMoveAction)) return;
            // Three native seconds are one move action; spending only that budget preserves standard/swift
            // and does not turn this into a speed-0 or Dazed condition.
            unit.CombatState.Cooldown.MoveAction = Math.Max(3f, unit.CombatState.Cooldown.MoveAction);
            WhiteRavenRules.Remove(unit, noMoveAction);
        }
    }
}

[TypeId("b2bc5a434fd14467af0985e5bbc01909")]
public sealed class StoneDragonAnchor : UnitBuffComponentDelegate<StoneDragonAnchor.Memory>, IEntityPositionChangedHandler {
    public sealed class Memory {
        [JsonProperty] public bool Initialized;
        [JsonProperty] public Vector3 Anchor;
    }
    public override void OnActivate() {
        if (Data.Initialized) return;
        Data.Anchor = Owner.Position;
        Data.Initialized = true;
    }
    public void HandleEntityPositionChanged(EntityDataBase entity) {
        if (entity != Owner || !Data.Initialized) return;
        float limit = WhiteRavenRules.Ft(5);
        if ((Owner.Position - Data.Anchor).sqrMagnitude > limit * limit + .0001f)
            Buff.Remove();
    }
}
