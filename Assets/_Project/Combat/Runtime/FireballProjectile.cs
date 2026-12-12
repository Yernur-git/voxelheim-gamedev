using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Pooled straight-flying projectile. Moves with a sphere cast each frame (no Rigidbody), damages the
    /// first enemy <see cref="IDamageable"/> it touches, stops on walls, and returns itself to the pool.
    /// </summary>
    public sealed class FireballProjectile : MonoBehaviour
    {
        [SerializeField, Tooltip("Visual spin in degrees per second.")]
        private float spinSpeed = 540f;

        private readonly RaycastHit[] _hits = new RaycastHit[12];
        private Vector3 _direction;
        private float _speed;
        private float _radius;
        private float _despawnAt;
        private DamageRequest _request;
        private Transform _ignoreRoot;
        private Action<FireballProjectile> _release;
        private Action<IDamageable, DamageResult> _onHit;
        private bool _live;

        public bool IsLive => _live;

        public void Launch(Vector3 position, Vector3 direction, float speed, float lifetime, float radius,
            in DamageRequest request, Transform ignoreRoot, Action<IDamageable, DamageResult> onHit,
            Action<FireballProjectile> release)
        {
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            _direction = direction.normalized;
            _speed = speed;
            _radius = radius;
            _despawnAt = Time.time + lifetime;
            _request = request;
            _ignoreRoot = ignoreRoot;
            _onHit = onHit;
            _release = release;
            _live = true;
        }

        private void Update()
        {
            if (!_live) return;
            if (Time.time >= _despawnAt)
            {
                Despawn();
                return;
            }

            var step = _speed * Time.deltaTime;
            var origin = transform.position;
            var count = Physics.SphereCastNonAlloc(origin, _radius, _direction, _hits, step, ~0, QueryTriggerInteraction.Ignore);

            var bestDistance = float.MaxValue;
            IDamageable bestTarget = null;
            var blocked = false;
            for (var i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null) continue;
                if (_ignoreRoot != null && col.transform.IsChildOf(_ignoreRoot)) continue;

                var target = Damageables.FindHostile(col, _request.SourceTeam);
                if (target == null && Damageables.Find(col) != null)
                    continue; // fly through allies and corpses; anything else without a damageable is a wall

                if (_hits[i].distance < bestDistance)
                {
                    bestDistance = _hits[i].distance;
                    bestTarget = target;
                    blocked = true;
                }
            }

            if (blocked)
            {
                if (bestTarget != null)
                {
                    var result = bestTarget.ApplyDamage(_request);
                    _onHit?.Invoke(bestTarget, result);
                }

                Despawn();
                return;
            }

            transform.position = origin + _direction * step;
            transform.Rotate(0f, 0f, spinSpeed * Time.deltaTime, Space.Self);
        }

        private void Despawn()
        {
            if (!_live) return;
            _live = false;
            _onHit = null;
            var release = _release;
            _release = null;
            if (release != null) release(this);
            else gameObject.SetActive(false);
        }
    }
}
