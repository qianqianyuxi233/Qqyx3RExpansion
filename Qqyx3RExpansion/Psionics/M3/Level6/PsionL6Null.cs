using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Root;
using Kingmaker.Controllers;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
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
using Kingmaker.View;
using Newtonsoft.Json;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL6Null {
    internal const string Id = "null-psionic-field", Prefix = "fc6ed61147dd4c5489da58c4cb97",
        Bp = Prefix + "0601", Host = Prefix + "0602", AreaId = Prefix + "0603", Member = Prefix + "0604",
        Sentinel = Prefix + "0605", Dismiss = Prefix + "0606", Arcane = Prefix + "0607",
        ArcaneHost = Prefix + "0608", ArcaneDismiss = Prefix + "0609";
    internal static readonly PsionLearning.Power[] Powers = {
#if QQYX_3R_112
        new(Id, Bp, "Null Psionics Field", "反灵能力场", 6, 11, 0, 2),
#endif
    };

    internal static BlueprintBuff HostBuff, ArcaneHostBuff, MemberBuff, SafeSentinel;
    private static BlueprintAbilityAreaEffect field;
    private static readonly List<AreaEffectEntityData> fields = new();
    private static readonly HashSet<UnitEntityData> tracked = new();
    private static int cachedFrame = -1;
    private static bool syncing;
    private static readonly float radiusSquared = 10.Feet().Meters * 10.Feet().Meters;
    internal static void Configure() {
#if QQYX_3R_112
        var icon = PsionL5.Icon(Id);
        var native = BlueprintTool.Get<BlueprintAbilityAreaEffect>("eb638d89e10248fa857fc3a169974308");
        var arcaneIcon = IconLoader.Load("Art2026/antimagic_field.png") ?? PsionPowers.RequireIcon("icon_arcane_antimagic_field.png");
        SafeSentinel = BuffConfigurator.New("QqyxL6Null.Sentinel", Sentinel).Configure();
        // Retain the old marker blueprint only for migration from prior test saves.
        MemberBuff = BuffConfigurator.New("QqyxL6Null.Membership", Member)
            .SetDisplayName(PsionClass.L(Id + ".Member.Name", "Suppressed by Null Field", "受反灵能力场压制"))
            .SetIcon(icon).OnConfigure(b => b.Stacking = StackingType.Stack)
            .AddComponent(new QqyxL6NullMember()).Configure();
        field = AbilityAreaEffectConfigurator.New("QqyxL6Null.Area", AreaId)
            .OnConfigure(bp => {
                bp.Shape = AreaEffectShape.Cylinder;
                bp.Size = 10.Feet();
                bp.Fx = native?.Fx;
                bp.AffectEnemies = true;
                bp.AffectDead = false;
                bp.SpellResistance = false;
            })
            .AddComponent(new QqyxL6NullArea()).Configure();
        HostBuff = BuildHost("QqyxL6Null.Host", Host, Dismiss, Id, "Null Psionics Field", "反灵能力场", icon);
        ArcaneHostBuff = BuildHost("QqyxArcaneAntimagic.Host", ArcaneHost, ArcaneDismiss,
            "arcane-antimagic-field", "Antimagic Field", "反魔场", arcaneIcon);
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 11, false, false,
            (int e, out PsionicEffect effect) => { effect = new PsionicEffect(0,0,0,0,Id); return e == 0; }));
        const string textEn = "A 10-foot field moves with you. Spells and powers are suppressed, not dispelled. Standard enhancement bonuses, elemental weapon enchantments, and magical item activations are suppressed; ordinary equipment still functions. Summoned creatures temporarily disappear.";
        const string textZh = "半径 10 英尺的场域随你移动。场内的法术和异能受到压制，但不会被解除。常见装备魔法增强、武器元素附魔和主动魔法物品在场内失效，装备本身仍然可用。召唤生物在场内暂时消失。";
        PsionL4Attack.Ability(Id, Bp, "Null Psionics Field", "反灵能力场",
            textEn + " Duration: 10 minutes per ML.", textZh + " 持续时间：每 ML 10 分钟。",
            icon, AbilityRange.Personal, false).SetCanTargetSelf(true).AddComponent(PsionL4Attack.Mark(Id))
            .AddComponent(PsionL4Attack.Run(new QqyxL6NullCast())).Configure();

        var arcane = AbilityConfigurator.New("QqyxArcaneAntimagic.Field", Arcane)
            .SetDisplayName(PsionClass.L("arcane-antimagic-field.Name", "Antimagic Field", "反魔场"))
            .SetDescription(PsionClass.L("arcane-antimagic-field.Description",
                textEn + " End the field with Dismiss Antimagic Field (a standard action).",
                textZh + " 可用「解除反魔场」以标准动作提前结束。"))
            .SetIcon(arcaneIcon).SetType(AbilityType.Spell).SetRange(AbilityRange.Personal)
            .SetActionType(UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(true).SetCanTargetFriends(false).SetCanTargetEnemies(false)
            .AddComponent(new SpellComponent { School = SpellSchool.Abjuration })
            .AddComponent(PsionL4Attack.Run(new QqyxL6NullCast { ArcaneSource = true }))
            .AddToSpellList(6, BlueprintTool.GetRef<BlueprintSpellListReference>(SpellListRefs.WizardSpellList.ToString()))
            .OnConfigure(bp => {
                bp.SpellResistance = false;
                bp.AvailableMetamagic = Metamagic.Extend | Metamagic.Quicken;
                bp.LocalizedDuration = PsionClass.L("arcane-antimagic-field.Duration", "10 minutes/level", "10 分钟/等级");
                bp.LocalizedSavingThrow = PsionClass.L("arcane-antimagic-field.Save", "None", "无");
            });
        arcane.Configure();

        PsionL4Attack.Ability(Id + ".dismiss", Dismiss, "Dismiss Null Field", "解除反灵能力场",
            "Dismiss your own null field at no PP cost.", "结束自己维持的反灵能力场，不花 PP。",
            icon, AbilityRange.Personal, false, UnitCommand.CommandType.Free)
            .SetType(AbilityType.Special).SetCanTargetSelf(true).AddComponent(PsionL4Attack.Run(new QqyxL6NullCast { Dismiss = true })).Configure();
        PsionL4Attack.Ability("arcane-antimagic-field.dismiss", ArcaneDismiss, "Dismiss Antimagic Field", "解除反魔场",
            "Dismiss your own antimagic field.", "结束自己维持的反魔场。",
            arcaneIcon, AbilityRange.Personal, false, UnitCommand.CommandType.Standard)
            .SetType(AbilityType.Special).SetCanTargetSelf(true)
            .AddComponent(PsionL4Attack.Run(new QqyxL6NullCast { ArcaneSource = true, Dismiss = true })).Configure();
#endif
    }

    internal static double DurationMinutes(int level, bool extended) => 10d * Math.Max(0, level) * (extended ? 2d : 1d);

    private static BlueprintBuff BuildHost(string bpName, string guid, string dismiss, string key, string en, string zh, Sprite icon) =>
        BuffConfigurator.New(bpName, guid)
            .SetDisplayName(PsionClass.L(key + ".Host.Name", en, zh)).SetIcon(icon)
            .OnConfigure(b => b.Stacking = StackingType.Replace)
            .AddComponent(new AddAreaEffect { m_AreaEffect = BlueprintTool.GetRef<BlueprintAbilityAreaEffectReference>(AreaId) })
            .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(dismiss) } }).Configure();

    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) =>
        plan.Power.Id == Id && caster != null && target?.Unit == caster && !Inside(caster);

    internal static bool Magical(BlueprintAbility ability) =>
        ability != null && (ability.Type is AbilityType.Spell or AbilityType.SpellLike or AbilityType.Supernatural ||
            ability.GetComponent<PsionicAbilityComponent>() != null);
    private static bool Magical(AbilityData ability) =>
        Magical(ability?.Blueprint) || (ability?.SourceItem is ItemEntityUsable item &&
        item.Blueprint.Type is UsableItemType.Scroll or UsableItemType.Wand or UsableItemType.Potion);
    private static bool Magical(MechanicsContext context) =>
        Magical(context?.SourceAbilityContext?.Ability) || Magical(context?.SourceAbility);

    private static bool FieldAbility(BlueprintAbility ability) {
        var id = ability?.AssetGuid.ToString();
        return id == Bp || id == Arcane || id == Dismiss || id == ArcaneDismiss;
    }

    private static bool Protected(BlueprintBuff buff) => buff != null && (
        buff == HostBuff || buff == ArcaneHostBuff || buff == MemberBuff || buff == SafeSentinel ||
        buff == PsionL3TimeHop.Absence || buff == BlueprintRoot.Instance?.SystemMechanics?.SummonedUnitBuff);
    private static bool Magical(Buff buff) => buff != null && !Protected(buff.Blueprint) &&
        (buff.IsFromSpell || Magical(buff.Context));

    private static void EnsureFields(bool force = false) {
        if (field == null || Game.Instance?.State == null || Game.Instance.IsLoadingSave) {
            if (fields.Count != 0) fields.Clear();
            cachedFrame = -1;
            return;
        }
        int now = Time.frameCount;
        if (!force && cachedFrame == now) return;
        cachedFrame = now;
        fields.Clear();
        foreach (var area in Game.Instance.State.AreaEffects)
            if (area.Blueprint == field && !area.IsEnded && area.View != null && area.IsInGame &&
                area.Context?.MaybeCaster is { } caster && caster.IsInGame && !caster.Suppressed &&
                !caster.Destroyed && !caster.State.IsDead)
                fields.Add(area);
    }

    private static bool Covers(AreaEffectEntityData a, Vector3 pt) {
        // The view's position can trail its owner by one controller tick.
        var caster = a.Context?.MaybeCaster;
        if (caster == null || caster.Suppressed || caster.Destroyed || caster.State.IsDead || !caster.IsInGame)
            return false;
        var center = caster.Position;
        var delta = pt - center;
        if (Mathf.Abs(delta.y) > 1.25f) return false;
        delta.y = 0;
        if (delta.sqrMagnitude > radiusSquared) return false;
        return delta.sqrMagnitude < .0001f || ClearAntimagicLine(center,pt);
    }

    internal static bool ClearAntimagicLine(Vector3 origin,Vector3 point) =>
        !LineOfSightGeometry.Instance.HasObstacle(origin + Vector3.up * .3f,point + Vector3.up * .3f,0);

    private static bool HasCoverageSources => fields.Count != 0
#if QQYX_3R_112
        || Polymorph3R.ThreeRTransferForms.HasCones
#endif
        ;
    private static bool InAntimagicCone(Vector3 point,UnitEntityData excludeOwner=null) {
#if QQYX_3R_112
        return Polymorph3R.ThreeRTransferForms.CoveredByCone(point,excludeOwner);
#else
        return false;
#endif
    }
    internal static bool Inside(Vector3 point) {
        if (field == null) return false;
        EnsureFields();
        foreach (var area in fields) if (!area.IsEnded && Covers(area, point)) return true;
        return InAntimagicCone(point);
    }
    internal static bool Inside(UnitEntityData unit) {
        // CharacterStats runs before UnitDescriptor has assigned State, even on the
        // main menu. Treat partial/preview units as outside without reading position.
        if (field == null || unit?.Descriptor?.State is not { IsDead: false } ||
            !unit.IsInGame || unit.Destroyed) return false;
        EnsureFields();
        var pt=unit.Position;
        foreach(var area in fields)
            if(!area.IsEnded && !PsionL6Temporal.BlocksEnemyEffect(area.Context?.MaybeCaster,unit) &&
                Covers(area,pt))return true;
        return InAntimagicCone(pt,unit);
    }
    private static bool Inside(TargetWrapper target) =>
        target != null && (target.Unit != null ? Inside(target.Unit) : Inside(target.Point));

    internal static void Track(UnitEntityData unit) { if (unit != null) tracked.Add(unit); }

    // Spell casts and projectile delivery use exact geometry. Only sustained
    // effects which remove/rebuild facts are latched across a transient exit.
    internal static bool SustainedCoverage(UnitEntityData unit) {
        if (unit?.Descriptor?.State is not { IsDead: false } || !unit.IsInGame || unit.Destroyed) return false;
        EnsureFields();
        return HasCoverageSources && (unit.Get<QqyxL6NullPresence>()?.Covered == true || Inside(unit));
    }

    internal static bool ArcaneOpeningOvercomes(int casterLevel, int roll, int resistance) =>
        casterLevel + roll >= resistance;

    internal static void CheckOpeningSummonResistance(Buff host, UnitEntityData caster, MechanicsContext cast, int casterLevel) {
        EnsureFields(true);
        // The native attached-area controller clones the host buff's context. This
        // exact parent check keeps an overlapping field from inheriting our roll.
        var created = fields.FirstOrDefault(a => a.Context?.MaybeCaster == caster &&
            ReferenceEquals(a.Context.ParentContext, host.Context));
        if (created == null || string.IsNullOrEmpty(created.UniqueId)) return;

        var existing = Game.Instance.State.Units.Where(u => u != null && !u.Suppressed &&
            QqyxL6NullPhase.HasLiveSummonLifetime(u) && Covers(created, u.Position)).ToArray();
        foreach (var unit in existing) {
            int resistance = unit.Get<UnitPartSpellResistance>()?.GetValue(cast) ?? 0;
            if (resistance <= 0) continue;
            int roll = cast.TriggerRule(new RuleRollD20(caster)).Result;
            bool overcome = ArcaneOpeningOvercomes(casterLevel, roll, resistance);
            Main.Log?.Log($"[Antimagic] existing summon {unit.CharacterName}: {roll}+{casterLevel} vs SR {resistance}; {(overcome ? "suppressed" : "resisted")}");
            if (overcome) continue;
            unit.Ensure<QqyxL6NullPhase>().ExemptOpening(created.UniqueId);
            Track(unit);
        }
    }

    private static bool PhaseInCoveringField(UnitEntityData unit, QqyxL6NullPhase phase, bool inField) {
        if (!phase.HasOpeningExemptions) return inField;
        phase.PruneOpeningExemptions(id => inField && fields.Any(a =>
            a.UniqueId == id && !a.IsEnded && Covers(a, unit.Position)));
        return inField && (InAntimagicCone(unit.Position,unit) ||
            fields.Any(a => !a.IsEnded && !PsionL6Temporal.BlocksEnemyEffect(a.Context?.MaybeCaster,unit) &&
                Covers(a, unit.Position) && !phase.HasOpeningExemption(a.UniqueId)));
    }
    internal static void Resynchronize(bool force = false) {
        if (syncing || field == null || Game.Instance?.State == null || Game.Instance.IsLoadingSave) return;
        syncing = true;
        try {
            EnsureFields(force);
            if (HasCoverageSources) {
                foreach (var unit in Game.Instance.State.Units) {
                    if (!Inside(unit)) continue;
                    if (unit.Suppressed && unit.Get<QqyxL6NullPhase>()?.Active != true) continue;
                    tracked.Add(unit);
                }
            }
            if (tracked.Count == 0) return;
            foreach (var unit in tracked.ToArray()) {
                if (unit.IsDisposed || unit.Destroyed || !unit.IsInState) {
                    tracked.Remove(unit);
                    continue;
                }
                bool observed = Inside(unit);
                var presence = unit.Get<QqyxL6NullPresence>();
                bool inField = observed;
                if (observed || presence != null) {
                    presence ??= unit.Ensure<QqyxL6NullPresence>();
                    bool immediateExit = !HasCoverageSources || !unit.IsInGame ||
                        unit?.Descriptor?.State is not { IsDead: false };
                    inField = presence.ObserveCoverage(observed, immediateExit, Time.unscaledTime);
                }

                var phase = unit.Get<QqyxL6NullPhase>();
                bool liveSummon = inField && QqyxL6NullPhase.HasLiveSummonLifetime(unit);
                if (phase != null || liveSummon) {
                    phase ??= unit.Ensure<QqyxL6NullPhase>();
                    phase.UpdatePhase(PhaseInCoveringField(unit, phase, liveSummon));
                }

                if (!inField && unit.Get<QqyxL6NullPhase>()?.Active != true)
                    tracked.Remove(unit);
            }
        } finally { syncing = false; }
    }

    private static bool OwnsHiddenSummon(UnitEntityData unit) =>
        unit?.Suppressed == true && unit.Get<QqyxL6NullPhase>()?.Active == true;

    // An antimagic phase hides but must not detach the summoned unit's native view.
    // The area-part optimizer otherwise converts a suppressed unit to a dummy view
    // or clears its suppression, even while an A* callback still references it.
    [HarmonyPatch(typeof(SuppressEntitiesController), "UpdateEntity")]
    private static class PreservePhasedSummonView {
        private static bool Prefix(EntityDataBase entity) => !OwnsHiddenSummon(entity as UnitEntityData);
    }

    [HarmonyPatch(typeof(UnitEntityData), nameof(UnitEntityData.UpdateHasDummyView))]
    private static class PreservePhasedSummonFromDummySwap {
        private static bool Prefix(UnitEntityData __instance) => !OwnsHiddenSummon(__instance);
    }

    // A delayed path request can still reach a retired view during an actual area
    // unload or native view swap. There is no movement indicator to update then.
    [HarmonyPatch(typeof(UnitEntityView), "OnMovementStarted")]
    private static class IgnoreDetachedMovementView {
        private static bool Prefix(UnitEntityView __instance) => __instance && __instance.EntityData != null;
    }

    [HarmonyPatch(typeof(AreaEffectsController), nameof(AreaEffectsController.Tick))]
    private static class AreaTick {
        private static void Postfix() => Resynchronize();
    }

    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.IsAvailableForCast), MethodType.Getter)]
    private static class CastingAvailable {
        private static void Postfix(AbilityData __instance, ref bool __result) {
            if (__result && field != null && Magical(__instance) && Inside(__instance.Caster?.Unit)) __result = false;
        }
    }
    [HarmonyPatch(typeof(UnitUseAbility), "OnStart")]
    private static class CastingStart {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(UnitUseAbility __instance) {
            if (field == null || __instance.Cutscene || !Magical(__instance.Ability) || !Inside(__instance.Executor)) return true;
            __instance.Interrupt();
            return false;
        }
    }
    [HarmonyPatch(typeof(RuleCastSpell), nameof(RuleCastSpell.OnTrigger))]
    private static class CastingDelivery {
        private static void Prefix(RuleCastSpell __instance) {
            if (field != null && !__instance.IsCutscene && Magical(__instance.Spell) && Inside(__instance.Initiator))
                __instance.ForceFail = true;
        }
    }

    // This overload receives the actual centre, before selecting any recipient in the
    // area. The lower-level effect guard filters covered units of an outside-centred spell.
    [HarmonyPatch(typeof(AbilityExecutionProcess), "ApplyEffect", typeof(AbilityExecutionContext),
        typeof(TargetWrapper), typeof(AbilityApplyEffect), typeof(AbilitySelectTarget), typeof(bool))]
    private static class DeliveryOrigin {
        private static bool Prefix(AbilityExecutionContext context, TargetWrapper deliveryTarget) =>
            field == null || !Magical(context?.Ability) || FieldAbility(context.AbilityBlueprint) || !Inside(deliveryTarget);
    }
    [HarmonyPatch(typeof(AbilityExecutionProcess), "DoApplyEffect")]
    private static class DeliveryRecipient {
        private static bool Prefix(AbilityExecutionContext context, TargetWrapper target) =>
            field == null || !Magical(context?.Ability) || FieldAbility(context.AbilityBlueprint) || !Inside(target);
    }

    [HarmonyPatch(typeof(ContextActionDealDamage), nameof(ContextActionDealDamage.RunAction))]
    private static class StandardDamageAction {
        private static bool Prefix() {
            if (field == null) return true;
            var scope = ContextData<MechanicsContext.Data>.Current;
            return !Magical(scope?.Context) || !Inside(scope.CurrentTarget);
        }
    }
    [HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
    private static class BlockPeriodicMagic {
        private static bool Prefix(RuleDealDamage __instance) {
            if (field == null || !(Magical(__instance.SourceAbility) || Magical(__instance.Reason?.Context)) ||
                !Inside(__instance.Target)) return true;
            __instance.ResultList = new();
            return false;
        }
    }
    [HarmonyPatch(typeof(RuleCanApplyBuff), nameof(RuleCanApplyBuff.OnTrigger))]
    private static class IncomingPersistent {
        private static void Postfix(RuleCanApplyBuff __instance) {
            if (field != null && !Protected(__instance.Blueprint) && Magical(__instance.Context)
                && SustainedCoverage(__instance.Initiator))
                __instance.CanApply = false;
        }
    }

    // Base-game persistent spell areas run an ActionList per unit in enter/move/round.
    // Leave the exit cleanup list alone and never clear the area's native unit tracking.
    [HarmonyPatch(typeof(ActionList), nameof(ActionList.Run))]
    private static class AreaAction {
        private static bool Prefix(ActionList __instance) {
            if (field == null) return true;
            var area = ContextData<AreaEffectContextData>.Current?.Entity;
            if (area == null || area.Blueprint == field || !Magical(area.Context)) return true;
            var target = ContextData<MechanicsContext.Data>.Current?.CurrentTarget;
            if (!Inside(target) && !Inside(area.Position)) return true;
            return !area.Blueprint.GetComponents<AbilityAreaEffectRunAction>().Any(a =>
                ReferenceEquals(__instance, a.UnitEnter) || ReferenceEquals(__instance, a.UnitMove) ||
                ReferenceEquals(__instance, a.Round));
        }
    }

    [HarmonyPatch(typeof(UnitPartBuffSuppress), nameof(UnitPartBuffSuppress.IsSuppressed))]
    private static class SuppressExisting {
        private static void Postfix(Buff buff, ref bool __result) {
            if (!__result && field != null && Magical(buff) && buff.Owner.Unit.Get<QqyxL6NullPresence>()?.Covered == true)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(WeaponEnhancementBonus), nameof(WeaponEnhancementBonus.OnEventAboutToTrigger))]
    private static class WeaponPlus {
        private static bool Prefix(RuleCalculateWeaponStats evt) => !Inside(evt.Weapon?.Wielder?.Unit);
    }
    [HarmonyPatch(typeof(WeaponEnergyDamageDice), nameof(WeaponEnergyDamageDice.OnEventAboutToTrigger))]
    private static class WeaponElement {
        private static bool Prefix(RuleCalculateWeaponStats evt) => !Inside(evt.Weapon?.Wielder?.Unit);
    }
    [HarmonyPatch]
    private static class WeaponPlusQueries {
        private static System.Reflection.MethodBase TargetMethod() => AccessTools.DeclaredMethod(
            typeof(GameHelper), nameof(GameHelper.GetItemEnhancementBonus), new[] { typeof(ItemEntityWeapon) });
        private static bool Prefix(ItemEntityWeapon weapon, ref int __result) =>
            ReadEnhancement(weapon, ref __result);
    }
    [HarmonyPatch]
    private static class ArmorPlusQueries {
        private static System.Reflection.MethodBase TargetMethod() => AccessTools.DeclaredMethod(
            typeof(GameHelper), nameof(GameHelper.GetItemEnhancementBonus), new[] { typeof(ItemEntity) });
        private static bool Prefix(ItemEntity item, ref int __result) => ReadEnhancement(item, ref __result);
    }
    private static bool ReadEnhancement(ItemEntity item, ref int result) {
        if (!Inside(item?.Wielder?.Unit)) return true;
        result = 0;
        return false;
    }
}

public sealed class QqyxL6NullCast : ContextAction {
    public bool Dismiss;
    public bool ArcaneSource;
    public override string GetCaption() => Dismiss ? "Dismiss your field" : "Create a moving field";
    public override void RunAction() {
        var ctx = Context?.SourceAbilityContext;
        var caster = ctx?.MaybeCaster;
        var host = ArcaneSource ? PsionL6Null.ArcaneHostBuff : PsionL6Null.HostBuff;
        if (caster == null || host == null) return;
        if (Dismiss) {
            caster.Buffs.GetBuff(host)?.Remove();
            PsionL6Null.Resynchronize(true);
            return;
        }

        int level;
        if (ArcaneSource) level = ctx.Params.CasterLevel;
        else {
            if (!PsionicHarmonyPatches.TryGetPlan(ctx, out var plan) || plan.Power.Id != PsionL6Null.Id) return;
            level = plan.Source.ManifesterLevel;
        }
        if (level < 1) return;
        var duration = PsionL6Null.DurationMinutes(level, ArcaneSource && ctx.HasMetamagic(Metamagic.Extend));
        var buff = caster.Descriptor.AddBuff(host, Context, TimeSpan.FromMinutes(duration));
        if (buff != null) {
            buff.IsNotDispelable = true;
            if (ArcaneSource) {
                buff.IsFromSpell = true;
                PsionL6Null.CheckOpeningSummonResistance(buff, caster, ctx, level);
            }
            Main.Log?.Log($"[Antimagic] {(ArcaneSource ? "arcane CL" : "psionic ML")} {level}; {duration} minutes");
        }
        PsionL6Null.Resynchronize(true);
    }
}

public sealed class QqyxL6NullPresence : UnitPart {
    [JsonProperty] private HashSet<string> sources = new(); // Read prior preview saves.
    [JsonProperty] private bool covered;
    [JsonIgnore] private bool needsRefresh;
    [JsonIgnore] private float outsideSince = -1f;
    private const float ExitDwellSeconds = .45f;
    internal bool Covered => covered || sources.Count != 0;
    public override void OnPostLoad() {
        needsRefresh = true;
        outsideSince = -1f;
        PsionL6Null.Track(Owner);
    }

    internal static bool StableCoverage(bool covered, bool observed, bool immediateExit, float now, ref float outsideSince) {
        if (observed || !covered || immediateExit) {
            outsideSince = -1f;
            return observed;
        }
        if (outsideSince < 0f || now < outsideSince) outsideSince = now;
        return now - outsideSince < ExitDwellSeconds;
    }

    internal bool ObserveCoverage(bool observed, bool immediateExit, float now) {
        bool previous = Covered;
        SetCovered(StableCoverage(previous, observed, immediateExit || needsRefresh, now, ref outsideSince));
        if (previous != Covered)
            Main.Log?.Log($"[Antimagic] coverage {(Covered ? "entered" : "exited")}: {Owner.CharacterName}");
        return Covered;
    }

    internal void SetCovered(bool desired) {
        bool legacy = sources.Count != 0;
        if (covered == desired && !needsRefresh && !legacy) return;
        needsRefresh = false;
        covered = desired;
        // Discard preview memberships: Area + position, not an old context or timer,
        // now decide whether the unit is covered.
        if (legacy) {
            sources.Clear();
            var buffs = Owner.Buffs.Enumerable.Where(b => b.Blueprint == PsionL6Null.MemberBuff).ToArray();
            foreach (var marker in buffs) marker.Remove();
        }
        var native = Owner.Get<UnitPartBuffSuppress>();
        // This private sentinel belongs only to our two fields. Normalize its count
        // when loading or transitioning, without disturbing other suppression sources.
        native?.m_Buffs.RemoveAll(PsionL6Null.SafeSentinel);
        if (Covered) {
            native ??= Owner.Ensure<UnitPartBuffSuppress>();
            native.PrepareForSuppression(PsionL6Null.SafeSentinel);
        }
        native?.ApplyChanges();
        Owner.Body?.Armor?.MaybeArmor?.RecalculateStats();
        Owner.Body?.PrimaryHand?.MaybeShield?.ArmorComponent?.RecalculateStats();
        Owner.Body?.SecondaryHand?.MaybeShield?.ArmorComponent?.RecalculateStats();
    }
}
public sealed class QqyxL6NullMember : UnitBuffComponentDelegate {
    public override void OnActivate() => PsionL6Null.Track(Owner);
    public override void OnDeactivate() => PsionL6Null.Track(Owner);
}

public sealed class QqyxL6NullArea : AbilityAreaEffectLogic { }

public sealed class QqyxL6NullPhase : UnitPart {
    [JsonProperty] private bool active;
    [JsonProperty] private HashSet<string> openingExemptions = new();
    internal bool Active => active;
    internal bool HasOpeningExemptions => openingExemptions.Count != 0;
    internal void ExemptOpening(string fieldId) => openingExemptions.Add(fieldId);
    internal bool HasOpeningExemption(string fieldId) => openingExemptions.Contains(fieldId);
    internal void PruneOpeningExemptions(Predicate<string> stillCovered) =>
        openingExemptions.RemoveWhere(id => !stillCovered(id));

    internal static bool HasLiveSummonLifetime(UnitEntityData unit) =>
        unit is { IsInGame: true, IsDisposed: false, Destroyed: false, DestroyMark: false } &&
        !unit.State.IsDead && unit.Get<UnitPartSummonedMonster>()?.Summoner != null &&
        unit.Buffs.GetBuff(BlueprintRoot.Instance.SystemMechanics.SummonedUnitBuff)?.TimeLeft > TimeSpan.Zero;
    public override void OnPostLoad() => PsionL6Null.Track(Owner);

    internal void UpdatePhase(bool inField) {
        if (Owner == null || Owner.IsDisposed || Owner.Destroyed || Owner.DestroyMark || Owner.State.IsDead) return;
        if (PsionL3TimeHop.Away(Owner)) {
            // The Time Hop remains the suppression owner until its scheduled return.
            if (!inField) active = false;
            return;
        }
        var lifetime = Owner.Buffs.GetBuff(BlueprintRoot.Instance.SystemMechanics.SummonedUnitBuff);
        if (lifetime != null && lifetime.TimeLeft <= TimeSpan.Zero) {
            // Use vanilla expiry, not an artificial kill/dismiss operation.
            if (active) lifetime.Remove();
            active = false;
            return;
        }
        if (inField) {
            if (!active) {
                if (Owner.Suppressed || lifetime == null) return;
                active = true;
                Owner.Commands.InterruptAll(true);
                Owner.View?.AgentASP?.Stop();
            }
            // Suppressed is not serialized. Reassert an owned hide after loading.
            if (!Owner.Suppressed) Owner.Suppressed = true;
        } else if (active) {
            active = false;
            if (lifetime != null && !Owner.State.IsDead) Owner.Suppressed = false;
        }
    }
}
