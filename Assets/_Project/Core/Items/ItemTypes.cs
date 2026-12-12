using System;

namespace Voxelheim.Core
{
    public readonly struct ItemStack
    {
        public readonly string ItemId;
        public readonly int Quantity;

        public ItemStack(string itemId, int quantity)
        {
            if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity cannot be negative.");
            ItemId = itemId;
            Quantity = quantity;
        }
    }

    /// <summary>What Player &amp; Combat needs to know about the equipped weapon. Values come from item data.</summary>
    public readonly struct WeaponInfo
    {
        public readonly string ItemId;
        public readonly float BaseDamage;
        public readonly DamageType DamageType;
        public readonly float Range;
        public readonly float Cooldown;

        public WeaponInfo(string itemId, float baseDamage, DamageType damageType, float range, float cooldown)
        {
            ItemId = itemId;
            BaseDamage = baseDamage;
            DamageType = damageType;
            Range = range;
            Cooldown = cooldown;
        }
    }

    /// <summary>Effect of a consumed potion. Player &amp; Combat applies it (and caps it at max HP/MP).</summary>
    public readonly struct ConsumableEffect
    {
        public readonly float RestoreHealth;
        public readonly float RestoreMana;

        public ConsumableEffect(float restoreHealth, float restoreMana)
        {
            RestoreHealth = restoreHealth;
            RestoreMana = restoreMana;
        }
    }

    public enum InventoryResult
    {
        Success = 0,
        InvalidItem,
        InvalidQuantity,
        InventoryFull,
        NotEnoughItems,
        NotEnoughGold,
        NotEquippable,
        NotConsumable,
        NotSellable,
    }
}
