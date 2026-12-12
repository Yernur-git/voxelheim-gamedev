using System;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Items;
using Voxelheim.Persistence;

namespace Voxelheim.UI
{
    /// <summary>
    /// Scene adapter of <see cref="DeathCoordinator"/> (UI &amp; Services owns the death flow, SHARED_CONTRACTS rule 6).
    /// Wire the player, inventory and world through Core interfaces, plus the save coordinator, the item catalog (only
    /// items of category Resource are lost) and the game UI (death screen). Sits next to <see cref="GameUIController"/>
    /// on the GameUI root. Flow: Died → penalty once → death screen → save → Retry → respawn point → Respawn.
    /// After a load or a new game the death screen closes and a player still dead is respawned.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathCoordinatorBehaviour : MonoBehaviour
    {
        [Header("Other systems (Core interfaces)")]
        [SerializeField, Tooltip("Player & Combat: PlayerVitals (Died, Respawn).")]
        private InterfaceRef<IPlayerCharacter> player;
        [SerializeField, Tooltip("UI & Services: InventoryComponent (the penalty removes resources through it).")]
        private InterfaceRef<IInventory> inventory;
        [SerializeField, Tooltip("World & Quests: WorldProgress (respawn point).")]
        private InterfaceRef<IWorldProgress> world;

        [Header("UI & Services")]
        [SerializeField] private SaveCoordinatorBehaviour saveCoordinator;
        [SerializeField, Tooltip("Decides what is a resource. Empty = the GameUIController's catalog.")]
        private ItemCatalog itemCatalog;
        [SerializeField, Tooltip("Empty = the GameUIController on this object.")]
        private GameUIController ui;

        private DeathCoordinator _coordinator;
        private Func<bool> _saveOverride;
        private bool _subscribed;

        public DeathCoordinator Coordinator
        {
            get
            {
                Initialize();
                return _coordinator;
            }
        }

        private void OnEnable() => Initialize();

        private void OnDisable() => Unsubscribe();

        /// <summary>Resolves references and subscribes (idempotent; also used by edit-mode tests where OnEnable does not run).</summary>
        public void Initialize()
        {
            if (_coordinator == null)
            {
                if (ui == null) ui = GetComponent<GameUIController>();
                _coordinator = new DeathCoordinator(player.Value, inventory.Value, world.Value, IsResource, Save);
            }

            Subscribe();
        }

        /// <summary>Tests: replaces the file save (so no save file is written).</summary>
        public void SetSaveForTests(Func<bool> save) => _saveOverride = save;

        private void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            _coordinator.Attach();
            _coordinator.DeathHandled += OnDeathHandled;
            _coordinator.Respawned += OnRespawned;
            if (ui != null) ui.RetryRequested += OnRetryRequested;
            if (saveCoordinator != null)
            {
                saveCoordinator.GameLoaded += OnGameLoaded;
                saveCoordinator.NewGameStarted += OnNewGameStarted;
            }
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            _subscribed = false;
            _coordinator.Detach();
            _coordinator.DeathHandled -= OnDeathHandled;
            _coordinator.Respawned -= OnRespawned;
            if (ui != null) ui.RetryRequested -= OnRetryRequested;
            if (saveCoordinator != null)
            {
                saveCoordinator.GameLoaded -= OnGameLoaded;
                saveCoordinator.NewGameStarted -= OnNewGameStarted;
            }
        }

        private void OnDeathHandled(System.Collections.Generic.IReadOnlyList<ItemStack> losses)
        {
            if (ui != null) ui.ShowDeathScreen(losses);
        }

        private void OnRetryRequested() => _coordinator.Retry();

        /// <summary>A rewarded revive was granted: closes the pending death (see <see cref="DeathCoordinator.Revived"/>).</summary>
        public bool NotifyRevived()
        {
            Initialize();
            return _coordinator.Revived();
        }

        private void OnRespawned()
        {
            if (ui != null) ui.HideDeathScreen();
        }

        private void OnGameLoaded(SaveLoadResult _) => _coordinator.OnGameLoaded();

        private void OnNewGameStarted() => _coordinator.OnGameLoaded();

        private bool IsResource(string itemId)
        {
            ItemDefinition definition = null;
            var found = itemCatalog != null ? itemCatalog.TryGetDefinition(itemId, out definition)
                : ui != null && ui.TryGetItem(itemId, out definition);
            return found && definition != null && definition.Category == ItemCategory.Resource;
        }

        private bool Save()
        {
            if (_saveOverride != null) return _saveOverride();
            return saveCoordinator != null && saveCoordinator.SaveGame();
        }
    }
}
