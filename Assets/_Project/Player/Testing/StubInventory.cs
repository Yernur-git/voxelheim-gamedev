using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;

namespace Voxelheim.Player.Testing
{
    /// <summary>
    /// TEST STUB of UI &amp; Services' <see cref="IInventory"/>: a sword equipped, the three weapons and some
    /// potions. Real item data and stats belong to UI &amp; Services.
    /// </summary>
    public sealed class StubInventory : MonoBehaviour, IInventory
    {
        [SerializeField] private string equippedWeaponId = CombatIds.Sword;
        [SerializeField] private int healthPotions = 3;
        [SerializeField] private int manaPotions = 3;
        [SerializeField] private int gold = 50;

        private static readonly Dictionary<string, WeaponInfo> Weapons = new Dictionary<string, WeaponInfo>
        {
            { CombatIds.Sword, new WeaponInfo(CombatIds.Sword, 20f, DamageType.Physical, 2.0f, 0.55f) },
            { CombatIds.Axe, new WeaponInfo(CombatIds.Axe, 28f, DamageType.Physical, 1.9f, 0.85f) },
            { CombatIds.Staff, new WeaponInfo(CombatIds.Staff, 14f, DamageType.Magic, 2.2f, 0.7f) },
        };

        private static readonly Dictionary<string, ConsumableEffect> Potions = new Dictionary<string, ConsumableEffect>
        {
            { CombatIds.HealthPotion, new ConsumableEffect(50f, 0f) },
            { CombatIds.ManaPotion, new ConsumableEffect(0f, 40f) },
        };

        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();
        private bool _ready;

        public event Action InventoryChanged;
        public event Action EquipmentChanged;

        public int Gold => gold;
        public string EquippedWeaponId => string.IsNullOrEmpty(equippedWeaponId) ? null : equippedWeaponId;

        public IReadOnlyList<ItemStack> Items
        {
            get
            {
                Ensure();
                var list = new List<ItemStack>();
                foreach (var kv in _counts)
                {
                    if (kv.Value > 0) list.Add(new ItemStack(kv.Key, kv.Value));
                }

                return list;
            }
        }

        private void Ensure()
        {
            if (_ready) return;
            _ready = true;
            foreach (var id in Weapons.Keys) _counts[id] = 1;
            _counts[CombatIds.HealthPotion] = healthPotions;
            _counts[CombatIds.ManaPotion] = manaPotions;
        }

        public int GetCount(string itemId)
        {
            Ensure();
            return itemId != null && _counts.TryGetValue(itemId, out var n) ? n : 0;
        }

        public bool CanAdd(string itemId, int quantity) => !string.IsNullOrEmpty(itemId) && quantity > 0;

        public InventoryResult TryAdd(string itemId, int quantity)
        {
            if (!CanAdd(itemId, quantity)) return InventoryResult.InvalidQuantity;
            Ensure();
            _counts[itemId] = GetCount(itemId) + quantity;
            InventoryChanged?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult TryRemove(string itemId, int quantity)
        {
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (GetCount(itemId) < quantity) return InventoryResult.NotEnoughItems;
            _counts[itemId] -= quantity;
            InventoryChanged?.Invoke();
            return InventoryResult.Success;
        }

        public void AddGold(int amount)
        {
            gold = Mathf.Max(0, gold + amount);
            InventoryChanged?.Invoke();
        }

        public bool TryGetEquippedWeapon(out WeaponInfo weapon)
        {
            if (EquippedWeaponId != null && Weapons.TryGetValue(EquippedWeaponId, out weapon)) return true;
            weapon = default;
            return false;
        }

        public InventoryResult TryEquipWeapon(string itemId)
        {
            if (itemId == null || !Weapons.ContainsKey(itemId)) return InventoryResult.NotEquippable;
            if (GetCount(itemId) <= 0) return InventoryResult.NotEnoughItems;
            equippedWeaponId = itemId;
            EquipmentChanged?.Invoke();
            return InventoryResult.Success;
        }

        /// <summary>Number of <see cref="TryConsume"/> calls (any result), so tests can prove the inventory was not asked.</summary>
        public int ConsumeCalls { get; private set; }

        /// <summary>Test helper: sets the count of one item (0 removes it).</summary>
        public void SetCount(string itemId, int count)
        {
            Ensure();
            _counts[itemId] = Mathf.Max(0, count);
            InventoryChanged?.Invoke();
        }

        /// <summary>Test helper: sword -> axe -> staff -> sword.</summary>
        public void CycleWeapon()
        {
            var order = new[] { CombatIds.Sword, CombatIds.Axe, CombatIds.Staff };
            var i = Array.IndexOf(order, equippedWeaponId);
            TryEquipWeapon(order[(i + 1 + order.Length) % order.Length]);
        }

        public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
        {
            ConsumeCalls++;
            effect = default;
            if (string.IsNullOrEmpty(itemId)) return InventoryResult.InvalidItem;
            if (!Potions.TryGetValue(itemId, out var e))
                return Weapons.ContainsKey(itemId) ? InventoryResult.NotConsumable : InventoryResult.InvalidItem;
            if (GetCount(itemId) <= 0) return InventoryResult.NotEnoughItems;
            _counts[itemId]--;
            effect = e;
            InventoryChanged?.Invoke();
            return InventoryResult.Success;
        }

        /// <summary>Read-only potion effect (no count check, nothing consumed); false for weapons and unknown items.</summary>
        public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
        {
            effect = default;
            return !string.IsNullOrEmpty(itemId) && Potions.TryGetValue(itemId, out effect);
        }

        public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.InvalidItem;
        public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.NotSellable;
    }
}
