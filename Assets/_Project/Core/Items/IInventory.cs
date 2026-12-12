using System;
using System.Collections.Generic;

namespace Voxelheim.Core
{
    /// <summary>
    /// Inventory, equipment, gold and vendor trade. Implemented by UI &amp; Services; the UI uses the same
    /// API (no UI-only inventory). Every operation is atomic: a failed call changes nothing.
    /// </summary>
    public interface IInventory
    {
        int Gold { get; }

        /// <summary>Copy of the current stacks.</summary>
        IReadOnlyList<ItemStack> Items { get; }

        int GetCount(string itemId);
        bool CanAdd(string itemId, int quantity);

        /// <summary>Adds all or nothing. A full inventory returns InventoryFull and never drops items silently.</summary>
        InventoryResult TryAdd(string itemId, int quantity);

        InventoryResult TryRemove(string itemId, int quantity);
        void AddGold(int amount);

        /// <summary>Null when no weapon is equipped.</summary>
        string EquippedWeaponId { get; }

        bool TryGetEquippedWeapon(out WeaponInfo weapon);
        InventoryResult TryEquipWeapon(string itemId);

        /// <summary>Removes one consumable and returns its effect; the caller (Player &amp; Combat) applies it.</summary>
        InventoryResult TryConsume(string itemId, out ConsumableEffect effect);

        /// <summary>
        /// Read-only: the effect of a consumable item, without removing it (so the user can refuse a useless potion
        /// before it is spent). False for an unknown or non-consumable item. Does not check the item count.
        /// </summary>
        bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect);

        /// <summary>Vendor purchase at the item's price. On failure both gold and items stay unchanged.</summary>
        InventoryResult TryBuy(string itemId, int quantity);

        /// <summary>Vendor sale/exchange at the item's price. On failure both gold and items stay unchanged.</summary>
        InventoryResult TrySell(string itemId, int quantity);

        /// <summary>Items or gold changed.</summary>
        event Action InventoryChanged;

        /// <summary>Equipped weapon changed; Player &amp; Combat re-reads <see cref="TryGetEquippedWeapon"/>.</summary>
        event Action EquipmentChanged;
    }
}
