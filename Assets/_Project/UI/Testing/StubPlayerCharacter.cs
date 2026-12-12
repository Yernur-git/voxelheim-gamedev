using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>
    /// Test stand-in for Player &amp; Combat's <see cref="IPlayerCharacter"/> and <see cref="IConsumableUser"/>.
    /// Follows the shared potion rule: the UI calls <see cref="TryUseConsumable"/>, the player calls
    /// <see cref="IInventory.TryConsume"/>, applies the effect capped at the maximums and reports what was restored.
    /// </summary>
    public sealed class StubPlayerCharacter : MonoBehaviour, IPlayerCharacter, IConsumableUser
    {
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float health = 64f;
        [SerializeField] private float maxMana = 60f;
        [SerializeField] private float mana = 22f;
        [SerializeField] private InterfaceRef<IInventory> inventory;

        private IInventory _inventoryOverride;
        private bool _hasInventoryOverride;

        public Transform Root => transform;
        public VitalsSnapshot Vitals => new VitalsSnapshot(health, maxHealth, mana, maxMana);

        public event Action<VitalsSnapshot> VitalsChanged;
        public event Action Died;
        public event Action<string, ConsumableEffect> ConsumableUsed;

        private IInventory Inventory => _hasInventoryOverride ? _inventoryOverride : inventory.Value;

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            health = maxHealth;
            mana = maxMana;
            VitalsChanged?.Invoke(Vitals);
        }

        /// <summary>Moves the living player; HP/MP unchanged, no <see cref="VitalsChanged"/>. Ignored while dead.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (health <= 0f) return;
            transform.SetPositionAndRotation(position, rotation);
        }

        public ConsumableUseResult TryUseConsumable(string itemId, out InventoryResult inventoryResult)
        {
            inventoryResult = InventoryResult.InvalidItem;
            if (health <= 0f) return ConsumableUseResult.Dead;
            var inv = Inventory;
            if (inv == null) return ConsumableUseResult.NoInventory;

            // Shared rule (SHARED_CONTRACTS rule 2): read the effect first, never consume to probe.
            if (!inv.TryGetConsumableEffect(itemId, out var preview))
            {
                inventoryResult = RefusalReason(inv, itemId);
                return ConsumableUseResult.InventoryRefused;
            }

            if (!Consumables.WouldRestore(preview, Vitals)) return ConsumableUseResult.AlreadyFull;

            inventoryResult = inv.TryConsume(itemId, out var effect);
            if (inventoryResult != InventoryResult.Success) return ConsumableUseResult.InventoryRefused;

            var restoredHealth = Mathf.Clamp(effect.RestoreHealth, 0f, maxHealth - health);
            var restoredMana = Mathf.Clamp(effect.RestoreMana, 0f, maxMana - mana);
            health += restoredHealth;
            mana += restoredMana;
            VitalsChanged?.Invoke(Vitals);
            ConsumableUsed?.Invoke(itemId, new ConsumableEffect(restoredHealth, restoredMana));
            return ConsumableUseResult.Used;
        }

        /// <summary>Not consumable: an item the player owns (or wields) is NotConsumable, anything else InvalidItem.</summary>
        private static InventoryResult RefusalReason(IInventory inv, string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return InventoryResult.InvalidItem;
            return inv.GetCount(itemId) > 0 || inv.EquippedWeaponId == itemId ? InventoryResult.NotConsumable : InventoryResult.InvalidItem;
        }

        /// <summary>For tests: replaces the inspector inventory (null = no inventory wired).</summary>
        public void SetInventoryForTests(IInventory value)
        {
            _inventoryOverride = value;
            _hasInventoryOverride = true;
        }

        [ContextMenu("Take 15 damage")]
        public void TakeDamage15()
        {
            if (health <= 0f) return;
            health = Mathf.Max(0f, health - 15f);
            VitalsChanged?.Invoke(Vitals);
            if (health <= 0f) Died?.Invoke();
        }

        [ContextMenu("Spend 10 mana")]
        public void SpendMana10()
        {
            mana = Mathf.Max(0f, mana - 10f);
            VitalsChanged?.Invoke(Vitals);
        }

        public void SetVitals(float newHealth, float newMana)
        {
            health = Mathf.Clamp(newHealth, 0f, maxHealth);
            mana = Mathf.Clamp(newMana, 0f, maxMana);
            VitalsChanged?.Invoke(Vitals);
        }
    }
}
