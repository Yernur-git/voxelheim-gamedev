using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// The single death coordinator (SHARED_CONTRACTS rule 6), plain C#:
    /// <see cref="IPlayerCharacter.Died"/> → the 30 % resource penalty (once per death, through
    /// <see cref="IInventory.TryRemove"/>) → <see cref="DeathHandled"/> (death screen with the losses) → save →
    /// <see cref="Retry"/>: <see cref="IWorldProgress.TryGetRespawnPoint"/> → <see cref="IPlayerCharacter.Respawn"/>
    /// (full HP/MP). A repeated Died before Retry and a second Retry do nothing, so the penalty is never doubled.
    /// Equipment, XP and quest progress are never touched.
    /// </summary>
    public sealed class DeathCoordinator
    {
        private readonly IPlayerCharacter _player;
        private readonly IInventory _inventory;
        private readonly IWorldProgress _world;
        private readonly Predicate<string> _isResource;
        private readonly Func<bool> _save;
        private readonly List<ItemStack> _losses = new List<ItemStack>();
        private bool _attached;

        /// <param name="isResource">True for items of category Resource (the only ones the penalty may remove).</param>
        /// <param name="save">Writes the save file; called once per death, after the penalty.</param>
        public DeathCoordinator(IPlayerCharacter player, IInventory inventory, IWorldProgress world, Predicate<string> isResource,
            Func<bool> save)
        {
            _player = player;
            _inventory = inventory;
            _world = world;
            _isResource = isResource;
            _save = save;
        }

        /// <summary>True from a handled death until the player is respawned.</summary>
        public bool IsAwaitingRetry { get; private set; }

        /// <summary>What the latest penalty actually removed.</summary>
        public IReadOnlyList<ItemStack> LastLosses => _losses;

        /// <summary>Deaths that applied the penalty (tests, diagnostics).</summary>
        public int DeathsHandled { get; private set; }

        /// <summary>Raised once per death after the penalty with the removed resources: show the death screen.</summary>
        public event Action<IReadOnlyList<ItemStack>> DeathHandled;

        /// <summary>Raised after the player was respawned (Retry, or a dead player after loading): hide the death screen.</summary>
        public event Action Respawned;

        public void Attach()
        {
            if (_attached || _player == null) return;
            _player.Died += OnPlayerDied;
            _player.VitalsChanged += OnVitalsChanged;
            _attached = true;
        }

        public void Detach()
        {
            if (!_attached) return;
            _player.Died -= OnPlayerDied;
            _player.VitalsChanged -= OnVitalsChanged;
            _attached = false;
        }

        /// <summary>
        /// The player came back to life while the death screen was waiting (the rewarded revive respawns the hero at the
        /// death spot through <see cref="IPlayerCharacter.Respawn"/>): the death ends like <see cref="Revived"/>.
        /// Retry and loads clear the flag before they respawn, so they never get here.
        /// </summary>
        private void OnVitalsChanged(VitalsSnapshot vitals)
        {
            if (IsAwaitingRetry && vitals.IsAlive) Revived();
        }

        /// <summary>Handler of <see cref="IPlayerCharacter.Died"/> (public for tests).</summary>
        public void OnPlayerDied()
        {
            if (IsAwaitingRetry) return; // the same death reported twice: the penalty is applied once
            if (_player != null && _player.Vitals.IsAlive) return; // a stray event for a living player is not a death
            IsAwaitingRetry = true;
            DeathsHandled++;
            ApplyPenalty();
            DeathHandled?.Invoke(_losses);

            // Saved after the penalty, so quitting on the death screen cannot undo the loss. The player is dead in the
            // file; loading it revives them at the respawn point (see SavedPlayerPlacement and OnGameLoaded).
            if (_save != null && !_save()) Debug.LogWarning("DeathCoordinator: the game could not be saved after the death.");
        }

        /// <summary>Retry: respawn at the village/checkpoint with full HP/MP. False (nothing happens) when no death is pending.</summary>
        public bool Retry()
        {
            if (!IsAwaitingRetry || _player == null) return false;
            IsAwaitingRetry = false;
            RespawnAtRespawnPoint();
            Respawned?.Invoke();
            return true;
        }

        /// <summary>
        /// The player was revived by a rewarded offer (<see cref="RewardedPlacement.Revive"/>; the offer service revives
        /// the player and gives the losses back). Ends the pending death without a respawn at the checkpoint, so the
        /// next death is handled normally. A player who is somehow still dead is respawned at the respawn point.
        /// False when no death is pending.
        /// </summary>
        public bool Revived()
        {
            if (!IsAwaitingRetry) return false;
            IsAwaitingRetry = false;
            _losses.Clear();
            if (_player != null && !_player.Vitals.IsAlive) RespawnAtRespawnPoint();
            Respawned?.Invoke();
            return true;
        }

        /// <summary>
        /// After a load or a new game: a death that was on screen belongs to the previous state and is dropped. A player
        /// who is still dead (an implementation that keeps HP 0 from the file) is respawned at the respawn point.
        /// </summary>
        public void OnGameLoaded()
        {
            IsAwaitingRetry = false;
            _losses.Clear();
            if (_player != null && !_player.Vitals.IsAlive) RespawnAtRespawnPoint();
            Respawned?.Invoke();
        }

        private void ApplyPenalty()
        {
            _losses.Clear();
            if (_inventory == null) return;
            foreach (var loss in DeathPenalty.Compute(_inventory.Items, _isResource))
            {
                var result = _inventory.TryRemove(loss.ItemId, loss.Quantity);
                if (result == InventoryResult.Success) _losses.Add(loss);
                else Debug.LogWarning($"DeathCoordinator: could not remove {loss.Quantity} x {loss.ItemId}: {result}");
            }
        }

        private void RespawnAtRespawnPoint()
        {
            Vector3 position;
            Quaternion rotation;
            if (_world == null || !_world.TryGetRespawnPoint(out position, out rotation))
            {
                var root = _player.Root;
                position = root != null ? root.position : Vector3.zero;
                rotation = root != null ? root.rotation : Quaternion.identity;
                Debug.LogWarning("DeathCoordinator: no respawn point from IWorldProgress; respawning in place.");
            }

            _player.Respawn(position, rotation);
        }
    }
}
