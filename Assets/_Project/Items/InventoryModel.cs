using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Items
{
    /// <summary>
    /// Plain C# inventory: fixed bag slots, stacking, one separate weapon slot and gold.
    /// Every public operation is atomic: it validates everything first, and a failed call changes
    /// nothing and raises no event.
    /// <para>
    /// The equipped weapon lives in the weapon slot, not in the bag, so it is not part of
    /// <see cref="GetItems"/> / <see cref="GetCount"/> and can never be sold, removed or lost
    /// by the death penalty. Equipping swaps the previous weapon back into the bag.
    /// </para>
    /// </summary>
    public sealed class InventoryModel
    {
        public const int DefaultSlotCount = 16;
        public const int MaxGold = 999_999_999;

        private readonly IItemLookup _lookup;
        private readonly string[] _slotIds;
        private readonly int[] _slotQuantities;
        private int _gold;
        private string _equippedWeaponId;

        public InventoryModel(IItemLookup lookup, int slotCount = DefaultSlotCount)
        {
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            _lookup = lookup ?? throw new ArgumentNullException(nameof(lookup));
            _slotIds = new string[slotCount];
            _slotQuantities = new int[slotCount];
        }

        /// <summary>Items or gold changed.</summary>
        public event Action Changed;

        /// <summary>The equipped weapon changed.</summary>
        public event Action EquipmentChanged;

        public IItemLookup Lookup => _lookup;
        public int SlotCount => _slotIds.Length;
        public int Gold => _gold;
        public string EquippedWeaponId => _equippedWeaponId;

        public int UsedSlotCount
        {
            get
            {
                var used = 0;
                for (var i = 0; i < _slotIds.Length; i++)
                {
                    if (_slotIds[i] != null) used++;
                }

                return used;
            }
        }

        /// <summary>The stack in a slot; ItemId is null for an empty slot.</summary>
        public ItemStack GetSlot(int index)
        {
            if (index < 0 || index >= _slotIds.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return _slotIds[index] == null ? default : new ItemStack(_slotIds[index], _slotQuantities[index]);
        }

        /// <summary>A new list with the non-empty bag stacks in slot order.</summary>
        public List<ItemStack> GetItems()
        {
            var list = new List<ItemStack>(_slotIds.Length);
            for (var i = 0; i < _slotIds.Length; i++)
            {
                if (_slotIds[i] != null) list.Add(new ItemStack(_slotIds[i], _slotQuantities[i]));
            }

            return list;
        }

        /// <summary>Quantity in the bag (the equipped weapon is not counted).</summary>
        public int GetCount(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return 0;
            var total = 0;
            for (var i = 0; i < _slotIds.Length; i++)
            {
                if (_slotIds[i] == itemId) total += _slotQuantities[i];
            }

            return total;
        }

        public bool CanAdd(string itemId, int quantity)
        {
            return quantity > 0 && _lookup.TryGet(itemId, out var spec) && FreeCapacity(spec) >= quantity;
        }

        public InventoryResult TryAdd(string itemId, int quantity)
        {
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (!_lookup.TryGet(itemId, out var spec)) return InventoryResult.InvalidItem;
            if (FreeCapacity(spec) < quantity) return InventoryResult.InventoryFull;

            AddUnchecked(spec, quantity);
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult TryRemove(string itemId, int quantity)
        {
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (!_lookup.TryGet(itemId, out _)) return InventoryResult.InvalidItem;
            if (GetCount(itemId) < quantity) return InventoryResult.NotEnoughItems;

            RemoveUnchecked(itemId, quantity);
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        /// <summary>Adds gold, capped at <see cref="MaxGold"/>. Non-positive amounts are rejected.</summary>
        public bool TryAddGold(int amount)
        {
            if (amount <= 0) return false;
            var newGold = (int)Math.Min((long)_gold + amount, MaxGold);
            if (newGold == _gold) return false;
            _gold = newGold;
            Changed?.Invoke();
            return true;
        }

        public bool TryGetEquippedWeapon(out WeaponInfo weapon)
        {
            if (_equippedWeaponId != null && _lookup.TryGet(_equippedWeaponId, out var spec) && spec.IsWeapon)
            {
                weapon = spec.Weapon;
                return true;
            }

            weapon = default;
            return false;
        }

        /// <summary>
        /// Moves one weapon from the bag to the weapon slot. The previous weapon goes back into the
        /// freed bag slot. Equipping the already equipped weapon succeeds without changes.
        /// </summary>
        public InventoryResult TryEquipWeapon(string itemId)
        {
            if (!_lookup.TryGet(itemId, out var spec)) return InventoryResult.InvalidItem;
            if (!spec.IsWeapon) return InventoryResult.NotEquippable;
            if (_equippedWeaponId == itemId) return InventoryResult.Success;

            var slot = LastSlotOf(itemId);
            if (slot < 0) return InventoryResult.NotEnoughItems;

            var previous = _equippedWeaponId;
            // Weapons never stack (MaxStack 1), so the slot is freed and the previous weapon fits there.
            _slotQuantities[slot]--;
            if (_slotQuantities[slot] == 0)
            {
                _slotIds[slot] = null;
                if (previous != null)
                {
                    _slotIds[slot] = previous;
                    _slotQuantities[slot] = 1;
                    previous = null;
                }
            }

            if (previous != null)
            {
                // Only possible with a misconfigured stackable weapon; keep the operation atomic.
                if (!_lookup.TryGet(previous, out var previousSpec) || FreeCapacity(previousSpec) < 1)
                {
                    _slotIds[slot] = itemId;
                    _slotQuantities[slot]++;
                    return InventoryResult.InventoryFull;
                }

                AddUnchecked(previousSpec, 1);
            }

            _equippedWeaponId = itemId;
            Changed?.Invoke();
            EquipmentChanged?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
        {
            effect = default;
            if (!_lookup.TryGet(itemId, out var spec)) return InventoryResult.InvalidItem;
            if (!spec.IsConsumable) return InventoryResult.NotConsumable;
            if (GetCount(itemId) < 1) return InventoryResult.NotEnoughItems;

            RemoveUnchecked(itemId, 1);
            effect = spec.Consumable;
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        /// <summary>
        /// Read-only: the effect of a consumable from its item definition, without removing anything and without
        /// checking the count (<see cref="IInventory.TryGetConsumableEffect"/>). False for an unknown or non-consumable item.
        /// </summary>
        public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
        {
            if (_lookup.TryGet(itemId, out var spec) && spec.IsConsumable)
            {
                effect = spec.Consumable;
                return true;
            }

            effect = default;
            return false;
        }

        public InventoryResult TryBuy(string itemId, int quantity)
        {
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (!_lookup.TryGet(itemId, out var spec)) return InventoryResult.InvalidItem;
            if (!spec.CanBuy) return InventoryResult.NotSellable;

            var cost = (long)spec.BuyPrice * quantity;
            if (cost > _gold) return InventoryResult.NotEnoughGold;
            if (FreeCapacity(spec) < quantity) return InventoryResult.InventoryFull;

            AddUnchecked(spec, quantity);
            _gold -= (int)cost;
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult TrySell(string itemId, int quantity)
        {
            if (quantity <= 0) return InventoryResult.InvalidQuantity;
            if (!_lookup.TryGet(itemId, out var spec)) return InventoryResult.InvalidItem;
            if (!spec.CanSell) return InventoryResult.NotSellable;
            // Only bag items are counted: the equipped weapon can never be sold.
            if (GetCount(itemId) < quantity) return InventoryResult.NotEnoughItems;

            RemoveUnchecked(itemId, quantity);
            _gold = (int)Math.Min(_gold + (long)spec.SellPrice * quantity, MaxGold);
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        /// <summary>
        /// Replaces the whole state (new game or load). Unknown items, bad quantities and stacks that
        /// do not fit are skipped and reported in <paramref name="problems"/>. Raises both events.
        /// </summary>
        public void Reset(int gold, string equippedWeaponId, IEnumerable<ItemStack> items, List<string> problems = null)
        {
            Array.Clear(_slotIds, 0, _slotIds.Length);
            Array.Clear(_slotQuantities, 0, _slotQuantities.Length);
            _gold = Mathf.Clamp(gold, 0, MaxGold);
            if (gold < 0) problems?.Add($"negative gold {gold} set to 0");

            _equippedWeaponId = null;
            if (!string.IsNullOrEmpty(equippedWeaponId))
            {
                if (_lookup.TryGet(equippedWeaponId, out var weaponSpec) && weaponSpec.IsWeapon) _equippedWeaponId = equippedWeaponId;
                else problems?.Add($"equipped weapon '{equippedWeaponId}' is unknown or not a weapon");
            }

            if (items != null)
            {
                foreach (var stack in items)
                {
                    if (stack.Quantity <= 0)
                    {
                        problems?.Add($"stack '{stack.ItemId}' has quantity {stack.Quantity}");
                        continue;
                    }

                    if (!_lookup.TryGet(stack.ItemId, out var spec))
                    {
                        problems?.Add($"unknown item '{stack.ItemId}'");
                        continue;
                    }

                    var fits = (int)Math.Min(FreeCapacity(spec), stack.Quantity);
                    if (fits < stack.Quantity) problems?.Add($"{stack.Quantity - fits} x '{stack.ItemId}' did not fit");
                    if (fits > 0) AddUnchecked(spec, fits);
                }
            }

            Changed?.Invoke();
            EquipmentChanged?.Invoke();
        }

        public void WriteTo(InventorySaveData data)
        {
            data.gold = _gold;
            data.equippedWeaponId = _equippedWeaponId;
            data.items.Clear();
            for (var i = 0; i < _slotIds.Length; i++)
            {
                if (_slotIds[i] != null) data.items.Add(new ItemStackData { itemId = _slotIds[i], quantity = _slotQuantities[i] });
            }
        }

        public void ReadFrom(InventorySaveData data, List<string> problems = null)
        {
            var stacks = new List<ItemStack>();
            if (data?.items != null)
            {
                foreach (var entry in data.items)
                {
                    if (entry == null || entry.quantity <= 0)
                    {
                        problems?.Add("empty or invalid stack entry skipped");
                        continue;
                    }

                    stacks.Add(new ItemStack(entry.itemId, entry.quantity));
                }
            }

            Reset(data?.gold ?? 0, data?.equippedWeaponId, stacks, problems);
        }

        // ---- internals -------------------------------------------------------------------

        private long FreeCapacity(ItemSpec spec)
        {
            long free = 0;
            for (var i = 0; i < _slotIds.Length; i++)
            {
                if (_slotIds[i] == null) free += spec.MaxStack;
                else if (_slotIds[i] == spec.Id) free += Math.Max(0, spec.MaxStack - _slotQuantities[i]);
            }

            return free;
        }

        /// <summary>Fills existing stacks first, then empty slots. Caller has checked capacity.</summary>
        private void AddUnchecked(ItemSpec spec, int quantity)
        {
            for (var i = 0; i < _slotIds.Length && quantity > 0; i++)
            {
                if (_slotIds[i] != spec.Id) continue;
                var room = spec.MaxStack - _slotQuantities[i];
                if (room <= 0) continue;
                var add = Math.Min(room, quantity);
                _slotQuantities[i] += add;
                quantity -= add;
            }

            for (var i = 0; i < _slotIds.Length && quantity > 0; i++)
            {
                if (_slotIds[i] != null) continue;
                var add = Math.Min(spec.MaxStack, quantity);
                _slotIds[i] = spec.Id;
                _slotQuantities[i] = add;
                quantity -= add;
            }

            if (quantity > 0) throw new InvalidOperationException("Inventory capacity check failed: this is a bug.");
        }

        /// <summary>Removes from the last stacks first, so earlier stacks stay full. Caller has checked the count.</summary>
        private void RemoveUnchecked(string itemId, int quantity)
        {
            for (var i = _slotIds.Length - 1; i >= 0 && quantity > 0; i--)
            {
                if (_slotIds[i] != itemId) continue;
                var take = Math.Min(_slotQuantities[i], quantity);
                _slotQuantities[i] -= take;
                quantity -= take;
                if (_slotQuantities[i] == 0) _slotIds[i] = null;
            }

            if (quantity > 0) throw new InvalidOperationException("Inventory count check failed: this is a bug.");
        }

        private int LastSlotOf(string itemId)
        {
            for (var i = _slotIds.Length - 1; i >= 0; i--)
            {
                if (_slotIds[i] == itemId) return i;
            }

            return -1;
        }
    }
}
