using System;
using System.Linq;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal static class DiamondMindContent {
    internal const string Flow = "diamond";
    private static BlueprintAbility clarityTarget;
    private static BlueprintBuff disrupted;
    internal static bool Active(UnitEntityData u, string key) => WhiteRavenRules.Has(u, WhiteRaven.Find(key)?.Buff);

    internal static void Configure() {
        clarityTarget = AbilityConfigurator.New("QqyxDiamondMindClarityTarget", "e58a40f6af7a4ed8ac039402c4d101a1")
            .SetIcon(NineSwordsArt.Get("clarityTarget")).SetDisplayName(WhiteRaven.L("dmClaritySelect", "明净体：选定目标"))
            .SetDescription(WhiteRaven.L("dmClaritySelectDesc", "自由动作。每轮一次，选择一个敌人，作为明净体的专注目标。"))
            .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(UnitCommand.CommandType.Free)
            .SetRange(AbilityRange.Custom).SetCustomRange(120.Feet()).SetCanTargetEnemies(true)
            .AddComponent(new DiamondClarityRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] { new DiamondClaritySelect() } } })
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true).Configure();
        disrupted = BuffConfigurator.New("QqyxDiamondMindDisrupted", "e58a40f6af7a4ed8ac039402c4d101a2")
            .SetDisplayName(WhiteRaven.L("dmDisrupted", "愁思剑"))
            .SetDescription(WhiteRaven.L("dmDisruptedDesc", "你暂时不能主动采取行动，但仍可发动借机攻击。"))
            .Configure();

        Toggle("dmPerfectMind", "完美精神", 1, "意志");
        Toggle("dmBeforeThought", "行在意前", 2, "反射");
        Toggle("dmMindOverBody", "精神御体", 3, "强韧");
        Attack("dmSapphire", "梦魇剑·青玉", 1, 0, "近战攻击前以武技专注对抗目标 AC。通过时仅本击视目标措手不及，命中附加 1d6 伤害；失败时本次攻击检定 -2。");
        Stance("dmClarity", "明净体", 1, 0, "对专注目标获得 +2 洞察 AC，对其他攻击者 AC -2。战斗中每轮一次，你可以自由动作选定或更换目标。");
        Attack("dmEmerald", "翠玉斩", 2, 1, "发动一次以目标接触 AC 判定的近战武器攻击，命中后照常造成武器伤害。");
        Attack("dmInsight", "先觉剑", 3, 1, "发动一次近战攻击。若命中，以武技专注检定结果取代该击的通常伤害，不叠加武器、属性及其他附伤。");
        Stance("dmPearl", "疑虑珍珠", 3, 1, "敌人的近战攻击每次因未击穿你的防御而落空，你获得 +2 闪避 AC，直到你下次开始回合。此加值可以累积。");
        NineSwordsContent.Add(Flow, "dmBounding", "弹射斩", 4, 2, false,
            "发动一次忽略困难地形的整轮冲锋，照常享受冲锋和猛扑等效果。墙壁与其他障碍仍会挡住冲锋。",
            UnitCommand.CommandType.Standard, NineSwordsTarget.Enemy, fullRound: true);
        Attack("dmRuby", "梦魇剑·红玉", 4, 2, "近战攻击前以武技专注对抗目标 AC。通过时本击正常武器伤害乘二；失败时本次攻击检定 -2。重击倍率按 3R 相加。");
        Attack("dmMindStrike", "破魂剑", 4, 2, "发动一次近战武器攻击。命中后目标进行意志豁免（DC 14 + 你的力量调整值），失败额外受到 1d4 感知伤害。");
        Attack("dmDisrupt", "愁思剑", 5, 2, "发动一次近战武器攻击。命中后目标进行意志豁免（DC 15 + 你的力量调整值），失败后 1 轮不能主动行动，但仍可发动借机攻击。");
        Stance("dmHearing", "听音辨器", 5, 2, "获得 30 尺盲感及察觉检定 +5 洞察加值。盲感不替代盲视。");
        Attack("dmGreaterInsight", "真·先觉剑", 6, 2, "发动一次近战攻击。若命中，以武技专注检定结果的两倍取代该击的通常伤害。");
        Stance("dmMomentAlacrity", "神速瞬息", 6, 2, "先攻检定获得 +20 加值，不改变已经掷出的先攻。");
        Attack("dmAvalanche", "飘雪剑", 7, 3, "对一名敌人连续发动近战攻击，首击正常，每次后续攻击累计 -4。首次未击中或目标出局时结束。", true);
        NineSwordsContent.Add(Flow, "dmQuickSilver", "缩地", 7, 3, false,
            "以迅捷动作传送到最多相当于自己当前移速的可用地点，不额外授予移动动作。",
            UnitCommand.CommandType.Swift, NineSwordsTarget.Point, Teleport, canTarget: ValidTeleport);
        Attack("dmDiamondBlade", "梦魇剑·金刚", 8, 3, "近战攻击前以武技专注对抗目标 AC。通过时本击正常武器伤害乘四；失败时本次攻击检定 -2。重击倍率按 3R 相加。");
    }

    private static void Toggle(string key, string name, int rank, string target) =>
        NineSwordsContent.AddReaction(Flow, key, name, rank, 0,
            $"自由开关。打开且已准备、未消耗时，下一次{target}豁免自动改用武技专注（d20 + 武道家等级 + 体质调整值），并消耗该招式。自然 1 或 20 不自动失败或成功。",
            canUse: null, toggle: true);
    private static void Stance(string key, string name, int rank, int prerequisite, string detail) =>
        NineSwordsContent.Add(Flow, key, name, rank, prerequisite, true, detail, UnitCommand.CommandType.Swift, NineSwordsTarget.Self);
    private static void Attack(string key, string name, int rank, int prerequisite, string detail, bool fullRound = false) =>
        NineSwordsContent.Add(Flow, key, name, rank, prerequisite, false, detail, UnitCommand.CommandType.Standard,
            NineSwordsTarget.Enemy, (u,t,ctx) => ResolveAttack(key,u,t?.Unit,ctx), fullRound:fullRound);

    internal static void ConfigureStanceBuff(string key, BlueprintBuff buff) {
        if (buff == null) return;
        switch (key) {
            case "dmClarity" when clarityTarget != null:
                BuffConfigurator.For(buff.AssetGuid.ToString()).AddComponent(new DiamondClarityGrant { Ability = clarityTarget.ToReference<BlueprintAbilityReference>() }).Configure();
                break;
            case "dmMomentAlacrity":
                BuffConfigurator.For(buff.AssetGuid.ToString()).AddComponent(new AddStatBonus { Stat = StatType.Initiative, Descriptor = ModifierDescriptor.UntypedStackable, Value = 20 }).Configure();
                break;
            case "dmHearing":
                BuffConfigurator.For(buff.AssetGuid.ToString()).AddComponent(new Blindsense { Range = 30.Feet(), Blindsight = false })
                    .AddComponent(new AddStatBonus { Stat = StatType.SkillPerception, Descriptor = ModifierDescriptor.Insight, Value = 5 }).Configure();
                break;
        }
    }

    internal static bool ValidTeleport(UnitEntityData unit, TargetWrapper destination) {
        if (unit?.View == null || destination == null || destination.Unit != null || unit.GetSaddledUnit() != null) return false;
        var point = destination.Point;
        var maxMeters = unit.Stats.Speed.ModifiedValue.Feet().Meters;
        if ((point-unit.Position).sqrMagnitude > maxMeters*maxMeters) return false;
        if (!new AbilityCustomTeleportation().IsTargetRestrictionPassed(unit,destination)) return false;
        return !(Game.Instance?.State?.Units?.Any(u=>u!=unit && u.IsInGame && !u.State.IsDead && u.View!=null &&
            (u.Position-point).sqrMagnitude < Math.Pow(Math.Max(0, u.Corpulence + unit.Corpulence - .12f), 2)) ?? true);
    }
    private static void Teleport(UnitEntityData u, TargetWrapper destination, MechanicsContext ctx) {
        if (!ValidTeleport(u,destination)) return;
        u.View.StopMoving();
        u.CombatState.PreventAttacksOfOpporunityNextFrame = true;
        u.Position = destination.Point;
    }

    private static int FocusBonus(UnitEntityData u,MartialTrack source) => MartialSourceDispatch.Initiator(u,source) + u.Stats.Constitution.Bonus + MartialStyleFeats.DiamondFocus(u);
    private static int Focus(UnitEntityData u,MartialTrack source,MechanicsContext c) => Rulebook.Trigger(new RuleRollD20(u)).Result + (MartialGear.IsGear(c)?MartialGear.Initiator(u,c)+u.Stats.Constitution.Bonus+MartialStyleFeats.DiamondFocus(u):FocusBonus(u,source));
    private sealed class AttackTag {
        public int Multiplier, FlatMultiplier, ExtraDice; public MartialTrack Source; public MechanicsContext Context;
    }
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,AttackTag> Attacks = new();
    private static void ResolveAttack(string key, UnitEntityData u, UnitEntityData t, MechanicsContext ctx) {
        var w = u?.Body.PrimaryHand.Weapon ?? u?.Body.EmptyHandWeapon;
        if (t?.IsInGame != true || t.State.IsDead || u == null || !u.IsEnemy(t) || w?.Blueprint.IsMelee != true) return;
        if (key == "dmAvalanche") {
            for (int i = 0; i < 100 && t.IsInGame && !t.State.IsDead && t.HPLeft >= 0; ++i) {
                var hit = Rulebook.Trigger(new RuleAttackWithWeapon(u,t,w,4*i));
                if (hit.AttackRoll?.IsHit != true) break;
            }
            return;
        }

        int penalty = 0;
        var tag = new AttackTag { Multiplier = 1, Context=ctx, Source = (MartialTrack)(ctx?.SourceAbility?.GetComponent<WhiteRavenRestriction>()?.SourceTrack ?? (int)MartialTrack.Warblade) };
        bool nightmare = key is "dmSapphire" or "dmRuby" or "dmDiamondBlade";
        bool focused = false;
        if (nightmare) {
            int dc = Rulebook.Trigger(new RuleCalculateAC(u,t,AttackType.Melee)).Result;
            focused = Focus(u,tag.Source,ctx) >= dc;
            if (!focused) penalty = 2; // Native attackBonusPenalty is subtracted from BAB.
            else if (key == "dmSapphire") tag.ExtraDice = 1;
            else tag.Multiplier = key == "dmRuby" ? 2 : 4;
        }
        if (key is "dmInsight" or "dmGreaterInsight")
            tag.FlatMultiplier = key == "dmInsight" ? 1 : 2;

        var a = new RuleAttackWithWeapon(u,t,w,penalty) {
            ReplaceAttackType = key=="dmEmerald",
            AttackTypeReplacement = AttackType.Touch,
            ForceFlatFooted = focused && key=="dmSapphire",
        };
        Attacks.Add(a, tag);
        var result = Rulebook.Trigger(a);
        if (result.AttackRoll?.IsHit != true || t.State.IsDead) return;
        if (key is "dmMindStrike" or "dmDisrupt") {
            var save = new RuleSavingThrow(t, SavingThrowType.Will, (key=="dmMindStrike"?14:15)+u.Stats.Strength.Bonus + MartialStyleFeats.ManeuverSaveBonus(u));
            if (ctx != null) ctx.TriggerRule(save); else Rulebook.Trigger(save);
            if (save.IsPassed) return;
            if (key=="dmMindStrike") {
                var damage = new RuleDealStatDamage(u,t,StatType.Wisdom,new DiceFormula(1,DiceType.D4),0);
                if (ctx != null) ctx.TriggerRule(damage); else Rulebook.Trigger(damage);
            } else WhiteRavenRules.Buff(t,disrupted,u,1);
        }
    }

    [HarmonyPatch(typeof(RuleCalculateDamage),nameof(RuleCalculateDamage.OnTrigger))]
    private static class Damage {
        private static void Prefix(RuleCalculateDamage __instance) {
            if ((__instance.ParentRule?.AttackRoll?.RuleAttackWithWeapon ?? __instance.ParentRule?.Reason?.Rule as RuleAttackWithWeapon) is not { } atk || !Attacks.TryGetValue(atk,out var tag) ||
                __instance.DamageBundle?.WeaponDamage is not BaseDamage original) return;
            if (tag.FlatMultiplier > 0) {
                var replacement = original.CreateTypeDescription().CreateDamage(new DiceFormula(0,DiceType.D6),Math.Max(0, Focus(atk.Initiator,tag.Source,tag.Context) * tag.FlatMultiplier));
                replacement.IgnoreModifiers = true;
                __instance.Remove(_=>true);
                __instance.ParentRule.DisablePrecisionDamage = true;
                __instance.ParentRule.DisableSneakDamage = true;
                __instance.AddUnsafe(replacement);
            } else {
                if (tag.Multiplier>1) original.CriticalModifier = Math.Max(1, original.CriticalModifier ?? 1) + tag.Multiplier-1;
                if (tag.ExtraDice>0)
                    __instance.AddUnsafe(original.CreateTypeDescription().CreateDamage(new DiceFormula(tag.ExtraDice,DiceType.D6),0));
            }
        }
    }

    internal static bool CanSelectClarity(UnitEntityData u) =>
        u?.IsInCombat==true && (!WhiteRaven.IsTb || WhiteRaven.OwnTurn(u)) && Active(u,"dmClarity") &&
        (u.Get<DiamondMindDefense>()?.CanSelect() ?? true);

    [HarmonyPatch(typeof(RuleCalculateAC),nameof(RuleCalculateAC.OnTrigger))]
    private static class Defense {
        private static void Prefix(RuleCalculateAC __instance) {
            var u=__instance.Target;
            if (u != null && __instance.Initiator?.IsEnemy(u)==true && WhiteRaven.Find("dmClarity")?.Buff is {} clarity &&
                u.Buffs.GetBuff(clarity) is {Active:true, IsSuppressed:false} source) {
                bool marked = u.Get<DiamondMindDefense>()?.ClarityTarget == __instance.Initiator.UniqueId;
                __instance.AddModifier(marked?2:-2,source,marked?ModifierDescriptor.Insight:ModifierDescriptor.UntypedStackable);
            }
            if (u?.Get<DiamondMindDefense>() is { } pearl && pearl.PearlBonus>0 && WhiteRaven.Find("dmPearl")?.Buff is {} pearlBp &&
                u.Buffs.GetBuff(pearlBp) is {Active:true, IsSuppressed:false} pearlFact)
                __instance.AddModifier(pearl.PearlBonus,pearlFact,ModifierDescriptor.Dodge);
        }
    }

    [HarmonyPatch(typeof(RuleAttackRoll),nameof(RuleAttackRoll.OnTrigger))]
    private static class Pearl {
        private static void Postfix(RuleAttackRoll __instance) {
            var u = __instance.Target;
            if (__instance.IsFake || __instance.IsHit || __instance.Weapon?.Blueprint.IsMelee != true ||
                __instance.Roll >= __instance.TargetAC && __instance.D20.Result != 1 ||
                __instance.Initiator?.IsEnemy(u) != true || !Active(u,"dmPearl")) return;
            u.Ensure<DiamondMindDefense>().AddPearl();
        }
    }

    private sealed class SavingTag { public int Bonus; }
    private static readonly ConditionalWeakTable<RuleSavingThrow,SavingTag> Saves = new();
    internal static bool Replaces(RuleSavingThrow save) => save!=null && Saves.TryGetValue(save,out _);
    [HarmonyPatch(typeof(RuleSavingThrow),nameof(RuleSavingThrow.OnTrigger))]
    private static class SaveStart {
        [HarmonyPriority(Priority.High)]
        private static void Prefix(RuleSavingThrow __instance) {
            var u=__instance.Initiator;
            if (u?.State.CanAct != true || !u.IsInCombat || __instance.AutoPass || __instance.D20?.IsFake==true || Saves.TryGetValue(__instance,out _)) return;
            var key=__instance.Type switch {
                SavingThrowType.Will=>"dmPerfectMind",
                SavingThrowType.Reflex=>"dmBeforeThought",
                SavingThrowType.Fortitude=>"dmMindOverBody",
                _=>null,
            };
            if (key==null || ! (u.Get<WhiteRavenPart>() is { } p) || !p.TryArmedSource(key,out var source) || !WhiteRaven.Legal(u,source) ||
                !p.Commit(source, () => NineSwordsImmediate.Commit(u))) return;
            Saves.Add(__instance,new SavingTag { Bonus=FocusBonus(u,source.Track) });
            WhiteRavenRules.MarkUse(u,source.Track);
        }
    }
    [HarmonyPatch(typeof(RuleSavingThrow),"get_IsPassed")]
    private static class SaveCompare {
        private static bool Prefix(RuleSavingThrow __instance,ref bool __result) {
            if (!Saves.TryGetValue(__instance,out var tag)) return true;
            __result=__instance.D20.Result+tag.Bonus>=__instance.DifficultyClass;
            return false;
        }
    }
    [HarmonyPatch(typeof(RuleSavingThrow),"get_RollResult")]
    private static class SaveDisplay {
        private static void Postfix(RuleSavingThrow __instance,ref int __result) {
            if (Saves.TryGetValue(__instance,out var tag)) __result=__instance.D20.Result+tag.Bonus;
        }
    }

    [HarmonyPatch(typeof(UnitCommand),nameof(UnitCommand.Start))]
    private static class Disrupted {
        private static bool Prefix(UnitCommand __instance) {
            var u=__instance.Executor;
            if (!WhiteRavenRules.Has(u,disrupted) || __instance is UnitAttackOfOpportunity) return true;
            __instance.Interrupt();
            return false;
        }
    }
}

[TypeId("e58a40f6af7a4ed8ac039402c4d101a3")]
public sealed class DiamondClarityRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) => DiamondMindContent.CanSelectClarity(ability?.Caster?.Unit);
    public string GetAbilityRestrictionUIText() => "需要在战斗中维持明净体，且本轮尚未选择目标。";
}

[TypeId("e58a40f6af7a4ed8ac039402c4d101a4")]
public sealed class DiamondClaritySelect : ContextAction {
    public override string GetCaption() => "Select the focus target of Stance of Clarity";
    public override void RunAction() {
        var u=Context?.MaybeCaster; var t=Target?.Unit;
        if (DiamondMindContent.CanSelectClarity(u) && t!=null && u.IsEnemy(t))
            u.Ensure<DiamondMindDefense>().Select(t);
    }
}

[TypeId("e58a40f6af7a4ed8ac039402c4d101a5")]
public sealed class DiamondClarityGrant : UnitFactComponentDelegate {
    public BlueprintAbilityReference Ability;
    public override void OnTurnOn() {
        var a=Ability?.Get();
        if (a!=null && !Owner.Descriptor.HasFact(a)) Owner.Descriptor.AddFact(a);
    }
    public override void OnTurnOff() {
        var a=Ability?.Get();
        if (a!=null) Owner.Descriptor.RemoveFact(a);
        Owner.Get<DiamondMindDefense>()?.ClearClarity();
    }
}

[TypeId("e58a40f6af7a4ed8ac039402c4d101a6")]
public sealed class DiamondMindDefense : UnitPart,Kingmaker.PubSubSystem.IUnitNewCombatRoundHandler,Kingmaker.PubSubSystem.IUnitCombatHandler {
    [JsonProperty] internal string ClarityTarget { get; private set; }
    [JsonProperty] private bool selected;
    [JsonProperty] private bool freeCounterUsed;
    [JsonProperty] private int pearlBonus;
    internal int PearlBonus => pearlBonus;
    internal bool CanSelect()=>!selected;
    internal void Select(UnitEntityData target) { ClarityTarget=target.UniqueId;selected=true; }
    internal void ClearClarity()=>ClarityTarget=null;
    internal void AddPearl()=>pearlBonus+=2;
    internal bool HasFreeCounter => !freeCounterUsed;
    internal bool SpendFreeCounter() {
        if (freeCounterUsed) return false;
        freeCounterUsed=true; return true;
    }
    public void HandleNewCombatRound(UnitEntityData unit) { if (unit==Owner) { selected=false; freeCounterUsed=false; pearlBonus=0; } }
    public void HandleUnitJoinCombat(UnitEntityData unit) { if (unit==Owner) { ClearClarity();HandleNewCombatRound(unit); } }
    public void HandleUnitLeaveCombat(UnitEntityData unit) { if (unit==Owner) { ClearClarity();HandleNewCombatRound(unit); } }
}
