using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>
    /// Overworld spawn zone: keeps up to <see cref="activeCap"/> enemies alive by asking Enemy &amp; Progression
    /// (<see cref="IEnemyEncounters.TryActivate"/>). Every spawn takes a new sequence from the saved world counter
    /// (<see cref="WorldState.TakeEncounterSequence"/>), so IDs "&lt;spawnId&gt;#&lt;n&gt;" (<see cref="EncounterIds"/>) are
    /// never reused within a save, also after loading. A defeated enemy is
    /// replaced after <see cref="respawnDelay"/>. Disabling the zone (area unload, entering a floor) returns
    /// its enemies to the pool without rewards.
    /// </summary>
    public sealed class EnemySpawnZone : MonoBehaviour
    {
        [SerializeField] private string spawnId = WorldIds.SpawnForestEdge;
        [SerializeField] private string enemyTypeId = WorldIds.GoblinRaider;
        [SerializeField, Min(1)] private int activeCap = 3;
        [SerializeField, Min(0f)] private float firstSpawnDelay = 1f;
        [SerializeField, Min(0.5f)] private float respawnDelay = 12f;
        [SerializeField] private Transform[] points = new Transform[0];
        [SerializeField] private InterfaceRef<IEnemyEncounters> encounters;
        [SerializeField, Tooltip("Owner of the saved encounter sequence.")]
        private WorldProgress world;

        private readonly List<string> _active = new List<string>();
        private IEnemyEncounters _encounters;
        private int _nextPoint;
        private float _nextSpawnAt;

        public string SpawnId => spawnId;
        public int ActiveCount => _active.Count;

        /// <summary>Encounter IDs this zone activated and that are still alive.</summary>
        public IReadOnlyList<string> ActiveEncounterIds => _active;

        private void OnEnable()
        {
            _encounters = encounters.Value;
            if (_encounters == null)
            {
                Debug.LogWarning($"EnemySpawnZone {spawnId}: no IEnemyEncounters assigned.", this);
                return;
            }

            if (world == null)
            {
                Debug.LogWarning($"EnemySpawnZone {spawnId}: no WorldProgress assigned; enemies need its encounter sequence and will not spawn.", this);
                _encounters = null;
                return;
            }

            _encounters.EnemyDefeated += OnEnemyDefeated;
            _nextSpawnAt = Time.time + firstSpawnDelay;
        }

        private void OnDisable()
        {
            if (_encounters == null) return;
            _encounters.EnemyDefeated -= OnEnemyDefeated;
            foreach (var id in _active)
            {
                if (_encounters.IsActive(id)) _encounters.Deactivate(id);
            }

            _active.Clear();
            _encounters = null;
        }

        private void Update()
        {
            if (_encounters == null || Time.time < _nextSpawnAt) return;
            if (_active.Count >= activeCap)
            {
                PruneInactive();
                _nextSpawnAt = Time.time + respawnDelay;
                return;
            }

            _nextSpawnAt = Time.time + (TrySpawnOne() ? 0.75f : respawnDelay);
        }

        private bool TrySpawnOne()
        {
            if (points == null || points.Length == 0) return false;
            var point = points[_nextPoint++ % points.Length];
            if (point == null) return false;
            // A refused request (cap, unknown type) still used its sequence value: IDs only need to be unique, not dense.
            var id = EncounterIds.Create(spawnId, world.State.TakeEncounterSequence());
            if (!_encounters.TryActivate(new EncounterRequest(id, enemyTypeId, point.position, point.rotation))) return false;
            _active.Add(id);
            return true;
        }

        // Enemies may be returned to the pool by someone else (e.g. pool reset): free their slots.
        private void PruneInactive()
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                if (!_encounters.IsActive(_active[i])) _active.RemoveAt(i);
            }
        }

        private void OnEnemyDefeated(EnemyDefeatedInfo info)
        {
            if (_active.Remove(info.EncounterId)) _nextSpawnAt = Mathf.Max(_nextSpawnAt, Time.time + respawnDelay);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f);
            if (points == null) return;
            foreach (var p in points)
            {
                if (p != null) Gizmos.DrawWireSphere(p.position + Vector3.up * 0.5f, 0.5f);
            }
        }
    }
}
