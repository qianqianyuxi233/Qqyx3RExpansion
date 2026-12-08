using Kingmaker;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private PsionHudCursor cursorOverlay;

    // PCCursor switches to a software sprite in turn-based combat and hides the
    // hardware cursor. Its native canvas is behind this ledger, so draw a local
    // pointer only in the portion of the screen whose hits this ledger owns.
    private void LateUpdate() {
        var game = Game.Instance;
        if (Cursor.visible || Cursor.lockState == CursorLockMode.Locked
            || game == null || !game.IsControllerMouse || !BlocksWorldPointer() || !cursorOver
            || root == null || !root.gameObject.activeInHierarchy
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, Input.mousePosition,
                raycaster.eventCamera, out var point)) {
            if (cursorOverlay != null && cursorOverlay.gameObject.activeSelf)
                cursorOverlay.gameObject.SetActive(false);
            return;
        }

        if (cursorOverlay == null || cursorOverlay.transform.parent != root) {
            if (cursorOverlay != null) {
                cursorOverlay.gameObject.SetActive(false);
                Destroy(cursorOverlay.gameObject);
            }
            var node = new GameObject("Ledger Cursor", typeof(RectTransform), typeof(CanvasRenderer));
            node.transform.SetParent(root, false);
            cursorOverlay = node.AddComponent<PsionHudCursor>();
            cursorOverlay.raycastTarget = false;
            cursorOverlay.rectTransform.anchorMin = cursorOverlay.rectTransform.anchorMax = root.pivot;
            cursorOverlay.rectTransform.pivot = new Vector2(0f, 1f);
            cursorOverlay.rectTransform.sizeDelta = Vector2.one * 30f;
        }
        if (cursorOverlay.transform.GetSiblingIndex() != root.childCount - 1)
            cursorOverlay.transform.SetAsLastSibling();
        cursorOverlay.rectTransform.anchoredPosition = point;
        if (!cursorOverlay.gameObject.activeSelf) cursorOverlay.gameObject.SetActive(true);
    }
}

internal sealed class PsionHudCursor : Graphic {
    private static readonly Color32 Outline = new(28, 20, 43, 255);
    private static readonly Color32 Face = new(255, 245, 221, 255);

    protected override void OnPopulateMesh(VertexHelper mesh) {
        mesh.Clear();
        // The upper-left tip is the actual hit point, not the center of the sprite.
        // Outline and face are two matching triangulated silhouettes, detached from input.
        Shape(mesh, Outline, new(0, 0), new(21, -18), new(13, -18), new(18, -26), new(12, -29), new(7, -20), new(2, -25));
        Shape(mesh, Face, new(2, -4), new(17, -16), new(10, -16), new(15, -25), new(13, -26), new(8, -17), new(4, -21));
    }

    private static void Shape(VertexHelper mesh, Color32 color,
        Vector2 a, Vector2 b, Vector2 c, Vector2 d, Vector2 e, Vector2 f, Vector2 g) {
        int i = mesh.currentVertCount;
        mesh.AddVert(a, color, Vector2.zero);
        mesh.AddVert(b, color, Vector2.zero);
        mesh.AddVert(c, color, Vector2.zero);
        mesh.AddVert(d, color, Vector2.zero);
        mesh.AddVert(e, color, Vector2.zero);
        mesh.AddVert(f, color, Vector2.zero);
        mesh.AddVert(g, color, Vector2.zero);
        mesh.AddTriangle(i, i + 1, i + 2);
        mesh.AddTriangle(i, i + 2, i + 5);
        mesh.AddTriangle(i, i + 5, i + 6);
        mesh.AddTriangle(i + 2, i + 3, i + 4);
        mesh.AddTriangle(i + 2, i + 4, i + 5);
    }
}

