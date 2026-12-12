using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Original pixel art of the mobile controls, drawn by code (no external assets): the joystick ring and knob, the
    /// round button bases in the shared UI tokens (panel #1B140E, frame #6B4A2B / frame-light #A57A45 / frame-dark
    /// #0D0906, gold #E8B64C), a press rim, a cooldown disc and 18 px icons (sword, axe, staff, fireball, heal, jump,
    /// roll, interact, empty). Written as PNGs under <see cref="Folder"/> and imported as point-filtered, uncompressed
    /// sprites (they are tiny). Deterministic: rebuilding gives the same pixels.
    /// </summary>
    public static class MobileControlsArt
    {
        public const string Folder = "Assets/_Project/Player/Art/MobileControls";

        // shared visual tokens (final polish stage)
        public static readonly Color32 Panel = Hex(0x1B140E);
        public static readonly Color32 Panel2 = Hex(0x2A2017);
        public static readonly Color32 FrameDark = Hex(0x0D0906);
        public static readonly Color32 Frame = Hex(0x6B4A2B);
        public static readonly Color32 FrameLight = Hex(0xA57A45);
        public static readonly Color32 Gold = Hex(0xE8B64C);
        public static readonly Color32 GoldLight = Hex(0xFFD98A);
        public static readonly Color32 Text = Hex(0xF2E6CC);
        public static readonly Color32 TextMuted = Hex(0xB9A68A);

        // icon colours (local to these icons)
        private static readonly Color32 SteelLight = Hex(0xDDE4EA);
        private static readonly Color32 Steel = Hex(0x97A4B0);
        private static readonly Color32 SteelDark = Hex(0x5E6A76);
        private static readonly Color32 Wood = Hex(0x9A6434);
        private static readonly Color32 WoodDark = Hex(0x5E3A1C);
        private static readonly Color32 Arcane = Hex(0xB066E0);
        private static readonly Color32 ArcaneLight = Hex(0xE3B8FF);
        private static readonly Color32 Fire = Hex(0xF07A2A);
        private static readonly Color32 FireDark = Hex(0xD8442F);
        private static readonly Color32 FireLight = Hex(0xFFD98A);
        private static readonly Color32 HealGreen = Hex(0x7DC24A);
        private static readonly Color32 HealLight = Hex(0xC8F0A0);
        private static readonly Color32 HealDark = Hex(0x2F5A1A);

        public const int IconSize = 18;

        public static readonly string[] SpriteNames =
        {
            "mc_stick_ring", "mc_stick_knob", "mc_button", "mc_button_primary", "mc_button_rim", "mc_button_disc",
            "mc_icon_sword", "mc_icon_axe", "mc_icon_staff", "mc_icon_fireball", "mc_icon_heal", "mc_icon_jump",
            "mc_icon_roll", "mc_icon_interact", "mc_icon_empty",
        };

        public static string PathOf(string name) => Folder + "/" + name + ".png";

        public static Sprite Load(string name) =>
            AssetDatabase.LoadAssetAtPath<Sprite>(PathOf(name)) ?? throw new InvalidOperationException("Missing sprite " + PathOf(name));

        /// <summary>Draws every sprite, writes the PNGs and imports them as pixel sprites.</summary>
        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            var images = new Dictionary<string, Color32[,]>
            {
                ["mc_stick_ring"] = StickRing(76),
                ["mc_stick_knob"] = StickKnob(34),
                ["mc_button"] = ButtonBase(56, Frame, FrameLight),
                ["mc_button_primary"] = ButtonBase(56, Gold, GoldLight),
                ["mc_button_rim"] = Ring(56, 26.2f, 28f, GoldLight),
                ["mc_button_disc"] = Disc(56, 26.5f, new Color32(255, 255, 255, 255)),
                ["mc_icon_sword"] = Outline(Sword()),
                ["mc_icon_axe"] = Outline(Axe()),
                ["mc_icon_staff"] = Outline(Staff()),
                ["mc_icon_fireball"] = Outline(Fireball()),
                ["mc_icon_heal"] = Outline(Heal()),
                ["mc_icon_jump"] = Outline(Jump()),
                ["mc_icon_roll"] = Outline(Roll()),
                ["mc_icon_interact"] = Outline(Hand()),
                ["mc_icon_empty"] = Outline(Empty()),
            };

            foreach (var pair in images) Write(pair.Key, pair.Value);
            AssetDatabase.Refresh();
            foreach (var name in images.Keys) Import(PathOf(name));
            Debug.Log("[Player] MOBILE_ART " + images.Count + " sprites in " + Folder);
        }

        private static void Write(string name, Color32[,] px)
        {
            int w = px.GetLength(0), h = px.GetLength(1);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var colors = new Color32[w * h];
            // px is [x, yFromTop]; textures start at the bottom row
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                colors[(h - 1 - y) * w + x] = px[x, y];
            tex.SetPixels32(colors);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            var path = PathOf(name);
            if (File.Exists(path) && FileEquals(path, bytes)) return; // unchanged: keep the file (and its import)
            File.WriteAllBytes(path, bytes);
        }

        private static bool FileEquals(string path, byte[] bytes)
        {
            var old = File.ReadAllBytes(path);
            if (old.Length != bytes.Length) return false;
            for (var i = 0; i < old.Length; i++)
                if (old[i] != bytes[i]) return false;
            return true;
        }

        private static void Import(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var changed = importer.textureType != TextureImporterType.Sprite || importer.filterMode != FilterMode.Point ||
                          importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                          importer.spriteImportMode != SpriteImportMode.Single || !importer.alphaIsTransparency;
            if (!changed) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = 100f;
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------ bases

        private static Color32[,] New(int size) => new Color32[size, size];

        private static float Dist(int x, int y, int size)
        {
            var c = size * 0.5f;
            return Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c));
        }

        private static float Angle(int x, int y, int size)
        {
            var c = size * 0.5f;
            // 0 = right, 90 = up (y counts from the top)
            return Mathf.Repeat(Mathf.Atan2(c - (y + 0.5f), x + 0.5f - c) * Mathf.Rad2Deg, 360f);
        }

        private static Color32 A(Color32 c, float alpha) => new Color32(c.r, c.g, c.b, (byte)Mathf.RoundToInt(255f * alpha));

        private static Color32[,] Disc(int size, float r, Color32 c)
        {
            var px = New(size);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                if (Dist(x, y, size) <= r) px[x, y] = c;
            return px;
        }

        private static Color32[,] Ring(int size, float r0, float r1, Color32 c)
        {
            var px = New(size);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Dist(x, y, size);
                if (d > r0 && d <= r1) px[x, y] = c;
            }

            return px;
        }

        /// <summary>Round button: translucent panel face, 2 px frame with a lit upper-left and a dark outer line.</summary>
        private static Color32[,] ButtonBase(int size, Color32 frame, Color32 frameLight)
        {
            var px = New(size);
            var r = size * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Dist(x, y, size);
                if (d > r) continue;
                var a = Angle(x, y, size);
                var upperLeft = a > 95f && a < 205f;
                var lowerRight = a > 275f || a < 25f;
                if (d > r - 1f) px[x, y] = A(FrameDark, 0.95f);
                else if (d > r - 3f) px[x, y] = upperLeft && d <= r - 2f ? frameLight : frame;
                else if (d > r - 4f) px[x, y] = A(FrameDark, 0.8f);
                else
                {
                    // face: panel, a touch lighter near the top, darker band at the bottom (depth)
                    var t = (y + 0.5f) / size;
                    var face = Color32.Lerp(Panel2, Panel, Mathf.Clamp01((t - 0.2f) / 0.7f));
                    var alpha = 0.72f;
                    if (lowerRight && d > r - 6f) face = Color32.Lerp(face, FrameDark, 0.5f);
                    if (upperLeft && d > r - 6f && d <= r - 5f) face = Color32.Lerp(face, frame, 0.35f);
                    px[x, y] = A(face, alpha);
                }
            }

            return px;
        }

        /// <summary>Joystick base: thin framed ring on a faint panel disc, with four gold direction ticks.</summary>
        private static Color32[,] StickRing(int size)
        {
            var px = New(size);
            var r = size * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Dist(x, y, size);
                if (d > r) continue;
                var a = Angle(x, y, size);
                var upperLeft = a > 95f && a < 205f;
                if (d > r - 1f) px[x, y] = A(FrameDark, 0.9f);
                else if (d > r - 3f) px[x, y] = upperLeft && d <= r - 2f ? FrameLight : Frame;
                else if (d > r - 4f) px[x, y] = A(FrameDark, 0.7f);
                else px[x, y] = A(Panel, 0.38f);

                // direction ticks just inside the ring
                if (d > r - 8f && d <= r - 5f)
                {
                    foreach (var tick in new[] { 0f, 90f, 180f, 270f })
                    {
                        var delta = Mathf.Abs(Mathf.DeltaAngle(a, tick));
                        if (delta * Mathf.Deg2Rad * d < 1.6f) px[x, y] = A(Gold, 0.9f);
                    }
                }
            }

            return px;
        }

        /// <summary>Joystick knob: a raised disc (panel-2), frame-light rim, gold-light glint on the upper left.</summary>
        private static Color32[,] StickKnob(int size)
        {
            var px = New(size);
            var r = size * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Dist(x, y, size);
                if (d > r) continue;
                var a = Angle(x, y, size);
                var upperLeft = a > 95f && a < 205f;
                if (d > r - 1f) px[x, y] = FrameDark;
                else if (d > r - 3f) px[x, y] = upperLeft ? GoldLight : Gold;
                else if (d > r - 4f) px[x, y] = FrameDark;
                else
                {
                    var t = (y + 0.5f) / size;
                    px[x, y] = A(Color32.Lerp(Frame, Panel2, Mathf.Clamp01(t * 1.4f - 0.1f)), 0.95f);
                }
            }

            // glint
            var c = size / 2;
            foreach (var (gx, gy) in new[] { (c - 7, c - 8), (c - 6, c - 8), (c - 8, c - 7), (c - 8, c - 6), (c - 7, c - 7) })
                px[gx, gy] = A(GoldLight, 0.85f);
            return px;
        }

        // ------------------------------------------------------------------ icons (18 x 18, y from the top)

        private sealed class Canvas
        {
            public readonly Color32[,] Px = new Color32[IconSize, IconSize];

            public void Set(int x, int y, Color32 c)
            {
                if (x < 0 || y < 0 || x >= IconSize || y >= IconSize) return;
                Px[x, y] = c;
            }

            public void Line(int x0, int y0, int x1, int y1, Color32 c)
            {
                int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, err = dx + dy;
                while (true)
                {
                    Set(x0, y0, c);
                    if (x0 == x1 && y0 == y1) break;
                    var e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x0 += sx; }
                    if (e2 <= dx) { err += dx; y0 += sy; }
                }
            }

            public void Rect(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (var y = y0; y <= y1; y++)
                for (var x = x0; x <= x1; x++)
                    Set(x, y, c);
            }

            public void Disc(float cx, float cy, float r, Color32 c)
            {
                for (var y = 0; y < IconSize; y++)
                for (var x = 0; x < IconSize; x++)
                {
                    var dx = x + 0.5f - cx;
                    var dy = y + 0.5f - cy;
                    if (dx * dx + dy * dy <= r * r) Set(x, y, c);
                }
            }
        }

        /// <summary>Dark 1 px outline (8-neighbour) around every drawn pixel; the outline is what reads at a glance.</summary>
        private static Color32[,] Outline(Canvas canvas)
        {
            var src = canvas.Px;
            var dst = (Color32[,])src.Clone();
            for (var y = 0; y < IconSize; y++)
            for (var x = 0; x < IconSize; x++)
            {
                if (src[x, y].a != 0) continue;
                var near = false;
                for (var oy = -1; oy <= 1 && !near; oy++)
                for (var ox = -1; ox <= 1 && !near; ox++)
                {
                    int nx = x + ox, ny = y + oy;
                    if (nx < 0 || ny < 0 || nx >= IconSize || ny >= IconSize) continue;
                    near = src[nx, ny].a != 0;
                }

                if (near) dst[x, y] = FrameDark;
            }

            return dst;
        }

        private static Canvas Sword()
        {
            var c = new Canvas();
            // blade from the guard (lower left) to the tip (upper right), two-tone steel
            c.Line(6, 11, 14, 3, SteelLight);
            c.Line(7, 11, 14, 4, Steel);
            c.Line(6, 12, 13, 5, Steel);
            c.Set(15, 2, SteelLight);
            // guard across the blade
            c.Line(3, 9, 8, 14, Gold);
            c.Line(4, 9, 8, 13, GoldLight);
            // grip and pommel
            c.Line(5, 12, 3, 14, WoodDark);
            c.Line(4, 12, 2, 14, Wood);
            c.Rect(1, 15, 2, 16, Gold);
            return c;
        }

        private static Canvas Axe()
        {
            var c = new Canvas();
            // haft, slightly tilted
            c.Line(11, 3, 6, 16, Wood);
            c.Line(12, 3, 7, 16, WoodDark);
            // head: a broad crescent on the left of the haft top
            for (var y = 1; y <= 10; y++)
            for (var x = 2; x <= 10; x++)
            {
                var dx = x + 0.5f - 10.5f;
                var dy = y + 0.5f - 5.5f;
                var d = Mathf.Sqrt(dx * dx * 0.55f + dy * dy);
                if (d <= 4.6f && x <= 10) c.Set(x, y, d > 3.4f ? SteelLight : Steel);
            }

            c.Line(10, 3, 10, 8, SteelDark);
            // back spike
            c.Rect(13, 4, 14, 6, SteelDark);
            c.Set(15, 5, Steel);
            return c;
        }

        private static Canvas Staff()
        {
            var c = new Canvas();
            c.Line(3, 16, 11, 6, Wood);
            c.Line(4, 16, 12, 6, WoodDark);
            // gold collar
            c.Rect(11, 5, 13, 6, Gold);
            // orb with a glint
            c.Disc(13.5f, 3.6f, 3.1f, Arcane);
            c.Set(12, 2, ArcaneLight);
            c.Set(13, 2, ArcaneLight);
            c.Set(12, 3, ArcaneLight);
            // little sparks
            c.Set(16, 7, ArcaneLight);
            c.Set(8, 2, ArcaneLight);
            return c;
        }

        private static Canvas Fireball()
        {
            var c = new Canvas();
            // tail streaming to the upper right
            c.Line(9, 8, 15, 2, FireDark);
            c.Line(10, 9, 16, 4, Fire);
            c.Line(8, 7, 13, 1, Fire);
            c.Line(11, 10, 16, 7, FireDark);
            // core
            c.Disc(7f, 11f, 5.2f, FireDark);
            c.Disc(7f, 11f, 4f, Fire);
            c.Disc(6.4f, 11.6f, 2.4f, FireLight);
            c.Set(5, 11, Text);
            return c;
        }

        private static Canvas Heal()
        {
            var c = new Canvas();
            c.Rect(7, 2, 10, 15, HealGreen);
            c.Rect(2, 7, 15, 10, HealGreen);
            c.Rect(7, 2, 7, 15, HealLight);
            c.Rect(2, 7, 15, 7, HealLight);
            c.Rect(10, 8, 10, 15, HealDark);
            c.Rect(8, 10, 15, 10, HealDark);
            return c;
        }

        private static Canvas Jump()
        {
            var c = new Canvas();
            // arrow head
            for (var row = 0; row < 6; row++) c.Line(8 - row, 2 + row, 9 + row, 2 + row, Text);
            // shaft
            c.Rect(7, 8, 10, 12, Text);
            c.Rect(7, 8, 7, 12, TextMuted);
            // ground line
            c.Rect(3, 15, 14, 15, Gold);
            return c;
        }

        private static Canvas Roll()
        {
            // dash: two bold chevrons pointing forward with speed lines behind (dodge roll)
            var c = new Canvas();
            for (var i = 0; i < 2; i++)
            {
                var x0 = 6 + i * 5;
                c.Line(x0, 3, x0 + 4, 8, Text);
                c.Line(x0 + 1, 3, x0 + 5, 8, Text);
                c.Line(x0 + 4, 9, x0, 14, Text);
                c.Line(x0 + 5, 9, x0 + 1, 14, Text);
                c.Line(x0, 3, x0 + 4, 7, i == 0 ? TextMuted : Text);
            }

            c.Rect(1, 6, 3, 6, Gold);
            c.Rect(0, 9, 3, 9, Gold);
            c.Rect(1, 12, 3, 12, Gold);
            return c;
        }

        private static Canvas Hand()
        {
            var c = new Canvas();
            // open hand, fingers up
            c.Rect(4, 9, 13, 15, Text);
            c.Rect(5, 3, 6, 9, Text);
            c.Rect(8, 2, 9, 9, Text);
            c.Rect(11, 3, 12, 9, Text);
            c.Rect(14, 7, 15, 11, Text);
            c.Rect(4, 13, 13, 15, TextMuted);
            c.Rect(13, 9, 13, 12, TextMuted);
            c.Set(5, 3, Gold);
            c.Set(8, 2, Gold);
            c.Set(11, 3, Gold);
            return c;
        }

        private static Canvas Empty()
        {
            var c = new Canvas();
            c.Rect(5, 8, 12, 9, TextMuted);
            return c;
        }

        private static Color32 Hex(int rgb) => new Color32((byte)((rgb >> 16) & 255), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), 255);
    }
}
