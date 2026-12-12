using System;
using UnityEngine;
using UnityEngine.AI;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;
using Voxelheim.Enemies.AI;
using Voxelheim.Enemies.Encounters;

namespace Voxelheim.Enemies
{
    /// <summary>
    /// Drives one pooled enemy: feeds <see cref="EnemyBrain"/> with perception, moves the
    /// <see cref="NavMeshAgent"/>, plays Animator states and lands attacks on the player's
    /// <see cref="IDamageable"/> (found with <see cref="Damageables.Find"/> from <see cref="IPlayerCharacter.Root"/>).
    /// Its own <see cref="EnemyHealth"/> sits on the prefab root, next to this component. Spawned and recycled by
    /// <see cref="EncounterManager"/> through <see cref="IEncounterActor"/>. No per-frame allocations.
    /// <para>An optional <see cref="EnemyAbility"/> on the same object adds type-specific behaviour (ranged cast,
    /// boss phases and slams) through hooks; boss phases change the damage, move and attack speed multipliers with
    /// <see cref="SetCombatModifiers"/>.</para>
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(EnemyHealth))]
    [DisallowMultipleComponent]
    public sealed class EnemyController : MonoBehaviour, IEncounterActor, ICombatTarget
    {
        [SerializeField] private EnemyDefinition definition;
        [SerializeField] private Animator animator;
        [SerializeField, Min(0.02f), Tooltip("Seconds between AI decisions.")]
        private float thinkInterval = 0.1f;
        [SerializeField, Min(0.05f), Tooltip("Seconds between chase path updates.")]
        private float repathInterval = 0.25f;
        [SerializeField, Min(0f)] private float turnSpeedDegrees = 540f;
        [SerializeField, Tooltip("Optional: chase to an own slot of a ring around the player (EngagementRing) instead of " +
                                 "the player's position, so a pack surrounds the player rather than piling up. Off = chase the player.")]
        private bool spreadAroundTarget;
        [SerializeField, Range(0.5f, 1f), Tooltip("Ring radius as a fraction of the attack range.")]
        private float ringRadiusFactor = 0.88f;

        private NavMeshAgent _agent;
        private EnemyHealth _health;
        private Collider[] _colliders;
        private EnemyBrain _brain;
        private IDamageFormula _formula;
        private IPlayerCharacter _player;
        private IDamageable _playerDamageable;
        private IEnemySummoner _summoner;
        private EnemyAbility _ability;
        private ICombatTarget _combatView;
        private Transform _activeParent;
        private Transform _poolParent;

        private string _encounterId;
        private Vector3 _home;
        private float _nextThinkTime;
        private float _nextRepathTime;
        private float _patrolWaitUntil;
        private bool _hasPatrolPoint;
        private float _pendingHitTime = -1f;
        private float _despawnTime;
        private bool _deathFinishedRaised;
        private bool _initialized;
        private float _lastDamagedTime = -1f;
        private float _damageMultiplier = 1f;
        private float _moveSpeedMultiplier = 1f;
        private float _attackSpeedMultiplier = 1f;

        public event Action<IEncounterActor> Killed;
        public event Action<IEncounterActor> DeathSequenceFinished;

        public EnemyDefinition Definition => definition;
        public EnemyBrain Brain => _brain;
        public EnemyState State => _brain?.State ?? EnemyState.Patrol;
        public string EncounterId => _encounterId;
        public EnemyHealth Health => _health;
        public Vector3 Position => transform.position;
        public Animator Animator => animator;
        public bool SpreadAroundTarget => spreadAroundTarget;
        public EnemyAbility Ability => _ability;
        public NavMeshAgent Agent => _agent;
        public IEnemySummoner Summoner => _summoner;

        /// <summary>Parent of active enemies (world-space effects such as projectiles and decals go here).</summary>
        public Transform ActiveParent => _activeParent;

        /// <summary>True while chasing or attacking a target.</summary>
        public bool IsEngaged => State == EnemyState.Chase || State == EnemyState.Attack;

        public float DamageMultiplier => _damageMultiplier;
        public float MoveSpeedMultiplier => _moveSpeedMultiplier;
        public float AttackSpeedMultiplier => _attackSpeedMultiplier;

        // ------------------------------------------------------------------ ICombatTarget (HUD target frame, display only)

        string ICombatTarget.NameKey => definition != null ? definition.NameKey : null;
        string ICombatTarget.DefaultName => definition != null ? definition.DefaultName : name;
        int ICombatTarget.Level => definition != null ? definition.Level : 1;
        float ICombatTarget.Health => _health != null ? _health.Health : 0f;
        float ICombatTarget.MaxHealth => _health != null ? _health.MaxHealth : 0f;
        bool ICombatTarget.IsAlive => _health != null && _health.IsAlive && State != EnemyState.Dead;
        bool ICombatTarget.IsEngaged => IsEngaged;
        float ICombatTarget.LastDamagedTime => _lastDamagedTime;

        Vector3 ICombatTarget.LabelPosition
        {
            get
            {
                // Agent height is in local units: bosses are scaled-up prefab variants.
                var height = (_agent != null ? _agent.height : 1.8f) * Mathf.Abs(transform.lossyScale.y);
                return transform.position + Vector3.up * (height + 0.45f);
            }
        }

        private void OnEnable()
        {
            InitializeIfNeeded();
            CombatTargets.Register(_combatView);
        }

        /// <summary>Called once by the encounter manager right after Instantiate (scene references).</summary>
        public void Bind(EnemyDefinition enemyDefinition, IDamageFormula formula, IPlayerCharacter player,
            Transform activeParent, Transform poolParent)
        {
            Bind(enemyDefinition, formula, player, activeParent, poolParent, null);
        }

        /// <summary>
        /// Same as the other overload, plus the summoner a boss uses for its adds (the encounter manager itself).
        /// </summary>
        public void Bind(EnemyDefinition enemyDefinition, IDamageFormula formula, IPlayerCharacter player,
            Transform activeParent, Transform poolParent, IEnemySummoner summoner)
        {
            if (enemyDefinition != null) definition = enemyDefinition;
            _formula = formula;
            _player = player;
            _playerDamageable = null;
            _activeParent = activeParent;
            _poolParent = poolParent;
            _summoner = summoner;
            InitializeIfNeeded();
        }

        private void InitializeIfNeeded()
        {
            if (_initialized) return;
            _initialized = true;
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<EnemyHealth>();
            _colliders = GetComponentsInChildren<Collider>(true);
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            _brain = new EnemyBrain(definition != null ? definition.CreateBrainSettings() : new EnemyBrainSettings(8f, 12f, 1.4f, 20f, 1.2f));
            _brain.StateChanged += OnStateChanged;
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _ability = GetComponent<EnemyAbility>();
            _combatView = _ability != null && _ability.CombatTargetView != null ? _ability.CombatTargetView : this;
            if (_ability != null) _ability.Attach(this);
        }

        private void Awake()
        {
            InitializeIfNeeded();
        }

        // ------------------------------------------------------------------ IEncounterActor

        public void Spawn(in EncounterRequest request)
        {
            InitializeIfNeeded();
            _encounterId = request.EncounterId;
            _home = request.Position;
            _lastDamagedTime = -1f;
            _pendingHitTime = -1f;
            _deathFinishedRaised = false;
            _hasPatrolPoint = false;
            _patrolWaitUntil = 0f;
            _nextThinkTime = 0f;
            _nextRepathTime = 0f;
            _damageMultiplier = 1f;
            _moveSpeedMultiplier = 1f;
            _attackSpeedMultiplier = 1f;

            var stats = definition != null ? definition.Stats : new CharacterStats(30f, 0f, 3f, 0f, 1f, 0f);
            _health.ResetHealth(stats, _formula);
            _brain.Reset(definition != null ? definition.CreateBrainSettings() : _brain.Settings);
            for (var i = 0; i < _colliders.Length; i++) _colliders[i].enabled = true;

            // Position while still parked under the inactive pool root, then wake up in place.
            transform.SetPositionAndRotation(request.Position, request.Rotation);
            if (_activeParent != null) transform.SetParent(_activeParent, true);
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            if (Application.isPlaying && _agent.isActiveAndEnabled)
            {
                _agent.Warp(request.Position);
                _agent.speed = definition != null ? definition.PatrolSpeed : 1.5f;
                _agent.stoppingDistance = 0.3f;
                if (_agent.isOnNavMesh) _agent.isStopped = false;
            }

            if (animator != null && animator.isActiveAndEnabled)
            {
                animator.Rebind();
                animator.speed = 1f;
                animator.Update(0f);
            }

            if (_ability != null) _ability.OnSpawned();
        }

        public void Despawn()
        {
            // Scene unload: a spawn zone's OnDisable can return an enemy that Unity has already destroyed.
            if (this == null) return;
            if (_ability != null) _ability.OnDespawned();
            EngagementRing.Shared.Release(this);
            _pendingHitTime = -1f;
            if (_agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh) _agent.ResetPath();
            if (_poolParent != null) transform.SetParent(_poolParent, false);
            else gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ update

        private void Update()
        {
            if (_brain == null || definition == null) return;
            var now = Time.time;

            if (_brain.IsDead)
            {
                if (!_deathFinishedRaised && now >= _despawnTime)
                {
                    _deathFinishedRaised = true;
                    DeathSequenceFinished?.Invoke(this);
                }

                return;
            }

            if (animator != null) animator.SetFloat(EnemyAnimator.Speed, _agent.velocity.magnitude);

            if (_ability != null)
            {
                _ability.Tick(now);
                if (_brain.IsDead) return;
                if (_ability.IsBusy)
                {
                    _pendingHitTime = -1f;
                    return;
                }
            }

            if (_pendingHitTime >= 0f && now >= _pendingHitTime)
            {
                _pendingHitTime = -1f;
                LandHit();
            }

            var suppress = _ability != null && _ability.SuppressAttack;
            if (_brain.State == EnemyState.Attack && !suppress) FaceTarget();
            if (now < _nextThinkTime) return;
            _nextThinkTime = now + thinkInterval;

            var perception = Perceive();
            if (_brain.Tick(perception, now) && !suppress) StartAttack(now);
            Act(now);
        }

        /// <summary>Horizontal position of the living, hostile target (the player), if there is one.</summary>
        public bool TryGetTargetPosition(out Vector3 position) => TryGetTarget(out position);

        /// <summary>The player's IDamageable (found with Damageables.Find from IPlayerCharacter.Root), or null.</summary>
        public IDamageable TargetDamageable => TryGetTarget(out _) ? _playerDamageable : null;

        /// <summary>Distance on the ground plane between this enemy and <paramref name="point"/>.</summary>
        public float HorizontalDistanceTo(Vector3 point) => HorizontalDistance(transform.position, point);

        /// <summary>
        /// Outgoing damage of this enemy for <paramref name="baseDamage"/>: IDamageFormula.ComputeOutgoing with the
        /// definition's stats, times the current damage multiplier (boss phases). 0 for invalid results.
        /// </summary>
        public float ComputeOutgoingDamage(float baseDamage, DamageType type)
        {
            if (definition == null) return 0f;
            var stats = definition.Stats;
            var amount = _formula != null
                ? _formula.ComputeOutgoing(stats, baseDamage, type)
                : baseDamage + (type == DamageType.Magic ? stats.MagicPower : stats.PhysicalPower);
            amount *= _damageMultiplier;
            return amount > 0f && !float.IsInfinity(amount) ? amount : 0f;
        }

        /// <summary>
        /// Boss phase modifiers (all 1 on spawn): outgoing damage, NavMesh speed, and attack speed (shorter cooldown,
        /// earlier hit, faster Animator).
        /// </summary>
        public void SetCombatModifiers(float damageMultiplier, float moveSpeedMultiplier, float attackSpeedMultiplier)
        {
            _damageMultiplier = damageMultiplier > 0f ? damageMultiplier : 1f;
            _moveSpeedMultiplier = moveSpeedMultiplier > 0.1f ? moveSpeedMultiplier : 1f;
            _attackSpeedMultiplier = attackSpeedMultiplier > 0.1f ? attackSpeedMultiplier : 1f;
            if (definition == null || _brain == null) return;
            var s = definition.CreateBrainSettings();
            _brain.ApplySettings(new EnemyBrainSettings(s.DetectRange, s.LoseRange, s.AttackRange, s.LeashRange,
                s.AttackCooldown / _attackSpeedMultiplier, s.HomeArriveDistance));
            if (animator != null) animator.speed = _attackSpeedMultiplier;
            if (_agent != null && _agent.isActiveAndEnabled && State == EnemyState.Chase) _agent.speed = definition.ChaseSpeed * _moveSpeedMultiplier;
        }

        /// <summary>Plays the Attack clip (abilities that time their own strike, e.g. a slam).</summary>
        public void PlayAttackAnimation()
        {
            if (animator != null) animator.SetTrigger(EnemyAnimator.Attack);
        }

        /// <summary>Turns toward <paramref name="point"/> on the ground plane at the normal turn speed.</summary>
        public void TurnTowards(Vector3 point, float deltaTime)
        {
            var direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), turnSpeedDegrees * deltaTime);
        }

        /// <summary>
        /// Wakes a freshly spawned enemy up as if it had been hit (summoned adds join the fight at once).
        /// </summary>
        public void Alert()
        {
            if (_brain == null || _brain.IsDead) return;
            _brain.NotifyDamaged(Perceive());
        }

        /// <summary>After an ability gave the body back: decide again right away.</summary>
        public void ResumeAi()
        {
            _nextThinkTime = 0f;
            _nextRepathTime = 0f;
            if (_agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh || _brain == null) return;
            if (_brain.State == EnemyState.Chase || _brain.State == EnemyState.Return || _brain.State == EnemyState.Patrol) _agent.isStopped = false;
        }

        private EnemyPerception Perceive()
        {
            var position = transform.position;
            var homeDistance = HorizontalDistance(position, _home);
            if (!TryGetTarget(out var targetPosition)) return EnemyPerception.NoTarget(homeDistance);
            return new EnemyPerception(true, HorizontalDistance(position, targetPosition), homeDistance);
        }

        private bool TryGetTarget(out Vector3 position)
        {
            position = default;
            if (_player == null || _player is UnityEngine.Object o && o == null) return false;
            var root = _player.Root;
            if (root == null) return false;

            if (_playerDamageable == null || _playerDamageable is UnityEngine.Object d && d == null)
            {
                _playerDamageable = Damageables.Find(root);
            }

            var alive = _playerDamageable != null ? _playerDamageable.IsAlive : _player.Vitals.IsAlive;
            if (!alive || _playerDamageable != null && _playerDamageable.Team == CombatTeam.Enemy) return false;
            position = root.position;
            return true;
        }

        private void Act(float now)
        {
            if (!_agent.isActiveAndEnabled || !_agent.isOnNavMesh) return;

            switch (_brain.State)
            {
                case EnemyState.Patrol:
                    Patrol(now);
                    break;
                case EnemyState.Chase:
                    if (now >= _nextRepathTime && TryGetTarget(out var target))
                    {
                        _nextRepathTime = now + repathInterval;
                        _agent.SetDestination(ChaseDestination(target));
                    }

                    break;
                case EnemyState.Return:
                    if (!_agent.hasPath && !_agent.pathPending) _agent.SetDestination(_home);
                    break;
            }
        }

        private Vector3 ChaseDestination(Vector3 target)
        {
            if (!spreadAroundTarget || definition == null) return target;
            var inner = definition.AttackRange * ringRadiusFactor;
            var slot = EngagementRing.Shared.Destination(this, transform.position, target, inner, inner + 1.5f);
            return NavMesh.SamplePosition(slot, out var hit, 0.8f, _agent.areaMask) ? hit.position : target;
        }

        private void OnDisable()
        {
            CombatTargets.Unregister(_combatView ?? this);
            if (_initialized) EngagementRing.Shared.Release(this);
        }

        private void Patrol(float now)
        {
            var arrived = !_agent.pathPending && (!_agent.hasPath || _agent.remainingDistance <= _agent.stoppingDistance + 0.1f);
            if (!arrived) return;

            if (_hasPatrolPoint)
            {
                _hasPatrolPoint = false;
                _patrolWaitUntil = now + definition.PatrolWaitSeconds * UnityEngine.Random.Range(0.6f, 1.4f);
                return;
            }

            if (now < _patrolWaitUntil) return;
            var radius = definition.PatrolRadius;
            if (radius <= 0.1f) return;
            var offset = UnityEngine.Random.insideUnitCircle * radius;
            var candidate = _home + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(candidate, out var hit, 2f, _agent.areaMask) && _agent.SetDestination(hit.position))
            {
                _hasPatrolPoint = true;
            }
        }

        private void OnStateChanged(EnemyState previous, EnemyState next)
        {
            if (next != EnemyState.Chase && next != EnemyState.Attack) EngagementRing.Shared.Release(this);
            if (definition == null || _agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh) return;
            switch (next)
            {
                case EnemyState.Patrol:
                    _agent.isStopped = false;
                    _agent.speed = definition.PatrolSpeed * _moveSpeedMultiplier;
                    _agent.stoppingDistance = 0.3f;
                    _agent.ResetPath();
                    _hasPatrolPoint = false;
                    _patrolWaitUntil = Time.time + definition.PatrolWaitSeconds * 0.5f;
                    break;
                case EnemyState.Chase:
                    _agent.isStopped = false;
                    _agent.speed = definition.ChaseSpeed * _moveSpeedMultiplier;
                    _agent.stoppingDistance = spreadAroundTarget ? 0.15f : definition.AttackRange * 0.75f;
                    _nextRepathTime = 0f;
                    break;
                case EnemyState.Attack:
                    _agent.isStopped = true;
                    _agent.ResetPath();
                    break;
                case EnemyState.Return:
                    _pendingHitTime = -1f;
                    _agent.isStopped = false;
                    _agent.speed = definition.PatrolSpeed * 1.5f;
                    _agent.stoppingDistance = 0.2f;
                    _agent.SetDestination(_home);
                    break;
                case EnemyState.Dead:
                    _agent.isStopped = true;
                    _agent.ResetPath();
                    break;
            }
        }

        // ------------------------------------------------------------------ combat

        private void StartAttack(float now)
        {
            if (animator != null) animator.SetTrigger(EnemyAnimator.Attack);
            _pendingHitTime = now + definition.AttackHitDelay / _attackSpeedMultiplier;
        }

        private void LandHit()
        {
            if (_brain.State != EnemyState.Attack) return;
            if (_ability != null && _ability.HandleAttackHit()) return;
            if (!TryGetTarget(out var targetPosition) || _playerDamageable == null) return;

            var toTarget = targetPosition - transform.position;
            toTarget.y = 0f;
            var reach = definition.AttackRange * EnemyBrainSettings.AttackExitFactor + 0.25f;
            if (toTarget.sqrMagnitude > reach * reach) return;
            if (toTarget.sqrMagnitude > 0.01f && Vector3.Dot(transform.forward, toTarget.normalized) < 0.2f) return;

            var amount = ComputeOutgoingDamage(definition.AttackBaseDamage, definition.AttackDamageType);
            if (!(amount > 0f)) return;
            _playerDamageable.ApplyDamage(new DamageRequest(amount, definition.AttackDamageType, CombatTeam.Enemy, gameObject));
        }

        private void FaceTarget()
        {
            if (TryGetTarget(out var targetPosition)) TurnTowards(targetPosition, Time.deltaTime);
        }

        private void OnDamaged(DamageResult result)
        {
            _lastDamagedTime = Time.time;
            if (animator != null) animator.SetTrigger(EnemyAnimator.Hit);
            _brain.NotifyDamaged(Perceive());
            if (_ability != null) _ability.OnDamaged(result);
        }

        private void OnDied()
        {
            _pendingHitTime = -1f;
            _brain.Kill();
            for (var i = 0; i < _colliders.Length; i++) _colliders[i].enabled = false;
            if (animator != null)
            {
                animator.ResetTrigger(EnemyAnimator.Hit);
                animator.ResetTrigger(EnemyAnimator.Attack);
                animator.SetFloat(EnemyAnimator.Speed, 0f);
                animator.speed = 1f;
                animator.SetTrigger(EnemyAnimator.Death);
            }

            _despawnTime = Time.time + (definition != null ? definition.DespawnDelay : 2f);
            if (_ability != null) _ability.OnDied();
            Killed?.Invoke(this);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
