using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>Interface icons (16x16, y up, black outline): stats, tabs, settings, quest, cooldown, actions.</summary>
    public static partial class UIArtGenerator
    {
        private static readonly Color32 BlueDark = Hex("1B3A6B");
        private static readonly Color32 RedDark = Hex("7A1D14");
        private static readonly Color32 GreenDark = Hex("2F5A1A");
        private static readonly Color32 Green = Hex("7DC24A");
        private static readonly Color32 Paper = Hex("EAD9AE");
        private static readonly Color32 PaperDark = Hex("BFA16A");

        private static IEnumerable<KeyValuePair<string, Pix>> InterfaceIcons()
        {
            yield return Icon("ui_icon_heart", IconHeart());
            yield return Icon("ui_icon_mana", IconManaDrop());
            yield return Icon("ui_icon_xp", IconXpStar());
            yield return Icon("ui_icon_physical", IconFist());
            yield return Icon("ui_icon_magic", IconMagic());
            yield return Icon("ui_icon_defense", IconShield());
            yield return Icon("ui_icon_speed", IconBoot());
            yield return Icon("ui_icon_quest", IconScroll());
            yield return Icon("ui_icon_gear", IconGear());
            yield return Icon("ui_icon_graphics", IconMonitor());
            yield return Icon("ui_icon_sound", IconSpeaker());
            yield return Icon("ui_icon_controls", IconGamepad());
            yield return Icon("ui_icon_language", IconGlobe());
            yield return Icon("ui_icon_save", IconChest());
            yield return Icon("ui_icon_hourglass", IconHourglass());
            yield return Icon("ui_icon_play", IconPlay());
            yield return Icon("ui_icon_exit", IconDoor());
            yield return Icon("ui_icon_back", IconBack());
            yield return Icon("ui_icon_ad", IconAd());
            yield return Icon("ui_icon_revive", IconRevive());
            yield return Icon("ui_icon_character", IconHelmet());
            yield return Icon("ui_icon_progress", IconProgress());
            yield return Icon("ui_icon_trash", IconTrash());
            yield return Icon("ui_icon_restart", IconRestart());
            yield return Icon("ui_icon_continue", IconContinue());
            yield return Icon("ui_icon_lock", IconLock());
            yield return Icon("ui_icon_warning", IconWarning());
            yield return Icon("ui_icon_race_human", IconRaceHuman());
            yield return Icon("ui_icon_race_elf", IconRaceElf());
            yield return Icon("ui_icon_race_orc", IconRaceOrc());
        }

        private static KeyValuePair<string, Pix> Icon(string name, Pix p) => new KeyValuePair<string, Pix>(name, p);

        private static Pix IconPause()
        {
            var p = new Pix(16, 16);
            p.Rect(4, 3, 3, 10, White);
            p.Rect(9, 3, 3, 10, White);
            p.Rect(6, 3, 1, 10, Stone);
            p.Rect(11, 3, 1, 10, Stone);
            p.Outline(Black);
            return p;
        }

        private static Pix IconHeart()
        {
            var p = new Pix(16, 16);
            p.Disc(5f, 10f, 3.3f, THp);
            p.Disc(10.5f, 10f, 3.3f, THp);
            for (var y = 2; y <= 10; y++)
            {
                var half = (y - 2) * 0.8f + 0.5f;
                for (var x = 0; x < 16; x++)
                    if (Mathf.Abs(x - 7.75f) <= half) p.Set(x, y, THp);
            }

            p.ForEach((x, y, c) => c.a > 0 && (x + (12 - y) > 16) ? RedDark : c);
            p.Set(4, 11, White);
            p.Set(5, 12, White);
            p.Set(4, 10, Hex("F08A78"));
            p.Outline(Black);
            return p;
        }

        private static Pix IconManaDrop()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 6f, 4.4f, TMp);
            for (var y = 6; y <= 14; y++)
            {
                var half = (14 - y) * 0.5f;
                for (var x = 0; x < 16; x++)
                    if (Mathf.Abs(x - 7.5f) <= half) p.Set(x, y, TMp);
            }

            p.ForEach((x, y, c) => c.a > 0 && x > 8 && y < 7 ? BlueDark : c);
            p.Set(5, 7, White);
            p.Set(5, 6, White);
            p.Set(6, 9, Hex("9CC6FF"));
            p.Outline(Black);
            return p;
        }

        private static Pix IconXpStar()
        {
            var p = new Pix(16, 16);
            for (var y = 0; y < 16; y++)
            for (var x = 0; x < 16; x++)
            {
                var dx = x - 7.5f;
                var dy = y - 7.5f;
                var a = Mathf.Atan2(dy, dx);
                var r = Mathf.Sqrt(dx * dx + dy * dy);
                var star = 3.2f + 3.6f * Mathf.Pow(Mathf.Abs(Mathf.Cos(2.5f * (a - Mathf.PI / 2f))), 2.2f);
                if (r <= star) p.Set(x, y, y > 8 ? Hex("B8E986") : Green);
            }

            p.Set(7, 8, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconFist()
        {
            // A sword upright: physical power.
            var p = new Pix(16, 16);
            p.Rect(7, 6, 2, 8, Iron);
            p.Rect(7, 6, 1, 8, White);
            p.Set(7, 14, White);
            p.Rect(4, 5, 8, 1, TGold);
            p.Rect(7, 2, 2, 3, Leather);
            p.Rect(7, 1, 2, 1, TGold);
            p.Outline(Black);
            return p;
        }

        private static Pix IconMagic()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 6f, 4.2f, Arcane);
            for (var y = 6; y <= 14; y++)
            {
                var half = (14 - y) * 0.45f;
                for (var x = 0; x < 16; x++)
                    if (Mathf.Abs(x - 7.5f - (y - 6) * 0.25f) <= half) p.Set(x, y, Arcane);
            }

            p.Disc(7.5f, 5.5f, 2.2f, Hex("C9B8FF"));
            p.Set(7, 5, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconShield()
        {
            var p = new Pix(16, 16);
            for (var y = 1; y <= 14; y++)
            {
                var half = y >= 7 ? 5.5f : 5.5f - (7 - y) * 0.85f;
                for (var x = 0; x < 16; x++)
                    if (Mathf.Abs(x - 7.5f) <= half) p.Set(x, y, x < 8 ? Iron : IronDark);
            }

            p.Rect(7, 2, 2, 12, TGold);
            p.Rect(3, 9, 10, 2, TGold);
            p.Set(4, 13, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconBoot()
        {
            var p = new Pix(16, 16);
            p.Rect(5, 5, 5, 9, Leather);
            p.Rect(5, 2, 9, 4, Leather);
            p.Rect(5, 2, 9, 1, WoodDark);
            p.Rect(5, 12, 5, 2, Wood);
            p.Rect(1, 9, 3, 1, White);
            p.Rect(2, 6, 2, 1, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconScroll()
        {
            var p = new Pix(16, 16);
            p.Rect(3, 3, 10, 10, Paper);
            p.Rect(2, 12, 12, 2, PaperDark);
            p.Rect(2, 2, 12, 2, PaperDark);
            for (var i = 0; i < 3; i++) p.Rect(5, 9 - i * 2, 6 - (i == 2 ? 2 : 0), 1, WoodDark);
            p.Set(11, 5, ClothRed);
            p.Set(12, 5, ClothRed);
            p.Outline(Black);
            return p;
        }

        private static Pix IconGear()
        {
            var p = new Pix(16, 16);
            for (var y = 0; y < 16; y++)
            for (var x = 0; x < 16; x++)
            {
                var dx = x - 7.5f;
                var dy = y - 7.5f;
                var r = Mathf.Sqrt(dx * dx + dy * dy);
                var a = Mathf.Atan2(dy, dx);
                var teeth = Mathf.Cos(a * 8f) > 0.2f ? 6.6f : 5.0f;
                if (r <= teeth && r > 2.2f) p.Set(x, y, dy > 0 ? Iron : IronDark);
            }

            p.Outline(Black);
            return p;
        }

        private static Pix IconMonitor()
        {
            var p = new Pix(16, 16);
            p.Rect(1, 5, 14, 9, IronDark);
            p.Rect(2, 6, 12, 7, Water);
            p.Rect(2, 6, 12, 2, LeafGreen);
            p.Disc(10f, 11f, 1.4f, Hex("FFE9A0"));
            p.Rect(7, 3, 2, 2, IronDark);
            p.Rect(4, 2, 8, 1, IronDark);
            p.Outline(Black);
            return p;
        }

        private static Pix IconSpeaker()
        {
            var p = new Pix(16, 16);
            p.Rect(2, 6, 3, 4, Iron);
            for (var i = 0; i < 4; i++) p.Rect(5 + i, 6 - i, 1, 4 + i * 2, Iron);
            p.Set(11, 8, White);
            p.Set(11, 7, White);
            p.Rect(12, 5, 1, 6, White);
            p.Set(13, 4, White);
            p.Set(13, 11, White);
            p.Rect(14, 6, 1, 4, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconGamepad()
        {
            var p = new Pix(16, 16);
            p.Rect(2, 5, 12, 6, IronDark);
            p.Disc(3f, 5.5f, 2.2f, IronDark);
            p.Disc(12.5f, 5.5f, 2.2f, IronDark);
            p.Rect(4, 7, 3, 1, White);
            p.Rect(5, 6, 1, 3, White);
            p.Set(11, 8, ClothRed);
            p.Set(12, 7, TGold);
            p.Set(10, 7, Water);
            p.Set(11, 6, LeafGreen);
            p.Outline(Black);
            return p;
        }

        private static Pix IconGlobe()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 7.5f, 6.4f, Water);
            p.Rect(4, 9, 3, 3, LeafGreen);
            p.Rect(5, 8, 2, 1, LeafGreen);
            p.Rect(9, 4, 3, 4, LeafGreen);
            p.Rect(8, 11, 2, 1, LeafGreen);
            p.ForEach((x, y, c) => c.a > 0 && x + y > 20 ? Shade(c, 0.7f) : c);
            p.Set(4, 12, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconChest()
        {
            var p = new Pix(16, 16);
            p.Rect(1, 2, 14, 7, Wood);
            p.Rect(1, 9, 14, 4, Leather);
            p.Rect(2, 13, 12, 1, Leather);
            p.Rect(1, 8, 14, 1, WoodDark);
            p.Rect(3, 2, 1, 11, TGold);
            p.Rect(12, 2, 1, 11, TGold);
            p.Rect(7, 6, 2, 4, TGold);
            p.Set(7, 7, Black);
            p.Outline(Black);
            return p;
        }

        private static Pix IconHourglass()
        {
            var p = new Pix(16, 16);
            p.Rect(3, 1, 10, 2, Wood);
            p.Rect(3, 13, 10, 2, Wood);
            for (var y = 3; y <= 12; y++)
            {
                var half = Mathf.Abs(y - 7.5f) * 0.75f + 0.6f;
                for (var x = 0; x < 16; x++)
                    if (Mathf.Abs(x - 7.5f) <= half) p.Set(x, y, Hex("CFE6F0"));
            }

            for (var y = 3; y <= 5; y++)
            for (var x = 4; x <= 11; x++)
                if (p.Get(x, y).a > 0) p.Set(x, y, Hex("E8C27A"));
            p.Rect(7, 6, 2, 3, Hex("E8C27A"));
            p.Rect(6, 10, 4, 2, Hex("E8C27A"));
            p.Outline(Black);
            return p;
        }

        private static Pix IconPlay()
        {
            var p = new Pix(16, 16);
            for (var y = 2; y <= 13; y++)
            {
                var len = 11 - Mathf.Abs(y - 7.5f) * 1.8f;
                for (var x = 4; x < 4 + len; x++) p.Set(x, y, y > 8 ? TGoldLight : TGold);
            }

            p.Outline(Black);
            return p;
        }

        private static Pix IconDoor()
        {
            var p = new Pix(16, 16);
            p.Rect(2, 1, 8, 14, WoodDark);
            p.Rect(3, 2, 6, 12, Wood);
            p.Set(7, 8, TGold);
            p.Rect(10, 7, 4, 2, White);
            p.Set(13, 9, White);
            p.Set(13, 6, White);
            p.Set(12, 10, White);
            p.Set(12, 5, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconBack()
        {
            var p = new Pix(16, 16);
            p.Rect(5, 6, 9, 4, White);
            for (var i = 0; i < 6; i++) p.Rect(1 + i, 7 - i, 1, 2 + i * 2, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconAd()
        {
            // A small film screen with a play mark: "watch a short video".
            var p = new Pix(16, 16);
            p.Rect(1, 3, 14, 10, IronDark);
            p.Rect(2, 4, 12, 8, Hex("2A2017"));
            for (var y = 5; y <= 10; y++)
            {
                var len = 5 - Mathf.Abs(y - 7.5f) * 1.6f;
                for (var x = 6; x < 6 + len; x++) p.Set(x, y, TGoldLight);
            }

            for (var x = 2; x < 14; x += 3)
            {
                p.Set(x, 3, White);
                p.Set(x, 12, White);
            }

            p.Outline(Black);
            return p;
        }

        private static Pix IconRevive()
        {
            var p = IconHeart();
            p.Rect(10, 1, 6, 6, Clear);
            p.Rect(12, 1, 2, 6, White);
            p.Rect(10, 3, 6, 2, White);
            return p;
        }

        private static Pix IconHelmet()
        {
            var p = new Pix(16, 16);
            p.Disc(7.5f, 8f, 5.6f, Iron);
            p.Rect(2, 2, 12, 6, Iron);
            p.Rect(2, 2, 12, 1, IronDark);
            p.Rect(4, 6, 8, 2, Black);
            p.Rect(7, 3, 2, 3, Black);
            p.Rect(7, 9, 2, 5, TGold);
            p.ForEach((x, y, c) => c.a > 0 && c.r == Iron.r && x > 10 ? IronDark : c);
            p.Outline(Black);
            return p;
        }

        private static Pix IconProgress()
        {
            var p = new Pix(16, 16);
            p.Rect(2, 1, 3, 4, Green);
            p.Rect(6, 1, 3, 7, Green);
            p.Rect(10, 1, 3, 10, Green);
            p.Rect(2, 1, 1, 4, GreenDark);
            p.Rect(6, 1, 1, 7, GreenDark);
            p.Rect(10, 1, 1, 10, GreenDark);
            p.Line(2, 8, 9, 13, TGold);
            p.Rect(9, 12, 3, 3, TGold);
            p.Outline(Black);
            return p;
        }

        private static Pix IconTrash()
        {
            var p = new Pix(16, 16);
            p.Rect(3, 1, 10, 10, IronDark);
            p.Rect(5, 2, 1, 8, Iron);
            p.Rect(8, 2, 1, 8, Iron);
            p.Rect(11, 2, 1, 8, Iron);
            p.Rect(2, 11, 12, 2, Iron);
            p.Rect(6, 13, 4, 1, Iron);
            p.Outline(Black);
            return p;
        }

        private static Pix IconRestart()
        {
            var p = new Pix(16, 16);
            for (var y = 0; y < 16; y++)
            for (var x = 0; x < 16; x++)
            {
                var dx = x - 7.5f;
                var dy = y - 7.5f;
                var r = Mathf.Sqrt(dx * dx + dy * dy);
                var a = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                if (r <= 5.8f && r >= 3.6f && !(a > 40f && a < 100f)) p.Set(x, y, White);
            }

            p.Rect(10, 11, 4, 2, White);
            p.Rect(12, 9, 2, 4, White);
            p.Outline(Black);
            return p;
        }

        private static Pix IconContinue()
        {
            var p = IconPlay();
            p.Rect(12, 2, 2, 12, TGold);
            return p;
        }

        private static Pix IconLock()
        {
            var p = new Pix(16, 16);
            p.Rect(3, 1, 10, 8, TGold);
            p.Rect(3, 1, 10, 1, TGoldDark);
            p.Rect(4, 9, 2, 4, Iron);
            p.Rect(10, 9, 2, 4, Iron);
            p.Rect(5, 12, 6, 2, Iron);
            p.Rect(7, 3, 2, 3, Black);
            p.Outline(Black);
            return p;
        }

        private static Pix IconWarning()
        {
            var p = new Pix(16, 16);
            for (var y = 1; y <= 14; y++)
            {
                var half = (14 - y) * 0.5f + 0.5f;
                for (var x = 0; x < 16; x++)
                    if (Mathf.Abs(x - 7.5f) <= half) p.Set(x, y, TGold);
            }

            p.Rect(7, 6, 2, 5, Black);
            p.Rect(7, 3, 2, 2, Black);
            p.Outline(Black);
            return p;
        }

        // ---- race medallions (small faces for the race cards) --------------------------------------

        private static Pix Face(Color32 skin, Color32 hair, bool elfEars, bool tusks)
        {
            var p = new Pix(16, 16);
            p.Rect(4, 3, 8, 9, skin);
            p.Rect(3, 9, 10, 5, hair);
            p.Rect(3, 6, 1, 4, hair);
            p.Rect(12, 6, 1, 4, hair);
            p.Rect(4, 11, 8, 1, hair);
            p.Set(6, 8, Black);
            p.Set(9, 8, Black);
            p.Rect(6, 5, 4, 1, Shade(skin, 0.6f));
            if (elfEars)
            {
                p.Rect(1, 8, 3, 2, skin);
                p.Rect(12, 8, 3, 2, skin);
                p.Set(0, 10, skin);
                p.Set(15, 10, skin);
            }

            if (tusks)
            {
                p.Set(5, 4, White);
                p.Set(10, 4, White);
                p.Set(5, 5, White);
                p.Set(10, 5, White);
                p.Rect(2, 7, 2, 2, skin);
                p.Rect(12, 7, 2, 2, skin);
            }

            p.Outline(Black);
            return p;
        }

        private static Pix IconRaceHuman() => Face(Hex("E8B58E"), Hex("5A3A22"), false, false);
        private static Pix IconRaceElf() => Face(Hex("F0CDA8"), Hex("E8C860"), true, false);
        private static Pix IconRaceOrc() => Face(Hex("7FA85A"), Hex("2E241B"), false, true);
    }
}
