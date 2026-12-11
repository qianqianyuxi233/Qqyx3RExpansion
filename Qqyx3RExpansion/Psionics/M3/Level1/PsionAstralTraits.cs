using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionAstralTraits {
    private const string CleaveFeat = "d809b6c4ff2aaff4fa70d712a70f7d7b";
    private const string MobilityFeat = "2a6091b97ad940943b46262600eaeaeb";
    private const string PowerAttackFeat = "9972f33f977fc724c838e59641b2fca5";
    private const string OutflankFeat = "422dab7309e1ad343935f33a4d6e9f11";
    private const string GhostWingsBuff = "bd6980649fd60fa4085c34aa74ac47f2";

    internal static BlueprintComponent[] Passive(string id, int hd, int baseDr) => id switch {
        "hide" => HitPoints(5),
        "speed" => Stat(StatType.Speed, 10, ModifierDescriptor.UntypedStackable),
        "cleave" => Feat(CleaveFeat),
        "deflection" => Deflection(1),
        "fly" => GroundProjectedWings(),
        "mobility" => Feat(MobilityFeat),
        "power-attack" => Feat(PowerAttackFeat),
        "resist-fire" => Resistance(DamageEnergyType.Fire),
        "resist-cold" => Resistance(DamageEnergyType.Cold),
        "resist-acid" => Resistance(DamageEnergyType.Acid),
        "resist-electricity" => Resistance(DamageEnergyType.Electricity),
        "resist-sonic" => Resistance(DamageEnergyType.Sonic),
        "heal" => new BlueprintComponent[] { new QqyxAstralPositiveFastHealing() },
        "heavy-deflection" => Deflection(4),
        "improved-hide" => HitPoints(15),
        "outflank" => Feat(OutflankFeat),
        "muscle" => Stat(StatType.Strength, 4, ModifierDescriptor.UntypedStackable),
        "blindsight" => new BlueprintComponent[] { new Blindsense { Range = 60.Feet(), Blindsight = true } },
        "extra-hide" => HitPoints(30),
        "extreme-deflection" => Deflection(8),
        "invisibility" => new BlueprintComponent[] { new QqyxAstralIntrinsicInvisibility(),
            new AddCondition { Condition = UnitCondition.Invisible },
            new AddCondition { Condition = UnitCondition.GreaterInvisibility } },
        "sr" => new BlueprintComponent[] { new AddSpellResistance { Value = Simple(10 + hd) } },
        // Physical mitigation stacks by rule with the chassis's own DR, and is built by the
        // construct factory as one native resistance value. The factory also upgrades slam.
        "slam" or "improved-dr" or "extreme-dr" => Array.Empty<BlueprintComponent>(),
        _ => null,
    };

    private static ContextValue Simple(int value) => new() { ValueType = ContextValueType.Simple, Value = value };
    private static BlueprintComponent[] HitPoints(int amount) =>
        Stat(StatType.HitPoints, amount, ModifierDescriptor.UntypedStackable);
    private static BlueprintComponent[] Deflection(int amount) =>
        Stat(StatType.AC, amount, ModifierDescriptor.Deflection);
    private static BlueprintComponent[] Stat(StatType stat, int amount, ModifierDescriptor descriptor) =>
        new BlueprintComponent[] { new AddStatBonus { Stat = stat, Value = amount, Descriptor = descriptor } };

    private static BlueprintComponent[] Feat(string guid) => new BlueprintComponent[] {
        new AddFacts { m_Facts = new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(guid) } },
    };
    private static BlueprintComponent[] Resistance(DamageEnergyType element) => new BlueprintComponent[] {
        new AddDamageResistanceEnergy { Type = element, Value = Simple(5) },
    };

    private static BlueprintComponent[] GroundProjectedWings() {
        var native = BlueprintTool.Get<BlueprintBuff>(GhostWingsBuff).GetComponent<AddEquipmentEntity>();
        if (native == null) throw new InvalidOperationException("Native spectral wings attachment was not found.");
        return new BlueprintComponent[] {
            // Mirror the game's supported wing traversal without inheriting unrelated stock
            // melee dodge or ground-spell immunities. Ground speed and grid pathing are unchanged.
            new AddEquipmentEntity { EquipmentEntity = native.EquipmentEntity },
            new QqyxAstralWingsFallback(),
            new AddConditionImmunity { Condition = UnitCondition.DifficultTerrain },
        };
    }
}

public sealed class QqyxAstralPositiveFastHealing : UnitFactComponentDelegate, ITickEachRound {
    public void OnNewRound() {
        if (Owner.HPLeft > 0 && !Owner.State.IsDead && Owner.Damage > 0)
            GameHelper.HealDamage(Owner, Owner, 2, Fact);
    }
}

public sealed class QqyxAstralIntrinsicInvisibility : UnitFactComponentDelegate {
    // The permanent fact supplies both native invisibility conditions. Unlike a spell
    // buff it cannot be dispelled or removed by performing an offensive action.
    public override void OnTurnOn() => Owner.Stealth.BecameInvisibleThisFrame = true;
}


/// <summary>Monsters such as earth elementals may have no humanoid CharacterAvatar.
/// In that case attach simple spectral wing meshes to their view instead.</summary>
public sealed class QqyxAstralWingsFallback : UnitFactComponentDelegate, IUnitViewAttachedHandler {
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData, QqyxAstralWingVisual> Active = new();

    public override void OnTurnOn() => Attach();
    public void HandleUnitViewAttached() => Attach();
    public override void OnTurnOff() => Detach();

    private void Detach() {
        if (!Active.TryGetValue(Owner, out var visual)) return;
        Active.Remove(Owner);
        if (visual != null) UnityEngine.Object.Destroy(visual.gameObject);
    }

    private void Attach() {
        var view = Owner.View;
        if (view == null || view.CharacterAvatar != null) {
            Detach();
            return;
        }
        if (Active.TryGetValue(Owner, out var current) && current != null && current.transform.parent == view.transform) return;
        Detach();

        var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
        if (shader == null) {
            Main.Log?.Error("[Psionics] Cannot render construct wings: no compatible shader.");
            return;
        }

        var root = new GameObject("Qqyx Astral Wings (non-avatar)");
        root.transform.SetParent(view.transform, false);
        float radius = Mathf.Max(.38f, view.Corpulence);
        root.transform.localPosition = new Vector3(0f, radius * 2.3f, -radius * .55f);
        root.transform.localScale = Vector3.one * (radius / .52f);
        var visual = root.AddComponent<QqyxAstralWingVisual>();
        visual.Initialize(shader);
        Active.Add(Owner, visual);
    }
}

internal sealed class QqyxAstralWingVisual : MonoBehaviour {
    private Material membrane, rim;
    private Mesh mesh;
    private Transform left, right;
    private static readonly Vector3[] Outline = {
        new(0f, 0f, 0f), new(.45f, .35f, -.11f), new(1.25f, .94f, -.33f),
        new(1.68f, .75f, -.41f), new(1.53f, .43f, -.35f), new(1.19f, .4f, -.29f),
        new(1.18f, .11f, -.2f), new(.85f, .17f, -.14f), new(.68f, -.15f, -.06f),
        new(.45f, -.05f, -.03f), new(.27f, -.32f, 0f), new(.35f, .18f, -.065f),
    };

    internal void Initialize(Shader shader) {
        membrane = new Material(shader) { color = new Color(.44f, .67f, .96f) };
        rim = new Material(shader) { color = new Color(.77f, .9f, 1f) };
        mesh = MakeMesh();
        left = CreateWing("Left spectral wing", -1f);
        right = CreateWing("Right spectral wing", 1f);
    }

    private Transform CreateWing(string name, float direction) {
        var wing = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        wing.transform.SetParent(transform, false);
        wing.transform.localScale = new Vector3(direction, 1f, 1f);
        wing.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = wing.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { membrane, rim };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return wing.transform;
    }

    private static Mesh MakeMesh() {
        var points = Outline.ToList();
        var fill = new List<int>();
        var edges = new List<int>();
        for (int i = 0; i < Outline.Length - 1; i++) {
            int j = (i + 1) % (Outline.Length - 1);
            Face(fill, Outline.Length - 1, i, j);
            var a = Outline[i];
            var b = Outline[j];
            var inward = Outline[Outline.Length - 1];
            int start = points.Count;
            points.Add(a);
            points.Add(b);
            points.Add(Vector3.Lerp(a, inward, .09f) + new Vector3(0f, 0f, .003f));
            points.Add(Vector3.Lerp(b, inward, .09f) + new Vector3(0f, 0f, .003f));
            Face(edges, start, start + 1, start + 3);
            Face(edges, start, start + 3, start + 2);
        }
        var wing = new Mesh { name = "Astral spectral wing", subMeshCount = 2 };
        wing.SetVertices(points);
        wing.SetTriangles(fill, 0);
        wing.SetTriangles(edges, 1);
        wing.RecalculateNormals();
        wing.RecalculateBounds();
        return wing;
    }

    private static void Face(List<int> tris, int a, int b, int c) {
        tris.Add(a); tris.Add(b); tris.Add(c);
        tris.Add(a); tris.Add(c); tris.Add(b);
    }

    private void Update() {
        if (left == null || right == null) return;
        float sweep = 12f + Mathf.Sin(Time.time * 2.5f) * 9f;
        left.localRotation = Quaternion.Euler(0f, sweep, 0f);
        right.localRotation = Quaternion.Euler(0f, -sweep, 0f);
    }

    private void OnDestroy() {
        if (mesh != null) Destroy(mesh);
        if (membrane != null) Destroy(membrane);
        if (rim != null) Destroy(rim);
    }
}
