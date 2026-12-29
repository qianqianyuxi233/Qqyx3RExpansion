using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Abilities.Components.TargetCheckers;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using TurnBased.Controllers;
using UnityEngine;

#if QQYX_3R_112
using Qqyx3RExpansion.Polymorph3R;
#endif

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4Utility {
    internal const string Door = "dimension-door-psionic", Anchor = "dimensional-anchor-psionic",
        Dismissal = "dismissal-psionic", Morph = "metamorphosis";
    internal const string DoorBlueprint = "581c3c277df544d8bcada0557a577d1e", AnchorBlueprint = "f08c6193563c4f9793fed2994a59b7f0",
        DismissalBlueprint = "27a860cfe44f4417a332a92a622a8c48", MorphBlueprint = "3603dcc3747d4f17aeba14ea0a9c9289";
    private const string DoorLock = "174abe1ae9ce4ba4a478023d562ceaaf", AnchorBuff = "c099cc44db9a4df18cf471037abba4a3";
    internal const string RevertForm = "2f53c5a1c01047a5a8d93404927cdafd";
    // Keep every stable blueprint loadable while this experimental family is unavailable.
    internal static bool MetamorphosisEnabled => false;
    private const string NativeDoor = "5bdc37e4acfa209408334326076a43bc", NativeAnchorBuff = "e68d6527396a4383b4600f56fe7aa201",
        NativeDismissal = "95f7cdcec94e293489a85afdf5af1fd7", Extraplanar = "136fa0343d5b4b348bdaa05d83408db3",
        AnchorRay = "fe47a7660448bc54289823b07547bbe8", RayWeapon = "f6ef95b1f7bb52b408a5b345a330ffe8";

    private sealed record Form(string En, string Zh, int HD, string NativeBuff, string Buff);
    private static readonly Form[] Forms = {
        new("Wolf", "狼", 2, "470fb1a22e7eb5849999f1101eacc5dc", "339aca681e06480096632e5245e5de5d"),
        new("Leopard", "豹", 3, "8abf1c437ebee8048a4a3335efc27eb3", "d85921cc88c0473cbf4a1456055aca2a"),
        new("Smilodon", "剑齿虎", 14, "49a77c5c5266c42429f7afbb038ada60", "907748deed8d458eaab4dbbf17e3bde2"),
    };

#if QQYX_3R_112
    private static ThreeRFormSpec SharedForm(int index) =>
        index >= 0 && index < ThreeRShapeRuntime.ManifestForms.Length ? ThreeRShapeRuntime.ManifestForms[index] : null;
    internal static int FormCount => ThreeRShapeRuntime.ManifestForms.Length;
    internal static bool FormVisible(UnitEntityData unit,int index) =>
        SharedForm(index) is { } form && ThreeRTransferForms.CanSee(unit,form);
    internal static int FormCap(UnitEntityData unit) => unit==null ? 0 : Math.Min(15,Psiotheurgist.PowerML(unit,Morph));
    internal static bool FormUnlocked(UnitEntityData unit,int index) =>
        SharedForm(index) is { } form && FormVisible(unit,index) && form.HD<=FormCap(unit);
    internal static int FormHitDice(int index) => SharedForm(index)?.HD ?? int.MaxValue;
    internal static string FormOptionText(int index) {
        var form = SharedForm(index);
        if (form == null) return PsionClass.Text("Choose a form", "选择形态");
        return PsionClass.Text(form.En, form.Zh) + $" · {form.HD} HD · {form.Strength}/{form.Dexterity}/{form.Constitution} · "
            + PsionClass.Text("NA ", "天防 ") + form.NaturalArmor + ThreeRTransferForms.MenuSuffix(form);
    }
    private static bool ValidMorph(UnitEntityData caster, UnitEntityData unit, int ml, int menu) =>
        unit == caster && !Mounted(caster)
        && ThreeRShapeRuntime.MayUse(ThreeRShapeTier.Metamorphosis, SharedForm(menu), caster, unit, ml);
    internal static void ApplySharedMorph(AbilityExecutionContext context, UnitEntityData unit, ManifestPlan plan) {
        ThreeRShapeRuntime.Apply(ThreeRShapeTier.Metamorphosis, SharedForm(plan.MenuOption), context, unit,
            TimeSpan.FromMinutes(plan.Source.ManifesterLevel));
    }
#else
    internal static int FormCount => Forms.Length;
    internal static int FormHitDice(int index) => index >= 0 && index < Forms.Length ? Forms[index].HD : int.MaxValue;
    internal static string FormOptionText(int index) => index >= 0 && index < Forms.Length
        ? PsionClass.Text(Forms[index].En, Forms[index].Zh) + $" · {Forms[index].HD} HD"
        : PsionClass.Text("Choose a form", "选择形态");
    private static bool ValidMorph(UnitEntityData caster, UnitEntityData unit, int ml, int menu) =>
        unit == caster && !Mounted(caster) && FormHitDice(menu) <= Math.Min(15, ml);
#endif
    private static T Copy<T>(T original) where T : BlueprintComponent =>
        (T)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(original, null);

    internal static void Configure() {
        var doorIcon = PsionPowers.RequireIcon("icon_dimension_door_psionic.png");
        var anchorIcon = PsionPowers.RequireIcon("icon_dimensional_anchor_psionic.png");
        var dismissIcon = PsionPowers.RequireIcon("icon_dismissal_psionic.png");
        var morphIcon = PsionPowers.RequireIcon("icon_metamorphosis.png");
        foreach (var id in new[] { Door, Anchor, Dismissal, Morph }) {
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, 7, id is Anchor or Dismissal, id is Anchor or Morph,
                (int extra, out PsionicEffect effect) => {
                    effect = new PsionicEffect(0, 1, 0, 0, id);
                    return extra == 0 || id == Door && extra == 6;
                }));
        }

        BuffConfigurator.New("QqyxL4DoorAftereffect", DoorLock)
            .SetDisplayName(PsionClass.L(Door + ".Lock.Name", "Dimension Door: aftereffect", "灵能任意门：余效"))
            .SetDescription(PsionClass.L(Door + ".Lock.Desc", "The manifester cannot act again until the next turn.", "显能者在下一回合前不能再行动。"))
            .SetIcon(doorIcon).OnConfigure(bp => bp.Stacking = StackingType.Replace)
            .AddComponent(new AddCondition { Condition = UnitCondition.CantAct }).Configure();

        var nativeDoor = BlueprintTool.Get<BlueprintAbility>(NativeDoor);
        var nativeDelivery = nativeDoor.GetComponent<AbilityCustomDimensionDoor>();
        var doorDelivery = new PsionL4DoorDelivery {
            PortalFromPrefab = nativeDelivery.PortalFromPrefab, PortalToPrefab = nativeDelivery.PortalToPrefab,
            PortalBone = nativeDelivery.PortalBone, CasterDisappearFx = nativeDelivery.CasterDisappearFx,
            CasterAppearFx = nativeDelivery.CasterAppearFx, SideDisappearFx = nativeDelivery.SideDisappearFx,
            SideAppearFx = nativeDelivery.SideAppearFx, m_CasterDisappearProjectile = nativeDelivery.m_CasterDisappearProjectile,
            m_CasterAppearProjectile = nativeDelivery.m_CasterAppearProjectile,
            m_SideDisappearProjectile = nativeDelivery.m_SideDisappearProjectile,
            m_SideAppearProjectile = nativeDelivery.m_SideAppearProjectile, Radius = 0.Feet(),
        };
        Ability(Door, DoorBlueprint, "Dimension Door, Psionic", "灵能任意门",
                "Teleport to legal ground at long range. Choose solo travel or nearby party members; up to one Medium-equivalent passenger per 3 ML, from within 10 feet. You cannot act again until your next turn. Spending 6 extra PP changes the manifestation to a move action, not the aftereffect.",
                "传送到远距内的合法地面。可选单人或带附近队友；10 英尺内每 3 显能等级最多额外携带一个中型生物当量。显能者下一回合前无法再行动。额外投入 6 PP 改用移动动作，余效不变。",
                AbilityRange.Long, doorIcon)
            .SetCanTargetPoint(true).AddComponent(new LineOfSightIgnorance())
            .AddComponent(doorDelivery)
            .Configure();

        var nativeAnchor = BlueprintTool.Get<BlueprintBuff>(NativeAnchorBuff);
        var nativeForbid = nativeAnchor.GetComponent<ForbidSpecificSpellsCast>();
        var forbid = Copy(nativeForbid);
        forbid.m_Spells = nativeForbid.m_Spells.Concat(new[] {
            BlueprintTool.GetRef<BlueprintAbilityReference>(DoorBlueprint),
            BlueprintTool.GetRef<BlueprintAbilityReference>(PsionL2Utility.SwapBlueprint),
        }).ToArray();
        BuffConfigurator.New("QqyxL4DimensionalAnchorBuff", AnchorBuff)
            .SetDisplayName(PsionClass.L(Anchor + ".Buff.Name", "Dimensional Anchor", "次元锚"))
            .SetDescription(PsionClass.L(Anchor + ".Buff.Desc", "Prevents magical travel such as Dimension Door until this effect ends.", "效果结束前，无法通过任意门等能力传送。"))
            .SetIcon(anchorIcon).OnConfigure(bp => { bp.Stacking = StackingType.Replace; bp.FxOnStart = nativeAnchor.FxOnStart; })
            .AddComponent(forbid).Configure();
        Ability(Anchor, AnchorBlueprint, "Dimensional Anchor, Psionic", "次元锚",
                "Strike a creature with a ranged touch ray. For 1 minute per ML it cannot use teleportation abilities such as Dimension Door or be carried by them. This does not prevent story travel. No saving throw.",
                "以远程接触射线命中生物。每显能等级 1 分钟内，目标无法使用任意门等传送能力，也无法被此类能力带走。剧情转场不受影响。无豁免。",
                AbilityRange.Medium, anchorIcon, true)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .OnConfigure(bp => bp.LocalizedDuration = PsionClass.L(Anchor + ".Duration", "1 minute per ML", "每显能等级 1 分钟"))
            .AddComponent(new AbilityDeliverProjectile {
                m_Projectiles = new[] { BlueprintTool.GetRef<BlueprintProjectileReference>(AnchorRay) },
                m_Weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(RayWeapon),
                Type = AbilityProjectileType.Simple, NeedAttackRoll = true,
            }).Configure();

        var rootDismiss = BlueprintTool.Get<BlueprintAbility>(NativeDismissal);
        Ability(Dismissal, DismissalBlueprint, "Dismissal, Psionic", "驱逐术",
                "One hostile extraplanar creature must succeed at a Will save or be removed from the encounter. The save DC is adjusted by your ML minus its HD. Essential and party characters are excluded.",
                "使一个敌对异界生物进行意志豁免，失败则将其移出遭遇。豁免 DC 加显能等级、减目标生命骰。剧情关键角色及己方队员不能成为目标。",
                AbilityRange.Close, dismissIcon, true)
            .SetCanTargetEnemies(true)
            .OnConfigure(bp => bp.LocalizedSavingThrow = PsionClass.L(Dismissal + ".Save", "Will negates", "意志通过则无效"))
            .AddComponent(Copy(rootDismiss.GetComponent<AbilitySpawnFx>())).Configure();

        AbilityConfigurator.New("QqyxL4MetamorphosisRevert", RevertForm)
            .SetDisplayName(PsionClass.L(Morph + ".Revert.Name", "End Metamorphosis", "结束超态变化"))
            .SetDescription(PsionClass.L(Morph + ".Revert.Desc", "Resume your original shape.", "恢复自己的原本形态。"))
            .SetIcon(morphIcon).SetRange(AbilityRange.Personal).SetType(AbilityType.Special)
            .SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Standard)
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true)
            .AddComponent(Effect(new PsionL4EndForm())).Configure();

        foreach (var form in Forms) {
            var native = BlueprintTool.Get<BlueprintBuff>(form.NativeBuff);
            var key = Morph + "." + form.En;
            var buff = BuffConfigurator.New("QqyxL4Metamorphosis" + form.En, form.Buff)
                .SetDisplayName(PsionClass.L(key + ".Name", "Metamorphosis: " + form.En, "超态变化：" + form.Zh))
                .SetDescription(PsionClass.L(key + ".Desc", "Retain your mind and manifesting while adapting the creature's physical form.",
                    "采用该生物的形态，同时保留精神属性与显能能力。"))
                .SetIcon(morphIcon)
                .OnConfigure(bp => { bp.Stacking = StackingType.Replace; bp.FxOnStart = native.FxOnStart; })
                .AddComponent(new SpellDescriptorComponent { Descriptor = SpellDescriptor.Polymorph })
                .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(RevertForm) } });
            foreach (var component in native.ComponentsArray.Where(c => c is Polymorph || c.GetType().Name is "ReplaceAsksList" or "ReplaceCastSource"))
                buff.AddComponent(Copy(component));
            buff.Configure();
        }
        Ability(Morph, MorphBlueprint, "Metamorphosis", "超态变化",
#if QQYX_3R_112
                "Open the psionics panel and explicitly select any unlocked form before using the ability. Lasts 1 minute per ML. The form cannot exceed your ML or 15 HD. It replaces physical ability scores and grants the selected form's armor, movement and attacks, while keeping your mental scores and manifesting. Taking form restores 1 HP per character HD once. You can end the effect early.",
                "显能前先在灵能面板主动选取任何已解锁形态。持续每 ML 1 分钟。形态 HD 不得超过 ML 或 15 HD。替换肉体属性并获得所选形态的天生防御、移动和攻击；心智属性和显能能力保留。变身时一次性恢复每角色 HD 1 点生命值。可提前解除。",
#else
                "Assume a selected creature shape for 1 minute per ML: wolf (2 HD), leopard (3 HD), or smilodon (14 HD). The shape cannot exceed your ML or 15 HD. Retain mental scores and manifesting; gain the chosen form's physical bonuses and attacks. Your equipment returns when the form ends. On taking form regain as many hit points as a night's natural rest. You may end the form early.",
                "每显能等级持续 1 分钟。可变为狼（2 HD）、豹（3 HD）或剑齿虎（14 HD）；形态生命骰不超过 ML，且最多 15。保留精神属性和显能能力，获得所选形态的肉体加值及攻击。形态解除后恢复原有装备。变形时恢复一次自然过夜休息所得生命。可主动解除。",
#endif
                AbilityRange.Personal, morphIcon)
            .SetCanTargetSelf(true).SetSpellDescriptor(SpellDescriptor.Polymorph)
            .OnConfigure(bp => {
                bp.Hidden = !MetamorphosisEnabled;
                bp.LocalizedDuration = PsionClass.L(Morph + ".Duration", "1 minute per ML", "每显能等级 1 分钟");
            })
            .Configure();
    }

    private static AbilityEffectRunAction Effect(ContextAction action) =>
        new() { Actions = new ActionList { Actions = new GameAction[] { action } } };

    private static AbilityConfigurator Ability(string id, string guid, string en, string zh, string desc, string zhDesc,
        AbilityRange range, Sprite icon, bool pr = false) =>
        AbilityConfigurator.New("QqyxL4." + id, guid)
            .SetDisplayName(PsionClass.L(id + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(id, desc, zhDesc))
            .SetType(AbilityType.SpellLike).SetRange(range).SetActionType(UnitCommand.CommandType.Standard).SetIcon(icon)
            .OnConfigure(bp => {
                bp.SpellResistance = pr;
                bp.m_AutoUseIsForbidden = true;
                if (pr) bp.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = id, Dynamic = true })
            .AddComponent(new PsionL4UtilityRestriction { Power = id })
            .AddComponent(Effect(new PsionL4UtilityAction()));

    internal static bool IsAnchored(UnitEntityData unit) => unit != null && unit.Buffs.Enumerable.Any(b =>
        b.Blueprint.AssetGuid.ToString() is AnchorBuff or NativeAnchorBuff);

    internal static bool ValidatePlan(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) {
        if (plan == null) return false;
        return Validate(plan.Power.Id, caster, target, plan.Source.ManifesterLevel, plan.MenuOption);
    }

    internal static bool Validate(string id, UnitEntityData caster, TargetWrapper target, int ml, int menu) {
        if (caster is not { IsInGame: true } || caster.State.IsDead || target == null || ml < 1) return false;
        var unit = target.Unit;
        return id switch {
            Door => menu is 0 or 1 && ValidDoor(caster, target, ml),
            Anchor => Living(unit) && InRange(caster, unit, 100 + ml * 10),
            Dismissal => DismissalTarget(caster, unit) && InRange(caster, unit, 25 + 5 * (ml / 2)),
            Morph => MetamorphosisEnabled && ValidMorph(caster, unit, ml, menu),
            _ => false,
        };
    }

    private static bool Living(UnitEntityData unit) => unit is { IsInGame: true } && !unit.State.IsDead;
    private static bool Mounted(UnitEntityData unit) => unit.GetSaddledUnit() != null || unit.GetRider() != null;
    private static bool InRange(UnitEntityData caster, UnitEntityData unit, int feet) =>
        caster.DistanceTo(unit) <= feet.Feet().Meters + caster.Corpulence + unit.Corpulence;

    private static bool ValidDoor(UnitEntityData caster, TargetWrapper target, int ml) {
        if (IsAnchored(caster) || caster.View == null || Mounted(caster)) return false;
        var point = target.Point;
        var delta = point - caster.Position;
        delta.y = 0f;
        var range = (400 + ml * 40).Feet().Meters;
        if (float.IsNaN(point.y) || float.IsInfinity(point.y) || !(delta.sqrMagnitude <= range * range)) return false;
        var ground = new TargetWrapper(point);
        return ObstacleAnalyzer.IsPointInsideNavMesh(point) && !FogOfWarController.IsInFogOfWar(point)
            && !AbilityCustomDimensionDoor.CheckTargetIsOnDisabledIsland(ground);
    }

    private static bool DismissalTarget(UnitEntityData caster, UnitEntityData unit) =>
        Living(unit) && unit != caster && caster.IsEnemy(unit) && !unit.IsPlayerFaction && !unit.IsStoryCompanion()
        && !unit.Descriptor.IsEssentialForGame && unit.HasFact(BlueprintTool.Get<BlueprintFeature>(Extraplanar));

    internal static List<UnitEntityData> Passengers(UnitEntityData caster, ManifestPlan plan) {
        var result = new List<UnitEntityData> { caster };
        if (plan.MenuOption != 1) return result;
        int budget = plan.Source.ManifesterLevel / 3;
        var nearby = Enumerable.Range(0, caster.Group.Count).Select(i => caster.Group[i])
            .Where(u => Living(u) && u != caster && u.View != null && u.State.IsConscious
                && caster.IsAlly(u) && !Mounted(u) && !IsAnchored(u) && InRange(caster, u, 10))
            .OrderBy(u => u.DistanceTo(caster)).ThenBy(u => u.UniqueId, StringComparer.Ordinal);
        foreach (var unit in nearby) {
            int cost = 1 << Math.Max(0, (int)unit.State.Size - (int)Size.Medium);
            if (cost > budget) continue;
            result.Add(unit);
            budget -= cost;
            if (budget == 0) break;
        }
        return result;
    }

    internal static bool ApplyUtilityBuff(UnitEntityData target, ManifestPlan plan) {
        if (plan.Power.Id == Anchor) {
            Apply(AnchorBuff, 60 * plan.Source.ManifesterLevel, true);
        } else if (plan.Power.Id == Door) {
            if (target is { IsInCombat: true })
                target.Descriptor.AddBuff(BlueprintTool.Get<BlueprintBuff>(DoorLock), null, TimeSpan.FromSeconds(6));
#if !QQYX_3R_112
        } else if (plan.Power.Id == Morph) {
            RemoveForms(target);
            var buff = Forms[plan.MenuOption].Buff;
            Apply(buff, 60 * plan.Source.ManifesterLevel, true);
            return target.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(buff)) != null;
#endif
        }
        return false;
    }

    internal static void RemoveForms(UnitEntityData unit) {
        if (unit == null) return;
        foreach (var form in Forms)
            unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(form.Buff))?.Remove();
    }

    private static void Apply(string buff, int seconds, bool dispellable) =>
        new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff), IsFromSpell = dispellable,
            UseDurationSeconds = true, DurationSeconds = seconds,
        }.RunAction();

    internal static PsionicCastOptions Choice(UnitEntityData caster, string id) =>
        PsionicHarmonyPatches.TryGetFrozenChoice(caster, id, out var frozen) ? frozen : PsionAugmentMenu.Selection(caster, id);

    [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.ActionType), MethodType.Getter)]
    private static class DoorActionType {
        private static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result) {
            if (PsionicAbilityAdapter.Mark(__instance)?.PowerId != Door || __instance.Caster?.Unit is not { } caster)
                return;
            __result = Choice(caster, Door).Extra == 6 ? UnitCommand.CommandType.Move : UnitCommand.CommandType.Standard;
        }
    }

    [HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange))]
    private static class UtilityRange {
        private static void Postfix(AbilityData abilityData, ref Feet __result) {
            var id = PsionicAbilityAdapter.Mark(abilityData)?.PowerId;
            if (id is not (Door or Anchor or Dismissal) || abilityData.Caster?.Unit is not { } caster) return;
            int ml = PsionicHarmonyPatches.TryGetCommandPlan(abilityData, out var plan)
                ? plan.Source.ManifesterLevel : PsionClass.ManifestingLevel(caster)+PsionM4CastSettings.BonusMl(caster,id)
                    +(abilityData.SourceItem==null ? Psiotheurgist.BonusForPower(caster,id) : 0);
            __result = (id == Door ? 400 + 40 * ml : id == Anchor ? 100 + 10 * ml : 25 + 5 * (ml / 2)).Feet();
        }
    }

    // Scenarios use specially named / restriction-ignoring Door blueprints to stage actors.
    // Leave those scripts alone even when their actors happen to have the combat debuff.
    [ThreadStatic] private static int scriptedDelivery;
    private static bool ScriptedDoor(BlueprintAbility ability) =>
        ability != null && (ability.name.IndexOf("Cutscene", StringComparison.OrdinalIgnoreCase) >= 0
            || ability.GetComponent<DimensionDoorRestrictionIgnorance>() != null);

    private static IEnumerator<AbilityDeliveryTarget> IgnoreCombatAnchors(IEnumerator<AbilityDeliveryTarget> inner) {
        using (inner) {
            while (true) {
                bool advance;
                scriptedDelivery++;
                try { advance = inner.MoveNext(); }
                finally { scriptedDelivery--; }
                if (!advance) yield break;
                yield return inner.Current;
            }
        }
    }

    [HarmonyPatch(typeof(AbilityCustomDimensionDoor), nameof(AbilityCustomDimensionDoor.Deliver),
        new[] { typeof(AbilityExecutionContext), typeof(TargetWrapper) })]
    private static class ScriptedDimensionDoor {
        private static void Postfix(AbilityExecutionContext __0, ref IEnumerator<AbilityDeliveryTarget> __result) {
            if (__result != null && ScriptedDoor(__0?.AbilityBlueprint)) __result = IgnoreCombatAnchors(__result);
        }
    }

    [HarmonyPatch(typeof(AbilityCustomTeleportation), nameof(AbilityCustomTeleportation.Deliver))]
    private static class ScriptedTeleportation {
        private static void Postfix(AbilityExecutionContext __0, ref IEnumerator<AbilityDeliveryTarget> __result) {
            if (__result != null && ScriptedDoor(__0?.AbilityBlueprint)) __result = IgnoreCombatAnchors(__result);
        }
    }

    [HarmonyPatch(typeof(AbilityCustomDimensionDoor), nameof(AbilityCustomDimensionDoor.Deliver),
        new[] { typeof(DimensionDoorSettings), typeof(UnitEntityData), typeof(TargetWrapper), typeof(TimeSpan?) })]
    private static class NativeAnchorGate {
        private static bool Prefix(DimensionDoorSettings __0, UnitEntityData __1, ref IEnumerator<AbilityDeliveryTarget> __result) {
            if (scriptedDelivery > 0 || __1 == null) return true;
            if (IsAnchored(__1) || IsAnchored(__1.GetSaddledUnit()) || IsAnchored(__1.GetRider())) {
                __result = Enumerable.Empty<AbilityDeliveryTarget>().GetEnumerator();
                return false;
            }
            __0.Targets?.RemoveAll(u => u == null || IsAnchored(u) || IsAnchored(u.GetSaddledUnit()) || IsAnchored(u.GetRider()));
            return true;
        }
    }

    [HarmonyPatch(typeof(PsionL2Utility), nameof(PsionL2Utility.ValidateSwap))]
    private static class SwapAnchorGate {
        private static void Postfix(UnitEntityData caster, UnitEntityData first, UnitEntityData second, ref bool __result) {
            if (__result && (IsAnchored(caster) || IsAnchored(first) || IsAnchored(second))) __result = false;
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.Start))]
    private static class DoorNextTurn {
        private static void Prefix(TurnController __instance) {
            RemoveLock(__instance.Rider);
            RemoveLock(__instance.Mount);
        }
        private static void RemoveLock(UnitEntityData unit) => unit?.Buffs.Enumerable.FirstOrDefault(b => b.Blueprint.AssetGuid.ToString() == DoorLock)?.Remove();
    }
}

public sealed class PsionL4UtilityRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public string Power;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) =>
        caster != null && PsionL4Utility.Validate(Power, caster, target, Psiotheurgist.PowerML(caster,Power), PsionL4Utility.Choice(caster, Power).MenuOption);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) => Power switch {
        PsionL4Utility.Door => PsionClass.Text("Choose legal ground without an active anchor; dismount before transport.", "请选择合法地面。若被次元锚锁定或正在骑乘，不能传送。"),
        PsionL4Utility.Dismissal => PsionClass.Text("Choose a nonessential hostile extraplanar creature in range.", "请选择射程内不受剧情保护的敌对异界生物。"),
        PsionL4Utility.Morph => PsionL4Utility.MetamorphosisEnabled ? PsionClass.Text("Choose a form whose hit dice your ML supports; dismount first.", "请选显能等级允许的形态；骑乘时须先下马。")
            : PsionClass.Text("Metamorphosis is temporarily unavailable.", "超态变化暂不可用。"),
        _ => PsionClass.Text("Choose a creature in range.", "请选择射程内的生物。"),
    };
}

public sealed class PsionL4DoorDelivery : AbilityCustomDimensionDoor {
    [ThreadStatic] private static List<UnitEntityData> passengers;

    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper target) {
        var caster = context.MaybeCaster;
        if (caster == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan) || !PsionL4Utility.ValidatePlan(plan, caster, target))
            yield break;
        var group = PsionL4Utility.Passengers(caster, plan);
        using var delivery = base.Deliver(context, new TargetWrapper(target.Point));
        while (true) {
            bool hasNext;
            var previous = passengers;
            passengers = group;
            try { hasNext = delivery.MoveNext(); }
            finally { passengers = previous; }
            if (!hasNext) yield break;
            yield return delivery.Current;
        }
    }

    public override List<UnitEntityData> GetTargets(UnitEntityData caster) => passengers ?? new List<UnitEntityData> { caster };
}

public sealed class PsionL4UtilityAction : ContextAction {
    public override string GetCaption() => "Resolve rank-four psychoportation or metamorphosis";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        var caster = Context?.MaybeCaster;
        if (context == null || caster == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        if (plan.Power.Id == PsionL4Utility.Door) {
            // Native delivery yields a target after teleportation. Range/anchor checks happened before delivery.
            PsionL4Utility.ApplyUtilityBuff(caster, plan);
            return;
        }
        if (!PsionL4Utility.ValidatePlan(plan, caster, Target)
            || plan.Power.Id == PsionL4Utility.Anchor && context.AttackRoll is { IsHit: false }) return;
        var unit = Target.Unit;
#if QQYX_3R_112
        if (plan.Power.Id == PsionL4Utility.Morph) {
            PsionL4Utility.ApplySharedMorph(context, unit, plan);
            return; // Shared runtime heals only once, after a successful transformation.
        }
#endif
        if (plan.Power.Id == PsionL4Utility.Dismissal) {
            int dc = plan.DifficultyClass + plan.Source.ManifesterLevel - unit.Descriptor.Progression.CharacterLevel;
            new ContextActionSavingThrow {
                Type = SavingThrowType.Will, HasCustomDC = true, CustomDC = Math.Max(0, dc),
                Actions = new ActionList { Actions = new GameAction[] { new PsionL4DismissFailedSave() } },
            }.RunAction();
        } else {
#if QQYX_3R_112
            PsionL4Utility.ApplyUtilityBuff(unit, plan);
#else
            if (PsionL4Utility.ApplyUtilityBuff(unit, plan) && unit.Damage > 0)
                Context.TriggerRule(new RuleHealDamage(caster, unit, unit.Descriptor.Progression.CharacterLevel));
#endif
        }
    }
}

public sealed class PsionL4DismissFailedSave : ContextAction {
    public override string GetCaption() => "Remove the dismissed extraplanar creature";
    public override void RunAction() {
        if (Context.SavingThrow is not { IsPassed: false } || Target?.Unit is not { } unit
            || unit.State.IsDead || unit.Descriptor.IsEssentialForGame || unit.IsPlayerFaction) return;
        if (unit.Get<UnitPartSummonedMonster>() != null && unit.Buffs.GetBuff(Game.Instance.BlueprintRoot.SystemMechanics.SummonedUnitBuff) is { } summon)
            summon.Remove();
        else
            new ContextActionKill().RunAction();
    }
}

public sealed class PsionL4EndForm : ContextAction {
    public override string GetCaption() => "End the manifester's current metamorphosis";
    public override void RunAction() {
        var caster = Context?.MaybeCaster;
        // Personal ability: no target-unit lookup is needed. Only the owner who
        // executed this ability can end their form, even if the target wrapper lacks a Unit.
        if (caster == null) return;
        PsionL4Utility.RemoveForms(caster);
#if QQYX_3R_112
        ThreeRShapeRuntime.DismissMetamorphosis(caster);
#endif
    }
}

[HarmonyPatch(typeof(UnitUseAbility), "OnStart")]
internal static class PsionL4EndFormAnimation {
    private static void Prefix(UnitUseAbility __instance) {
        // Stay a standard action, but do not wait for a cast animation on the beast
        // form's view. This is a voluntary cancellation, not a new manifestation.
        if (__instance.Ability?.Blueprint?.AssetGuid.ToString() == PsionL4Utility.RevertForm)
            __instance.ShouldSkipAnimation = true;
    }
}
