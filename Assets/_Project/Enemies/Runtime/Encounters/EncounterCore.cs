using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using Voxelheim.Core;

namespace Voxelheim.Enemies.Encounters
{
    /// <summary>One pooled enemy instance as seen by <see cref="EncounterCore"/> (an EnemyController in scenes).</summary>
    public interface IEncounterActor
    {
        Vector3 Position { get; }

        /// <summary>Place and wake up for a new encounter (full health, Patrol).</summary>
        void Spawn(in EncounterRequest request);

        /// <summary>Hide and stop everything; called when the actor goes back to the pool.</summary>
        void Despawn();

        /// <summary>Raised when the enemy dies. Repeats are tolerated (the core rewards once).</summary>
        event Action<IEncounterActor> Killed;

        /// <summary>Raised when the death animation is over and the body can go back to the pool.</summary>
        event Action<IEncounterActor> DeathSequenceFinished;
    }

    /// <summary>
    /// Plain C# heart of <see cref="EncounterManager"/>: per-type <see cref="ObjectPool{T}"/>, global active cap,
    /// encounter bookkeeping and the reward rule "XP via IProgression.TryGrantXp(xp, encounterId), then
    /// EnemyDefeated, exactly once per encounter ID".
    /// <para>An encounter counts toward the cap from TryActivate until its actor is back in the pool (dying
    /// bodies included). <see cref="IsActive"/> is true from TryActivate until death or Deactivate.
    /// A defeated encounter ID cannot be activated again in this session (once-per-ID contract).</para>
    /// <para>Save participant (<see cref="SaveLoadPhase.CharacterAndProgression"/>, writes nothing): on new game and
    /// on load every encounter returns to the pool without a reward and the defeated set is forgotten, so World &amp;
    /// Quests can spawn again from its loaded state (its IDs come from the saved sequence and are never reused).</para>
    /// <para>Boss adds come in through <see cref="TrySummon"/> (same rules, but not limited by the cap) and leave through
    /// <see cref="Dismiss"/>; an actor may dismiss other encounters from its own Despawn (re-entrant release is safe).</para>
    /// </summary>
    public sealed class EncounterCore : ISaveParticipant, IEnemySummoner
    {
        private sealed class EnemyType
        {
            public string Id;
            public int XpReward;
            public ObjectPool<IEncounterActor> Pool;
        }

        private sealed class Entry
        {
            public string EncounterId;
            public EnemyType Type;
            public IEncounterActor Actor;
            public bool Defeated;
        }

        private readonly Dictionary<string, EnemyType> _types = new Dictionary<string, EnemyType>(StringComparer.Ordinal);
        private readonly Dictionary<string, Entry> _byEncounter = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<IEncounterActor, Entry> _byActor = new Dictionary<IEncounterActor, Entry>();
        private readonly HashSet<string> _defeated = new HashSet<string>(StringComparer.Ordinal);
        private readonly Stack<Entry> _freeEntries = new Stack<Entry>();

        public EncounterCore(int maxActive)
        {
            MaxActive = Math.Max(0, maxActive);
        }

        public int MaxActive { get; set; }

        /// <summary>Encounters currently out of the pool (alive or playing their death).</summary>
        public int ActiveCount => _byEncounter.Count;

        /// <summary>Who receives XP. May be null (then XpGranted is 0 and a warning is logged once).</summary>
        public IProgression Progression { get; set; }

        /// <summary>Raised once per encounter ID, after XP has been granted.</summary>
        public event Action<EnemyDefeatedInfo> EnemyDefeated;

        /// <summary>Optional diagnostics for rejected requests.</summary>
        public event Action<string> Rejected;

        /// <summary>
        /// Raised by TryActivate (before the other checks; the request is NOT rejected for it) when a non-empty ID
        /// is not in the <see cref="EncounterIds"/> format "&lt;baseId&gt;#&lt;n&gt;". Diagnostics only.
        /// </summary>
        public event Action<string> NonStandardId;

        /// <summary>Number of encounter IDs defeated since the last new game / load.</summary>
        public int DefeatedCount => _defeated.Count;

        private bool _warnedNoProgression;

        public bool HasType(string enemyTypeId) => enemyTypeId != null && _types.ContainsKey(enemyTypeId);

        /// <summary>Registers an enemy type with its own pool. <paramref name="create"/> builds a new actor.</summary>
        public void RegisterType(string enemyTypeId, int xpReward, Func<IEncounterActor> create,
            Action<IEncounterActor> destroy = null, int defaultCapacity = 4, int maxPoolSize = 32)
        {
            if (string.IsNullOrEmpty(enemyTypeId)) throw new ArgumentException("Enemy type ID is required.", nameof(enemyTypeId));
            if (create == null) throw new ArgumentNullException(nameof(create));
            if (_types.ContainsKey(enemyTypeId)) throw new InvalidOperationException($"Enemy type '{enemyTypeId}' is already registered.");

            var type = new EnemyType { Id = enemyTypeId, XpReward = Math.Max(0, xpReward) };
            type.Pool = new ObjectPool<IEncounterActor>(
                createFunc: () =>
                {
                    var actor = create();
                    actor.Killed += OnActorKilled;
                    actor.DeathSequenceFinished += OnActorDeathFinished;
                    return actor;
                },
                actionOnGet: null,
                actionOnRelease: actor => actor.Despawn(),
                actionOnDestroy: actor =>
                {
                    actor.Killed -= OnActorKilled;
                    actor.DeathSequenceFinished -= OnActorDeathFinished;
                    destroy?.Invoke(actor);
                },
                collectionCheck: true,
                defaultCapacity: Math.Max(1, defaultCapacity),
                maxSize: Math.Max(1, maxPoolSize));
            _types.Add(enemyTypeId, type);
        }

        /// <summary>Pool statistics of a type: (created in total, inactive in the pool).</summary>
        public (int created, int inactive) GetPoolStats(string enemyTypeId)
        {
            return _types.TryGetValue(enemyTypeId ?? string.Empty, out var t) ? (t.Pool.CountAll, t.Pool.CountInactive) : (0, 0);
        }

        /// <summary>Creates up to <paramref name="count"/> parked actors of a type (never spawned).</summary>
        public void Prewarm(string enemyTypeId, int count)
        {
            if (enemyTypeId == null || !_types.TryGetValue(enemyTypeId, out var type)) return;
            var missing = count - type.Pool.CountInactive;
            if (missing <= 0) return;
            var taken = new IEncounterActor[missing];
            for (var i = 0; i < missing; i++) taken[i] = type.Pool.Get();
            for (var i = 0; i < missing; i++) type.Pool.Release(taken[i]);
        }

        public bool IsActive(string encounterId)
        {
            return encounterId != null && _byEncounter.TryGetValue(encounterId, out var e) && !e.Defeated;
        }

        public bool WasDefeated(string encounterId) => encounterId != null && _defeated.Contains(encounterId);

        /// <summary>
        /// IDs for which <see cref="IsActive"/> is true right now (alive: not defeated, not deactivated), boss adds
        /// included. Enumerates lazily (allocates an enumerator): for tools, tests and diagnostics, not per frame.
        /// </summary>
        public IEnumerable<string> ActiveEncounterIds
        {
            get
            {
                foreach (var pair in _byEncounter)
                {
                    if (!pair.Value.Defeated) yield return pair.Key;
                }
            }
        }

        public bool TryActivate(in EncounterRequest request) => TryActivate(request, false, out _);

        /// <summary>
        /// Activates a boss add: same checks as <see cref="TryActivate(in EncounterRequest)"/> except the global cap
        /// (the number of adds is fixed by the boss data, so this is never an unbounded spawn).
        /// </summary>
        public bool TrySummon(in EncounterRequest request, out IEncounterActor actor) => TryActivate(request, true, out actor);

        /// <summary>Same as <see cref="Deactivate"/>: back to the pool without reward.</summary>
        public void Dismiss(string encounterId) => Deactivate(encounterId);

        private bool TryActivate(in EncounterRequest request, bool ignoreCap, out IEncounterActor spawned)
        {
            spawned = null;
            var id = request.EncounterId;
            if (string.IsNullOrEmpty(id)) return Reject("empty encounter ID");
            if (!EncounterIds.IsEncounterId(id)) NonStandardId?.Invoke(id);
            if (request.EnemyTypeId == null || !_types.TryGetValue(request.EnemyTypeId, out var type)) return Reject($"unknown enemy type '{request.EnemyTypeId}' ({id})");
            if (_byEncounter.ContainsKey(id)) return Reject($"encounter '{id}' is already active");
            if (_defeated.Contains(id)) return Reject($"encounter '{id}' was already defeated");
            if (!ignoreCap && _byEncounter.Count >= MaxActive) return Reject($"active cap {MaxActive} reached ({id})");

            var actor = type.Pool.Get();
            var entry = _freeEntries.Count > 0 ? _freeEntries.Pop() : new Entry();
            entry.EncounterId = id;
            entry.Type = type;
            entry.Actor = actor;
            entry.Defeated = false;
            _byEncounter.Add(id, entry);
            _byActor.Add(actor, entry);
            actor.Spawn(request);
            spawned = actor;
            return true;
        }

        /// <summary>Back to the pool without any reward (area unload, floor reset). Unknown IDs are ignored.</summary>
        public void Deactivate(string encounterId)
        {
            if (encounterId == null || !_byEncounter.TryGetValue(encounterId, out var entry)) return;
            Release(entry);
        }

        /// <summary>Returns every active encounter to the pool without rewards.</summary>
        public void DeactivateAll()
        {
            if (_byEncounter.Count == 0) return;
            // By ID, not by entry: releasing a boss dismisses its adds from Despawn, so later IDs may already be gone.
            var ids = new List<string>(_byEncounter.Keys);
            foreach (var id in ids) Deactivate(id);
        }

        // ------------------------------------------------------------------ ISaveParticipant

        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;

        /// <summary>New game: every enemy back to the pool (no reward), defeated IDs forgotten.</summary>
        public void ResetForNewGame() => ResetSession();

        /// <summary>Encounters are not part of the save file: nothing is written.</summary>
        public void WriteTo(SaveData data)
        {
        }

        /// <summary>Load: same as a new game for encounters; World &amp; Quests spawns again after its own ReadFrom.</summary>
        public void ReadFrom(SaveData data) => ResetSession();

        private void ResetSession()
        {
            DeactivateAll();
            _defeated.Clear();
        }

        /// <summary>Destroys pooled (inactive) actors.</summary>
        public void ClearPools()
        {
            foreach (var t in _types.Values) t.Pool.Clear();
        }

        private void OnActorKilled(IEncounterActor actor)
        {
            if (actor == null || !_byActor.TryGetValue(actor, out var entry) || entry.Defeated) return;
            entry.Defeated = true;
            _defeated.Add(entry.EncounterId);

            var xpGranted = 0;
            var progression = Progression;
            if (progression != null)
            {
                if (entry.Type.XpReward > 0 && progression.TryGrantXp(entry.Type.XpReward, entry.EncounterId)) xpGranted = entry.Type.XpReward;
            }
            else if (!_warnedNoProgression)
            {
                _warnedNoProgression = true;
                Debug.LogWarning("EncounterCore: no IProgression assigned, enemy kills grant no XP.");
            }

            EnemyDefeated?.Invoke(new EnemyDefeatedInfo(entry.EncounterId, entry.Type.Id, actor.Position, xpGranted));
        }

        private void OnActorDeathFinished(IEncounterActor actor)
        {
            if (actor == null || !_byActor.TryGetValue(actor, out var entry)) return;
            Release(entry);
        }

        private void Release(Entry entry)
        {
            _byEncounter.Remove(entry.EncounterId);
            _byActor.Remove(entry.Actor);
            var actor = entry.Actor;
            var pool = entry.Type.Pool;
            entry.Actor = null;
            entry.Type = null;
            entry.EncounterId = null;
            _freeEntries.Push(entry);
            pool.Release(actor); // calls Despawn
        }

        private bool Reject(string reason)
        {
            Rejected?.Invoke(reason);
            return false;
        }
    }
}
