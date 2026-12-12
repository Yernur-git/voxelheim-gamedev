using System;
using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// The player's HP/MP, damage receiver and save section. Implements <see cref="IPlayerCharacter"/>,
    /// <see cref="IDamageable"/> (team Player) and <see cref="ISaveParticipant"/> (phase PlayerState).
    /// Max values come from <see cref="IPlayerStatsProvider"/>; a max change clamps current values and never
    /// refills them. Death is raised once per life; only <see cref="Respawn"/> revives.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerVitals : MonoBehaviour, IPlayerCharacter, IDamageable, ISaveParticipant, ICombatant
    {
        public const string DefaultSpawnPointId = "spawn.village_start";

        /// <summary>Used when no stats provider is wired (GDD human values).</summary>
        public static readonly CharacterStats FallbackStats = new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f);

        [SerializeField] private InterfaceRef<IPlayerStatsProvider> statsProvider;
        [SerializeField] private InterfaceRef<IDamageFormula> damageFormula;
        [SerializeField] private CombatTuning tuning;
        [SerializeField] private string spawnPointId = DefaultSpawnPointId;

        private VitalsModel _vitals;
        private OutOfCombatRegen _regen;
        private IPlayerStatsProvider _stats;
        private IPlayerStatsProvider _subscribedStats;
        private IDamageFormula _formula;
        private PlayerMotor _motor;
        private CharacterStats _currentStats = FallbackStats;
        private bool _sourcesResolved;

        public event Action<VitalsSnapshot> VitalsChanged;
        public event Action Died;

        /// <summary>Raised after <see cref="Respawn"/> (animation reset, UI).</summary>
        public event Action Respawned;

        /// <summary>
        /// Raised after every instant move (Teleport, Respawn, save load), so followers such as the camera
        /// can snap instead of looking at the player from the old place.
        /// </summary>
        public event Action Teleported;

        /// <summary>Raised for every hit that was not ignored (hit reaction, feedback).</summary>
        public event Action<DamageRequest, DamageResult> Damaged;

        public Transform Root => transform;
        public CombatTeam Team => CombatTeam.Player;
        public bool IsAlive => Model.IsAlive;
        public CharacterStats Stats => _currentStats;
        public VitalsModel CombatVitals => Model;
        public VitalsSnapshot Vitals => Model.Snapshot;
        public SaveLoadPhase Phase => SaveLoadPhase.PlayerState;
        public bool IsInCombat => Regen.IsInCombat(Time.time);
        public string SpawnPointId => spawnPointId;

        private VitalsModel Model
        {
            get
            {
                Ensure();
                return _vitals;
            }
        }

        private OutOfCombatRegen Regen
        {
            get
            {
                Ensure();
                return _regen;
            }
        }

        /// <summary>Explicit wiring (tests, runtime spawning). Replaces the inspector references.</summary>
        public void Initialize(IPlayerStatsProvider stats, IDamageFormula formula)
        {
            Unsubscribe();
            _stats = stats;
            _formula = formula;
            _sourcesResolved = true;
            _vitals = null;
            Ensure();
            Subscribe();
        }

        private void Awake() => Ensure();

        private void OnEnable()
        {
            Ensure();
            Subscribe();
        }

        private void OnDisable() => Unsubscribe();

        private void Ensure()
        {
            if (!_sourcesResolved)
            {
                _stats = statsProvider.Value;
                _formula = damageFormula.Value;
                _sourcesResolved = true;
            }

            if (_motor == null) _motor = GetComponent<PlayerMotor>();
            if (_vitals != null) return;

            _currentStats = _stats != null ? _stats.CurrentStats : FallbackStats;
            _vitals = new VitalsModel(_currentStats.MaxHealth, _currentStats.MaxMana);
            _vitals.Changed += OnModelChanged;
            _vitals.Died += OnModelDied;
            var t = tuning != null ? tuning : CombatTuning.CreateDefault();
            _regen = new OutOfCombatRegen(t.OutOfCombatDelay, t.ManaRegenPerSecond);
        }

        private void Subscribe()
        {
            if (_stats == null || ReferenceEquals(_subscribedStats, _stats)) return;
            Unsubscribe();
            _stats.StatsChanged += OnStatsChanged;
            _subscribedStats = _stats;
            OnStatsChanged(_stats.CurrentStats); // catch up with changes made while disabled
        }

        private void Unsubscribe()
        {
            if (_subscribedStats == null) return;
            _subscribedStats.StatsChanged -= OnStatsChanged;
            _subscribedStats = null;
        }

        private void OnStatsChanged(CharacterStats stats)
        {
            _currentStats = stats;
            Model.SetMaximums(stats.MaxHealth, stats.MaxMana);
        }

        private void Update()
        {
            Regen.Tick(_vitals, Time.time, Time.deltaTime);
        }

        public DamageResult ApplyDamage(in DamageRequest request)
        {
            Ensure();
            if (DamageRules.ShouldIgnore(request, Team, _vitals.IsAlive)) return DamageResult.Ignored;
            if (_motor != null && _motor.IsInvulnerable) return DamageResult.Ignored; // dodge i-frames

            var result = DamageRules.Apply(request, Team, _vitals, _formula, _currentStats);
            _regen.MarkCombat(Time.time);
            Damaged?.Invoke(request, result);
            return result;
        }

        public void NotifyDamageDealt(in DamageResult result) => Regen.MarkCombat(Time.time);

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            Ensure();
            if (_stats != null) _currentStats = _stats.CurrentStats;
            _vitals.SetMaximums(_currentStats.MaxHealth, _currentStats.MaxMana);
            _vitals.Revive();
            _regen.Reset();
            MoveTo(position, rotation);
            Respawned?.Invoke();
        }

        /// <summary>
        /// Moves the living player (floor travel, save load) without touching HP/MP and without raising
        /// <see cref="VitalsChanged"/>. Clears the motor velocity and syncs the CharacterController so the
        /// player cannot snap back. Ignored while dead: the death coordinator uses <see cref="Respawn"/>.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (!IsAlive) return;
            MoveTo(position, rotation);
        }

        // ---------------------------------------------------------------- save (phase PlayerState)

        public void ResetForNewGame()
        {
            Ensure();
            if (_stats != null) OnStatsChanged(_stats.CurrentStats);
            _vitals.Revive();
            _regen.Reset();
            spawnPointId = DefaultSpawnPointId;
        }

        public void WriteTo(SaveData data)
        {
            if (data == null) return;
            Ensure();
            data.player ??= new PlayerStateSaveData();
            var p = data.player;
            p.health = _vitals.Health;
            p.mana = _vitals.Mana;
            p.spawnPointId = string.IsNullOrEmpty(spawnPointId) ? DefaultSpawnPointId : spawnPointId;
            p.hasPosition = true;
            p.position = transform.position;
            p.yaw = transform.eulerAngles.y;
        }

        public void ReadFrom(SaveData data)
        {
            var p = data?.player;
            if (p == null)
            {
                ResetForNewGame();
                return;
            }

            Ensure();
            if (_stats != null) OnStatsChanged(_stats.CurrentStats); // stats were loaded in an earlier phase
            _vitals.Restore(p.health, p.mana);
            _regen.Reset();
            spawnPointId = StableId.IsValid(p.spawnPointId, StableId.Spawn) ? p.spawnPointId : DefaultSpawnPointId;

            if (p.hasPosition && IsFinite(p.position) && !float.IsNaN(p.yaw))
            {
                MoveTo(p.position, Quaternion.Euler(0f, p.yaw, 0f)); // same routine as Teleport
            }
        }

        // ----------------------------------------------------------------

        /// <summary>The one teleport routine (Teleport, Respawn, save load): pose, velocity, CharacterController sync.</summary>
        private void MoveTo(Vector3 position, Quaternion rotation)
        {
            if (_motor == null) _motor = GetComponent<PlayerMotor>();
            if (_motor != null)
            {
                _motor.Teleport(position, rotation);
            }
            else
            {
                // No motor (tests, bare rigs): still keep a CharacterController from undoing the move.
                var controller = GetComponent<CharacterController>();
                var wasEnabled = controller != null && controller.enabled;
                if (wasEnabled) controller.enabled = false;
                transform.SetPositionAndRotation(position, rotation);
                if (wasEnabled) controller.enabled = true;
                Physics.SyncTransforms();
            }

            Teleported?.Invoke();
        }

        private void OnModelChanged() => VitalsChanged?.Invoke(_vitals.Snapshot);

        private void OnModelDied() => Died?.Invoke();

        private static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                     float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
        }
    }
}
