using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Enemies.Testing
{
    /// <summary>
    /// Test-scene stand-in for World &amp; Quests spawning: on Start it asks <see cref="IEnemyEncounters"/> to
    /// activate one enemy per spawn point with IDs <c>&lt;spawnId&gt;#&lt;n&gt;</c>, and (optionally) a fresh one
    /// at the same point a few seconds after each defeat. Logs every EnemyDefeated event.
    /// </summary>
    public sealed class TestEncounterSpawner : MonoBehaviour
    {
        [Serializable]
        public struct SpawnPoint
        {
            public string spawnId;
            public string enemyTypeId;
            public Transform point;
        }

        [SerializeField] private InterfaceRef<IEnemyEncounters> encounters;
        [SerializeField] private SpawnPoint[] spawnPoints = Array.Empty<SpawnPoint>();
        [SerializeField] private bool respawnAfterDefeat = true;
        [SerializeField, Min(0f)] private float respawnDelay = 6f;

        private readonly Dictionary<string, int> _counters = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _pointOfEncounter = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<(float time, int index)> _pending = new List<(float, int)>();
        private IEnemyEncounters _encounters;

        public int DefeatedCount { get; private set; }
        public int TotalXpGranted { get; private set; }

        private void OnEnable()
        {
            _encounters = encounters.Value;
            if (_encounters != null) _encounters.EnemyDefeated += OnEnemyDefeated;
        }

        private void OnDisable()
        {
            if (_encounters != null) _encounters.EnemyDefeated -= OnEnemyDefeated;
        }

        private void Start()
        {
            for (var i = 0; i < spawnPoints.Length; i++) Activate(i);
        }

        private void Update()
        {
            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                if (Time.time < _pending[i].time) continue;
                var index = _pending[i].index;
                _pending.RemoveAt(i);
                Activate(index);
            }
        }

        private bool Activate(int index)
        {
            if (_encounters == null || index < 0 || index >= spawnPoints.Length) return false;
            var spawn = spawnPoints[index];
            if (spawn.point == null) return false;
            if (!StableId.IsValid(spawn.spawnId))
            {
                Debug.LogError($"TestEncounterSpawner: spawn ID '{spawn.spawnId}' is not a valid StableId.", this);
                return false;
            }

            // Session-only counter per spawn ID: fine for this test scene. World & Quests takes the sequence from
            // the save (WorldSaveData.nextEncounterSequence) so IDs never repeat after a load.
            _counters.TryGetValue(spawn.spawnId, out var n);
            _counters[spawn.spawnId] = ++n;
            var request = new EncounterRequest(EncounterIds.Create(spawn.spawnId, n), spawn.enemyTypeId, spawn.point.position, spawn.point.rotation);
            if (!_encounters.TryActivate(request)) return false;
            _pointOfEncounter[request.EncounterId] = index;
            return true;
        }

        private void OnEnemyDefeated(EnemyDefeatedInfo info)
        {
            DefeatedCount++;
            TotalXpGranted += info.XpGranted;
            Debug.Log($"ENEMY_TEST defeated {info.EncounterId} ({info.EnemyTypeId}) xp={info.XpGranted} total={DefeatedCount}");
            if (!_pointOfEncounter.TryGetValue(info.EncounterId, out var index)) return; // not ours
            _pointOfEncounter.Remove(info.EncounterId);
            if (respawnAfterDefeat) _pending.Add((Time.time + respawnDelay, index));
        }
    }
}
