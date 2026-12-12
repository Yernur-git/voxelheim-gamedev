using System;
using Voxelheim.Core;

namespace Voxelheim.Items
{
    public enum ItemCategory
    {
        Resource = 0,
        Weapon = 1,
        Consumable = 2,
    }

    /// <summary>
    /// Immutable runtime description of an item, built from an <see cref="ItemDefinition"/> asset
    /// (or directly in tests). The inventory logic only works with specs, never with assets.
    /// </summary>
    public sealed class ItemSpec
    {
        public readonly string Id;
        public readonly ItemCategory Category;
        public readonly int MaxStack;

        /// <summary>Vendor price for buying one item; 0 means the vendor does not sell it.</summary>
        public readonly int BuyPrice;

        /// <summary>Gold the vendor pays for one item; 0 means it cannot be sold.</summary>
        public readonly int SellPrice;

        public readonly string NameKey;
        public readonly string DescriptionKey;

        /// <summary>English fallback name, used when the localization key is missing.</summary>
        public readonly string DefaultName;

        /// <summary>Valid only when <see cref="Category"/> is Weapon.</summary>
        public readonly WeaponInfo Weapon;

        /// <summary>Valid only when <see cref="Category"/> is Consumable.</summary>
        public readonly ConsumableEffect Consumable;

        public ItemSpec(string id, ItemCategory category, int maxStack, int buyPrice, int sellPrice,
            WeaponInfo weapon = default, ConsumableEffect consumable = default,
            string nameKey = null, string descriptionKey = null, string defaultName = null)
        {
            if (!StableId.IsValid(id, StableId.Item)) throw new ArgumentException($"Invalid item id '{id}'.", nameof(id));
            if (maxStack < 1) throw new ArgumentOutOfRangeException(nameof(maxStack), maxStack, "Max stack must be at least 1.");
            if (buyPrice < 0) throw new ArgumentOutOfRangeException(nameof(buyPrice));
            if (sellPrice < 0) throw new ArgumentOutOfRangeException(nameof(sellPrice));

            Id = id;
            Category = category;
            // A weapon is a single object: it never stacks, so equipping always frees its slot.
            MaxStack = category == ItemCategory.Weapon ? 1 : maxStack;
            BuyPrice = buyPrice;
            SellPrice = sellPrice;
            Weapon = category == ItemCategory.Weapon
                ? new WeaponInfo(id, weapon.BaseDamage, weapon.DamageType, weapon.Range, weapon.Cooldown)
                : default;
            Consumable = category == ItemCategory.Consumable ? consumable : default;
            NameKey = string.IsNullOrEmpty(nameKey) ? id + ".name" : nameKey;
            DescriptionKey = string.IsNullOrEmpty(descriptionKey) ? id + ".desc" : descriptionKey;
            DefaultName = string.IsNullOrEmpty(defaultName) ? id : defaultName;
        }

        public bool IsWeapon => Category == ItemCategory.Weapon;
        public bool IsConsumable => Category == ItemCategory.Consumable;
        public bool IsResource => Category == ItemCategory.Resource;
        public bool CanBuy => BuyPrice > 0;
        public bool CanSell => SellPrice > 0;
    }
}
