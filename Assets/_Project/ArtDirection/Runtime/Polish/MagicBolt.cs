using UnityEngine;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// One glowing staff bolt (final polish): flies from the staff tip along a slight arc to a target collider and
    /// arrives exactly <c>duration</c> seconds after launch (the moment the staff's hit window opens and the damage is
    /// applied), then bursts. Owned and pooled by <see cref="StaffMagicFx"/>; presentation only.
    /// </summary>
    public sealed class MagicBolt : MonoBehaviour
    {
        [SerializeField] private TrailRenderer trail;
        [SerializeField] private ParticleSystem[] systems = System.Array.Empty<ParticleSystem>();
        [SerializeField, Tooltip("Burst played where the bolt lands (pooled through FxPool).")] private GameObject impact;
        [SerializeField, Tooltip("Sideways / upward bow of the flight path (m).")] private Vector2 arc = new Vector2(0.5f, 0.45f);

        private Collider _target;
        private Vector3 _from, _fallback, _side;
        private float _start, _duration, _linger;
        private bool _flying;

        public bool Busy => _flying || _linger > 0f;
        public bool Flying => _flying;
        public float ArrivesAt => _start + _duration;

        public void Configure(TrailRenderer trailRenderer, ParticleSystem[] particleSystems, GameObject impactPrefab)
        {
            trail = trailRenderer;
            systems = particleSystems;
            impact = impactPrefab;
        }

        /// <param name="sideSign">Bows the path left (-1) or right (+1) so several bolts fan out.</param>
        public void Launch(Vector3 from, Collider target, Vector3 fallbackPoint, float duration, float sideSign)
        {
            _from = from;
            _target = target;
            _fallback = fallbackPoint;
            _start = Time.time;
            _duration = Mathf.Max(0.02f, duration);
            var dir = Aim() - from;
            dir.y = 0f;
            _side = Vector3.Cross(Vector3.up, dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward) * sideSign;
            transform.position = from;
            gameObject.SetActive(true);
            if (trail != null) trail.Clear();
            foreach (var ps in systems)
            {
                ps.Clear(true);
                ps.Play(true);
            }

            _flying = true;
            _linger = 0f;
        }

        private Vector3 Aim()
        {
            if (_target != null && _target.enabled && _target.gameObject.activeInHierarchy) return _target.bounds.center;
            return _fallback;
        }

        private void Update()
        {
            if (_flying)
            {
                var t = Mathf.Clamp01((Time.time - _start) / _duration);
                var to = Aim();
                // quadratic bow: leaves the staff upward/sideways, curls into the target
                var bow = 4f * t * (1f - t);
                var e = t * t * (3f - 2f * t) * 0.35f + t * 0.65f; // slight ease-in at the start, full speed at the end
                transform.position = Vector3.Lerp(_from, to, e) + (_side * arc.x + Vector3.up * arc.y) * bow;
                if (t >= 1f)
                {
                    _flying = false;
                    _linger = 0.22f; // let the trail fade out
                    foreach (var ps in systems) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    var dir = to - _from;
                    dir.y = 0f;
                    FxPool.Play(impact, to, dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward, 0.8f);
                }

                return;
            }

            if (_linger <= 0f) return;
            _linger -= Time.deltaTime;
            if (_linger <= 0f) gameObject.SetActive(false);
        }

        /// <summary>Stops at once (owner disabled).</summary>
        public void Kill()
        {
            _flying = false;
            _linger = 0f;
            gameObject.SetActive(false);
        }
    }
}
