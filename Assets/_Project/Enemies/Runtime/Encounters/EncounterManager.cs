using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;

namespace Voxelheim.Enemies.Encounters
{
    /// <summary>
    /// Scene adapter of <see cref="EncounterCore"/> and the implementation of <see cref="IEnemyEncounters"/>:
    /// a <c>UnityEngine.Pool</c> pool per enemy type, a global active cap, XP through
    /// <c>IProgression.TryGrantXp(xp, encounterId)</c>, then <see cref="EnemyDefeated"/> once per encounter.
    /// Bodies return to the pool after their death animation. World &amp; Quests calls TryActivate with
    /// <see cref="EncounterIds"/> such as <c>spawn.forest_edge#3</c> or <c>floor.ruins_1.guard_1#4</c>; other IDs are
    /// accepted with a warning.
    /// <para>Also an <see cref="ISaveParticipant"/> (phase CharacterAndProgression, writes nothing): register it with the
    /// save coordinator so new game and load return every enemy to the pool and forget defeated IDs.</para>
    /// <para>Bosses summon their adds through <see cref="IEnemySummoner"/> (internal to Enemies, not limited by the
    /// cap, bounded by the boss data); the summoned type is prewarmed so a phase change does not Instantiate.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EncounterManager : MonoBehaviour, IEnemyEncounters, ISaveParticipant, IEnemySummoner
    {
        [SerializeField] private EnemyDefinition[] enemyTypes = Array.Empty<EnemyDefinition>();
        [SerializeField, Min(0), Tooltip("Global cap of enemies out of the pool (alive or dying).")]
        private int maxActiveEnemies = 12;
        [SerializeField, Min(1)] private int poolCapacityPerType = 4;
        [SerializeField, Min(1)] private int poolMaxSizePerType = 16;
        [SerializeField, Min(0), Tooltip("Instances created up front per type (no Instantiate during play).")]
        private int prewarmPerType = 2;

        [Header("Wiring (InterfaceRef)")]
        [SerializeField] private InterfaceRef<IProgression> progression;
        [SerializeField] private InterfaceRef<IDamageFormula> damageFormula;
        [SerializeField] private InterfaceRef<IPlayerCharacter> player;

        [SerializeField] private bool logRejections = true;

        private EncounterCore _core;
        private Transform _poolRoot;
        private Transform _activeRoot;
        private readonly Dictionary<string, EnemyDefinition> _definitions = new Dictionary<string, EnemyDefinition>(StringComparer.Ordinal);

        /// <summary>Built lazily so listeners may subscribe before our Awake.</summary>
        public EncounterCore Core => _core ??= CreateCore();

        public int ActiveCount => Core.ActiveCount;
        public int MaxActiveEnemies => maxActiveEnemies;

        public event Action<EnemyDefeatedInfo> EnemyDefeated
        {
            add => Core.EnemyDefeated += value;
            remove => Core.EnemyDefeated -= value;
        }

        public bool TryActivate(in EncounterRequest request) => Core.TryActivate(request);
        public void Deactivate(string encounterId) => Core.Deactivate(encounterId);
        public bool IsActive(string encounterId) => Core.IsActive(encounterId);

        /// <summary>Encounters that are alive right now (see <see cref="EncounterCore.ActiveEncounterIds"/>); not per frame.</summary>
        public IEnumerable<string> ActiveEncounterIds => Core.ActiveEncounterIds;

        // IEnemySummoner (boss adds; logic and tests in EncounterCore)
        public bool TrySummon(in EncounterRequest request, out IEncounterActor actor) => Core.TrySummon(request, out actor);
        public void Dismiss(string encounterId) => Core.Dismiss(encounterId);

        // ISaveParticipant (logic and tests in EncounterCore)
        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;
        public void ResetForNewGame() => Core.ResetForNewGame();
        public void WriteTo(SaveData data) => Core.WriteTo(data);
        public void ReadFrom(SaveData data) => Core.ReadFrom(data);

        public bool TryGetDefinition(string enemyTypeId, out EnemyDefinition definition)
        {
            _ = Core;
            return _definitions.TryGetValue(enemyTypeId ?? string.Empty, out definition);
        }

        private void Awake()
        {
            var core = Core;
            if (!Application.isPlaying) return;
            // Create a few parked instances per type so the first spawns do not Instantiate.
            var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in _definitions)
            {
                var ability = pair.Value.Prefab.GetComponent<EnemyAbility>();
                var count = ability != null && ability.PrewarmCount >= 0 ? ability.PrewarmCount : prewarmPerType;
                wanted[pair.Key] = count;
            }

            // Summoned adds come on top of the type's own encounters.
            foreach (var definition in _definitions.Values)
            {
                var ability = definition.Prefab.GetComponent<EnemyAbility>();
                if (ability == null || string.IsNullOrEmpty(ability.SummonTypeId) || !wanted.ContainsKey(ability.SummonTypeId)) continue;
                wanted[ability.SummonTypeId] += ability.MaxSummonsAlive;
            }

            foreach (var pair in wanted) core.Prewarm(pair.Key, Mathf.Min(pair.Value, poolMaxSizePerType));
        }

        private void OnDestroy()
        {
            _core?.ClearPools();
        }

        private EncounterCore CreateCore()
        {
            _poolRoot = new GameObject("EnemyPool (inactive)").transform;
            _poolRoot.SetParent(transform, false);
            _poolRoot.gameObject.SetActive(false);
            _activeRoot = new GameObject("ActiveEnemies").transform;
            _activeRoot.SetParent(transform, false);

            var core = new EncounterCore(maxActiveEnemies) { Progression = progression.Value };
            if (logRejections) core.Rejected += reason => Debug.LogWarning($"EncounterManager: TryActivate rejected: {reason}", this);
            core.NonStandardId += id => Debug.LogWarning(
                $"EncounterManager: encounter ID '{id}' is not in the EncounterIds format '<baseId>#<n>' (accepted; build IDs with EncounterIds.Create).", this);
            if (progression.IsAssigned && progression.Value == null) Debug.LogError("EncounterManager: progression reference does not implement IProgression.", this);

            var formula = damageFormula.Value;
            if (formula == null) Debug.LogWarning("EncounterManager: no IDamageFormula assigned; enemies use raw damage.", this);
            var target = player.Value;

            foreach (var definition in enemyTypes)
            {
                if (definition == null) continue;
                if (!definition.HasValidId || _definitions.ContainsKey(definition.Id))
                {
                    Debug.LogError($"EncounterManager: enemy definition '{definition.name}' has an invalid or duplicate id '{definition.Id}'.", this);
                    continue;
                }

                if (definition.Prefab == null || definition.Prefab.GetComponent<EnemyController>() == null)
                {
                    Debug.LogError($"EncounterManager: '{definition.Id}' needs a prefab with an EnemyController.", this);
                    continue;
                }

                _definitions.Add(definition.Id, definition);
                var def = definition;
                core.RegisterType(def.Id, def.XpReward,
                    () => CreateActor(def, formula, target),
                    DestroyActor,
                    poolCapacityPerType, poolMaxSizePerType);
            }

            return core;
        }

        private IEncounterActor CreateActor(EnemyDefinition definition, IDamageFormula formula, IPlayerCharacter target)
        {
            var instance = Instantiate(definition.Prefab, _poolRoot);
            instance.name = definition.Prefab.name;
            var controller = instance.GetComponent<EnemyController>();
            controller.Bind(definition, formula, target, _activeRoot, _poolRoot, this);
            return controller;
        }

        private static void DestroyActor(IEncounterActor actor)
        {
            if (actor is Component component && component != null)
            {
                if (Application.isPlaying) Destroy(component.gameObject);
                else DestroyImmediate(component.gameObject);
            }
        }
    }
}
