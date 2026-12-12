using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Enemies.Testing
{
    /// <summary>
    /// Test-scene stand-in for Player &amp; Combat: a capsule that implements <see cref="IPlayerCharacter"/> and
    /// <see cref="IDamageable"/> (team Player), walks along waypoints and can optionally swing at nearby
    /// enemies so the kill → XP → EnemyDefeated loop can be watched. NOT the real player.
    /// </summary>
    public sealed class StubPlayerCharacter : MonoBehaviour, IPlayerCharacter, IDamageable
    {
        [Header("Path")]
        [SerializeField] private Transform[] waypoints = Array.Empty<Transform>();
        [SerializeField, Min(0f)] private float moveSpeed = 2.5f;
        [SerializeField, Min(0f)] private float waitAtWaypoint = 1.5f;
        [SerializeField] private bool loop = true;

        [Header("Stats")]
        [SerializeField, Tooltip("Optional: max HP and defense come from progression (IPlayerStatsProvider).")]
        private InterfaceRef<IPlayerStatsProvider> statsProvider;
        [SerializeField] private InterfaceRef<IDamageFormula> damageFormula;
        [SerializeField, Min(1f)] private float fallbackMaxHealth = 100f;
        [SerializeField, Min(0f)] private float fallbackDefense = 10f;
        [SerializeField, Min(0f), Tooltip("0 = stay dead. Otherwise the stub revives itself (no death coordinator here).")]
        private float autoRespawnSeconds = 4f;

        [Header("Optional auto attack (to test kills)")]
        [SerializeField] private bool autoAttack = true;
        [SerializeField, Min(0.1f)] private float attackRange = 1.8f;
        [SerializeField, Min(0.1f)] private float attackCooldown = 0.8f;
        [SerializeField, Min(0f)] private float attackBaseDamage = 10f;

        private readonly Collider[] _hits = new Collider[16];
        private float _health;
        private float _maxHealth;
        private float _defense;
        private int _waypoint;
        private int _direction = 1;
        private float _waitUntil;
        private float _nextAttack;
        private float _respawnAt = -1f;
        private bool _dead;
        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private IPlayerStatsProvider _stats;

        public Transform Root => transform;
        public VitalsSnapshot Vitals => new VitalsSnapshot(_health, _maxHealth, 0f, 0f);
        public event Action<VitalsSnapshot> VitalsChanged;
        public event Action Died;

        public CombatTeam Team => CombatTeam.Player;
        public bool IsAlive => !_dead && _health > 0f;
        public int DeathCount { get; private set; }
        public float TotalDamageTaken { get; private set; }
        public int TeleportCount { get; private set; }

        /// <summary>Tests: stop walking the waypoint path (the stub still fights back and takes hits).</summary>
        public bool HoldPosition { get; set; }

        private void Awake()
        {
            _startPosition = transform.position;
            _startRotation = transform.rotation;
            ReadStats();
            _health = _maxHealth;
        }

        private void OnEnable()
        {
            _stats = statsProvider.Value;
            if (_stats != null) _stats.StatsChanged += OnStatsChanged;
            ReadStats();
        }

        private void OnDisable()
        {
            if (_stats != null) _stats.StatsChanged -= OnStatsChanged;
            _stats = null;
        }

        private void OnStatsChanged(CharacterStats stats)
        {
            ReadStats();
            _health = Mathf.Min(_health, _maxHealth); // clamp, never refill (shared contract)
            VitalsChanged?.Invoke(Vitals);
        }

        private void ReadStats()
        {
            var provider = statsProvider.Value;
            _maxHealth = provider != null ? provider.CurrentStats.MaxHealth : fallbackMaxHealth;
            _defense = provider != null ? provider.CurrentStats.Defense : fallbackDefense;
        }

        private CharacterStats CurrentStats()
        {
            var provider = statsProvider.Value;
            return provider != null ? provider.CurrentStats : new CharacterStats(fallbackMaxHealth, 0f, 15f, 15f, 1f, fallbackDefense);
        }

        public DamageResult ApplyDamage(in DamageRequest request)
        {
            if (!IsAlive || request.SourceTeam == CombatTeam.Player) return DamageResult.Ignored;
            var formula = damageFormula.Value;
            var amount = formula != null ? formula.Mitigate(request.Amount, request.Type, CurrentStats()) : request.Amount;
            var applied = Mathf.Min(Mathf.Max(0f, amount), _health);
            _health -= applied;
            TotalDamageTaken += applied;
            var killed = _health <= 0f;
            if (killed)
            {
                _health = 0f;
                _dead = true;
                DeathCount++;
                _respawnAt = autoRespawnSeconds > 0f ? Time.time + autoRespawnSeconds : -1f;
            }

            VitalsChanged?.Invoke(Vitals);
            if (killed) Died?.Invoke();
            return new DamageResult(applied, killed);
        }

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            ReadStats();
            _health = _maxHealth;
            _dead = false;
            _respawnAt = -1f;
            _waypoint = 0;
            _direction = 1;
            VitalsChanged?.Invoke(Vitals);
        }

        /// <summary>
        /// Moves the living stub to a pose without touching HP or raising <see cref="VitalsChanged"/>.
        /// Ignored while dead (use <see cref="Respawn"/>). The stub has no CharacterController or velocity to clear.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (!IsAlive) return;
            transform.SetPositionAndRotation(position, rotation);
            TeleportCount++;
        }

        private void Update()
        {
            if (_dead)
            {
                if (_respawnAt >= 0f && Time.time >= _respawnAt) Respawn(_startPosition, _startRotation);
                return;
            }

            if (!HoldPosition) Walk();
            if (autoAttack) TryAutoAttack();
        }

        private void Walk()
        {
            if (waypoints == null || waypoints.Length == 0 || Time.time < _waitUntil) return;
            var target = waypoints[_waypoint];
            if (target == null) return;

            var goal = new Vector3(target.position.x, transform.position.y, target.position.z);
            var position = Vector3.MoveTowards(transform.position, goal, moveSpeed * Time.deltaTime);
            var step = goal - transform.position;
            if (step.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(step);
            transform.position = position;
            if ((goal - position).sqrMagnitude > 0.0025f) return;

            _waitUntil = Time.time + waitAtWaypoint;
            if (waypoints.Length == 1) return;
            var next = _waypoint + _direction;
            if (next >= waypoints.Length || next < 0)
            {
                if (loop) next = next < 0 ? waypoints.Length - 1 : 0;
                else
                {
                    _direction = -_direction;
                    next = _waypoint + _direction;
                }
            }

            _waypoint = next;
        }

        private void TryAutoAttack()
        {
            if (Time.time < _nextAttack) return;
            var count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, attackRange, _hits, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var target = Damageables.FindHostile(_hits[i], CombatTeam.Player);
                if (target == null || ReferenceEquals(target, this)) continue;
                var formula = damageFormula.Value;
                var amount = formula != null ? formula.ComputeOutgoing(CurrentStats(), attackBaseDamage, DamageType.Physical) : attackBaseDamage;
                target.ApplyDamage(new DamageRequest(amount, DamageType.Physical, CombatTeam.Player, gameObject));
                _nextAttack = Time.time + attackCooldown;
                return;
            }
        }
    }
}
