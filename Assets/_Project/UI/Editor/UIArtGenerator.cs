using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Generates the small pixel-art UI sprites (panel, button, slot, frame, item icons) from code,
    /// using only voxel_kit palette colours. Reproducible: re-running overwrites the PNGs.
    /// </summary>
    public static partial class UIArtGenerator
    {
        public const string SpriteFolder = "Assets/_Project/UI/Art/Sprites";
        private const int SpritePixelsPerUnit = 25; // 1 sprite pixel = 4 canvas units for sliced borders

        // voxel_kit PALETTE
        private static readonly Color32 Black = Hex("26262B");
        private static readonly Color32 Gold = Hex("F2C230");
        private static readonly Color32 WoodDark = Hex("6B4224");
        private static readonly Color32 Wood = Hex("9A6332");
        private static readonly Color32 Plank = Hex("C08A4E");
        private static readonly Color32 HairBrown = Hex("5A3A22");
        private static readonly Color32 Leather = Hex("8B5A2B");
        private static readonly Color32 Iron = Hex("B9C0C9");
        private static readonly Color32 IronDark = Hex("707884");
        private static readonly Color32 White = Hex("F4F4F0");
        private static readonly Color32 Stone = Hex("8E8E99");
        private static readonly Color32 StoneDark = Hex("5F5F6B");
        private static readonly Color32 OreRust = Hex("B5652B");
        private static readonly Color32 ClothRed = Hex("C8382E");
        private static readonly Color32 FlowerRed = Hex("E2483D");
        private static readonly Color32 ClothBlue = Hex("2F6FC0");
        private static readonly Color32 Water = Hex("3FA7E0");
        private static readonly Color32 Arcane = Hex("8E7CF0");
        private static readonly Color32 LeafGreen = Hex("4CAF3F");
        private static readonly Color32 Clear = new Color32(0, 0, 0, 0);

        // Design tokens (AGENT_COMMON.md "Visual direction", documented in UI/DESIGN_SYSTEM.md).
        internal static readonly Color32 TPanel = Hex("1B140E", 222);
        internal static readonly Color32 TPanel2 = Hex("2A2017", 232);
        internal static readonly Color32 TFrameDark = Hex("0D0906");
        internal static readonly Color32 TFrame = Hex("6B4A2B");
        internal static readonly Color32 TFrameLight = Hex("A57A45");
        internal static readonly Color32 TFrameShade = Hex("4A321D");
        internal static readonly Color32 TGold = Hex("E8B64C");
        internal static readonly Color32 TGoldLight = Hex("FFD98A");
        internal static readonly Color32 TGoldDark = Hex("B5832F");
        internal static readonly Color32 TGoldDeep = Hex("8A5A1E");
        internal static readonly Color32 TText = Hex("F2E6CC");
        internal static readonly Color32 TFace = Hex("4A3420");
        internal static readonly Color32 TFaceLight = Hex("6A4B2E");
        internal static readonly Color32 TFaceDark = Hex("2E2015");
        internal static readonly Color32 THp = Hex("D8442F");
        internal static readonly Color32 TMp = Hex("3E84E0");
        internal static readonly Color32 TXp = Hex("7DC24A");

        /// <summary>1 sprite pixel = 3 canvas units at the 1080 reference (big frames: panels, buttons, logo plates).</summary>
        public const float FramePpu = 100f / 3f;

        /// <summary>Writes and imports every sprite; returns them by file name without extension.</summary>
        public static Dictionary<string, Sprite> GenerateAll()
        {
            Directory.CreateDirectory(SpriteFolder);
            var result = new Dictionary<string, Sprite>();
            Sheet.Clear();

            // ---- design system frames (9-slice, point filtered) ----
            Save(result, "ui_panel", PanelFrame(), new Vector4(5, 5, 5, 5), FramePpu);
            Save(result, "ui_well", WellFrame(), new Vector4(3, 3, 3, 3), FramePpu);
            Save(result, "ui_button", ButtonFrame(TGold, TGoldLight, TGoldDark, TFace, TFaceLight, TFaceDark), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_button_hover", ButtonFrame(TGoldLight, Hex("FFF0C4"), TGold, Hex("5A4029"), Hex("7C5935"), TFace), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_button_pressed", ButtonFrame(TGoldDark, TGold, TGoldDeep, TFaceDark, Hex("231810"), TFace), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_button_disabled", ButtonFrame(Hex("6B5A44"), Hex("7E6B52"), Hex("4E4132"), Hex("2E241B"), Hex("3A2E22"), Hex("241B14")), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_button_primary", ButtonFrame(TGoldDeep, TGoldLight, Hex("6E4612"), TGold, Hex("FFE6A6"), Hex("C8902E"), true), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_button_primary_hover", ButtonFrame(TGoldDeep, Hex("FFF0C4"), Hex("6E4612"), Hex("F5C862"), Hex("FFF0C4"), Hex("D49A34"), true), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_button_primary_pressed", ButtonFrame(TGoldDeep, TGold, Hex("6E4612"), Hex("C8902E"), TGoldDark, TGold, true), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_tab", ButtonFrame(TFrame, TFrameLight, TFrameShade, Hex("2E2116"), Hex("3E2D1E"), Hex("231810")), new Vector4(4, 4, 4, 4), FramePpu);
            Save(result, "ui_slot", SlotFrame(), new Vector4(3, 3, 3, 3), FramePpu);
            Save(result, "ui_slot_rarity", RarityRing(), new Vector4(3, 3, 3, 3), FramePpu);
            Save(result, "ui_frame", Outline1(Hex("FFFFFF")), new Vector4(3, 3, 3, 3), FramePpu);
            Save(result, "ui_bar_back", BarBack(), new Vector4(2, 2, 2, 2), FramePpu);
            Save(result, "ui_bar_fill", BarFill(), Vector4.zero, FramePpu);
            Save(result, "ui_tooltip", TooltipFrame(), new Vector4(3, 3, 3, 3), FramePpu);
            Save(result, "ui_round_frame", RoundFrame(72), Vector4.zero, FramePpu);
            Save(result, "ui_circle", Circle(72), Vector4.zero, FramePpu);
            Save(result, "ui_badge", Badge(), Vector4.zero, FramePpu);
            Save(result, "ui_ornament", Ornament(), Vector4.zero, FramePpu);
            Save(result, "ui_knob", Knob(), Vector4.zero, FramePpu);
            Save(result, "ui_check", CheckMark(), Vector4.zero, FramePpu);
            Save(result, "ui_white", Solid(4, White), Vector4.zero);
            Save(result, "ui_coin", Coin(), Vector4.zero);
            Save(result, "ui_logo", Logo(), Vector4.zero, FramePpu);
            // Smooth (bilinear) helpers for effects: screen-edge flash and the level-up glow.
            Save(result, "ui_vignette", Vignette(64), new Vector4(0, 0, 0, 0), 100f, FilterMode.Bilinear);
            Save(result, "ui_glow", Glow(32), Vector4.zero, 100f, FilterMode.Bilinear);
            Save(result, "ui_sparkle", Sparkle(), Vector4.zero, FramePpu);

            // ---- item icons ----
            Save(result, "ui_icon_wood", IconWood(), Vector4.zero);
            Save(result, "ui_icon_stone", IconStone(false), Vector4.zero);
            Save(result, "ui_icon_iron_ore", IconStone(true), Vector4.zero);
            Save(result, "ui_icon_sword", IconSword(), Vector4.zero);
            Save(result, "ui_icon_axe", IconAxe(), Vector4.zero);
            Save(result, "ui_icon_staff", IconStaff(), Vector4.zero);
            Save(result, "ui_icon_potion_health", IconPotion(FlowerRed, ClothRed), Vector4.zero);
            Save(result, "ui_icon_potion_mana", IconPotion(Water, ClothBlue), Vector4.zero);
            Save(result, "ui_icon_knight_sword", IconKnightSword(), Vector4.zero);
            Save(result, "ui_icon_hunter_axe", IconHunterAxe(), Vector4.zero);
            Save(result, "ui_icon_rune_staff", IconRuneStaff(), Vector4.zero);

            // ---- interface icons (16x16) ----
            Save(result, "ui_icon_bag", IconBag(), Vector4.zero);
            Save(result, "ui_icon_menu", IconPause(), Vector4.zero);
            Save(result, "ui_icon_shop", IconShop(), Vector4.zero);
            Save(result, "ui_icon_all", IconAll(), Vector4.zero);
            Save(result, "ui_icon_spellbook", IconSpellbook(), Vector4.zero);
            Save(result, "ui_icon_close", IconClose(), Vector4.zero);
            foreach (var icon in InterfaceIcons()) Save(result, icon.Key, icon.Value, Vector4.zero);

            // ---- minimap marks ----
            Save(result, "ui_map_arrow", MapArrow(), Vector4.zero);
            Save(result, "ui_map_dot", MapDot(), Vector4.zero);
            Save(result, "ui_map_quest", MapQuest(), Vector4.zero);
            Save(result, "ui_map_door", MapDoor(), Vector4.zero);
            Save(result, "ui_map_skull", MapSkull(), Vector4.zero);
            Save(result, "ui_map_target", MapTarget(), Vector4.zero);
            WriteSheet();
            return result;
        }

        // ---- stage 6: new weapons (16x16, y up) ------------------------------------------------

        /// <summary>Knight's Blade: the sword with a longer, brighter blade, a blue grip and a gold cross-guard.</summary>
        private static Pix IconKnightSword()
        {
            var p = new Pix(16, 16);
            p.Line(5, 5, 14, 14, Iron);
            p.Line(5, 6, 13, 14, White);
            p.Line(6, 5, 14, 13, IronDark);
            p.Line(1, 7, 7, 1, Gold);
            p.Line(2, 7, 7, 2, Gold);
            p.Line(2, 2, 4, 4, ClothBlue);
            p.Set(1, 1, Gold);
            p.Set(0, 0, Gold);
            p.Outline(Black);
            return p;
        }

        /// <summary>Hunter's Axe: a dark double-sided head with a green leather wrap on the haft.</summary>
        private static Pix IconHunterAxe()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 11.5f, 3.6f, IronDark);
            p.Disc(12.5f, 9.5f, 2.2f, IronDark);
            p.ForEach((x, y, c) => c.a > 0 && x <= 5 ? Iron : c);
            p.Line(2, 1, 11, 13, Wood);
            p.Line(3, 1, 12, 13, WoodDark);
            p.Line(3, 3, 5, 6, LeafGreen);
            p.Line(4, 3, 6, 6, LeafGreen);
            p.Outline(Black);
            return p;
        }

        /// <summary>Rune Staff: dark wood, a glowing arcane crystal and rune marks along the shaft.</summary>
        private static Pix IconRuneStaff()
        {
            var p = new Pix(16, 16);
            p.Line(1, 1, 9, 9, WoodDark);
            p.Line(2, 1, 10, 9, HairBrown);
            p.Set(4, 4, Arcane);
            p.Set(6, 6, Arcane);
            p.Rect(10, 9, 2, 2, Gold);
            p.Disc(12.2f, 12.4f, 2.9f, Arcane);
            p.Disc(12.6f, 12.8f, 1.3f, Water);
            p.Set(12, 13, White);
            p.Outline(Black);
            return p;
        }

        // ---- stage 6: minimap marks (16x16, y up) -----------------------------------------------

        /// <summary>Player arrow pointing up (north = the facing direction at rotation 0).</summary>
        private static Pix MapArrow()
        {
            var p = new Pix(16, 16);
            for (var y = 2; y <= 14; y++)
            {
                var half = (14 - y) * 0.5f;
                if (y < 5) half = Mathf.Max(0f, half - (5 - y) * 2.2f);
                for (var x = 0; x < 16; x++)
                {
                    if (Mathf.Abs(x - 7.5f) <= half + 0.01f) p.Set(x, y, White);
                }
            }

            p.Rect(6, 2, 4, 3, Clear);
            p.Outline(Black);
            return p;
        }

        private static Pix MapDot()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 7.5f, 4.6f, White);
            p.Outline(Black);
            return p;
        }

        /// <summary>Quest giver: "!".</summary>
        private static Pix MapQuest()
        {
            var p = new Pix(16, 16);
            p.Rect(6, 6, 4, 8, White);
            p.Rect(6, 1, 4, 3, White);
            p.Outline(Black);
            return p;
        }

        /// <summary>Dungeon entrance / stairs: an arched door.</summary>
        private static Pix MapDoor()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 9.5f, 5.5f, White);
            p.Rect(2, 1, 12, 9, White);
            p.Rect(5, 1, 6, 8, Black);
            p.Disc(7.5f, 9f, 2.6f, Black);
            p.Outline(Black);
            return p;
        }

        private static Pix MapSkull()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 9.5f, 5.6f, White);
            p.Rect(4, 2, 8, 4, White);
            p.Rect(4, 8, 3, 3, Black);
            p.Rect(9, 8, 3, 3, Black);
            p.Set(7, 6, Black);
            p.Set(8, 6, Black);
            p.Rect(5, 2, 1, 2, Black);
            p.Rect(7, 2, 2, 2, Black);
            p.Rect(10, 2, 1, 2, Black);
            p.Outline(Black);
            return p;
        }

        /// <summary>Objective: a ring with a centre dot.</summary>
        private static Pix MapTarget()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 7.5f, 6.6f, White);
            p.Disc(7.5f, 7.5f, 4.4f, Clear);
            p.Disc(7.5f, 7.5f, 2.2f, White);
            p.Outline(Black);
            return p;
        }

        // ---- frames (HUD v2) ------------------------------------------------------------------

        // ---- HUD v2 icons (16x16, y up) -------------------------------------------------------

        private static Pix IconBag()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 5.5f, 5.2f, Leather);
            p.Rect(3, 5, 10, 4, Leather);
            p.Rect(5, 10, 6, 2, Leather);
            p.Rect(4, 12, 8, 2, Wood);
            p.Rect(6, 7, 4, 3, Plank);
            p.Set(7, 8, Gold);
            p.Set(8, 8, Gold);
            p.ForEach((x, y, c) => c.a > 0 && y < 3 ? WoodDark : c);
            p.Outline(Black);
            return p;
        }

        private static Pix IconShop()
        {
            // Anvil.
            var p = new Pix(16, 16);
            p.Rect(2, 9, 12, 3, Iron);
            p.Rect(1, 10, 2, 2, Iron);
            p.Rect(5, 5, 6, 4, IronDark);
            p.Rect(3, 2, 10, 3, IronDark);
            p.Rect(3, 11, 10, 1, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconAll()
        {
            var p = new Pix(16, 16);
            foreach (var x in new[] { 2, 9 })
            foreach (var y in new[] { 2, 9 })
                p.Rect(x, y, 5, 5, Stone);
            p.Outline(Black);
            return p;
        }

        private static Pix IconSpellbook()
        {
            var p = new Pix(16, 16);
            p.Rect(3, 2, 10, 12, ClothBlue);
            p.Rect(4, 2, 1, 12, Hex("1F4A84"));
            p.Rect(11, 3, 2, 10, White);
            p.Disc(8f, 8f, 2.4f, Arcane);
            p.Set(8, 8, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconClose()
        {
            var p = new Pix(16, 16);
            p.Line(3, 3, 12, 12, White);
            p.Line(4, 3, 12, 11, White);
            p.Line(3, 12, 12, 3, White);
            p.Line(3, 11, 11, 3, White);
            p.Outline(Black);
            return p;
        }

        private static Pix Solid(int size, Color32 color)
        {
            var p = new Pix(size, size);
            p.Rect(0, 0, size, size, color);
            return p;
        }

        private static Pix Coin()
        {
            var p = new Pix(12, 12);
            p.Disc(5.5f, 5.5f, 4.6f, Gold);
            p.Disc(5.5f, 5.5f, 2.6f, Plank);
            p.Rect(5, 4, 2, 4, Gold);
            p.Set(3, 8, White);
            p.Outline(Black);
            return p;
        }

        // ---- item icons (16x16, y up) ------------------------------------------------------

        private static Pix IconWood()
        {
            var p = new Pix(16, 16);
            p.Rect(1, 2, 11, 4, Wood);
            p.Rect(2, 3, 9, 1, WoodDark);
            p.Disc(12f, 4f, 2.2f, Plank);
            p.Set(12, 4, WoodDark);
            p.Rect(3, 8, 9, 4, Wood);
            p.Rect(4, 10, 7, 1, WoodDark);
            p.Disc(12.5f, 10f, 2.2f, Plank);
            p.Set(12, 10, WoodDark);
            p.Set(6, 12, Leather);
            p.Outline(Black);
            return p;
        }

        private static Pix IconStone(bool ore)
        {
            var p = new Pix(16, 16);
            var baseColor = ore ? StoneDark : Stone;
            var shade = ore ? Black : StoneDark;
            p.Disc(7.5f, 6.5f, 5.6f, baseColor);
            p.ForEach((x, y, c) => c.a > 0 && (y < 4 || x > 11) ? shade : c);
            p.Rect(0, 0, 16, 2, Clear);
            if (ore)
            {
                foreach (var s in new[] { (5, 5), (6, 5), (9, 8), (10, 8), (9, 9), (5, 9), (11, 5) }) p.Set(s.Item1, s.Item2, OreRust);
                foreach (var s in new[] { (7, 7), (4, 7), (10, 10) }) p.Set(s.Item1, s.Item2, Iron);
            }
            else
            {
                foreach (var s in new[] { (5, 9), (6, 9), (5, 8), (7, 10) }) p.Set(s.Item1, s.Item2, White);
            }

            p.Outline(Black);
            return p;
        }

        private static Pix IconSword()
        {
            var p = new Pix(16, 16);
            p.Line(5, 5, 13, 13, Iron);
            p.Line(5, 6, 12, 13, White);
            p.Line(6, 5, 13, 12, IronDark);
            p.Set(14, 14, Iron);
            p.Line(2, 6, 6, 2, Gold);
            p.Line(3, 6, 6, 3, Gold);
            p.Line(2, 2, 3, 3, Leather);
            p.Set(1, 1, Gold);
            p.Outline(Black);
            return p;
        }

        private static Pix IconAxe()
        {
            var p = new Pix(16, 16);
            p.Disc(8f, 11.5f, 3.4f, Iron);
            p.ForEach((x, y, c) => c.a > 0 && x <= 5 ? White : c);
            p.Line(2, 1, 11, 13, Wood);
            p.Line(3, 1, 12, 13, WoodDark);
            p.Set(11, 14, IronDark);
            p.Set(12, 14, IronDark);
            p.Outline(Black);
            return p;
        }

        private static Pix IconStaff()
        {
            var p = new Pix(16, 16);
            p.Line(2, 1, 9, 9, Wood);
            p.Line(3, 1, 10, 9, WoodDark);
            p.Set(9, 10, Gold);
            p.Set(10, 10, Gold);
            p.Set(11, 9, Gold);
            p.Disc(11.8f, 12f, 2.7f, Arcane);
            p.Set(11, 13, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconPotion(Color32 light, Color32 dark)
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 5.5f, 4.7f, dark);
            p.Disc(7f, 6f, 3.2f, light);
            p.Rect(6, 9, 4, 3, White);
            p.Rect(6, 12, 4, 2, Wood);
            p.Set(5, 7, White);
            p.Set(5, 6, White);
            p.Outline(Black);
            return p;
        }

        // ---- writing ----------------------------------------------------------------------------

        private static void Save(Dictionary<string, Sprite> result, string name, Pix pix, Vector4 border, float pixelsPerUnit = SpritePixelsPerUnit,
            FilterMode filter = FilterMode.Point)
        {
            Sheet.Add((name, pix));
            var path = $"{SpriteFolder}/{name}.png";
            File.WriteAllBytes(path, pix.EncodePng());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = pixelsPerUnit;
            importer.spriteBorder = border;
            importer.filterMode = filter;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException("Sprite import failed: " + path);
            result[name] = sprite;
        }

        internal static Color32 Hex(string hex, byte alpha = 255)
        {
            return new Color32(Convert.ToByte(hex.Substring(0, 2), 16), Convert.ToByte(hex.Substring(2, 2), 16),
                Convert.ToByte(hex.Substring(4, 2), 16), alpha);
        }

        /// <summary>Tiny pixel canvas, origin bottom-left.</summary>
        internal sealed class Pix
        {
            private readonly int _w;
            private readonly int _h;
            private readonly Color32[] _px;

            public Pix(int w, int h)
            {
                _w = w;
                _h = h;
                _px = new Color32[w * h];
            }

            public void Set(int x, int y, Color32 c)
            {
                if (x >= 0 && y >= 0 && x < _w && y < _h) _px[y * _w + x] = c;
            }

            public int W => _w;
            public int H => _h;

            public Color32 Get(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h ? _px[y * _w + x] : Clear;

            public void Rect(int x, int y, int w, int h, Color32 c)
            {
                for (var j = y; j < y + h; j++)
                for (var i = x; i < x + w; i++) Set(i, j, c);
            }

            public void Disc(float cx, float cy, float r, Color32 c)
            {
                for (var y = 0; y < _h; y++)
                for (var x = 0; x < _w; x++)
                {
                    var dx = x - cx;
                    var dy = y - cy;
                    if (dx * dx + dy * dy <= r * r) Set(x, y, c);
                }
            }

            public void Line(int x0, int y0, int x1, int y1, Color32 c)
            {
                int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
                int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
                var err = dx + dy;
                while (true)
                {
                    Set(x0, y0, c);
                    if (x0 == x1 && y0 == y1) break;
                    var e2 = 2 * err;
                    if (e2 >= dy)
                    {
                        err += dy;
                        x0 += sx;
                    }

                    if (e2 <= dx)
                    {
                        err += dx;
                        y0 += sy;
                    }
                }
            }

            public void ForEach(Func<int, int, Color32, Color32> map)
            {
                for (var y = 0; y < _h; y++)
                for (var x = 0; x < _w; x++) _px[y * _w + x] = map(x, y, _px[y * _w + x]);
            }

            /// <summary>Black outline around every opaque pixel (8-neighbourhood).</summary>
            public void Outline(Color32 c)
            {
                var copy = (Color32[])_px.Clone();
                for (var y = 0; y < _h; y++)
                for (var x = 0; x < _w; x++)
                {
                    if (copy[y * _w + x].a > 0) continue;
                    var near = false;
                    for (var j = -1; j <= 1 && !near; j++)
                    for (var i = -1; i <= 1 && !near; i++)
                    {
                        var nx = x + i;
                        var ny = y + j;
                        if (nx >= 0 && ny >= 0 && nx < _w && ny < _h && copy[ny * _w + nx].a > 0) near = true;
                    }

                    if (near) _px[y * _w + x] = c;
                }
            }

            public byte[] EncodePng()
            {
                var texture = new Texture2D(_w, _h, TextureFormat.RGBA32, false);
                texture.SetPixels32(_px);
                texture.Apply();
                var png = texture.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(texture);
                return png;
            }
        }
    }
}
