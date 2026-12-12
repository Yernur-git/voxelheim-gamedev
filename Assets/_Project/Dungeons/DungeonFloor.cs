using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Voxelheim.Core;

namespace Voxelheim.Dungeons
{
    /// <summary>
    /// One dungeon floor scene. Asks Enemy &amp; Progression for its required enemies, opens its gate when all of
    /// them are defeated and reports <see cref="Cleared"/>. Every run (<see cref="Begin"/>) takes ONE new encounter
    /// sequence and uses the IDs <c>&lt;floorId&gt;.&lt;slot&gt;#&lt;run&gt;</c> (<see cref="EncounterIds.ForFloorSlot"/>),
    /// so a repeated run never asks for an ID that was already defeated. Walking onto the exit stairs raises <see cref="ExitRequested"/>; onto the stairs
    /// behind the gate, <see cref="NextFloorRequested"/>. Scene loading and world state are handled by the
    /// caller (World's FloorTravel), which injects the dependencies with <see cref="Begin"/>.
    /// </summary>
    public sealed class DungeonFloor : MonoBehaviour
    {
        [Serializable]
        public sealed class EnemySlot
        {
            public string slot = "guard_1";
            public Transform point;
            [Tooltip("enemy.* of this slot; empty = the floor's default enemy type.")]
            public string enemyTypeId;
        }

        [SerializeField] private string floorId = "floor.ruins_1";
        [SerializeField] private string nextFloorId = "floor.ruins_2";
        [SerializeField] private string enemyTypeId = "enemy.skeleton_guard";
        [SerializeField] private List<EnemySlot> requiredEnemies = new List<EnemySlot>();

        [Header("Gate")]
        [SerializeField] private Transform gate;
        [SerializeField] private Vector3 gateOpenOffset = new Vector3(0f, 3.6f, 0f);
        [SerializeField, Min(0.05f)] private float gateOpenSeconds = 1.5f;
        [SerializeField] private NavMeshObstacle gateObstacle;

        [Header("Minimap")]
        [SerializeField, Tooltip("World XZ rectangle of the floor for the minimap (x = world x, y = world z), relative to this object.")]
        private Rect mapRect = new Rect(-7f, -1f, 14f, 50f);
        [SerializeField, Tooltip("Slot shown as the boss on the minimap while it is alive (empty = none).")]
        private string bossSlot;

        [Header("Points")]
        [SerializeField] private Transform entryPoint;
        [SerializeField] private Transform exitPoint;
        [SerializeField] private Transform nextFloorPoint;
        [SerializeField, Min(0.3f)] private float stairsRadius = 1.3f;
        [SerializeField, Min(0.5f)] private float retrySpawnSeconds = 2f;

        private readonly List<string> _requiredIds = new List<string>();
        private readonly List<string> _pending = new List<string>();
        private readonly List<string> _active = new List<string>();
        private readonly Dictionary<string, EnemySlot> _slotById = new Dictionary<string, EnemySlot>(StringComparer.Ordinal);

        private FloorGate _gate;
        private IEnemyEncounters _encounters;
        private IPlayerCharacter _player;
        private Vector3 _gateClosed;
        private float _gateT;
        private bool _gateCaptured;
        private float _retryAt;
        private bool _exitArmed;
        private bool _nextArmed;

        public string FloorId => floorId;
        public string NextFloorId => nextFloorId;
        public bool IsRunning { get; private set; }
        public bool IsGateOpen => _gate != null && _gate.IsOpen;
        public int RemainingEnemies => _gate?.Remaining ?? 0;

        /// <summary>Encounter sequence of the current run; 0 when no enemies were requested (cleared floor, not started).</summary>
        public int RunSequence { get; private set; }

        /// <summary>Encounter IDs the gate of the current run waits for.</summary>
        public IReadOnlyList<string> RequiredEncounterIds => _requiredIds;

        /// <summary>Enemy type of a slot (its own type, otherwise the floor's default).</summary>
        public string EnemyTypeOf(EnemySlot slot) => slot != null && !string.IsNullOrEmpty(slot.enemyTypeId) ? slot.enemyTypeId : enemyTypeId;

        /// <summary>World XZ rectangle of the floor for the minimap.</summary>
        public Rect MapBounds => new Rect(transform.position.x + mapRect.x, transform.position.z + mapRect.y, mapRect.width, mapRect.height);

        /// <summary>
        /// Adds this floor's minimap markers: the exit stairs, the stairs down (once the gate is open) and the boss while
        /// it is alive in the current run. No allocation besides the list growth.
        /// </summary>
        public void GetMapMarkers(List<MapMarker> into)
        {
            if (exitPoint != null) into.Add(new MapMarker(floorId + ".exit", MapMarkerKind.Stairs, exitPoint.position));
            if (nextFloorPoint != null && IsGateOpen)
                into.Add(new MapMarker(string.IsNullOrEmpty(nextFloorId) ? floorId + ".exit_up" : nextFloorId, MapMarkerKind.Stairs, nextFloorPoint.position));
            if (!string.IsNullOrEmpty(bossSlot) && IsRunning && !IsGateOpen)
            {
                foreach (var s in requiredEnemies)
                {
                    if (s == null || s.slot != bossSlot || s.point == null) continue;
                    into.Add(new MapMarker(EnemyTypeOf(s), MapMarkerKind.Boss, s.point.position));
                }
            }
        }

        /// <summary>
        /// Where the player should go on this floor: the nearest required enemy slot that is not defeated yet, otherwise
        /// the stairs down (or the exit on the last floor).
        /// </summary>
        public bool TryGetObjectivePoint(Vector3 from, out Vector3 point)
        {
            var best = float.MaxValue;
            point = default;
            if (IsRunning && _gate != null && !_gate.IsOpen)
            {
                foreach (var pair in _slotById)
                {
                    if (!_pending.Contains(pair.Key) && !_active.Contains(pair.Key)) continue;
                    var p = pair.Value.point != null ? pair.Value.point.position : transform.position;
                    var d = (p - from).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        point = p;
                    }
                }

                if (best < float.MaxValue) return true;
            }

            var target = !string.IsNullOrEmpty(nextFloorId) && nextFloorPoint != null ? nextFloorPoint : exitPoint;
            if (target == null) return false;
            point = target.position;
            return true;
        }

        public Pose EntryPose => entryPoint != null ? new Pose(entryPoint.position, entryPoint.rotation) : new Pose(transform.position, transform.rotation);

        /// <summary>Raised once with the floor ID when the gate opens because the required enemies were defeated.</summary>
        public event Action<string> Cleared;

        public event Action ExitRequested;
        public event Action<string> NextFloorRequested;

        /// <summary>Raised when the gate opened or a required enemy was defeated (minimap markers and objective changed).</summary>
        public event Action MapChanged;

        /// <summary>Encounter ID of a slot in the current run, e.g. "floor.ruins_1.guard_2#18". Null before a run with enemies.</summary>
        public string EncounterIdFor(string slot) => RunSequence >= EncounterIds.FirstSequence ? EncounterIds.ForFloorSlot(floorId, slot, RunSequence) : null;

        /// <summary>
        /// Starts a run of the floor. With <paramref name="alreadyCleared"/> the gate is open and no enemies spawn.
        /// Otherwise <paramref name="takeRunSequence"/> is called exactly once (World: <c>WorldState.TakeEncounterSequence</c>)
        /// and every required slot gets the ID <c>&lt;floorId&gt;.&lt;slot&gt;#&lt;run&gt;</c>.
        /// </summary>
        public void Begin(IEnemyEncounters encounters, IPlayerCharacter player, bool alreadyCleared, Func<int> takeRunSequence)
        {
            if (IsRunning) End();
            _encounters = encounters;
            _player = player;
            _pending.Clear();
            _active.Clear();
            _slotById.Clear();
            _requiredIds.Clear();
            RunSequence = 0;

            var hasSlots = requiredEnemies.Exists(s => s != null && !string.IsNullOrEmpty(s.slot));
            if (!alreadyCleared && hasSlots)
            {
                if (takeRunSequence == null) throw new ArgumentNullException(nameof(takeRunSequence), $"DungeonFloor {floorId}: a run needs an encounter sequence.");
                var run = takeRunSequence();
                if (run < EncounterIds.FirstSequence) throw new ArgumentOutOfRangeException(nameof(takeRunSequence), run, "Encounter sequences start at 1.");
                RunSequence = run;

                foreach (var s in requiredEnemies)
                {
                    if (s == null || string.IsNullOrEmpty(s.slot)) continue;
                    var id = EncounterIdFor(s.slot);
                    if (_slotById.ContainsKey(id)) continue;
                    _requiredIds.Add(id);
                    _slotById[id] = s;
                }
            }

            _gate = new FloorGate(floorId, _requiredIds);
            _gate.Opened += OnGateOpened;
            if (gate != null && !_gateCaptured)
            {
                _gateClosed = gate.localPosition;
                _gateCaptured = true;
            }
            _gateT = 0f;
            IsRunning = true;
            _exitArmed = _nextArmed = false;

            if (_encounters != null) _encounters.EnemyDefeated += OnEnemyDefeated;
            else Debug.LogWarning($"DungeonFloor {floorId}: no IEnemyEncounters, enemies cannot spawn.", this);

            if (alreadyCleared || _gate.IsOpen)
            {
                _gate.Opened -= OnGateOpened;
                _gate.ForceOpen();
                SetGateOpenInstant();
                if (!alreadyCleared) Cleared?.Invoke(floorId); // a floor without required enemies
                return;
            }

            if (gate != null) gate.localPosition = _gateClosed; // a repeated run starts with the gate closed
            _pending.AddRange(_requiredIds);
            TrySpawnPending();
            SetObstacle(true);
        }

        /// <summary>Stops the floor: unsubscribes and returns still active enemies to the pool without rewards.</summary>
        public void End()
        {
            if (!IsRunning) return;
            IsRunning = false;
            if (_encounters != null)
            {
                _encounters.EnemyDefeated -= OnEnemyDefeated;
                foreach (var id in _active)
                {
                    if (_encounters.IsActive(id)) _encounters.Deactivate(id);
                }
            }

            if (_gate != null) _gate.Opened -= OnGateOpened;
            _active.Clear();
            _pending.Clear();
        }

        private void OnDestroy() => End();

        private void OnEnemyDefeated(EnemyDefeatedInfo info)
        {
            if (_gate == null || !_gate.IsRequired(info.EncounterId)) return;
            _active.Remove(info.EncounterId);
            _pending.Remove(info.EncounterId);
            if (_gate.NotifyDefeated(info.EncounterId))
            {
                Debug.Log($"[Dungeon] {floorId}: {info.EncounterId} defeated, {_gate.Remaining} left.");
                MapChanged?.Invoke();
            }
        }

        private void OnGateOpened()
        {
            Debug.Log($"[Dungeon] {floorId}: all required enemies defeated, the gate opens.");
            SetObstacle(false);
            Cleared?.Invoke(floorId);
            MapChanged?.Invoke();
        }

        private void TrySpawnPending()
        {
            if (_encounters == null) return;
            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                var id = _pending[i];
                var slot = _slotById[id];
                var pos = slot.point != null ? slot.point.position : transform.position;
                var rot = slot.point != null ? slot.point.rotation : Quaternion.identity;
                if (_encounters.IsActive(id) || _encounters.TryActivate(new EncounterRequest(id, EnemyTypeOf(slot), pos, rot)))
                {
                    _active.Add(id);
                    _pending.RemoveAt(i);
                }
            }

            if (_pending.Count > 0)
            {
                _retryAt = Time.time + retrySpawnSeconds;
                Debug.LogWarning($"[Dungeon] {floorId}: {_pending.Count} enemies could not be activated yet (cap or unknown type), retrying.", this);
            }
        }

        private void Update()
        {
            if (!IsRunning) return;
            if (_pending.Count > 0 && Time.time >= _retryAt) TrySpawnPending();

            if (gate != null && _gate.IsOpen && _gateT < 1f)
            {
                _gateT = Mathf.Min(1f, _gateT + Time.deltaTime / gateOpenSeconds);
                gate.localPosition = _gateClosed + gateOpenOffset * Mathf.SmoothStep(0f, 1f, _gateT);
            }

            // The player object can be gone before the floor (scene teardown): a destroyed Unity object is not null in C#.
            if (_player is UnityEngine.Object playerObject && playerObject == null) _player = null;
            var root = _player?.Root;
            if (root == null) return;
            var p = root.position;
            if (CheckStairs(exitPoint, p, ref _exitArmed)) ExitRequested?.Invoke();
            if (_gate.IsOpen && CheckStairs(nextFloorPoint, p, ref _nextArmed)) NextFloorRequested?.Invoke(nextFloorId);
        }

        // Stairs fire when the player steps on them after having been away from them (no instant re-trigger on arrival).
        private bool CheckStairs(Transform point, Vector3 playerPos, ref bool armed)
        {
            if (point == null) return false;
            var d = playerPos - point.position;
            d.y = 0f;
            var sqr = d.sqrMagnitude;
            if (!armed)
            {
                if (sqr > (stairsRadius + 0.75f) * (stairsRadius + 0.75f)) armed = true;
                return false;
            }

            if (sqr > stairsRadius * stairsRadius) return false;
            armed = false;
            return true;
        }

        private void SetGateOpenInstant()
        {
            _gateT = 1f;
            if (gate != null) gate.localPosition = _gateClosed + gateOpenOffset;
            SetObstacle(false);
        }

        private void SetObstacle(bool closed)
        {
            if (gateObstacle != null) gateObstacle.enabled = closed;
            if (gate != null && gate.TryGetComponent<Collider>(out var c)) c.enabled = closed;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            foreach (var s in requiredEnemies)
            {
                if (s?.point != null) Gizmos.DrawWireSphere(s.point.position, 0.5f);
            }

            Gizmos.color = Color.cyan;
            if (exitPoint != null) Gizmos.DrawWireSphere(exitPoint.position, stairsRadius);
            if (nextFloorPoint != null) Gizmos.DrawWireSphere(nextFloorPoint.position, stairsRadius);
        }
    }
}
