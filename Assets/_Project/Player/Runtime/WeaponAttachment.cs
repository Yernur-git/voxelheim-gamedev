using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Shows the equipped weapon (<see cref="IInventory.EquippedWeaponId"/>) in the Hand.R socket.
    /// Spawned models are kept (inactive) and reused when the player switches back.
    /// </summary>
    public sealed class WeaponAttachment : MonoBehaviour
    {
        [SerializeField] private WeaponVisualLibrary library;
        [SerializeField] private InterfaceRef<IInventory> inventory;
        [SerializeField, Tooltip("WeaponSocket under the Hand.R bone.")] private Transform socket;

        private readonly Dictionary<string, GameObject> _spawned = new Dictionary<string, GameObject>();
        private IInventory _inventory;
        private GameObject _current;

        public string CurrentItemId { get; private set; }
        public Transform Socket => socket;

        /// <summary>Base weapon of an item (item.hunter_axe -> item.axe) for attack clips and feel; the id itself when unknown.</summary>
        public string FamilyOf(string itemId) => library != null ? library.FamilyOf(itemId) : itemId;

        public void SetSource(IInventory source)
        {
            Unsubscribe();
            _inventory = source;
            Subscribe();
        }

        private void OnEnable()
        {
            _inventory ??= inventory.Value;
            Subscribe();
        }

        private void OnDisable() => Unsubscribe();

        private void Subscribe()
        {
            if (_inventory != null)
            {
                _inventory.EquipmentChanged -= Refresh;
                _inventory.EquipmentChanged += Refresh;
            }

            Refresh();
        }

        private void Unsubscribe()
        {
            if (_inventory != null) _inventory.EquipmentChanged -= Refresh;
        }

        public void Refresh() => Show(_inventory?.EquippedWeaponId);

        public void Show(string itemId)
        {
            if (itemId == CurrentItemId && (_current != null || itemId == null)) return;
            if (_current != null) _current.SetActive(false);
            _current = null;
            CurrentItemId = itemId;
            if (library == null || socket == null || !library.TryGet(itemId, out var entry)) return;

            if (!_spawned.TryGetValue(itemId, out var go) || go == null)
            {
                go = WeaponVisualLibrary.Spawn(entry, socket);
                _spawned[itemId] = go;
            }

            go.SetActive(true);
            _current = go;
        }
    }
}
