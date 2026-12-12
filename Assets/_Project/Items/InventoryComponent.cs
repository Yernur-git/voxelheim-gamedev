using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Items
{
    /// <summary>Starting items and gold for a new game.</summary>
    [Serializable]
    public sealed class StartingKit
    {
        [Min(0)] public int gold = 60;
        public string equippedWeaponId = "item.sword";
        public List<ItemStackData> items = new List<ItemStackData>
        {
            new ItemStackData { itemId = "item.potion_health", quantity = 2 },
        };
    }

    /// <summary>
    /// Scene adapter of <see cref="InventoryModel"/>: implements <see cref="IInventory"/> for other systems
    /// and <see cref="ISaveParticipant"/> (inventory section) for the save coordinator.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryComponent : MonoBehaviour, IInventory, ISaveParticipant
    {
        [SerializeField] private ItemCatalog catalog;
        [SerializeField, Min(1)] private int slotCount = InventoryModel.DefaultSlotCount;
        [SerializeField] private StartingKit startingKit = new StartingKit();

        private InventoryModel _model;

        public event Action InventoryChanged;
        public event Action EquipmentChanged;

        /// <summary>The plain model (slots by index, used by the inventory screen and tests).</summary>
        public InventoryModel Model
        {
            get
            {
                EnsureModel();
                return _model;
            }
        }

        public ItemCatalog Catalog => catalog;

        private void Awake()
        {
            EnsureModel();
        }

        private void EnsureModel()
        {
            if (_model != null) return;
            var lookup = catalog != null ? catalog.CreateLookup() : new ItemLookup(null);
            if (catalog == null) Debug.LogWarning($"{name}: InventoryComponent has no ItemCatalog; every item will be invalid.", this);

            _model = new InventoryModel(lookup, slotCount);
            _model.Changed += () => InventoryChanged?.Invoke();
            _model.EquipmentChanged += () => EquipmentChanged?.Invoke();
            ApplyStartingKit();
        }

        private void ApplyStartingKit()
        {
            var problems = new List<string>();
            var stacks = new List<ItemStack>();
            if (startingKit?.items != null)
            {
                foreach (var entry in startingKit.items)
                {
                    if (entry != null && entry.quantity > 0) stacks.Add(new ItemStack(entry.itemId, entry.quantity));
                }
            }

            _model.Reset(startingKit?.gold ?? 0, startingKit?.equippedWeaponId, stacks, problems);
            LogProblems("starting kit", problems);
        }

        private void LogProblems(string context, List<string> problems)
        {
            if (problems.Count > 0) Debug.LogWarning($"{name}: inventory {context}: {string.Join("; ", problems)}", this);
        }

        // ---- IInventory ------------------------------------------------------------------

        public int Gold => Model.Gold;
        public IReadOnlyList<ItemStack> Items => Model.GetItems();
        public int GetCount(string itemId) => Model.GetCount(itemId);
        public bool CanAdd(string itemId, int quantity) => Model.CanAdd(itemId, quantity);
        public InventoryResult TryAdd(string itemId, int quantity) => Model.TryAdd(itemId, quantity);
        public InventoryResult TryRemove(string itemId, int quantity) => Model.TryRemove(itemId, quantity);

        public void AddGold(int amount)
        {
            if (amount < 0) Debug.LogWarning($"{name}: AddGold({amount}) ignored; gold is only removed by vendor operations.", this);
            else Model.TryAddGold(amount);
        }

        public string EquippedWeaponId => Model.EquippedWeaponId;
        public bool TryGetEquippedWeapon(out WeaponInfo weapon) => Model.TryGetEquippedWeapon(out weapon);
        public InventoryResult TryEquipWeapon(string itemId) => Model.TryEquipWeapon(itemId);
        public InventoryResult TryConsume(string itemId, out ConsumableEffect effect) => Model.TryConsume(itemId, out effect);
        public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect) => Model.TryGetConsumableEffect(itemId, out effect);
        public InventoryResult TryBuy(string itemId, int quantity) => Model.TryBuy(itemId, quantity);
        public InventoryResult TrySell(string itemId, int quantity) => Model.TrySell(itemId, quantity);

        // ---- ISaveParticipant ------------------------------------------------------------

        public SaveLoadPhase Phase => SaveLoadPhase.InventoryAndEquipment;

        public void ResetForNewGame()
        {
            EnsureModel();
            ApplyStartingKit();
        }

        public void WriteTo(SaveData data) => Model.WriteTo(data.inventory);

        public void ReadFrom(SaveData data)
        {
            var problems = new List<string>();
            Model.ReadFrom(data.inventory, problems);
            LogProblems("load", problems);
        }
    }
}
