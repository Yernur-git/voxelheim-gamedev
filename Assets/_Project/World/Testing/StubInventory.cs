using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Test stand-in for UI &amp; Services' inventory (World test scenes and EditMode tests only).
    /// 16 slots, stacks of 99, atomic operations, and a call log so tests can count reward grants.
    /// </summary>
    public sealed class StubInventory : MonoBehaviour, IInventory
    {
        private static readonly string[] KnownItems =
        {
            "item.wood", "item.stone", "item.iron_ore", "item.sword", "item.axe", "item.staff", "item.potion_health", "item.potion_mana",
            "item.knight_sword", "item.hunter_axe", "item.rune_staff", // stage 4 quest and floor rewards
        };

        [SerializeField, Min(1)] private int slotCapacity = 16;
        [SerializeField, Min(1)] private int maxStack = 99;
        [SerializeField, Tooltip("Debug: every TryAdd answers InventoryFull.")]
        private bool simulateFull;

        private readonly List<string> _order = new List<string>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.Ordinal);
        private int _gold;
        private string _weapon;

        /// <summary>Every call that changes or tries to change items/gold, e.g. "TryAdd item.wood x1 -> Success", "AddGold 50".</summary>
        public readonly List<string> CallLog = new List<string>();

        public int AddGoldCalls { get; private set; }
        public bool SimulateFull { get => simulateFull; set => simulateFull = value; }
        public int SlotCapacity { get => slotCapacity; set => slotCapacity = Mathf.Max(1, value); }

        public int Gold => _gold;

        public IReadOnlyList<ItemStack> Items
        {
            get
            {
                var list = new List<ItemStack>(_order.Count);
                foreach (var id in _order) list.Add(new ItemStack(id, _counts[id]));
                return list;
            }
        }

        public string EquippedWeaponId => _weapon;
        public event Action InventoryChanged;
        public event Action EquipmentChanged;

        public int GetCount(string itemId) => itemId != null && _counts.TryGetValue(itemId, out var c) ? c : 0;

        public bool CanAdd(string itemId, int quantity) => Check(itemId, quantity) == InventoryResult.Success;

        public InventoryResult TryAdd(string itemId, int quantity)
        {
            var r = Check(itemId, quantity);
            if (r == InventoryResult.Success)
            {
                if (!_counts.ContainsKey(itemId))
                {
                    _order.Add(itemId);
                    _counts[itemId] = 0;
                }

                _counts[itemId] += quantity;
                InventoryChanged?.Invoke();
            }

            CallLog.Add($"TryAdd {itemId} x{quantity} -> {r}");
            return r;
        }

        public InventoryResult TryRemove(string itemId, int quantity)
        {
            if (!IsKnown(itemId)) return InventoryResult.InvalidItem;
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (GetCount(itemId) < quantity) return InventoryResult.NotEnoughItems;
            _counts[itemId] -= quantity;
            if (_counts[itemId] == 0)
            {
                _counts.Remove(itemId);
                _order.Remove(itemId);
                if (_weapon == itemId)
                {
                    _weapon = null;
                    EquipmentChanged?.Invoke();
                }
            }

            CallLog.Add($"TryRemove {itemId} x{quantity}");
            InventoryChanged?.Invoke();
            return InventoryResult.Success;
        }

        public void AddGold(int amount)
        {
            AddGoldCalls++;
            CallLog.Add($"AddGold {amount}");
            if (amount <= 0) return;
            _gold += amount;
            InventoryChanged?.Invoke();
        }

        public bool TryGetEquippedWeapon(out WeaponInfo weapon)
        {
            weapon = _weapon != null ? new WeaponInfo(_weapon, 10f, (_weapon == "item.staff" || _weapon == "item.rune_staff") ? DamageType.Magic : DamageType.Physical, 2f, 0.6f) : default;
            return _weapon != null;
        }

        public InventoryResult TryEquipWeapon(string itemId)
        {
            if (!IsKnown(itemId)) return InventoryResult.InvalidItem;
            if (itemId != "item.sword" && itemId != "item.axe" && itemId != "item.staff") return InventoryResult.NotEquippable;
            if (GetCount(itemId) <= 0) return InventoryResult.NotEnoughItems;
            _weapon = itemId;
            EquipmentChanged?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
        {
            effect = default;
            if (!IsKnown(itemId)) return InventoryResult.InvalidItem;
            if (itemId != "item.potion_health" && itemId != "item.potion_mana") return InventoryResult.NotConsumable;
            var r = TryRemove(itemId, 1);
            if (r == InventoryResult.Success) effect = itemId == "item.potion_health" ? new ConsumableEffect(40f, 0f) : new ConsumableEffect(0f, 40f);
            return r;
        }

        /// <summary>Read-only potion effect (no count check, nothing removed); false for other items.</summary>
        public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
        {
            effect = itemId == "item.potion_health" ? new ConsumableEffect(40f, 0f)
                : itemId == "item.potion_mana" ? new ConsumableEffect(0f, 40f)
                : default;
            return itemId == "item.potion_health" || itemId == "item.potion_mana";
        }

        public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.NotSellable; // vendor is out of World's scope
        public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.NotSellable;

        private InventoryResult Check(string itemId, int quantity)
        {
            if (!IsKnown(itemId)) return InventoryResult.InvalidItem;
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (simulateFull) return InventoryResult.InventoryFull;
            var slots = 0;
            foreach (var id in _order) slots += SlotsFor(_counts[id] + (id == itemId ? quantity : 0));
            if (!_counts.ContainsKey(itemId)) slots += SlotsFor(quantity);
            return slots <= slotCapacity ? InventoryResult.Success : InventoryResult.InventoryFull;
        }

        private int SlotsFor(int count) => (count + maxStack - 1) / maxStack;

        private static bool IsKnown(string itemId) => itemId != null && Array.IndexOf(KnownItems, itemId) >= 0;
    }
}
