using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>Design-system frames, effect sprites, the pixel logo and the review contact sheet.</summary>
    public static partial class UIArtGenerator
    {
        private static readonly List<(string name, Pix pix)> Sheet = new List<(string, Pix)>();

        // ---- helpers ------------------------------------------------------------------------------------

        /// <summary>Ring <paramref name="i"/> (0 = outermost) of a w x h rectangle, per side colour (y up).</summary>
        private static void Ring(Pix p, int i, Color32 top, Color32 left, Color32 bottom, Color32 right)
        {
            int x0 = i, y0 = i, x1 = p.W - 1 - i, y1 = p.H - 1 - i;
            for (var x = x0; x <= x1; x++)
            {
                p.Set(x, y1, top);
                p.Set(x, y0, bottom);
            }

            for (var y = y0 + 1; y < y1; y++)
            {
                p.Set(x0, y, left);
                p.Set(x1, y, right);
            }
        }

        private static void Ring(Pix p, int i, Color32 c) => Ring(p, i, c, c, c, c);

        private static void Fill(Pix p, int inset, Color32 c) => p.Rect(inset, inset, p.W - inset * 2, p.H - inset * 2, c);

        private static void CutCorners(Pix p)
        {
            p.Set(0, 0, Clear);
            p.Set(p.W - 1, 0, Clear);
            p.Set(0, p.H - 1, Clear);
            p.Set(p.W - 1, p.H - 1, Clear);
        }

        private static Color32 Shade(Color32 c, float k) =>
            new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), c.a);

        // ---- frames -------------------------------------------------------------------------------------

        /// <summary>Window: dark outline, bevelled wood frame (light top-left), gold corner rivets, dark translucent fill.</summary>
        private static Pix PanelFrame()
        {
            var p = new Pix(16, 16);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, TFrameLight, TFrameLight, TFrameShade, TFrameShade);
            Ring(p, 2, TFrame, TFrame, TFrame, TFrame);
            Ring(p, 3, TFrameShade, TFrameShade, TFrame, TFrame);
            Ring(p, 4, Hex("0D0906", 235));
            Fill(p, 5, TPanel);
            foreach (var c in new[] { (2, 2), (13, 2), (2, 13), (13, 13) }) p.Set(c.Item1, c.Item2, TGold);
            foreach (var c in new[] { (1, 1), (14, 1), (1, 14), (14, 14) }) p.Set(c.Item1, c.Item2, TFrameDark);
            CutCorners(p);
            return p;
        }

        /// <summary>Inset well: dark outline, shadowed top-left inner edge, lit bottom-right, panel-2 fill.</summary>
        private static Pix WellFrame()
        {
            var p = new Pix(12, 12);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, Hex("120C08", 240), Hex("120C08", 240), Hex("3A2C20", 240), Hex("3A2C20", 240));
            Fill(p, 2, TPanel2);
            CutCorners(p);
            return p;
        }

        /// <summary>
        /// Button: dark outline, a 1 px border (light top-left, dark bottom-right), an inner face ring (light on top for the
        /// bevel, dark at the bottom) and the face. <paramref name="primary"/> = the gold call-to-action look.
        /// </summary>
        private static Pix ButtonFrame(Color32 border, Color32 borderLight, Color32 borderDark, Color32 face, Color32 faceLight, Color32 faceDark,
            bool primary = false)
        {
            var p = new Pix(12, 12);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, borderLight, borderLight, borderDark, borderDark);
            if (!primary) Ring(p, 2, TFrameDark, TFrameDark, TFrameDark, TFrameDark);
            Ring(p, primary ? 2 : 3, faceLight, face, faceDark, face);
            Fill(p, primary ? 3 : 4, face);
            if (primary)
            {
                Ring(p, 3, face, face, face, face);
                p.Rect(3, 3, 6, 1, faceDark);
            }

            CutCorners(p);
            return p;
        }

        /// <summary>Item slot: inset frame (shadowed top-left), dark well.</summary>
        private static Pix SlotFrame()
        {
            var p = new Pix(12, 12);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, TFrameShade, TFrameShade, TFrame, TFrame);
            Ring(p, 2, Hex("120C08", 235));
            Fill(p, 3, TPanel2);
            CutCorners(p);
            return p;
        }

        /// <summary>White ring on the slot's border ring (tinted with the rarity colour), transparent inside.</summary>
        private static Pix RarityRing()
        {
            var p = new Pix(12, 12);
            Ring(p, 1, Hex("FFFFFF"));
            p.Set(1, 1, Clear);
            p.Set(10, 1, Clear);
            p.Set(1, 10, Clear);
            p.Set(10, 10, Clear);
            return p;
        }

        private static Pix Outline1(Color32 line)
        {
            var p = new Pix(12, 12);
            Ring(p, 0, line);
            Ring(p, 1, line);
            CutCorners(p);
            return p;
        }

        /// <summary>Bar background: dark outline, a dark inner line, almost black fill.</summary>
        private static Pix BarBack()
        {
            var p = new Pix(8, 8);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, Hex("3A2818"));
            Fill(p, 2, Hex("1A120B")); // opaque: no sky tint behind empty bars
            CutCorners(p);
            return p;
        }

        /// <summary>Bar fill (white, tinted per bar): a bright top row, mid tone, a darker bottom row (pixel bevel).</summary>
        private static Pix BarFill()
        {
            var p = new Pix(4, 6);
            var rows = new byte[] { 150, 185, 215, 230, 245, 255 };
            for (var y = 0; y < 6; y++) p.Rect(0, y, 4, 1, new Color32(rows[y], rows[y], rows[y], 255));
            p.Rect(0, 4, 4, 1, new Color32(255, 255, 255, 255));
            p.Rect(0, 5, 4, 1, new Color32(255, 240, 220, 255));
            return p;
        }

        private static Pix TooltipFrame()
        {
            var p = new Pix(12, 12);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, TGold, TGold, TGoldDark, TGoldDark);
            Fill(p, 2, Hex("2A2017")); // panel-2, opaque: linear-space blending shows even 4 % of the sky on dark fills
            CutCorners(p);
            return p;
        }

        /// <summary>Round minimap frame: dark outline, bevelled wood ring, thin gold line, gold studs at N/E/S/W.</summary>
        private static Pix RoundFrame(int size)
        {
            var p = new Pix(size, size);
            var c = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = x - c;
                var dy = y - c;
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                var r = size * 0.5f;
                Color32 col = Clear;
                if (d <= r && d > r - 1.2f) col = TFrameDark;
                else if (d <= r - 1.2f && d > r - 4.2f)
                {
                    var lit = (-dx + dy) / Mathf.Max(0.01f, d); // light from the top-left
                    col = lit > 0.35f ? TFrameLight : lit < -0.35f ? TFrameShade : TFrame;
                }
                else if (d <= r - 4.2f && d > r - 5.2f) col = TGold;
                else if (d <= r - 5.2f && d > r - 6.2f) col = TFrameDark;
                if (col.a > 0) p.Set(x, y, col);
            }

            var mid = size / 2;
            foreach (var s in new[] { (mid - 1, size - 4), (mid - 1, 1), (1, mid - 1), (size - 4, mid - 1) })
            {
                p.Rect(s.Item1, s.Item2, 3, 3, TGold);
                p.Set(s.Item1 + 1, s.Item2 + 1, TGoldLight);
            }

            return p;
        }

        private static Pix Circle(int size)
        {
            var p = new Pix(size, size);
            p.Disc((size - 1) * 0.5f, (size - 1) * 0.5f, size * 0.5f - 5.4f, White);
            return p;
        }

        /// <summary>Level badge: a round gold medallion with a dark centre (the level number is text on top).</summary>
        private static Pix Badge()
        {
            var p = new Pix(22, 22);
            p.Disc(10.5f, 10.5f, 10.9f, TFrameDark);
            p.Disc(10.5f, 10.5f, 9.8f, TGoldDark);
            p.Disc(10.2f, 10.8f, 9.0f, TGold);
            p.Disc(10.5f, 10.5f, 7.6f, TFrameDark);
            p.Disc(10.5f, 10.5f, 6.8f, Hex("2A1A0E"));
            p.Set(4, 16, TGoldLight);
            p.Set(5, 17, TGoldLight);
            p.Set(6, 18, TGoldLight);
            return p;
        }

        /// <summary>Small gold diamond with a dark outline (ornament for headers and the plaque).</summary>
        private static Pix Ornament()
        {
            var p = new Pix(9, 9);
            for (var y = 0; y < 9; y++)
            for (var x = 0; x < 9; x++)
            {
                var d = Mathf.Abs(x - 4) + Mathf.Abs(y - 4);
                if (d <= 2) p.Set(x, y, d == 0 ? TGoldLight : y >= 4 && x <= 4 ? TGoldLight : TGold);
                else if (d == 3) p.Set(x, y, TFrameDark);
            }

            return p;
        }

        /// <summary>Slider knob: a small gold button.</summary>
        private static Pix Knob()
        {
            var p = new Pix(8, 10);
            Fill(p, 0, TFrameDark);
            Ring(p, 1, TGoldLight, TGoldLight, TGoldDark, TGoldDark);
            Fill(p, 2, TGold);
            p.Rect(3, 3, 2, 4, TGoldDark);
            CutCorners(p);
            return p;
        }

        private static Pix CheckMark()
        {
            var p = new Pix(12, 12);
            p.Line(2, 6, 4, 4, TGoldLight);
            p.Line(2, 5, 4, 3, TGold);
            p.Line(4, 4, 9, 9, TGoldLight);
            p.Line(4, 3, 9, 8, TGold);
            p.Outline(TFrameDark);
            return p;
        }

        private static Pix Sparkle()
        {
            var p = new Pix(7, 7);
            p.Rect(3, 0, 1, 7, TGoldLight);
            p.Rect(0, 3, 7, 1, TGoldLight);
            p.Set(3, 3, White);
            p.Set(2, 2, TGold);
            p.Set(4, 4, TGold);
            p.Set(2, 4, TGold);
            p.Set(4, 2, TGold);
            return p;
        }

        /// <summary>White with alpha rising towards the edges (screen-edge damage flash, tinted red).</summary>
        private static Pix Vignette(int size)
        {
            var p = new Pix(size, size);
            var c = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                // Only the outer band: clear inside 60 % (box and round distance), then a soft rise to the edge.
                var dx = Mathf.Abs(x - c) / c;
                var dy = Mathf.Abs(y - c) / c;
                var e = Mathf.Max(Mathf.Max(dx, dy), Mathf.Sqrt(dx * dx + dy * dy) * 0.8f);
                var d = Mathf.Clamp01((e - 0.6f) / 0.4f);
                p.Set(x, y, new Color32(255, 255, 255, (byte)(Mathf.Pow(d, 1.7f) * 255)));
            }

            return p;
        }

        private static Pix Glow(int size)
        {
            var p = new Pix(size, size);
            var c = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                var a = Mathf.Clamp01(1f - d);
                p.Set(x, y, new Color32(255, 255, 255, (byte)(a * a * 255)));
            }

            return p;
        }

        // ---- logo ---------------------------------------------------------------------------------------

        private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['V'] = new[] { "##.....##", "##.....##", "##.....##", ".##...##.", ".##...##.", ".##...##.", "..##.##..", "..##.##..", "...###...", "....#...." },
            ['O'] = new[] { "..####..", ".######.", "##....##", "##....##", "##....##", "##....##", "##....##", "##....##", ".######.", "..####.." },
            ['X'] = new[] { "##.....##", "##.....##", ".##...##.", "..##.##..", "...###...", "...###...", "..##.##..", ".##...##.", "##.....##", "##.....##" },
            ['E'] = new[] { "#######", "#######", "##.....", "##.....", "######.", "######.", "##.....", "##.....", "#######", "#######" },
            ['L'] = new[] { "##.....", "##.....", "##.....", "##.....", "##.....", "##.....", "##.....", "##.....", "#######", "#######" },
            ['H'] = new[] { "##....##", "##....##", "##....##", "##....##", "########", "########", "##....##", "##....##", "##....##", "##....##" },
            ['I'] = new[] { "######", "######", "..##..", "..##..", "..##..", "..##..", "..##..", "..##..", "######", "######" },
            ['M'] = new[] { "##......##", "###....###", "####..####", "##.####.##", "##..##..##", "##......##", "##......##", "##......##", "##......##", "##......##" },
        };

        /// <summary>
        /// "VOXELHEIM": blocky gold letters (light top rows to deep gold at the bottom, bevel highlights and shadows), a brown
        /// and a black outline and a drop shadow; under it a gold rule with diamond ends and crossed swords in the middle.
        /// </summary>
        private static Pix Logo()
        {
            const string word = "VOXELHEIM";
            const int glyphH = 10;
            const int gap = 2;
            var width = 0;
            foreach (var ch in word) width += Glyphs[ch][0].Length + gap;
            width -= gap;
            const int pad = 4;
            const int ornament = 13;
            var p = new Pix(width + pad * 2, glyphH + pad * 2 + ornament);
            var letters = new Pix(p.W, p.H);
            var baseY = ornament + pad; // bottom of the letters
            var x0 = pad;
            foreach (var ch in word)
            {
                var g = Glyphs[ch];
                for (var row = 0; row < glyphH; row++)
                for (var col = 0; col < g[row].Length; col++)
                {
                    if (g[row][col] != '#') continue;
                    var y = baseY + glyphH - 1 - row;
                    Color32 c = row <= 1 ? TGoldLight : row <= 5 ? TGold : row <= 7 ? Hex("D49A34") : Hex("A8701F");
                    letters.Set(x0 + col, y, c);
                }

                x0 += g[0].Length + gap;
            }

            // Bevel: lit top edges, dark bottom edges.
            var bevel = new Pix(p.W, p.H);
            for (var y = 0; y < p.H; y++)
            for (var x = 0; x < p.W; x++)
            {
                var c = letters.Get(x, y);
                if (c.a == 0) continue;
                if (letters.Get(x, y + 1).a == 0) c = Hex("FFF3C8");
                else if (letters.Get(x, y - 1).a == 0) c = Hex("7A4E14");
                else if (letters.Get(x - 1, y).a == 0 && y > baseY + 4) c = Hex("FFE7A8");
                bevel.Set(x, y, c);
            }

            // Ornament: a rule with diamond ends and crossed swords.
            var rule = new Pix(p.W, p.H);
            var ruleY = 6;
            var left = pad + 6;
            var right = p.W - pad - 7;
            var mid = p.W / 2;
            for (var x = left; x <= right; x++)
            {
                if (Mathf.Abs(x - mid) < 8) continue;
                rule.Set(x, ruleY, TGold);
                rule.Set(x, ruleY - 1, TGoldDeep);
            }

            foreach (var cx in new[] { left - 2, right + 2, mid - 9, mid + 9 })
            {
                for (var dy = -2; dy <= 2; dy++)
                for (var dx = -2; dx <= 2; dx++)
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) <= 2) rule.Set(cx + dx, ruleY + dy, Mathf.Abs(dx) + Mathf.Abs(dy) == 0 ? TGoldLight : TGold);
            }

            // Crossed swords (blades up), hilts gold, grips brown.
            for (var i = 0; i < 11; i++)
            {
                rule.Set(mid - 5 + i, 1 + i, Iron);
                rule.Set(mid + 5 - i, 1 + i, White);
            }

            rule.Set(mid - 5, 1, Leather);
            rule.Set(mid + 5, 1, Leather);
            rule.Set(mid - 4, 2, Leather);
            rule.Set(mid + 4, 2, Leather);
            foreach (var hx in new[] { (mid - 5, 4), (mid - 3, 2), (mid + 5, 4), (mid + 3, 2) }) rule.Set(hx.Item1, hx.Item2, TGold);
            rule.Set(mid - 4, 3, TGoldLight);
            rule.Set(mid + 4, 3, TGoldLight);

            // Compose: shadow, black outline, brown outline, letters.
            var shape = new Pix(p.W, p.H);
            for (var y = 0; y < p.H; y++)
            for (var x = 0; x < p.W; x++)
            {
                var c = bevel.Get(x, y);
                if (c.a == 0) c = rule.Get(x, y);
                if (c.a > 0) shape.Set(x, y, c);
            }

            var brown = Dilate(shape, Hex("3B220C"));
            var black = Dilate(brown, TFrameDark);
            for (var y = 0; y < p.H; y++)
            for (var x = 0; x < p.W; x++)
            {
                if (black.Get(x + 1, y + 2).a > 0) p.Set(x, y, Hex("0D0906", 150)); // drop shadow (down-right)
            }

            Over(p, black);
            Over(p, brown);
            Over(p, shape);
            return p;
        }

        private static Pix Dilate(Pix src, Color32 ring)
        {
            var d = new Pix(src.W, src.H);
            for (var y = 0; y < src.H; y++)
            for (var x = 0; x < src.W; x++)
            {
                var c = src.Get(x, y);
                if (c.a > 0)
                {
                    d.Set(x, y, c);
                    continue;
                }

                for (var j = -1; j <= 1; j++)
                for (var i = -1; i <= 1; i++)
                {
                    if (src.Get(x + i, y + j).a > 0)
                    {
                        d.Set(x, y, ring);
                        goto next;
                    }
                }

                next: ;
            }

            return d;
        }

        private static void Over(Pix dst, Pix src)
        {
            for (var y = 0; y < dst.H; y++)
            for (var x = 0; x < dst.W; x++)
            {
                var c = src.Get(x, y);
                if (c.a > 0) dst.Set(x, y, c);
            }
        }

        // ---- review sheet -------------------------------------------------------------------------------

        /// <summary>Every generated sprite, 4x, on a dark background: Logs/polish/ui_sprite_sheet.png (review only, not an asset).</summary>
        private static void WriteSheet()
        {
            const int scale = 4;
            const int cell = 80 * scale / 4 + 8;
            var columns = 12;
            var logo = Sheet.Find(s => s.name == "ui_logo").pix;
            var rows = (Sheet.Count + columns - 1) / columns;
            var w = columns * cell;
            var h = rows * cell + (logo != null ? logo.H * scale + 16 : 0);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var bg = new Color32(52, 70, 58, 255);
            var px = new Color32[w * h];
            for (var i = 0; i < px.Length; i++) px[i] = bg;
            void Blit(Pix pix, int ox, int oy, int k)
            {
                for (var y = 0; y < pix.H * k; y++)
                for (var x = 0; x < pix.W * k; x++)
                {
                    var tx = ox + x;
                    var ty = oy + y;
                    if (tx < 0 || ty < 0 || tx >= w || ty >= h) continue;
                    var c = pix.Get(x / k, y / k);
                    if (c.a == 0) continue;
                    var a = c.a / 255f;
                    var b = px[ty * w + tx];
                    px[ty * w + tx] = new Color32((byte)(c.r * a + b.r * (1 - a)), (byte)(c.g * a + b.g * (1 - a)), (byte)(c.b * a + b.b * (1 - a)), 255);
                }
            }

            for (var i = 0; i < Sheet.Count; i++)
            {
                var pix = Sheet[i].pix;
                if (Sheet[i].name == "ui_logo") continue;
                var k = Mathf.Max(1, Mathf.Min(scale, (cell - 8) / Mathf.Max(pix.W, pix.H)));
                Blit(pix, (i % columns) * cell + 4, h - (i / columns + 1) * cell + 4, k);
            }

            if (logo != null) Blit(logo, 8, 8, scale);
            tex.SetPixels32(px);
            tex.Apply();
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "polish"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "ui_sprite_sheet.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
