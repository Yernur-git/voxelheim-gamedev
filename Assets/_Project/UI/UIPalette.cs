using UnityEngine;

namespace Voxelheim.UI
{
    /// <summary>UI colours, taken from the shared voxel_kit PALETTE (Tools/Blender/voxel_kit.py).</summary>
    public static class UIPalette
    {
        public static readonly Color WoodDark = Hex(0x6B4224);
        public static readonly Color Wood = Hex(0x9A6332);
        public static readonly Color Plank = Hex(0xC08A4E);
        public static readonly Color HairBrown = Hex(0x5A3A22);
        public static readonly Color Gold = Hex(0xF2C230);
        public static readonly Color WallWhite = Hex(0xEDE3CF);
        public static readonly Color White = Hex(0xF4F4F0);
        public static readonly Color Black = Hex(0x26262B);
        public static readonly Color ClothRed = Hex(0xC8382E);
        public static readonly Color ClothBlue = Hex(0x2F6FC0);
        public static readonly Color MagicHeal = Hex(0x6BE38C);
        public static readonly Color MagicArcane = Hex(0x8E7CF0);
        public static readonly Color FlowerRed = Hex(0xE2483D);
        public static readonly Color Stone = Hex(0x8E8E99);

        // ---- design tokens (UI/DESIGN_SYSTEM.md) ----------------------------------------------------
        public static readonly Color Panel = Hex(0x1B140E, 0.86f);
        public static readonly Color Panel2 = Hex(0x2A2017, 0.9f);
        public static readonly Color FrameDark = Hex(0x0D0906);
        public static readonly Color Frame = Hex(0x6B4A2B);
        public static readonly Color FrameLight = Hex(0xA57A45);
        public static readonly Color GoldToken = Hex(0xE8B64C);
        public static readonly Color GoldLight = Hex(0xFFD98A);

        /// <summary>Main text on dark windows.</summary>
        public static readonly Color Text = Hex(0xF2E6CC);
        /// <summary>Secondary text: labels, hints, categories.</summary>
        public static readonly Color TextMuted = Hex(0xB9A68A);
        /// <summary>Headers, selected tabs, values worth reading first.</summary>
        public static readonly Color Accent = Hex(0xFFD98A);
        public static readonly Color Health = Hex(0xD8442F);
        public static readonly Color HealthDark = Hex(0x7A1D14);
        public static readonly Color ManaBar = Hex(0x3E84E0);
        public static readonly Color ManaDark = Hex(0x1B3A6B);
        public static readonly Color Xp = Hex(0x7DC24A);
        public static readonly Color XpDark = Hex(0x2F5A1A);
        public static readonly Color Danger = Hex(0xE0563A);
        public static readonly Color Positive = Hex(0x7DC24A);
        /// <summary>Thin separators.</summary>
        public static readonly Color Line = Hex(0x6B4A2B);

        public static readonly Color RarityCommon = Hex(0xC9C1B0);
        public static readonly Color RarityUncommon = Hex(0x62C24E);
        public static readonly Color RarityRare = Hex(0x4A92E6);
        public static readonly Color RarityEpic = Hex(0xB066E0);

        /// <summary>Text outline (dark brown-black).</summary>
        public static readonly Color Outline = Hex(0x0D0906, 0.92f);

        /// <summary>Semi-transparent screen dimmer.</summary>
        public static readonly Color Dim = Hex(0x0D0906, 0.62f);

        public static Color Rarity(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Uncommon: return RarityUncommon;
                case ItemRarity.Rare: return RarityRare;
                case ItemRarity.Epic: return RarityEpic;
                default: return RarityCommon;
            }
        }

        public static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
        }
    }
}
