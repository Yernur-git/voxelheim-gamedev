using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    public enum PotionUseResult
    {
        Used = 0,
        Dead,
        AlreadyFull,
        NoInventory,
        InventoryRefused,
    }

    /// <summary>Applies a consumed potion's effect to HP/MP, capped at the maximums.</summary>
    public static class ConsumableRules
    {
        /// <summary>Returns the health and mana actually restored.</summary>
        public static Vector2 Apply(VitalsModel vitals, in ConsumableEffect effect)
        {
            if (vitals == null || !vitals.IsAlive) return Vector2.zero;
            var hp = vitals.Heal(effect.RestoreHealth);
            var mp = vitals.RestoreMana(effect.RestoreMana);
            return new Vector2(hp, mp);
        }
    }

    /// <summary>
    /// Drinks potions: <see cref="IInventory.TryConsume"/> removes one item and returns its effect, and
    /// this component applies it (Player &amp; Combat is the only system that changes HP/MP).
    /// Implements the Core <see cref="IConsumableUser"/> for the inventory screen and quick slots; the
    /// keyboard/gamepad potion keys use the same <see cref="TryUseConsumable"/>.
    /// </summary>
    public sealed class PotionUser : MonoBehaviour, IConsumableUser
    {
        [SerializeField] private InterfaceRef<IInventory> inventory;

        private ICombatant _owner;
        private IInventory _inventory;

        /// <summary>Item ID and the health/mana actually restored (after capping). Only raised on success.</summary>
        public event Action<string, ConsumableEffect> ConsumableUsed;

        public void SetSources(IInventory inventorySource) => _inventory = inventorySource;

        private void Awake()
        {
            _owner = GetComponent<ICombatant>();
            _inventory ??= inventory.Value;
        }

        public PotionUseResult TryUse(string itemId) => TryUse(itemId, out _);

        /// <inheritdoc />
        public ConsumableUseResult TryUseConsumable(string itemId, out InventoryResult inventoryResult)
        {
            return ToConsumableResult(TryUse(itemId, out inventoryResult));
        }

        public static ConsumableUseResult ToConsumableResult(PotionUseResult result)
        {
            switch (result)
            {
                case PotionUseResult.Used: return ConsumableUseResult.Used;
                case PotionUseResult.Dead: return ConsumableUseResult.Dead;
                case PotionUseResult.AlreadyFull: return ConsumableUseResult.AlreadyFull;
                case PotionUseResult.NoInventory: return ConsumableUseResult.NoInventory;
                default: return ConsumableUseResult.InventoryRefused;
            }
        }

        public PotionUseResult TryUse(string itemId, out InventoryResult inventoryResult)
        {
            inventoryResult = InventoryResult.InvalidItem;
            _owner ??= GetComponent<ICombatant>();
            _inventory ??= inventory.Value;
            if (_owner == null || !_owner.IsAlive) return PotionUseResult.Dead;
            if (_inventory == null) return PotionUseResult.NoInventory;

            // SHARED_CONTRACTS rule 2: read the effect first and never consume to probe. A potion that would restore
            // nothing (health potion at full HP, even with MP missing; mana potion at full MP) is refused and kept.
            if (!_inventory.TryGetConsumableEffect(itemId, out var preview))
            {
                inventoryResult = RefusalReason(_inventory, itemId);
                return PotionUseResult.InventoryRefused;
            }

            var vitals = _owner.CombatVitals;
            if (!Consumables.WouldRestore(preview, vitals.Snapshot)) return PotionUseResult.AlreadyFull;

            inventoryResult = _inventory.TryConsume(itemId, out var effect);
            if (inventoryResult != InventoryResult.Success) return PotionUseResult.InventoryRefused;

            var restored = ConsumableRules.Apply(vitals, effect);
            ConsumableUsed?.Invoke(itemId, new ConsumableEffect(restored.x, restored.y));
            return PotionUseResult.Used;
        }

        /// <summary>
        /// Reason for an item that is not consumable, found without consuming anything: an item the player owns or
        /// wields is <see cref="InventoryResult.NotConsumable"/>, anything else <see cref="InventoryResult.InvalidItem"/>.
        /// </summary>
        public static InventoryResult RefusalReason(IInventory inventory, string itemId)
        {
            if (inventory == null || string.IsNullOrEmpty(itemId)) return InventoryResult.InvalidItem;
            return inventory.GetCount(itemId) > 0 || inventory.EquippedWeaponId == itemId
                ? InventoryResult.NotConsumable
                : InventoryResult.InvalidItem;
        }
    }
}
