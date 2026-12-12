using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Voxelheim.Core;
using Voxelheim.Dungeons;

namespace Voxelheim.World
{
    /// <summary>
    /// Moves the player between the overworld and dungeon floors.
    ///
    /// Choice: each floor is its own scene, loaded ADDITIVELY next to the overworld scene (the floor content sits
    /// at a far offset, x = 200 m), and the player is moved with <see cref="IPlayerCharacter.Teleport"/> (HP/MP kept). The overworld scene keeps every system object
    /// (player, inventory, progression, enemies, WorldProgress), so no DontDestroyOnLoad, no static state and no
    /// re-wiring of inspector references is needed; the floor gets its dependencies through
    /// <see cref="DungeonFloor.Begin"/>, including one encounter sequence per entry from <see cref="WorldState"/>. While in a floor the overworld environment, interactables and spawn zones
    /// are disabled (cheaper on Android). Leaving unloads the floor scene, so its memory is freed.
    /// </summary>
    public sealed class FloorTravel : MonoBehaviour
    {
        [Serializable]
        public sealed class FloorScene
        {
            public string floorId;
            public string sceneName;
            [Tooltip("Asset path, used in the Editor so the scene does not have to be in Build Settings.")]
            public string scenePath;
        }

        [SerializeField] private WorldProgress world;
        [SerializeField] private List<FloorScene> floors = new List<FloorScene>();
        [SerializeField, Tooltip("Overworld roots disabled while the player is inside a floor.")]
        private List<GameObject> overworldRoots = new List<GameObject>();

        private DungeonFloor _floor;
        private Scene _floorScene;
        private bool _busy;

        public bool IsInFloor => _floor != null;
        public bool IsBusy => _busy;
        public string ActiveFloorId => _floor != null ? _floor.FloorId : null;

        /// <summary>The floor the player is in (null in the overworld); the minimap reads its bounds and markers.</summary>
        public DungeonFloor ActiveFloor => _floor;

        /// <summary>Raised after the player entered or left a floor.</summary>
        public event Action FloorChanged;

        /// <summary>Raised with a short message key for HUD/world feedback (e.g. a floor that is not built yet).</summary>
        public event Action<string> Feedback;

        public bool HasScene(string floorId) => Find(floorId) != null;

        public bool EnterFloor(string floorId)
        {
            if (_busy || _floor != null) return false;
            var entry = Find(floorId);
            if (entry == null)
            {
                Debug.Log($"[Travel] {floorId} is planned for a later stage (no scene yet).");
                Feedback?.Invoke("ui.world.feedback.floor_not_ready");
                return false;
            }

            StartCoroutine(EnterRoutine(entry));
            return true;
        }

        private IEnumerator EnterRoutine(FloorScene entry)
        {
            _busy = true;
            var op = LoadAdditive(entry);
            if (op == null)
            {
                Debug.LogError($"[Travel] cannot load the scene of {entry.floorId} ('{entry.sceneName}'). Add it to Build Settings for player builds.");
                _busy = false;
                yield break;
            }

            yield return op;
            _floorScene = FindLoadedScene(entry);
            DungeonFloor floor = null;
            if (_floorScene.IsValid())
            {
                foreach (var root in _floorScene.GetRootGameObjects())
                {
                    floor = root.GetComponentInChildren<DungeonFloor>(true);
                    if (floor != null) break;
                }
            }

            if (floor == null)
            {
                Debug.LogError($"[Travel] scene '{entry.sceneName}' has no DungeonFloor.");
                if (_floorScene.IsValid()) SceneManager.UnloadSceneAsync(_floorScene);
                _busy = false;
                yield break;
            }

            foreach (var root in overworldRoots)
            {
                if (root != null) root.SetActive(false);
            }

            _floor = floor;
            _floor.Cleared += OnFloorCleared;
            _floor.ExitRequested += OnExitRequested;
            _floor.NextFloorRequested += OnNextFloorRequested;

            var state = world.State;
            state.EnterFloor(entry.floorId);
            state.SetCheckpoint(WorldIds.CheckpointRuinsEntrance);
            var cleared = state.IsFloorCleared(entry.floorId);
            _floor.Begin(world.Encounters, world.Player, cleared, state.TakeEncounterSequence);
            state.SyncClearedFloorObjective(cleared ? entry.floorId : WorldIds.Floors[Math.Max(0, WorldIds.FloorIndex(entry.floorId) - 1)]);
            TeleportPlayer(_floor.EntryPose);
            Debug.Log($"[Travel] entered {entry.floorId}.");
            _busy = false;
            FloorChanged?.Invoke();
        }

        /// <summary>Leaves the current floor. With <paramref name="teleportPlayer"/> the player appears at the ruins entrance.</summary>
        public void ExitFloor(bool teleportPlayer)
        {
            if (_floor == null) return;
            var floorId = _floor.FloorId;
            _floor.Cleared -= OnFloorCleared;
            _floor.ExitRequested -= OnExitRequested;
            _floor.NextFloorRequested -= OnNextFloorRequested;
            _floor.End();
            _floor = null;

            foreach (var root in overworldRoots)
            {
                if (root != null) root.SetActive(true);
            }

            world.State.ExitFloor();
            if (teleportPlayer && world.TryGetSpawnPose(WorldIds.SpawnRuinsEntrance, out var pose)) TeleportPlayer(pose);
            if (_floorScene.IsValid() && _floorScene.isLoaded) SceneManager.UnloadSceneAsync(_floorScene);
            Debug.Log($"[Travel] left {floorId}.");
            FloorChanged?.Invoke();
        }

        private void OnFloorCleared(string floorId) => world.State.MarkFloorCleared(floorId);
        private void OnExitRequested() => ExitFloor(teleportPlayer: true);

        private void OnNextFloorRequested(string nextFloorId)
        {
            if (string.IsNullOrEmpty(nextFloorId))
            {
                // The last floor: its far stairs lead back up to the ruins entrance.
                ExitFloor(teleportPlayer: true);
                return;
            }

            if (!HasScene(nextFloorId))
            {
                Debug.Log($"[Travel] {nextFloorId} is planned for a later stage.");
                Feedback?.Invoke("ui.world.feedback.floor_not_ready");
                return;
            }

            StartCoroutine(SwitchFloor(nextFloorId));
        }

        private IEnumerator SwitchFloor(string nextFloorId)
        {
            ExitFloor(teleportPlayer: false);
            yield return null;
            EnterFloor(nextFloorId);
        }

        // Floor travel moves the living player without touching HP/MP (SHARED_CONTRACTS rule 5a).
        private void TeleportPlayer(Pose pose)
        {
            var player = world.Player;
            if (player == null)
            {
                Debug.LogWarning("[Travel] no IPlayerCharacter assigned on WorldProgress; the player was not moved.", this);
                return;
            }

            player.Teleport(pose.position, pose.rotation);
        }

        private FloorScene Find(string floorId)
        {
            foreach (var f in floors)
            {
                if (f != null && f.floorId == floorId) return f;
            }

            return null;
        }

        private static AsyncOperation LoadAdditive(FloorScene entry)
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(entry.scenePath))
            {
                return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    entry.scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            }
#endif
            if (string.IsNullOrEmpty(entry.sceneName) || !Application.CanStreamedLevelBeLoaded(entry.sceneName)) return null;
            return SceneManager.LoadSceneAsync(entry.sceneName, LoadSceneMode.Additive);
        }

        private static Scene FindLoadedScene(FloorScene entry)
        {
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s.path == entry.scenePath || s.name == entry.sceneName) return s;
            }

            return default;
        }
    }
}
