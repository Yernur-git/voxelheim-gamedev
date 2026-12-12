using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Enemies.Abilities
{
    /// <summary>
    /// A slow, visible, non-homing magic projectile (enemy.goblin_shaman). Flies in a straight line so the player can
    /// sidestep it; sphere-casts each step, passes through enemies (own team), stops at the first world collider and
    /// damages the first hostile <see cref="IDamageable"/> it touches (found with <see cref="Damageables.FindHostile"/>,
    /// SHARED_CONTRACTS rule 1). Pooled by <see cref="RangedCasterAbility"/>: no collider, no light, no allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MagicBolt : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float radius = 0.22f;
        [SerializeField, Tooltip("Layers the bolt can hit (characters and world).")]
        private LayerMask hitMask = ~0;
        [SerializeField, Tooltip("Optional: spun and pulsed while flying.")]
        private Transform visual;
        [SerializeField] private float spinDegreesPerSecond = 540f;

        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private Vector3 _velocity;
        private float _dieAt;
        private float _damage;
        private DamageType _damageType;
        private GameObject _source;
        private Action<MagicBolt> _finished;
        private Vector3 _visualScale = Vector3.one;
        private bool _visualScaleKnown;

        public bool IsFlying { get; private set; }

        /// <summary>The target hit by the last flight, or null (diagnostics and tests).</summary>
        public IDamageable LastHit { get; private set; }

        /// <summary>True when the last flight ended on a world collider.</summary>
        public bool LastStoppedByWorld { get; private set; }

        public float Radius => radius;

        /// <summary>
        /// Starts a flight. <paramref name="finished"/> is called once when it hits, is blocked or expires (the pool
        /// takes it back there).
        /// </summary>
        public void Launch(Vector3 origin, Vector3 direction, float speed, float lifetime, float damage, DamageType damageType,
            GameObject source, Transform worldParent, Action<MagicBolt> finished)
        {
            if (direction.sqrMagnitude < 1e-6f) direction = Vector3.forward;
            if (!_visualScaleKnown && visual != null)
            {
                _visualScale = visual.localScale;
                _visualScaleKnown = true;
            }

            transform.SetParent(worldParent, false);
            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));
            _velocity = direction.normalized * Mathf.Max(0.1f, speed);
            _dieAt = Time.time + Mathf.Max(0.05f, lifetime);
            _damage = damage;
            _damageType = damageType;
            _source = source;
            _finished = finished;
            LastHit = null;
            LastStoppedByWorld = false;
            IsFlying = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        /// <summary>Ends the flight without a hit (owner despawned).</summary>
        public void Stop() => Finish();

        private void Update()
        {
            if (!IsFlying) return;
            if (Time.time >= _dieAt)
            {
                Finish();
                return;
            }

            Step(Time.deltaTime);
            if (IsFlying && visual != null)
            {
                visual.Rotate(0f, 0f, spinDegreesPerSecond * Time.deltaTime, Space.Self);
                var pulse = 1f + 0.12f * Mathf.Sin(Time.time * 18f);
                visual.localScale = _visualScale * pulse;
            }
        }

        /// <summary>Moves one step of <paramref name="deltaTime"/> and resolves hits on the way (public for tests).</summary>
        public void Step(float deltaTime)
        {
            if (!IsFlying || deltaTime <= 0f) return;
            var position = transform.position;
            var distance = _velocity.magnitude * deltaTime;
            var direction = _velocity.normalized;
            var count = Physics.SphereCastNonAlloc(position, radius, direction, _hits, distance, hitMask, QueryTriggerInteraction.Ignore);

            var best = -1;
            var bestDistance = float.PositiveInfinity;
            IDamageable bestTarget = null;
            for (var i = 0; i < count; i++)
            {
                var collider = _hits[i].collider;
                if (collider == null) continue;
                var damageable = Damageables.Find(collider);
                IDamageable target = null;
                if (damageable != null)
                {
                    target = Damageables.FindHostile(collider, CombatTeam.Enemy);
                    if (target == null) continue; // own team or already dead: fly through
                }

                if (_hits[i].distance < bestDistance)
                {
                    bestDistance = _hits[i].distance;
                    best = i;
                    bestTarget = target;
                }
            }

            if (best < 0)
            {
                transform.position = position + direction * distance;
                return;
            }

            if (bestTarget != null)
            {
                LastHit = bestTarget;
                if (_damage > 0f && !float.IsInfinity(_damage))
                {
                    bestTarget.ApplyDamage(new DamageRequest(_damage, _damageType, CombatTeam.Enemy, _source));
                }
            }
            else
            {
                LastStoppedByWorld = true;
            }

            transform.position = position + direction * bestDistance;
            Finish();
        }

        private void Finish()
        {
            if (!IsFlying) return;
            IsFlying = false;
            if (visual != null && _visualScaleKnown) visual.localScale = _visualScale;
            var finished = _finished;
            _finished = null;
            _source = null;
            if (finished != null) finished(this);
            else gameObject.SetActive(false);
        }
    }
}
