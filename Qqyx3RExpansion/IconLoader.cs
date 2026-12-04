using System;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 读本 mod 自带的图标（<c>&lt;Mod目录&gt;/Assets/Icons/*.png|*.jpg</c>）。
///
/// <para>
/// 支持任意尺寸：先建 2×2 的临时纹理，<c>ImageConversion.LoadImage</c> 会按图片实际尺寸重建，
/// 所以 64×64（手绘小图）和 512/1024（AI 生成）都能直接用。
/// </para>
/// </summary>
internal static class IconLoader {

    internal static Sprite Load(string fileName) {
        if (string.IsNullOrEmpty(fileName)) {
            return null;
        }

        try {
            var path = Path.Combine(Main.ModPath, "Assets", "Icons", fileName);
            if (!File.Exists(path)) {
                Main.Log?.Log("[图标] 找不到：" + fileName);
                return null;
            }

            var bytes = File.ReadAllBytes(path);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(texture, bytes);
            return Sprite.Create(texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0f, 0f));
        } catch (Exception e) {
            Main.Log?.Log("[图标] 读取 " + fileName + " 失败：" + e.Message);
            return null;
        }
    }
}
