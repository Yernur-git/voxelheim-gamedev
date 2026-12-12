using UnityEngine;
using UnityEngine.AI;
using Voxelheim.Enemies;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Goblin side of the Animation &amp; Combat Polish: drives LocoRate (playback rate of the walk/run
    /// blend so the feet match the NavMeshAgent speed) and adds a physical recoil on every hit - the
    /// model is knocked away from the hero, squashes and springs back - on top of the additive Hit
    /// clip that EnemyController's Hit trigger plays. Visual only: the agent and the AI are untouched.
    /// </summary>
    public sealed class EnemyAnimationPolish : MonoBehaviour
    {
        public static readonly int LocoRateId = Animator.StringToHash("LocoRate");

        [SerializeField] private Transform model;
        [SerializeField] private float walkClipSpeed = 1.6f;
        [SerializeField] private float runClipSpeed = 4.2f;
        [SerializeField, Tooltip("Recoil distance (m) of a normal hit.")] private float recoil = 0.16f;
        [SerializeField] private float stiffness = 260f;
        [SerializeField] private float damping = 17f;

        private EnemyController _enemy;
        private NavMeshAgent _agent;
        private Transform _hero;
        private Vector3 _restPos;
        private Vector3 _restScale;
        private Vector3 _offset, _offsetVel;
        private float _squash, _squashVel;
        private EnemyHealth _health;
        private System.Action<Voxelheim.Core.DamageResult> _onDamaged;
        private static Transform s_hero;

        public Vector3 RecoilOffset => _offset;

        public void Configure(Transform visual) => model = visual;

        private void Awake()
        {
            _enemy = GetComponent<EnemyController>();
            _agent = GetComponent<NavMeshAgent>();
            if (model == null && _enemy != null && _enemy.Animator != null) model = _enemy.Animator.transform;
            if (model != null)
            {
                _restPos = model.localPosition;
                _restScale = model.localScale;
            }

            // Subscribed once for the life of the object (Health sits on the same pooled object), not per enable:
            // a pooled spawn / despawn then allocates nothing (no delegate creation, no multicast combine).
            _health = GetComponent<EnemyHealth>();
            _onDamaged = OnDamaged;
            if (_health != null) _health.Damaged += _onDamaged;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Damaged -= _onDamaged;
        }

        private void OnEnable()
        {
            _offset = _offsetVel = Vector3.zero;
            _squash = _squashVel = 0f;
        }

        private void OnDisable()
        {
            if (model != null)
            {
                model.localPosition = _restPos;
                model.localScale = _restScale;
            }
        }

        private void OnDamaged(Voxelheim.Core.DamageResult result)
        {
            if (result.Applied <= 0f || !isActiveAndEnabled) return;
            if (_hero == null)
            {
                if (s_hero == null)
                {
                    var vitals = FindAnyObjectByType<PlayerVitals>();
                    if (vitals != null) s_hero = vitals.transform;
                }

                _hero = s_hero;
            }

            var away = _hero != null ? transform.position - _hero.position : -transform.forward;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : -transform.forward;
            var strength = result.Killed ? 1.6f : Mathf.Clamp(result.Applied / 20f, 0.7f, 1.5f);
            _offsetVel += transform.InverseTransformDirection(away) * (recoil * strength * 22f);
            _squashVel += 5.5f * strength;
        }

        private void Update()
        {
            if (_enemy == null || _enemy.Animator == null) return;
            var speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            float rate;
            if (speed < 0.05f) rate = 1f;
            else if (speed < walkClipSpeed) rate = Mathf.Clamp(speed / walkClipSpeed, 0.5f, 1f);
            else if (speed > runClipSpeed) rate = speed / runClipSpeed;
            else rate = 1f;
            _enemy.Animator.SetFloat(LocoRateId, rate);
        }

        private void LateUpdate()
        {
            if (model == null) return;
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            _offsetVel += (-_offset * stiffness - _offsetVel * damping) * dt;
            _offset += _offsetVel * dt;
            _squashVel += (-_squash * stiffness * 0.8f - _squashVel * damping * 0.7f) * dt;
            _squash += _squashVel * dt;
            var s = Mathf.Clamp(_squash, -0.4f, 0.4f) * 0.35f;
            model.localPosition = _restPos + _offset;
            model.localScale = Vector3.Scale(_restScale, new Vector3(1f + s * 0.5f, 1f - s, 1f + s * 0.5f));
        }
    }
}
