using System.IO;
using HarmonyLib;
using Kingmaker.View;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Original geometry on the four stock elemental rigs. No game rules, serialized fields, or prefab IDs change.</summary>
[HarmonyPatch(typeof(UnitEntityView), "OnDidAttachToData")]
internal static class PsionAstralAppearance {
    private const string UnitPrefix = "QqyxAstralConstruct.";
    private const string MeshName = "Qqyx3R.AstralConstructShell";
    private const string SourceResource = "Qqyx3RExpansion.AstralConstruct.acmesh";
    private static readonly Dictionary<Mesh, Mesh> Meshes = new();
    private static readonly Dictionary<Material, Material> Materials = new();
    private static readonly Bounds AnimatedBounds = new(new Vector3(0, .95f, .08f), new Vector3(4.05f, 3.1f, 4.05f));
    private static readonly string[] RigTargets = {
        "ElementalEarthSmall_Grey", "ElementalEarth_Grey", "ElementalEarthLarge_Grey", "ElementalEarthHuge_Grey"
    };
    private static OriginalShell shell;
    private static Texture2D paletteTexture, emissionTexture, maskTexture, normalTexture;
    private static bool warned;

    private static void Postfix(UnitEntityView __instance) {
        // Only touch this mod's own units, including instances reconstructed from an old save.
        if (!__instance || __instance.EntityData?.Blueprint?.name is not string name ||
            !name.StartsWith(UnitPrefix, StringComparison.Ordinal)) return;

        try {
            var selected = __instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r =>
                r && r.name == "MeshElemental" && r.transform.parent &&
                r.transform.parent.name == "ElementalEarth_body_rig" && r.transform.parent.parent &&
                RigTargets.Any(prefix => r.transform.parent.parent.name.StartsWith(prefix, StringComparison.Ordinal)));
            if (!selected || !selected.sharedMesh || selected.sharedMesh.name == MeshName) return;
            var oldMesh = selected.sharedMesh;
            var oldMaterials = selected.sharedMaterials;
            if (oldMaterials?.Length == 0 || !oldMaterials[0] || !oldMaterials[0].HasProperty("_BaseMap")) {
                Warn("native material is not compatible; kept original visual.");
                return;
            }
            var bones = selected.bones;
            if (bones == null || bones.Length != 34 || bones.Length != oldMesh.bindposes.Length) {
                Warn("native skeleton is not compatible; kept original visual.");
                return;
            }
            var newMesh = GetMesh(oldMesh, bones);
            if (!newMesh) {
                Warn("native bones could not be matched; kept original visual.");
                return;
            }
            var newMaterial = GetMaterial(oldMaterials[0]);
            var oldBounds = selected.localBounds;
            try {
                // Keep the native renderer, bones, root bone, sockets, animation graph, visibility and collider.
                selected.sharedMaterials = new[] { newMaterial };
                selected.sharedMesh = newMesh;
                selected.localBounds = AnimatedBounds;
                __instance.MarkRenderersAndCollidersUpdated();
            } catch {
                selected.sharedMesh = oldMesh;
                selected.sharedMaterials = oldMaterials;
                selected.localBounds = oldBounds;
                throw;
            }
        } catch (Exception ex) {
            Warn("kept original visual after an art error: " + ex.Message);
        }
    }

    private static void Warn(string message) {
        if (warned) return;
        warned = true;
        Main.Log?.Warning("Astral Construct visual: " + message);
    }

    private static Mesh GetMesh(Mesh source, Transform[] bones) {
        shell ??= OriginalShell.Read();
        var indices = shell.Names.Select(name => Array.FindIndex(bones, b => b && b.name == name)).ToArray();
        if (indices.Any(i => i < 0) || indices.Distinct().Count() != indices.Length) return null;
        if (Meshes.TryGetValue(source, out var existing) && existing) return existing;
        var data = shell;
        var result = new Mesh { name = MeshName };
        try {
            var weights = new BoneWeight[data.Joints.Length];
            for (var i = 0; i < weights.Length; i++)
                weights[i] = new BoneWeight { boneIndex0 = indices[data.Joints[i]], weight0 = 1 };
            result.vertices = data.Vertices;
            result.normals = data.Normals;
            result.tangents = data.Tangents;
            result.uv = data.Uv;
            result.bindposes = source.bindposes;
            result.boneWeights = weights;
            result.triangles = data.Triangles;
            result.bounds = AnimatedBounds;
            result.UploadMeshData(true);
            Meshes[source] = result;
            return result;
        } catch {
            Object.Destroy(result);
            throw;
        }
    }

    private static Texture2D Palette(Color32[] colors, bool linear, string name) {
        var t = new Texture2D(colors.Length, 1, TextureFormat.RGBA32, false, linear) {
            name = MeshName + "." + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
        };
        t.SetPixels32(colors);
        t.Apply(false, true);
        return t;
    }

    private static Material GetMaterial(Material source) {
        if (Materials.TryGetValue(source, out var cached) && cached) return cached;
        paletteTexture ??= Palette(shell.Palette, false, "Opal");
        emissionTexture ??= Palette(shell.Glow, true, "AstralLight");
        maskTexture ??= Palette(new[] { new Color32(0, 255, 0, 55) }, true, "OpaqueMask");
        normalTexture ??= Palette(new[] { new Color32(128, 128, 255, 128) }, true, "FlatNormal");
        var m = new Material(source) { name = MeshName + ".Material" };
        try {
            Texture("_BaseMap", paletteTexture);
            Texture("_MainTex", paletteTexture);
            Texture("_BumpMap", normalTexture);
            Texture("_MasksMap", maskTexture);
            Texture("_EmissionMap", emissionTexture);
            ColorValue("_BaseColor", Color.white);
            ColorValue("_Color", Color.white);
            ColorValue("_EmissionColor", Color.white);
            Value("_BumpScale", 0);
            Value("_Metallic", .06f);
            Value("_Roughness", .72f);
            Value("_Emission", 1);
            Value("_EmissionMapUsage", 1);
            Value("_EmissionColorFactor", 1);
            Value("_EmissionColorScale", 1.15f);
            m.EnableKeyword("_EMISSION");
            Materials[source] = m;
            return m;
        } catch {
            Object.Destroy(m);
            throw;
        }

        void Texture(string name, Texture2D t) {
            if (!m.HasProperty(name)) return;
            m.SetTexture(name, t);
            m.SetTextureScale(name, Vector2.one);
            m.SetTextureOffset(name, Vector2.zero);
        }
        void ColorValue(string name, Color c) {
            if (m.HasProperty(name)) m.SetColor(name, c);
        }
        void Value(string name, float f) {
            if (m.HasProperty(name)) m.SetFloat(name, f);
        }
    }

    private sealed class OriginalShell {
        public string[] Names;
        public Color32[] Palette, Glow;
        public Vector3[] Vertices, Normals;
        public Vector4[] Tangents;
        public Vector2[] Uv;
        public byte[] Joints;
        public int[] Triangles;

        public static OriginalShell Read() {
            using var bytes = typeof(PsionAstralAppearance).Assembly.GetManifestResourceStream(SourceResource)
                ?? throw new InvalidDataException("Astral Construct model is missing.");
            using var r = new BinaryReader(bytes);
            if (r.ReadUInt32() != 0x314d4341) throw new InvalidDataException("Unrecognized art format.");
            int jointCount = r.ReadInt32(), paletteCount = r.ReadInt32(), count = r.ReadInt32();
            if (jointCount != 10 || paletteCount is < 8 or > 64 || count is < 3 or > 30000 || count % 3 != 0)
                throw new InvalidDataException("Unexpected art geometry or material size.");
            var x = new OriginalShell {
                Names = new string[jointCount], Palette = new Color32[paletteCount], Glow = new Color32[paletteCount],
                Vertices = new Vector3[count], Normals = new Vector3[count], Tangents = new Vector4[count],
                Uv = new Vector2[count], Joints = new byte[count], Triangles = new int[count]
            };
            for (int i = 0; i < jointCount; i++) {
                int length = r.ReadByte();
                if (length is < 2 or > 32) throw new InvalidDataException("Invalid bone name.");
                x.Names[i] = new string(r.ReadChars(length));
            }
            for (var i = 0; i < paletteCount; i++) {
                byte red = r.ReadByte(), green = r.ReadByte(), blue = r.ReadByte(), glow = r.ReadByte();
                x.Palette[i] = new Color32(red, green, blue, 255);
                x.Glow[i] = new Color32(Emissive(red, glow), Emissive(green, glow), Emissive(blue, glow), 255);
            }
            for (var i = 0; i < count; i++) {
                var j = r.ReadByte();
                byte color = r.ReadByte();
                if (j >= jointCount || color >= paletteCount) throw new InvalidDataException("Invalid art index.");
                x.Joints[i] = j;
                x.Uv[i] = new Vector2((color + .5f) / paletteCount, .5f);
                x.Vertices[i] = ReadVector(r);
                Vector3 n = x.Normals[i] = ReadVector(r);
                Vector3 tangent = Vector3.Cross(Mathf.Abs(n.y) < .94f ? Vector3.up : Vector3.right, n).normalized;
                x.Tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, 1);
                x.Triangles[i] = i;
            }
            if (bytes.Position != bytes.Length) throw new InvalidDataException("Unexpected art data.");
            return x;
        }

        private static byte Emissive(byte color, byte glow) => (byte)Mathf.RoundToInt(
            Mathf.GammaToLinearSpace(color / 255f) * glow);

        private static Vector3 ReadVector(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}

