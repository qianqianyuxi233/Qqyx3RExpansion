using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.View;
using Newtonsoft.Json;
using Kingmaker.Designers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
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
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using UnityEngine;

#if QQYX_3R_112
using Qqyx3RExpansion.Counterspells;
using Qqyx3RExpansion.Reactions;
#endif

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3Control {
    internal const string Dispel = "dispel-psionics", Cocoon = "ectoplasmic-cocoon", Sight = "touchsight";
    internal const string DispelBp = "32512a9df5154331a5bac9ea4256c4bd", CocoonBp = "63eb0da91eba44829e20721b65db23f7",
        SightBp = "c7583b6bf7764737aeda5db0d4116986", DispelUnit = "299ee2d1cdc54f21806c613239c06ac5",
        DispelArea = "299ee2d1cdc54f21806c613239c06ac6", DismissCocoon = "299ee2d1cdc54f21806c613239c06ac7",
        RescueCocoon = "299ee2d1cdc54f21806c613239c06ac8", DismissSight = "299ee2d1cdc54f21806c613239c06ac9";
    private const string CocoonEffect = "299ee2d1cdc54f21806c613239c06ad1",
        CocoonRescueAccess = "299ee2d1cdc54f21806c613239c06ad2", CocoonDismissAccess = "299ee2d1cdc54f21806c613239c06ad3",
        SightEffect = "299ee2d1cdc54f21806c613239c06ad4";
    internal static BlueprintBuff CocoonBuff, RescueAccess, DismissAccess, SightBuff;
    internal static void Configure() {
        Register(Dispel, e => e >= 0 && e <= 5);
        Register(Cocoon, e => e == 0);
        Register(Sight, e => e >= 0 && e % 2 == 0);
        var dispel = PsionPowers.RequireIcon("icon_dispel_psionics.png");
        var cocoon = PsionPowers.RequireIcon("icon_ectoplasmic_cocoon.png");
        var sight = PsionPowers.RequireIcon("icon_touchsight.png");
        const string dEn = "Dispel eligible magic and psionics within medium range, checking all effects on one unit or all qualifying effects in a 20-foot radius. Each check is d20 + ML (maximum +10) against 11 + the source level. +2 to every check per extra PP (maximum 5 extra PP).";
        const string dZh = "中距。选择一个单位或半径20英尺的区域，逐一尝试解除所有符合条件的魔法和灵能效果。每次判定为 d20＋ML（最多＋10），DC 为11＋效果源等级；每额外投入1 PP，每次判定＋2，最多额外投入5 PP。";
#if QQYX_3R_112
        var dispelCounter = CounterspellContent.DispelPsionicsCounterGuid;
        Build(Dispel + ".counter", dispelCounter, "Counterspell", "反制法术", dEn, dZh, dispel, AbilityRange.Medium)
            .SetDescription(CounterspellContent.CounterDescription)
            .SetCanTargetEnemies(true).OnConfigure(bp => bp.m_Parent = Ref(DispelBp))
            .AddComponent(Mark(Dispel)).AddComponent(new QqyxCounterspellOnly()).Configure();
        var dispelModes = new[] { Ref(DispelUnit), Ref(DispelArea), Ref(dispelCounter) };
#else
        var dispelModes = new[] { Ref(DispelUnit), Ref(DispelArea) };
#endif
        Build(Dispel, DispelBp, "Dispel Psionics", "解除灵能", dEn, dZh, dispel, AbilityRange.Medium)
            .AddComponent(new AbilityVariants { m_Variants = dispelModes }).Configure();
        Build(Dispel + ".unit", DispelUnit, "Dispel Psionics: Target", "解除灵能：目标", dEn, dZh, dispel, AbilityRange.Medium)
            .SetCanTargetEnemies(true).SetCanTargetSelf(true).SetCanTargetFriends(true)
            .OnConfigure(bp => bp.m_Parent = Ref(DispelBp))
            .AddComponent(Mark(Dispel)).AddComponent(Action(new PsionL3DispelAction())).Configure();
        Build(Dispel + ".area", DispelArea, "Dispel Psionics: Area", "解除灵能：区域", dEn, dZh, dispel, AbilityRange.Medium)
            .SetCanTargetPoint(true).OnConfigure(bp => bp.m_Parent = Ref(DispelBp))
            .AddComponent(new PsionL3DispelRadius())
            .AddComponent(Mark(Dispel)).AddComponent(Action(new PsionL3DispelAction { Area = true })).Configure();

        Build(Cocoon + ".rescue", RescueCocoon, "Free from Ectoplasmic Cocoon", "解救星质茧中的盟友",
            "Touch an ally to free them from an ectoplasmic cocoon. Standard action.", "接触并解救被星质茧包裹的盟友，消耗标准动作。", cocoon, AbilityRange.Touch)
            .SetType(AbilityType.Special).SetCanTargetFriends(true)
            .AddComponent(new PsionL3CocoonRestriction()).AddComponent(Action(new PsionL3CocoonRelease())).Configure();
        Build(Cocoon + ".dismiss", DismissCocoon, "Dismiss Ectoplasmic Cocoon", "解消星质茧",
            "Dismiss your ectoplasmic cocoon within range. Standard action.", "解消范围内由你创造的星质茧，消耗标准动作。", cocoon, AbilityRange.Medium)
            .SetType(AbilityType.Special).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(new PsionL3CocoonRestriction { Dismiss = true }).AddComponent(Action(new PsionL3CocoonRelease { Dismiss = true })).Configure();
        RescueAccess = Buff(Cocoon + ".rescue", CocoonRescueAccess, "Cocoon Rescue", "解救星质茧", cocoon,
            new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(RescueCocoon) } });
        DismissAccess = Buff(Cocoon + ".dismiss", CocoonDismissAccess, "Dismiss Cocoon", "解消星质茧", cocoon,
            new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(DismissCocoon) } });
        CocoonBuff = Buff(Cocoon, CocoonEffect, "Ectoplasmic Cocoon", "星质茧", cocoon,
            new AddCondition { Condition = UnitCondition.CantMove },
            new AddCondition { Condition = UnitCondition.CanNotAttack },
            new PsionL3CocoonEffect());
        Build(Cocoon, CocoonBp, "Ectoplasmic Cocoon", "星质茧",
            "One Medium or smaller creature within medium range is trapped for 1 round per ML unless it succeeds at a Reflex save. It cannot move or take physical actions and is protected from external damage. Purely mental psionics and teleportation remain possible. Its allies can free it by touch as a standard action, and you can dismiss the cocoon. It cannot be dispelled.",
            "中距。一名中型或更小的生物若反射豁免失败，将被包裹每 ML 1 轮，无法移动或使用物理动作，并免受外部伤害；仍可使用纯精神灵能与传送。其盟友可用标准动作接触解救，你也可主动解消。星质茧无法被驱散。", cocoon, AbilityRange.Medium)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true).SetLocalizedSavingThrow(SavingThrow.ReflexNegates)
            .AddComponent(new PsionL3CocoonRestriction { Apply = true }).AddComponent(Mark(Cocoon)).AddComponent(Action(new PsionL3CocoonApply())).Configure();
        SightBuff = Buff(Sight, SightEffect, "Touchsight", "触感视域", sight, new PsionL3TouchsightMemory());
        Build(Sight + ".dismiss", DismissSight, "Dismiss Touchsight", "解消触感视域",
            "End your touchsight as a standard action.", "以标准动作解消自己的触感视域。", sight, AbilityRange.Personal)
            .SetType(AbilityType.Special).SetCanTargetSelf(true)
            .AddComponent(new PsionL3TouchsightDismissRestriction())
            .AddComponent(Action(new PsionL3TouchsightDismiss())).Configure();
        Build(Sight, SightBp, "Touchsight", "触感视域",
            "For 1 minute per ML, ignore invisibility, darkness and concealment within 60 feet when the line of effect is clear. +10 feet for each 2 extra PP. This only affects the manifester.",
            "持续每 ML 1 分钟。无阻挡的60英尺内，你无视隐形、黑暗和隐蔽；每额外投入2 PP，范围增加10英尺。只影响显能者本人。", sight, AbilityRange.Personal)
            .SetCanTargetSelf(true).AddComponent(Mark(Sight)).AddComponent(Action(new PsionL3TouchsightApply())).Configure();
    }
    private static void Register(string id, Func<int,bool> accepts) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 5, false, true, (int extra, out PsionicEffect result) => {
            result = new PsionicEffect(0, 1, 0, 0, id);
            return accepts(extra);
        }));
    private static AbilityConfigurator Build(string key, string guid, string en, string zh, string enDesc, string zhDesc, Sprite icon, AbilityRange range) =>
        AbilityConfigurator.New("QqyxPsionL3Control." + key, guid)
            .SetDisplayName(PsionClass.L("L3." + key + ".Name", en, zh))
            .SetDescription(key.EndsWith(".dismiss") || key.EndsWith(".rescue")
                ? PsionClass.L("L3." + key + ".Desc", enDesc, zhDesc)
                : PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; });
    private static BlueprintBuff Buff(string key, string guid, string en, string zh, Sprite icon, params BlueprintComponent[] components) {
        var build = BuffConfigurator.New("QqyxPsionL3Control.Buff." + key, guid)
            .SetDisplayName(PsionClass.L("L3.Buff." + key + ".Name", en, zh)).SetIcon(icon)
            .OnConfigure(bp => bp.Stacking = StackingType.Replace);
        foreach (var component in components) build.AddComponent(component);
        return build.Configure();
    }
    private static BlueprintAbilityReference Ref(string guid) => BlueprintTool.GetRef<BlueprintAbilityReference>(guid);
    private static PsionicAbilityComponent Mark(string id) => new() { PowerId = id, SourceId = PsionClass.Source, Dynamic = true };
    private static AbilityEffectRunAction Action(GameAction action) => new() { Actions = new() { Actions = new[] { action } } };
}

public sealed class PsionL3DispelRadius : BlueprintComponent, IAbilityAoERadiusProvider {
    public Feet AoERadius => 20.Feet();
    public TargetType Targets => TargetType.Any;
    public bool WouldTargetUnit(AbilityData ability, Vector3 point, UnitEntityData unit) =>
        unit?.IsInGame == true && !unit.State.IsDead
        && Vector3.Distance(point, unit.Position) <= AoERadius.Meters + (unit.View?.Corpulence ?? 0);
}
public sealed class PsionL3DispelAction : ContextAction {
    public bool Area;
    public override string GetCaption() => "Dispel all eligible effects";
    public override void RunAction() {
        if (Context is not AbilityExecutionContext cast || cast.MaybeCaster is not { } caster
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)) return;
        int bonus = (plan.Cost - plan.Power.BaseCost) * 2;
        int? maxCasterLevel = 10;
#if QQYX_3R_112
        if (plan.Power.Id == PsionL10LegendaryDispel.Id) maxCasterLevel = null; // use the full native ML
#endif
        void RemoveBuffs(UnitEntityData recipient) {
            foreach (var buff in recipient.Buffs.Enumerable
                .Where(b => b.Active && !b.IsNotDispelable && !b.HiddenInInspector && b.Context != null
                    && (b.IsFromSpell || b.Context.SourceAbility?.GetComponent<PsionicAbilityComponent>() != null))
                .OrderBy(b=>!Area && PsionL6Support.IsDispellingBuffer(b)).ThenByDescending(b => b.Context.Params.CasterLevel).ToArray()) {
                if (!buff.Active) continue;
                var rule = cast.TriggerRule(new RuleDispelMagic(caster, recipient, buff, RuleDispelMagic.CheckType.CasterLevel, StatType.Unknown, null)
                    { Bonus = bonus, MaxCasterLevel = maxCasterLevel });
                if (!rule.Success) buff.Blueprint.GetComponent<AddDispelMagicFailedTrigger>()?.OnDispelFailed(cast, buff);
            }
        }
        if (!Area) {
            if (Target.Unit != null) RemoveBuffs(Target.Unit);
            return;
        }
        var point = Target.Point;
        foreach (var unit in GameHelper.GetTargetsAround(point, 20.Feet(), true, false).ToArray())
            RemoveBuffs(unit);
        var areas = new List<AreaEffectEntityData>();
        foreach (var effect in Game.Instance.State.AreaEffects) {
            var bp = effect.Blueprint;
            if (bp.Shape == AreaEffectShape.AllArea || effect.Context?.SourceAbility == null || effect.View == null) continue;
            // WotR creates cylinders with radius Size and walls as oriented Size x 5 ft boxes.
            // Expanding the radial footprint by those actual shapes catches edge overlap.
            var view = effect.View.transform;
            float radius = 20.Feet().Meters;
            var delta = point - view.position;
            bool overlaps = effect.View.Contains(point);
            if (!overlaps && bp.Shape == AreaEffectShape.Cylinder && Mathf.Abs(delta.y) <= 50f)
                overlaps = delta.x * delta.x + delta.z * delta.z <= Mathf.Pow(radius + bp.Size.Meters, 2);
            if (!overlaps && bp.Shape == AreaEffectShape.Wall && Mathf.Abs(delta.y) <= 10.Feet().Meters) {
                delta.y = 0;
                float x = Mathf.Max(0, Mathf.Abs(Vector3.Dot(delta, view.right)) - bp.Size.Meters / 2);
                float z = Mathf.Max(0, Mathf.Abs(Vector3.Dot(delta, view.forward)) - 2.5f.Feet().Meters);
                overlaps = x * x + z * z <= radius * radius;
            }
            if (overlaps) areas.Add(effect);
        }
        foreach (var effect in areas)
            cast.TriggerRule(new RuleDispelMagic(caster, effect.Context.MaybeCaster ?? caster, effect,
                RuleDispelMagic.CheckType.CasterLevel, StatType.Unknown) { Bonus = bonus, MaxCasterLevel = maxCasterLevel });
    }
}

public sealed class PsionL3CocoonRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public bool Apply, Dismiss;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        var unit = target?.Unit;
        if (unit == null || unit.State.IsDead || !unit.IsInGame) return false;
        if (Apply) return (int)unit.Descriptor.State.Size <= (int)Size.Medium;
        var buff = unit.Buffs.GetBuff(PsionL3Control.CocoonBuff);
        return buff != null && (Dismiss ? ReferenceEquals(caster, buff.Context.MaybeCaster) : caster != unit && !caster.IsEnemy(unit));
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Invalid target for Ectoplasmic Cocoon.", "星质茧的目标无效。");
}
public sealed class PsionL3CocoonApply : ContextAction {
    public override string GetCaption() => "Trap one unit after a Reflex save";
    public override void RunAction() {
        var unit = Target.Unit;
        if (unit == null || Context is not AbilityExecutionContext cast || cast.MaybeCaster == null
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)
            || Context.TriggerRule(new RuleSavingThrow(unit, SavingThrowType.Reflex, Context.Params.DC)).IsPassed) return;
        var buff = unit.Buffs.AddBuff(PsionL3Control.CocoonBuff, Context, TimeSpan.FromSeconds(6 * plan.Source.ManifesterLevel));
        if (buff != null) {
            buff.IsNotDispelable = true;
            buff.IsFromSpell = true;
            PsionL3CocoonEffect.GrantActions(unit, cast.MaybeCaster, buff.Context, TimeSpan.FromSeconds(6 * plan.Source.ManifesterLevel));
        }
    }
}
public sealed class PsionL3CocoonRelease : ContextAction {
    public bool Dismiss;
    public override string GetCaption() => "Release the unit from Ectoplasmic Cocoon";
    public override void RunAction() {
        var unit = Target.Unit;
        var caster = Context?.MaybeCaster;
        if (unit == null || caster == null) return;
        var buff = unit.Buffs.GetBuff(PsionL3Control.CocoonBuff);
        if (buff != null && (Dismiss ? caster == buff.Context.MaybeCaster : caster != unit && !caster.IsEnemy(unit))) buff.Remove();
    }
}
public sealed class PsionL3CocoonEffect : UnitBuffComponentDelegate,
    ITargetRulebookHandler<RuleCalculateDamage>, IRulebookHandler<RuleCalculateDamage>, ISubscriber, ITargetRulebookSubscriber, IAbilityExecutionProcessHandler {
    internal static void GrantActions(UnitEntityData victim, UnitEntityData caster, Kingmaker.UnitLogic.Mechanics.MechanicsContext context, TimeSpan duration) {
        if (caster != null) Give(caster, PsionL3Control.DismissAccess, context, duration);
        foreach (var ally in Game.Instance.State.Units)
            if (ally != null && ally != victim && ally.IsInGame && !ally.State.IsDead && !ally.IsEnemy(victim))
                Give(ally, PsionL3Control.RescueAccess, context, duration);
    }
    private static void Give(UnitEntityData unit, BlueprintBuff access, Kingmaker.UnitLogic.Mechanics.MechanicsContext context, TimeSpan duration) {
        var old = unit.Buffs.GetBuff(access);
        if (old != null && old.TimeLeft >= duration) return;
        var accessBuff = unit.Buffs.AddBuff(access, context, duration);
        if (accessBuff != null) accessBuff.IsNotDispelable = true;
    }
    public void OnEventAboutToTrigger(RuleCalculateDamage evt) {
        if (evt.Initiator == Owner) return;
        foreach (var damage in evt.DamageBundle) damage.AddDecline(new DamageDecline(DamageDeclineType.Absolute, Fact));
    }
    public void OnEventDidTrigger(RuleCalculateDamage evt) { }
    private AbilityExecutionContext teleport;
    private Vector3 teleportStart;
    public void HandleExecutionProcessStart(AbilityExecutionContext context) {
        if (context?.MaybeCaster == Owner && PsionL3CocoonControls.IsTeleport(context.Ability?.Blueprint)) {
            teleport = context;
            teleportStart = Owner.Position;
        }
    }
    public void HandleExecutionProcessEnd(AbilityExecutionContext context) {
        if (teleport == null || !ReferenceEquals(context, teleport)) return;
        teleport = null;
        if ((Owner.Position - teleportStart).sqrMagnitude > 0.01f) Buff.Remove();
    }
}

public sealed class PsionL3TouchsightApply : ContextAction {
    public override string GetCaption() => "Gain nearby touchsight";
    public override void RunAction() {
        if (Context is not AbilityExecutionContext cast || cast.MaybeCaster is not { } unit
            || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan)) return;
        var buff = unit.Buffs.AddBuff(PsionL3Control.SightBuff, Context, TimeSpan.FromMinutes(plan.Source.ManifesterLevel));
        if (buff != null) {
            buff.IsFromSpell = true;
            buff.CallComponents<PsionL3TouchsightMemory>(state => state.SetExtra(plan.Cost - plan.Power.BaseCost));
        }
    }
}
public sealed class PsionL3TouchsightData { [JsonProperty] public int Extra; }
public sealed class PsionL3TouchsightMemory : UnitBuffComponentDelegate<PsionL3TouchsightData> {
    internal int Extra => Data.Extra;
    private Feet Radius => (60 + 10 * (Math.Max(0, Data.Extra) / 2)).Feet();
    public override void OnActivate() => Owner.Ensure<UnitPartBlindsense>().Add(Radius);
    public override void OnDeactivate() => Owner.Get<UnitPartBlindsense>()?.Remove(Radius);
    internal void SetExtra(int extra) {
        Owner.Get<UnitPartBlindsense>()?.Remove(Radius);
        Data.Extra = extra;
        Owner.Ensure<UnitPartBlindsense>().Add(Radius);
    }
}
[HarmonyPatch(typeof(UnitPartConcealment), nameof(UnitPartConcealment.Calculate))]
internal static class PsionL3TouchsightConcealment {
    private static bool Prefix(UnitEntityData initiator, UnitEntityData target, ref Concealment __result) {
        if (!CanSense(initiator, target)) return true;
        __result = Concealment.None;
        return false;
    }
    internal static bool CanSense(UnitEntityData initiator, UnitEntityData target) {
        if (initiator?.View == null || target?.View == null || PsionL3Control.SightBuff == null
            || initiator.Buffs.GetBuff(PsionL3Control.SightBuff) is not { IsSuppressed: false } buff) return false;
        int extra = 0;
        buff.CallComponents<PsionL3TouchsightMemory>(state => extra = Math.Max(0, state.Extra));
        return initiator.DistanceTo(target) - initiator.View.Corpulence - target.View.Corpulence
            <= (60 + 10 * (extra / 2)).Feet().Meters && initiator.HasLOS(target);
    }
}


public sealed class PsionL3TouchsightDismissRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) =>
        ability?.Caster?.Unit?.Buffs.GetBuff(PsionL3Control.SightBuff) != null;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No Touchsight to dismiss.", "没有可解消的触感视域。");
}
public sealed class PsionL3TouchsightDismiss : ContextAction {
    public override string GetCaption() => "Dismiss Touchsight";
    public override void RunAction() => Context?.MaybeCaster?.Buffs.GetBuff(PsionL3Control.SightBuff)?.Remove();
}

[HarmonyPatch(typeof(UnitUseAbility), nameof(UnitUseAbility.CanStart), MethodType.Getter)]
internal static class PsionL3CocoonControls {
    internal static bool IsTeleport(BlueprintAbility bp) => bp != null
        && (bp.GetComponent<AbilityCustomDimensionDoor>() != null
            || bp.GetComponent<AbilityCustomDimensionDoorTargets>() != null
            || bp.GetComponent<AbilityCustomDimensionDoorSwap>() != null
            || bp.GetComponent<AbilityCustomTeleportation>() != null);
    private static void Postfix(UnitUseAbility __instance, ref bool __result) {
        if (!__result || PsionL3Control.CocoonBuff == null
            || __instance.Executor?.Buffs.GetBuff(PsionL3Control.CocoonBuff) is not { IsSuppressed: false }) return;
        var bp = __instance.Ability?.Blueprint;
        if (bp == null || IsTeleport(bp) || PsionicAbilityAdapter.Mark(__instance.Ability) != null) return;
        // WotR has no general motor/somatic flag on abilities. Permit recognized mental spells
        // through the psionic marker and native teleport delivery, rather than allowing weapon,
        // potion, item and otherwise unclassified ordinary ability commands through the shell.
        __result = bp.AssetGuid.ToString() == PsionL3Control.DismissCocoon
            || bp.AssetGuid.ToString() == PsionL3Control.DismissSight;
    }
}
