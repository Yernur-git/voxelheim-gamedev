using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Pool;
using Voxelheim.Enemies.AI;

namespace Voxelheim.Enemies.Abilities
{
    /// <summary>
    /// Ranged caster (enemy.goblin_shaman): keeps its distance (<see cref="KeepDistance"/>) and, instead of a melee
    /// hit, releases a slow <see cref="MagicBolt"/> at the target at the attack's hit moment. The definition's attack
    /// range is the cast range, its base damage and damage type (Magic) are the bolt's. Bolts come from a small
    /// per-enemy <see cref="ObjectPool{T}"/> created when the enemy is bound (prewarmed with the encounter pool).
    /// </summary>
    public sealed class RangedCasterAbility : EnemyAbility
    {
        [Header("Projectile")]
        [SerializeField] private MagicBolt boltPrefab;
        [SerializeField, Tooltip("Where bolts appear (staff orb / hand). Empty: in front of the chest.")]
        private Transform castPoint;
        [SerializeField, Min(0.5f), Tooltip("m/s: slow enough to sidestep.")]
        private float boltSpeed = 7f;
        [SerializeField, Min(0.1f)] private float boltLifetime = 2.2f;
        [SerializeField, Min(0f), Tooltip("Aim this high above the target's feet.")]
        private float aimHeight = 1f;
        [SerializeField, Range(1, 6)] private int maxBolts = 3;

        [Header("Spacing (m)")]
        [SerializeField, Min(0.5f)] private float retreatBelow = 5.5f;
        [SerializeField, Min(0.5f)] private float retreatUntil = 7f;
        [SerializeField, Min(0.5f)] private float retreatStep = 3.5f;
        [SerializeField, Min(0.1f)] private float maxRetreatSeconds = 2.5f;
        [SerializeField, Min(0f)] private float retreatRestSeconds = 2f;
        [SerializeField, Range(0.3f, 1.5f), Tooltip("Retreat speed as a fraction of the chase speed.")]
        private float retreatSpeedFactor = 0.9f;

        private readonly List<MagicBolt> _inFlight = new List<MagicBolt>(4);
        private KeepDistance _spacing;
        private ObjectPool<MagicBolt> _pool;
        private System.Action<MagicBolt> _onBoltFinished;
        private bool _retreating;
        private float _nextRetreatPath;

        public override bool SuppressAttack => _retreating;

        public KeepDistance Spacing => _spacing;
        public bool IsRetreating => _retreating;
        public int BoltsInFlight => _inFlight.Count;
        public MagicBolt BoltPrefab => boltPrefab;

        public void Configure(MagicBolt prefab, Transform point)
        {
            boltPrefab = prefab;
            castPoint = point;
        }

        protected override void OnAttached()
        {
            var castRange = Owner.Definition != null ? Owner.Definition.AttackRange : 8f;
            _spacing = new KeepDistance(retreatBelow, retreatUntil, castRange, maxRetreatSeconds, retreatRestSeconds);
            _onBoltFinished = OnBoltFinished;
            if (boltPrefab == null) return;
            _pool = new ObjectPool<MagicBolt>(CreateBolt, null, ParkBolt, DestroyBolt, true, maxBolts, maxBolts);
            var warm = new MagicBolt[maxBolts];
            for (var i = 0; i < warm.Length; i++) warm[i] = _pool.Get();
            for (var i = 0; i < warm.Length; i++) _pool.Release(warm[i]);
        }

        public override void OnSpawned()
        {
            _spacing?.Reset();
            _retreating = false;
        }

        public override void OnDespawned()
        {
            _retreating = false;
            for (var i = _inFlight.Count - 1; i >= 0; i--) _inFlight[i].Stop(); // returns through OnBoltFinished
        }

        public override void OnDied()
        {
            _retreating = false; // bolts already in the air keep flying
        }

        public override void Tick(float now)
        {
            if (_spacing == null) return;
            if (Owner.State != EnemyState.Attack || !Owner.TryGetTargetPosition(out var target))
            {
                if (_retreating) StopRetreat();
                return;
            }

            var move = _spacing.Decide(Owner.HorizontalDistanceTo(target), now);
            if (move == RangedMove.Retreat)
            {
                if (!_retreating)
                {
                    _retreating = true;
                    _nextRetreatPath = 0f;
                }

                if (now >= _nextRetreatPath)
                {
                    _nextRetreatPath = now + 0.35f;
                    if (!TryPathAway(target))
                    {
                        _spacing.GiveUp(now); // cornered: stand and cast
                        StopRetreat();
                    }
                }
            }
            else if (_retreating)
            {
                StopRetreat();
            }
        }

        public override bool HandleAttackHit()
        {
            if (_pool == null || Owner.Definition == null) return true;
            if (!Owner.TryGetTargetPosition(out var target)) return true;
            var definition = Owner.Definition;
            var origin = castPoint != null
                ? castPoint.position
                : transform.position + Vector3.up * (1.1f * transform.lossyScale.y) + transform.forward * 0.5f;
            var aim = target + Vector3.up * aimHeight;
            var damage = Owner.ComputeOutgoingDamage(definition.AttackBaseDamage, definition.AttackDamageType);
            if (_inFlight.Count >= maxBolts) return true;
            var bolt = _pool.Get();
            _inFlight.Add(bolt);
            bolt.Launch(origin, aim - origin, boltSpeed, boltLifetime, damage, definition.AttackDamageType, gameObject,
                Owner.ActiveParent, _onBoltFinished);
            return true;
        }

        private bool TryPathAway(Vector3 target)
        {
            var agent = Owner.Agent;
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return false;
            var position = transform.position;
            var away = position - target;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
            away.Normalize();
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var yaw = attempt == 0 ? 0f : attempt == 1 ? 55f : -55f;
                var candidate = position + Quaternion.Euler(0f, yaw, 0f) * away * retreatStep;
                if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, agent.areaMask)) continue;
                if ((hit.position - position).sqrMagnitude < 1f) continue;
                agent.isStopped = false;
                agent.speed = Owner.Definition != null ? Owner.Definition.ChaseSpeed * retreatSpeedFactor * Owner.MoveSpeedMultiplier : 3f;
                agent.stoppingDistance = 0.2f;
                if (agent.SetDestination(hit.position)) return true;
            }

            return false;
        }

        private void StopRetreat()
        {
            _retreating = false;
            var agent = Owner.Agent;
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
            if (Owner.State == EnemyState.Attack)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            else
            {
                Owner.ResumeAi();
            }
        }

        private MagicBolt CreateBolt()
        {
            var bolt = Instantiate(boltPrefab, transform);
            bolt.name = boltPrefab.name;
            bolt.gameObject.SetActive(false);
            return bolt;
        }

        private void ParkBolt(MagicBolt bolt)
        {
            if (bolt == null) return;
            bolt.gameObject.SetActive(false);
            bolt.transform.SetParent(transform, false);
        }

        private static void DestroyBolt(MagicBolt bolt)
        {
            if (bolt == null) return;
            if (Application.isPlaying) Destroy(bolt.gameObject);
            else DestroyImmediate(bolt.gameObject);
        }

        private void OnBoltFinished(MagicBolt bolt)
        {
            if (!_inFlight.Remove(bolt)) return;
            if (this == null)
            {
                DestroyBolt(bolt);
                return;
            }

            _pool.Release(bolt);
        }

        private void OnDestroy()
        {
            for (var i = _inFlight.Count - 1; i >= 0; i--)
            {
                if (_inFlight[i] != null) DestroyBolt(_inFlight[i]);
            }

            _inFlight.Clear();
            _pool?.Clear();
        }
    }
}
