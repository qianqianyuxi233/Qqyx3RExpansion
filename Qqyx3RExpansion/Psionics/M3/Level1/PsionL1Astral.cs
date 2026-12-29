using Kingmaker.AI.Blueprints;
using Kingmaker.AI.Blueprints.Considerations;
using Kingmaker.RuleSystem.Rules.Damage;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.Configurators.Items.Weapons;
using Kingmaker.UnitLogic.Mechanics.Actions;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Localization;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Creation mechanics use a dedicated construct fact and native summon lifetime.</summary>
internal static class PsionL1Astral {
    internal const string Id = "astral-construct", Blueprint = "85f3d50267884ab9ac1da0ac3690dad9";
    internal const string DismissBlueprint = "b3ff75a0452e48f39dbd7e2a1a591134";
    private const string DismissId = "dismiss-astral-construct";
    private const string Marker = "149770571540486ba384b6071cedcf43";
    private const string ConstructType = "fd389783027d63343b4a5634bd81645f";
    private const string ConstructClass = "fd66bdea5c33e5f458e929022322e6bf";
    private const string SmallModel = "a940662426e68524680bc06e1794fa8d";
    private const string MediumModel = "11d8e4b048acc0e4c8e42e76b8ab869d";
    private const string StoneGolemPortrait = "2a1e6b8c31e245f7899825149ce4d113";
    private const string IronGolemPortrait = "7e857957320643acb335df05c2c75692";
    private const string SmallSlamBase = "f217709b11a0f8b439e5d658842e587c";
    private const string MediumSlamBase = "bbdf5d550dc406640a77c5d2a05244ca";
    private const string SmallSlam = "d9c69a664a5d4cc79985e6b64de28f5f";
    private const string MediumSlam = "da21cb7536db4b49949b6480f9176861";
    private sealed record ConstructStats(string Guid, int HitDice, Size Size, int Hp,
        int Str, int Dex, int Speed, int NaturalAC, int BAB, int Attack, int SaveBase,
        int DR, int DiceCount, DiceType Dice, int SizePenalty, int BaseAttacks);
    private static readonly ConstructStats[] Tiers = {
        new("6dbf2860f24d46498944f0539ad6376b", 1, Size.Small, 15, 15, 15, 30, 5, 2, 3, 0, 0, 1, DiceType.D4, 0, 1),
        new("9568966050ca46b385f71dedbe972ccc", 2, Size.Medium, 31, 17, 15, 40, 6, 3, 4, 0, 0, 1, DiceType.D6, 0, 1),
        new("afbd2f37d4074c34b23974464dca2914", 3, Size.Medium, 36, 21, 15, 40, 8, 4, 7, 1, 0, 1, DiceType.D6, 0, 1),
        new(AssetId("Unit.4"), 5, Size.Medium, 47, 25, 15, 40, 10, 5, 10, 1, 0, 1, DiceType.D6, 0, 1),
        new(AssetId("Unit.5"), 7, Size.Large, 68, 29, 13, 40, 13, 7, 13, 2, 5, 1, DiceType.D8, 1, 2),
        new(AssetId("Unit.6"), 10, Size.Large, 85, 33, 13, 40, 15, 9, 17, 3, 10, 1, DiceType.D8, 1, 2),
        new(AssetId("Unit.7"), 13, Size.Large, 101, 35, 13, 40, 17, 11, 20, 4, 10, 1, DiceType.D8, 1, 2),
        new(AssetId("Unit.8"), 16, Size.Large, 118, 39, 13, 40, 19, 14, 25, 5, 15, 1, DiceType.D8, 1, 2),
        new(AssetId("Unit.9"), 19, Size.Huge, 144, 43, 11, 50, 25, 16, 28, 6, 15, 2, DiceType.D6, 2, 2),
    };
    private static readonly string[] Models = {
        SmallModel, MediumModel, "6345d091fc79e0840b14b908a4e65d4d", "3e447739c6b1e2d41b301ee477e41ba7"
    };
    private static readonly string[] LegacyFeatures = {
        "ec438901d3c548e08d708509aaf51218", "548ce9007b774507bc66cb52b16fe651", "641d7db357da465282d41881d844d144",
    };
    private static readonly Dictionary<string, bool> Weapons = new(StringComparer.Ordinal);
    private static readonly Dictionary<int, BlueprintFeature> DrFeatures = new();
    private static string AssetId(string key) {
        using var hash = System.Security.Cryptography.MD5.Create();
        return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes("Qqyx.Astral.v2." + key))).Replace("-", "").ToLowerInvariant();
    }
    private static string FeatureGuid(int index, int tier) => index < 3
        ? LegacyFeatures[index] : AssetId("Feature." + PsionAstralMenu.Entries[index].Id + (PsionAstralMenu.Entries[index].Id is "sr" or "smite" ? "." + tier : ""));
    private static string UnitGuid(int tier, bool extra, bool claw) =>
        !extra && !claw ? Tiers[tier - 1].Guid : AssetId($"Unit.{tier}.{extra}.{claw}");
    private static string WeaponGuid(int tier, bool claw) => (tier, claw) switch {
        (1, false) => SmallSlam, (2, false) or (3, false) or (4, false) => MediumSlam,
        (5, false) or (6, false) or (7, false) or (8, false) => AssetId("Large.Slam"),
        (7, true) or (8, true) => AssetId("Large.Claw"),
        _ => AssetId(claw ? "Huge.Claw" : "Huge.Slam"),
    };
    internal static bool IsAstralConstruct(UnitEntityData unit) => mark != null && unit != null && unit.HasFact(mark);
    internal static bool IsConstructWeapon(BlueprintItemWeapon weapon, bool clawOnly = false) =>
        weapon != null && Weapons.TryGetValue(weapon.AssetGuid.ToString(), out var d) && (!clawOnly || d);

    private static BlueprintFeature DR(int value) {
        if (value == 0) return null;
        if (DrFeatures.TryGetValue(value, out var found)) return found;
        var feature = FeatureConfigurator.New("QqyxAstralDR" + value, AssetId("DR." + value))
            .SetDisplayName(PsionClass.L("Astral.DR." + value, $"DR {value}/magic", $"伤害减免 {value}／魔法"))
            .AddComponent(new AddDamageResistancePhysical { Value = value, BypassedByMagic = true, MinEnhancementBonus = 1 })
            .Configure();
        DrFeatures[value] = feature;
        return feature;
    }
    private sealed record Placement(Vector3 Point);
    private static readonly ConditionalWeakTable<AbilityExecutionContext, Placement> Placements = new();
    private static readonly ConditionalWeakTable<AbilityExecutionContext, object> Spawned = new();
    private static BlueprintFeature mark;
    private static bool ready;

    internal static int ExtraCap => PsionAstralMenu.MaximumExtra;
    internal static Feet CloseRange(int ml) => (25 + 5 * (ml / 2)).Feet();
    internal static int Tier(int cost) => PsionAstralMenu.Tier(cost);

    internal static void Configure() {
        if (ready) return;
        var icon = PsionPowers.RequireIcon("icon_astral_construct.png");
        PsionAstralPlayerControl.Configure(icon);
        mark = FeatureConfigurator.New("QqyxAstralConstructMarker", Marker)
            .SetDisplayName(PsionClass.L("Astral.Marker.Name", "Astral Construct", "星质构装体"))
            .SetDescription(PsionClass.L("Astral.Marker.Desc", "A temporary, created construct.", "暂时存在的星质构装体。"))
            .AddComponent(new AddCondition { Condition = UnitCondition.Unlootable })
            .AddComponent(new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(PsionAstralPlayerControl.Charge) } })
            .Configure();
        var configured = new HashSet<string>(StringComparer.Ordinal);
        for (int tier = 1; tier <= Tiers.Length; tier++) {
            var t = Tiers[tier - 1];
            for (int index = 0; index < PsionAstralMenu.Entries.Length; index++) {
                var entry = PsionAstralMenu.Entries[index];
                if (entry.Weight > PsionAstralMenu.Top(tier)) continue;
                string guid = FeatureGuid(index, tier);
                if (!configured.Add(guid)) continue;
                var feature = FeatureConfigurator.New("QqyxAstralOption." + entry.Id + "." + tier, guid)
                    .SetDisplayName(PsionClass.L("Astral.V2." + entry.Id, entry.English, entry.Chinese));
                var parts = entry.Detail.Split(new[] { " / " }, StringSplitOptions.None);
                feature.SetDescription(PsionClass.L("Astral.V2." + entry.Id + ".Description", parts[0], parts[parts.Length - 1]));
                var mechanics = PsionAstralTraits.Passive(entry.Id, t.HitDice, t.DR)
                    ?? PsionAstralCombatTraits.Build(entry.Id, t.HitDice);
                if ((mechanics?.Length ?? 0) == 0 && entry.Id is not ("slam" or "extra-attack" or "improved-critical" or "improved-dr" or "extreme-dr"))
                    throw new InvalidOperationException("Unimplemented astral construct selection: " + entry.Id);
                foreach (var c in mechanics ?? Array.Empty<BlueprintComponent>()) feature.AddComponent(c);
                if (entry.Id == "smite") feature.AddComponent(new AddFacts {
                    m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(PsionAstralPlayerControl.Smite) },
                });
                feature.Configure();
            }
            if (t.DR > 0) DR(t.DR);
            if (tier >= 4) DR(t.DR + 3);
            if (tier >= 7) DR(t.DR + 6);
            if (tier == 9) DR(t.DR + 9);
        }
        ConfigureCharge();
        for (int tier = 1; tier <= Tiers.Length; tier++) {
            foreach (bool claw in tier >= 7 ? new[] { false, true } : new[] { false }) {
                string weapon = WeaponGuid(tier, claw);
                if (!Weapons.ContainsKey(weapon)) ConfigureWeapon(tier, claw);
                ConfigureUnit(tier, false, claw);
                if (tier >= 4) ConfigureUnit(tier, true, claw);
            }
        }

        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 1, false, false,
            (int extra, out PsionicEffect effect) => {
                int tier = Tier(extra + 1);
                effect = new PsionicEffect(0, 1, 0, 0, Id);
                return tier > 0;
            }));
        AbilityConfigurator.New("QqyxPsionAstralConstruct", Blueprint)
            .SetDisplayName(PsionClass.L("Astral.Name", "Astral Construct", "星质构装体"))
            .SetDescription(PsionLearning.Description(Id,
                "As a full-round action, create one allied construct on open ground for 1 round per ML. Spend 1/3/5/7/9/11/13/15/17 PP for tiers I–IX. Choose a complete Menu A/B/C loadout in the ledger; each higher choice can be exchanged for two of the next lower menu. Party-created constructs are directly controlled until they expire or are dismissed.",
                "以整轮动作在空地创造一只友方构装体，每 ML 持续 1 轮。投入 1／3／5／7／9／11／13／15／17 PP 创造 I–IX 级。在典籍中配满 A／B／C 选单；每一项高阶能力可换成两项下阶能力。队伍创造的构装体可由玩家直接操控；到期后消散，施者也可提前解消。"))
            .SetIcon(icon).SetType(AbilityType.SpellLike).SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetPoint(true)
            .OnConfigure(bp => { bp.SetIsFullRoundAction(true); bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; })
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new PsionAstralPointRestriction())
            .AddComponent(Run(new PsionAstralSpawnAction())).Configure();
        AbilityConfigurator.New("QqyxPsionDismissAstralConstruct", DismissBlueprint)
            .SetDisplayName(PsionClass.L("Astral.Dismiss.Name", "Dismiss Astral Construct", "解消星质构装体"))
            .SetDescription(PsionLearning.Description(DismissId,
                "Dismiss one active construct that you created. Standard action; 0 PP.",
                "解消自己创造且仍存在的一只构装体。标准动作，0 PP。"))
            .SetIcon(icon).SetType(AbilityType.Special).SetRange(AbilityRange.Close)
            .SetActionType(UnitCommand.CommandType.Standard).SetCanTargetFriends(true)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; })
            .AddComponent(new PsionAstralDismissRestriction())
            .AddComponent(Run(new PsionAstralDismissAction())).Configure();
        ready = true;
    }

    private static AbilityEffectRunAction Run(GameAction action) => new() {
        Actions = new ActionList { Actions = new[] { action } },
    };

    private static void ConfigureWeapon(int tier, bool claw) {
        var t = Tiers[tier - 1];
        string guid = WeaponGuid(tier, claw);
        string template = claw ? "13a4ac62fe603fc4c99f9ed5e5d0b9d6" : tier == 1 ? SmallSlamBase : MediumSlamBase;
        string key = "QqyxAstralNatural." + guid;
        var vanilla = BlueprintTool.Get<BlueprintItemWeapon>(template);
        var typeGuid = AssetId("WeaponType." + guid);
        WeaponTypeConfigurator.New("QqyxAstralWeaponType." + guid, typeGuid)
            .CopyFrom(vanilla.Type.AssetGuid.ToString(), c => false)
            .SetAttackRange((tier == 9 ? 15 : tier >= 5 ? 10 : 5).Feet()).Configure();
        ItemWeaponConfigurator.New(key, guid)
            .CopyFrom(BlueprintTool.GetRef<BlueprintItemWeaponReference>(template), c => false)
            .SetDisplayNameText(claw ? PsionClass.L("Astral.Claw.Name", "Claw", "爪抓")
                                     : PsionClass.L("Astral.Slam.Name", "Slam", "挥击"))
            .OnConfigure(bp => {
                bp.m_Type = BlueprintTool.GetRef<BlueprintWeaponTypeReference>(typeGuid);
                bp.m_Size = t.Size;
                bp.m_OverrideDamageDice = true;
                bp.m_DamageDice = new DiceFormula(t.DiceCount, t.Dice);
                bp.m_Enchantments = Array.Empty<BlueprintWeaponEnchantmentReference>();
                bp.m_AlwaysPrimary = true;
            }).Configure();
        Weapons.Add(guid, claw);
    }


    private static BlueprintAiActionReference pounceCharge;
    private static readonly Dictionary<BlueprintGuid, BlueprintBrainReference> Brains = new();

    private static void ConfigureCharge() {
        var gate = BlueprintTool.Create<FactConsideration>("QqyxAstralPounceCondition", AssetId("Ai.PounceCondition"));
        gate.BaseScoreModifier = 1f;
        gate.HasFactScore = 1f;
        gate.NoFactScore = 0f;
        gate.m_Fact = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(FeatureGuid(PsionAstralMenu.Index("pounce"), 4)) };
        gate.OnEnable();
        var stock = BlueprintTool.Get<BlueprintAiCastSpell>("05003725a881c10419530387b6de5c9a");
        var action = BlueprintTool.Create<BlueprintAiCastSpell>("QqyxAstralPounceCharge", AssetId("Ai.PounceCharge"));
        action.m_Ability = stock.m_Ability;
        action.m_TargetConsiderations = stock.m_TargetConsiderations;
        action.m_ActorConsiderations = stock.m_ActorConsiderations.Concat(new[] {
            BlueprintTool.GetRef<ConsiderationReference>(gate.AssetGuid.ToString())
        }).ToArray();
        action.MinDifficulty = stock.MinDifficulty;
        action.BaseScore = stock.BaseScore;
        action.m_ForceTargetEnemy = true;
        action.OnEnable();
        pounceCharge = BlueprintTool.GetRef<BlueprintAiActionReference>(action.AssetGuid.ToString());
    }
    private static BlueprintBrainReference AstralBrain(BlueprintBrainReference source) {
        var original = source.Get();
        if (Brains.TryGetValue(original.AssetGuid, out var existing)) return existing;
        var key = AssetId("Brain." + original.AssetGuid);
        var brain = BlueprintTool.Create<BlueprintBrain>("QqyxAstralBrain." + original.AssetGuid, key);
        brain.m_Actions = original.m_Actions.Concat(new[] {
            BlueprintTool.GetRef<BlueprintAiActionReference>("4f9cd89dbe6ee6f41b7db1320efe032c"),
            pounceCharge,
        }).GroupBy(action => action.Guid).Select(list => list.First()).ToArray();
        brain.OnEnable();
        var result = BlueprintTool.GetRef<BlueprintBrainReference>(key);
        Brains.Add(original.AssetGuid, result);
        return result;
    }

    private static void ConfigureUnit(int tier, bool extra, bool claw) {
        var t = Tiers[tier - 1];
        var art = BlueprintTool.Get<BlueprintUnit>(Models[tier == 1 ? 0 : tier <= 4 ? 1 : tier <= 8 ? 2 : 3]);
        var unit = BlueprintTool.Create<BlueprintUnit>("QqyxAstralConstruct." + tier + "." + extra + "." + claw,
            UnitGuid(tier, extra, claw));
        var name = ScriptableObject.CreateInstance<SharedStringAsset>();
        name.String = PsionClass.L("Astral.UnitV2." + tier,
            "Astral Construct " + tier, "星质构装体 " + tier + " 级");
        unit.LocalizedName = name;
        unit.Prefab = art.Prefab;
        unit.Visual = art.Visual;
        unit.Gender = art.Gender;
        // PortraitSafe dereferences the reference before taking its placeholder fallback.
        unit.PortraitSafe = BlueprintTool.GetRef<BlueprintPortraitReference>(
            tier >= 5 ? IronGolemPortrait : StoneGolemPortrait).Get()
            ?? Kingmaker.Blueprints.Root.BlueprintRoot.Instance.UIRoot.MalePlaceholderPortrait;
        unit.m_Type = art.m_Type;
        unit.Faction = art.Faction;
        unit.FactionOverrides = new FactionOverrides();
        unit.m_Brain = AstralBrain(art.m_Brain);
        unit.Size = t.Size;
        unit.Strength = t.Str;
        unit.Dexterity = t.Dex;
        unit.Constitution = 0;
        unit.Intelligence = 0;
        unit.Wisdom = 11;
        unit.Charisma = 10;
        unit.Speed = t.Speed.Feet();
        unit.MaxHP = t.Hp;
        unit.Skills = new BlueprintUnit.UnitSkills();
        unit.Body.DisableHands = true;
        unit.Body.m_EmptyHandWeapon = art.Body.m_EmptyHandWeapon;
        var weapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(WeaponGuid(tier, claw));
        unit.Body.m_AdditionalLimbs = Enumerable.Repeat(weapon, t.BaseAttacks + (extra ? 1 : 0)).ToArray();
        unit.m_StartingInventory = Array.Empty<BlueprintItemReference>();
        unit.m_AdditionalTemplates = Array.Empty<BlueprintUnitTemplateReference>();
        unit.m_AddFacts = new[] {
            BlueprintTool.GetRef<BlueprintUnitFactReference>(ConstructType),
            BlueprintTool.GetRef<BlueprintUnitFactReference>(Marker),
        };
        int sizeModifier = tier == 1 ? 1 : -t.SizePenalty;
        int attackOffset = t.Attack - t.BAB - (t.Str - 10) / 2 - sizeModifier;
        // MainUnitFact saves runtime components by their source names, not by type.
        // Assign distinct, stable names before the first summon initializes its facts.
        unit.ComponentsArray = new BlueprintComponent[] {
            new AddClassLevels { name = "QqyxAstralHitDice", CharacterClass = BlueprintTool.Get<BlueprintCharacterClass>(ConstructClass), Levels = t.HitDice },
            new AddStatBonus { name = "QqyxAstralNaturalArmor", Stat = StatType.AC, Descriptor = ModifierDescriptor.NaturalArmor, Value = t.NaturalAC },
            new AddStatBonus { name = "QqyxAstralAttackOffset", Stat = StatType.AdditionalAttackBonus, Descriptor = ModifierDescriptor.UntypedStackable, Value = attackOffset },
        };
        unit.OnEnable();
    }

    internal static void TuneNaturalWeapon(RuleCalculateWeaponStats rule) {
        if (!IsAstralConstruct(rule.Initiator) || !IsConstructWeapon(rule.Weapon?.Blueprint)) return;
        bool claws = IsConstructWeapon(rule.Weapon.Blueprint, true);
        int count = rule.Initiator.Body.AdditionalLimbs.Count(slot => IsConstructWeapon(slot?.MaybeWeapon?.Blueprint));
        rule.OverrideDamageBonusStatMultiplier(count > 1 ? 1f : 1.5f);
        if (!claws && HasTrait(rule.Initiator, "slam")) rule.IncreaseWeaponSize(1);
    }
    internal static bool HasTrait(UnitEntityData unit, string id) {
        int i = PsionAstralMenu.Index(id);
        return i >= 0 && IsAstralConstruct(unit)
            && unit.HasFact(BlueprintTool.Get<BlueprintFeature>(FeatureGuid(i, 1)));
    }

    internal static bool ValidMenu(UnitEntityData caster, ManifestPlan plan) => plan != null
        && (!PsionAstralMenu.Swift(plan.MenuOption) || PsionAstralArchetype.CanCastSwift(caster))
        && PsionAstralMenu.Accepts(Tier(plan.Cost),plan.MenuOption,PsionAstralArchetype.BoostRank(caster));

    internal static bool ValidTarget(ManifestPlan plan, TargetWrapper target, UnitEntityData caster) =>
        plan != null && plan.Source.ManifesterLevel >= plan.Cost && ValidMenu(caster,plan)
        && TryPlacement(caster, target, plan.Source.ManifesterLevel, Tier(plan.Cost), out _);

    internal static bool CapturePlacement(AbilityExecutionContext execution, ManifestPlan plan, TargetWrapper target, UnitEntityData caster) {
        if (execution == null || plan == null || plan.Source.ManifesterLevel < plan.Cost
            || !ValidMenu(caster,plan)
            || !TryPlacement(caster, target, plan.Source.ManifesterLevel, Tier(plan.Cost), out var point)) return false;
        Placements.Remove(execution);
        Placements.Add(execution, new Placement(point));
        return true;
    }

    internal static bool TryPlacement(UnitEntityData caster, TargetWrapper target, int ml, int tier, out Vector3 point, bool checkOccupation = true) {
        point = default;
        if (target == null || target.IsUnit || caster?.View == null || tier < 1 || tier > Tiers.Length
            || Game.Instance?.CurrentlyLoadedArea == null || ml <= 0) return false;
        Vector3 requested = target.Point;
        if (!Finite(requested)) return false;
        var nearest = ObstacleAnalyzer.GetNearestNode(requested);
        if (nearest.node == null || !nearest.node.Walkable) return false;
        if (Flat(requested - nearest.position).sqrMagnitude > 0.0001f || Mathf.Abs(requested.y - nearest.position.y) > .75f)
            return false;
        point = nearest.position;

        // In addition to native ability tests, require the same open, walkable side of a
        // wall at the projected point. Do not silently walk the cast or relax it across a wall.
        var casterNode = ObstacleAnalyzer.GetNearestNode(caster.Position);
        if (casterNode.node == null || !casterNode.node.Walkable) return false;
        Vector3 start = casterNode.position;
        float range = CloseRange(ml).Meters;
        if (Flat(point - caster.Position).sqrMagnitude > range * range
            || Flat(ObstacleAnalyzer.TraceAlongNavmesh(start, point) - point).sqrMagnitude > 0.01f)
            return false;
        if (!checkOccupation) return true;
        // No auto-slide around occupied spots. A free adjacent point must be picked explicitly.
        float radius = Math.Max(.3f, GetUnit(tier).Prefab.Load(false, false)?.Corpulence ?? .5f);
        Vector3 localPoint = point;
        foreach (var direction in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right }) {
            var edge = localPoint + direction * radius;
            if (Flat(ObstacleAnalyzer.TraceAlongNavmesh(localPoint, edge) - edge).sqrMagnitude > 0.01f) return false;
        }
        return !Game.Instance.State.Units.Any(unit => unit != null && unit.IsInGame && !unit.Destroyed
            && !unit.DestroyMark && !unit.State.IsDead && unit.View != null
            && Mathf.Abs(unit.Position.y - localPoint.y) < 1.5f
            && Flat(unit.Position - localPoint).sqrMagnitude < Square(radius + unit.Corpulence));
    }

    private static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
        || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);
    private static float Square(float f) => f * f;
    private static BlueprintUnit GetUnit(int tier, bool extra = false, bool claw = false) => BlueprintTool.Get<BlueprintUnit>(UnitGuid(tier, extra, claw));

    internal static bool Owned(UnitEntityData caster, UnitEntityData unit) => caster != null && unit != null
        && unit.IsInGame && !unit.Destroyed && !unit.DestroyMark && !unit.State.IsDead && mark != null
        && unit.HasFact(mark) && ReferenceEquals(unit.Get<UnitPartSummonedMonster>()?.Summoner, caster)
        && unit.Buffs.GetBuff(Game.Instance.BlueprintRoot.SystemMechanics.SummonedUnitBuff) != null;

    internal static void Dismiss(UnitEntityData caster, UnitEntityData unit) {
        if (Owned(caster, unit)) unit.Buffs.GetBuff(Game.Instance.BlueprintRoot.SystemMechanics.SummonedUnitBuff)?.Remove();
    }

    internal static void Spawn(MechanicsContext context) {
        var execution = context?.SourceAbilityContext;
        if (execution == null || !PsionicHarmonyPatches.TryGetPlan(execution, out var plan) || plan.Power.Id != Id
            || Spawned.TryGetValue(execution, out _)) return;
        Spawned.Add(execution, new object());
        var caster = context.MaybeCaster;
        int tier = Tier(plan.Cost);
        if (caster == null || tier <= 0 || !ValidMenu(caster,plan)
            || !Placements.TryGetValue(execution, out var placement)) {
            Main.Log?.Error("[Psionics] Astral Construct: no captured legal placement.");
            return;
        }
        Placements.Remove(execution);
        // Calling RuleSummonUnit directly rather than ContextActionSpawnMonster avoids
        // the generic summon-count hook. Native lifetime, ownership and AI still apply.
        var picks = PsionAstralMenu.Choices(plan.MenuOption);
        bool Has(string id) => PsionAstralMenu.Has(picks, id);
        var t = Tiers[tier - 1];
        var rule = new RuleSummonUnit(caster, GetUnit(tier, Has("extra-attack"), Has("rend")),
            placement.Point, new Rounds(plan.Source.ManifesterLevel * (plan.Extended ? 2 : 1)), tier) { Context = context };
        foreach (int i in picks) rule.AddFact(BlueprintTool.Get<BlueprintFeature>(FeatureGuid(i, tier)));
        int dr = t.DR + (Has("improved-dr") ? 3 : 0) + (Has("extreme-dr") ? 6 : 0);
        if (dr > 0) rule.AddFact(DR(dr));
        try {
            var unit = context.TriggerRule(rule).SummonedUnit;
            if (unit == null) {
                Main.Log?.Error("[Psionics] Astral Construct: native summon returned no unit.");
                return;
            }
            // Grant actual native HD first; only normalize the fresh unit, not other summons.
            int hp = t.Hp + (Has("hide") ? 5 : 0) + (Has("improved-hide") ? 15 : 0) + (Has("extra-hide") ? 30 : 0);
            Tune(unit.Stats.HitPoints, hp);
            Tune(unit.Stats.BaseAttackBonus, t.BAB);
            Tune(unit.Stats.SaveFortitude, t.SaveBase);
            Tune(unit.Stats.SaveReflex, t.SaveBase + (t.Dex - 10) / 2);
            Tune(unit.Stats.SaveWill, t.SaveBase);
            if (PsionicsEngine.DiagnosticsEnabled)
                Main.Log?.Log($"[Psionics] Astral Construct tier={tier}, menu={plan.MenuOption}, PP={plan.Cost}, ML={plan.Source.ManifesterLevel}, HP={unit.Stats.HitPoints.ModifiedValue}, AC={unit.Stats.AC.ModifiedValue}, HD={unit.Progression.CharacterLevel}");
        } catch (Exception ex) {
            rule.SummonedUnit?.MarkForDestroy();
            Main.Log?.Error("[Psionics] Astral Construct: generation failed: " + ex);
        }
    }

    private static void Tune(ModifiableValue value, int target) => value.BaseValue += target - value.ModifiedValue;
}

public sealed class PsionAstralPointRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) {
        int ml = Psiotheurgist.PowerML(caster, PsionL1Astral.Id);
        // Radius uses the frozen tier at actual queue validation; the stock
        // CanTarget also runs later and must not consult mutable UI selections.
        return PsionL1Astral.TryPlacement(caster, target, ml, 1, out _, checkOccupation: false);
    }

    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose an empty, walkable point within close range and line of effect.", "请选择近距内、效果线可达的空地。");
}

public sealed class PsionAstralDismissRestriction : BlueprintComponent, IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper target) => PsionL1Astral.Owned(caster, target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, TargetWrapper target) =>
        PsionClass.Text("Choose one active astral construct that you created.", "请选择一只由你创造且仍存在的星质构装体。");
}

public sealed class PsionAstralSpawnAction : ContextAction {
    public override string GetCaption() => "Create one astral construct from the committed psionic plan";
    public override void RunAction() => PsionL1Astral.Spawn(Context);
}
public sealed class PsionAstralDismissAction : ContextAction {
    public override string GetCaption() => "Dismiss the caster's targeted astral construct";
    public override void RunAction() => PsionL1Astral.Dismiss(Context?.MaybeCaster, Target?.Unit);
}

[HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange))]
internal static class PsionAstralNativeRange {
    private static void Postfix(BlueprintAbility __instance, AbilityData abilityData, ref Feet __result) {
        string id = __instance.AssetGuid.ToString();
        if (id != PsionL1Astral.DismissBlueprint) return;
        var caster = abilityData?.Caster?.Unit;
        if (caster != null) __result = PsionL1Astral.CloseRange(PsionClass.ManifestingLevel(caster));
    }
}

// This is creation, not magical summoning. Keep stock summon lifetime, while skipping
// vanilla duration and stat bonuses triggered generically by RuleSummonUnit.
[HarmonyPatch(typeof(OnSpawnBuff), nameof(OnSpawnBuff.OnEventDidTrigger))]
internal static class PsionAstralSkipStockSummonBuff {
    private static bool Prefix(RuleSummonUnit evt) =>
        evt?.Context?.SourceAbility?.AssetGuid.ToString() != PsionL1Astral.Blueprint;
}
[HarmonyPatch(typeof(AddClassLevelToSummonDuration), nameof(AddClassLevelToSummonDuration.OnEventAboutToTrigger))]
internal static class PsionAstralSkipStockSummonDuration {
    private static bool Prefix(RuleSummonUnit evt) =>
        evt?.Context?.SourceAbility?.AssetGuid.ToString() != PsionL1Astral.Blueprint;
}

[HarmonyPatch(typeof(RuleCalculateWeaponStats), nameof(RuleCalculateWeaponStats.OnTrigger))]
internal static class PsionAstralNaturalWeaponTuning {
    private static void Prefix(RuleCalculateWeaponStats __instance) => PsionL1Astral.TuneNaturalWeapon(__instance);
}
[HarmonyPatch(typeof(RuleCalculateWeaponStats), "get_CriticalRange")]
internal static class PsionAstralImprovedCritical {
    private static void Postfix(RuleCalculateWeaponStats __instance, ref int __result) {
        var weapon = __instance.Weapon?.Blueprint;
        if (!__instance.DoubleCriticalEdge && PsionL1Astral.IsConstructWeapon(weapon)
            && PsionL1Astral.HasTrait(__instance.Initiator, "improved-critical"))
            __result += 20 - weapon.CriticalRollEdge + 1;
    }
}


[HarmonyPatch(typeof(RuleDealDamage), nameof(RuleDealDamage.OnTrigger))]
internal static class PsionAstralDestroyedAtZero {
    private static void Postfix(RuleDealDamage __instance) {
        var unit = __instance.Target;
        if (!__instance.IsFake && PsionL1Astral.IsAstralConstruct(unit) && !unit.State.IsDead && unit.HPLeft <= 0) {
            // Same native life-state route as KillUnit, without replacing the real damage log.
            unit.State.ForceKill = true;
            unit.Wake(1f, false);
        }
    }
}

