using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Persistence
{
    /// <summary>
    /// Scene adapter of <see cref="SaveCoordinator"/>. Drag every <see cref="ISaveParticipant"/> into
    /// the list (any order: they are sorted by phase). Saves to Application.persistentDataPath.
    /// With the player and world references wired it also applies <see cref="SavedPlayerPlacement"/>:
    /// no raw position is saved from inside a dungeon floor (or of a dead player), and after a load without a usable
    /// position, or after a new game, the player is teleported to the world's respawn point.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SaveCoordinatorBehaviour : MonoBehaviour
    {
        [SerializeField] private List<InterfaceRef<ISaveParticipant>> participants = new List<InterfaceRef<ISaveParticipant>>();
        [SerializeField] private string saveFileName = SaveCoordinator.DefaultFileName;

        [Header("Player placement (optional)")]
        [SerializeField, Tooltip("Player & Combat: the player (position rules after load/new game).")]
        private InterfaceRef<IPlayerCharacter> player;
        [SerializeField, Tooltip("World & Quests: current floor and respawn point.")]
        private InterfaceRef<IWorldProgress> world;

        [SerializeField, Tooltip("Save automatically when the app is paused (Android home button) or quits, while a game is running.")]
        private bool saveOnPauseAndQuit = true;

        private SaveCoordinator _coordinator;

        /// <summary>True between New Game/Continue and returning to the main menu.</summary>
        public bool IsSessionActive { get; private set; }

        /// <summary>Raised after <see cref="LoadGame"/> finished (every participant read, player placed), with its result.</summary>
        public event Action<SaveLoadResult> GameLoaded;

        /// <summary>Raised after <see cref="StartNewGame"/> reset every participant.</summary>
        public event Action NewGameStarted;

        public SaveCoordinator Coordinator
        {
            get
            {
                if (_coordinator == null)
                {
                    var list = new List<ISaveParticipant>();
                    foreach (var reference in participants)
                    {
                        var participant = reference.Value;
                        if (participant != null) list.Add(participant);
                        else if (reference.IsAssigned) Debug.LogWarning($"{name}: a save participant reference does not implement ISaveParticipant.", this);
                    }

                    _coordinator = new SaveCoordinator(new PhysicalFileSystem(), Application.persistentDataPath, list, saveFileName)
                    {
                        // A position inside a transient floor scene (or of a dead player) is never stored: see SavedPlayerPlacement.
                        BeforeWrite = data => SavedPlayerPlacement.BeforeWrite(data, world.Value, player.Value),
                        AfterRead = data => SavedPlayerPlacement.AfterRead(data, world.Value, player.Value),
                        AfterReset = () => SavedPlayerPlacement.PlaceAtRespawnPoint(world.Value, player.Value),
                    };
                }

                return _coordinator;
            }
        }

        public bool HasValidSave => Coordinator.HasValidSave();

        public void StartNewGame() => StartNewGame(null);

        /// <summary>
        /// New game; <paramref name="afterCharacterReset"/> runs right after the character/progression participants were
        /// reset (e.g. start the chosen race) and before inventory, world and player state are reset
        /// (<see cref="SaveCoordinator.ResetForNewGame(Action)"/>).
        /// </summary>
        public void StartNewGame(Action afterCharacterReset)
        {
            Coordinator.ResetForNewGame(afterCharacterReset);
            IsSessionActive = true;
            NewGameStarted?.Invoke();
        }

        public SaveLoadResult LoadGame()
        {
            var result = Coordinator.Load();
            IsSessionActive = true;
            GameLoaded?.Invoke(result);
            return result;
        }

        public bool SaveGame() => Coordinator.Save();

        /// <summary>Deletes the save and its backup (after the player confirmed it) and ends the session.</summary>
        public bool DeleteSave()
        {
            IsSessionActive = false;
            return Coordinator.DeleteSave();
        }

        /// <summary>Call when returning to the main menu (after saving).</summary>
        public void EndSession() => IsSessionActive = false;

        private void OnApplicationPause(bool paused)
        {
            if (paused && saveOnPauseAndQuit && IsSessionActive) SaveGame();
        }

        private void OnApplicationQuit()
        {
            if (saveOnPauseAndQuit && IsSessionActive) SaveGame();
        }
    }
}
