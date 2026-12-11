using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Clicks;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private int heldMask, releaseFrame = -1, observedFrame = -1;
    private bool cursorOver;
    private Vector2 observedPoint;
    private readonly List<RaycastResult> nativeHits = new();

    private void ClearCapture() {
        heldMask = 0;
        releaseFrame = -1;
        observedFrame = -1;
    }

    internal static bool BlocksWorldPointer() {
        var hud = instance;
        if (!IndependentUiPreferences.Visible || hud == null || hud.root == null || !hud.root.gameObject.activeInHierarchy || !Application.isFocused
            || hud.raycaster == null || !hud.raycaster.isActiveAndEnabled || !InPlay(Game.Instance)) return false;
        Vector2 mouse = Input.mousePosition;
        int frame = Time.frameCount;
        if (hud.observedFrame != frame || hud.observedPoint != mouse) {
            hud.observedFrame = frame;
            hud.observedPoint = mouse;
            hud.cursorOver = hud.OwnsPointerAt(mouse);
            for (int button = 0; button < 3; button++) {
                int bit = 1 << button;
                if (hud.cursorOver && Input.GetMouseButtonDown(button)) hud.heldMask |= bit;
                if ((hud.heldMask & bit) != 0 && !Input.GetMouseButton(button)) {
                    hud.heldMask &= ~bit;
                    hud.releaseFrame = frame;
                }
            }
        }
        return hud.cursorOver || hud.heldMask != 0 || hud.releaseFrame == frame;
    }

    private bool OwnsPointerAt(Vector2 mouse) {
        var es = EventSystem.current;
        var camera = raycaster.eventCamera;
        if (es == null || (!RectTransformUtility.RectangleContainsScreenPoint(badge, mouse, camera)
            && !(expanded && RectTransformUtility.RectangleContainsScreenPoint(panel, mouse, camera)))) return false;
        // Respect any native pop-up covering this panel. It, not the ledger, owns the pointer.
        nativeHits.Clear();
        es.RaycastAll(new PointerEventData(es) { position = mouse }, nativeHits);
        foreach (var hit in nativeHits) {
            if (hit.gameObject != null) return hit.gameObject.transform.IsChildOf(root);
        }
        return false;
    }
}

[HarmonyPatch(typeof(PointerController), "InGui", MethodType.Getter)]
internal static class PsionHudWorldPointer {
    private static bool Prefix(ref bool __result) {
        if (!PsionHud.BlocksWorldPointer()) return true;
        __result = true;
        return false;
    }
}


[HarmonyPatch(typeof(PointerController), "Tick")]
internal static class PsionHudWorldDispatch {
    private static readonly Dictionary<System.Reflection.Emit.OpCode, System.Reflection.Emit.OpCode> LongBranches = new() {
        [System.Reflection.Emit.OpCodes.Br_S] = System.Reflection.Emit.OpCodes.Br,
        [System.Reflection.Emit.OpCodes.Brfalse_S] = System.Reflection.Emit.OpCodes.Brfalse,
        [System.Reflection.Emit.OpCodes.Brtrue_S] = System.Reflection.Emit.OpCodes.Brtrue,
        [System.Reflection.Emit.OpCodes.Beq_S] = System.Reflection.Emit.OpCodes.Beq,
        [System.Reflection.Emit.OpCodes.Bge_S] = System.Reflection.Emit.OpCodes.Bge,
        [System.Reflection.Emit.OpCodes.Bge_Un_S] = System.Reflection.Emit.OpCodes.Bge_Un,
        [System.Reflection.Emit.OpCodes.Bgt_S] = System.Reflection.Emit.OpCodes.Bgt,
        [System.Reflection.Emit.OpCodes.Bgt_Un_S] = System.Reflection.Emit.OpCodes.Bgt_Un,
        [System.Reflection.Emit.OpCodes.Ble_S] = System.Reflection.Emit.OpCodes.Ble,
        [System.Reflection.Emit.OpCodes.Ble_Un_S] = System.Reflection.Emit.OpCodes.Ble_Un,
        [System.Reflection.Emit.OpCodes.Blt_S] = System.Reflection.Emit.OpCodes.Blt,
        [System.Reflection.Emit.OpCodes.Blt_Un_S] = System.Reflection.Emit.OpCodes.Blt_Un,
        [System.Reflection.Emit.OpCodes.Bne_Un_S] = System.Reflection.Emit.OpCodes.Bne_Un,
        [System.Reflection.Emit.OpCodes.Leave_S] = System.Reflection.Emit.OpCodes.Leave,
    };
    // The game's InGui check blocks new map presses. It can still dispatch a
    // release/drag that began outside the panel, so gate those dispatch sites too.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        System.Reflection.Emit.ILGenerator generator) {
        var op = AccessTools.Method(typeof(PsionHud), nameof(PsionHud.BlocksWorldPointer));
        foreach (var instruction in instructions) {
            if (LongBranches.TryGetValue(instruction.opcode, out var wide)) instruction.opcode = wide;
            if (instruction.opcode != System.Reflection.Emit.OpCodes.Callvirt
                || instruction.operand is not System.Reflection.MethodInfo method
                || (method.DeclaringType != typeof(IClickEventHandler) && method.DeclaringType != typeof(IDragClickEventHandler))
                || !method.Name.StartsWith("On", StringComparison.Ordinal) || method.ReturnType != typeof(bool)
                || instruction.blocks.Count != 0) {
                yield return instruction;
                continue;
            }
            var original = generator.DefineLabel();
            var finished = generator.DefineLabel();
            var test = new CodeInstruction(System.Reflection.Emit.OpCodes.Call, op);
            test.labels.AddRange(instruction.labels);
            instruction.labels.Clear();
            yield return test;
            yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Brfalse, original);
            for (int i = 0; i < method.GetParameters().Length + 1; i++)
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Pop);
            yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldc_I4_0);
            yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Br, finished);
            instruction.labels.Add(original);
            yield return instruction;
            var end = new CodeInstruction(System.Reflection.Emit.OpCodes.Nop);
            end.labels.Add(finished);
            yield return end;
        }
    }
}

[HarmonyPatch(typeof(Kingmaker.View.CameraZoom), "TickZoom")]
internal static class PsionHudCameraWheel {
    private static float ReadAxis(string name) => PsionHud.BlocksWorldPointer() ? 0f : Input.GetAxis(name);
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
        var axis = AccessTools.Method(typeof(Input), nameof(Input.GetAxis), new[] { typeof(string) });
        var gated = AccessTools.Method(typeof(PsionHudCameraWheel), nameof(ReadAxis));
        foreach (var instruction in instructions) {
            if (instruction.Calls(axis)) instruction.operand = gated;
            yield return instruction;
        }
    }
}
