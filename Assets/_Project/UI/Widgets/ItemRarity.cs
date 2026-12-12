using Voxelheim.Items;

namespace Voxelheim.UI
{
    /// <summary>Display rarity of an item (UI only: frame colour and the details label; no gameplay effect).</summary>
    public enum ItemRarity
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
    }

    public static class ItemRarities
    {
        /// <summary>
        /// Resources: common; potions: uncommon; weapons sold by the blacksmith: rare; quest reward weapons (not sold,
        /// buy price 0): epic.
        /// </summary>
        public static ItemRarity Of(ItemDefinition definition)
        {
            if (definition == null) return ItemRarity.Common;
            switch (definition.Category)
            {
                case ItemCategory.Consumable: return ItemRarity.Uncommon;
                case ItemCategory.Weapon: return definition.BuyPrice > 0 ? ItemRarity.Rare : ItemRarity.Epic;
                default: return ItemRarity.Common;
            }
        }

        public static string NameKey(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Uncommon: return "ui.rarity.uncommon";
                case ItemRarity.Rare: return "ui.rarity.rare";
                case ItemRarity.Epic: return "ui.rarity.epic";
                default: return "ui.rarity.common";
            }
        }

        public static string DefaultName(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Uncommon: return "Uncommon";
                case ItemRarity.Rare: return "Rare";
                case ItemRarity.Epic: return "Epic";
                default: return "Common";
            }
        }
    }
}
