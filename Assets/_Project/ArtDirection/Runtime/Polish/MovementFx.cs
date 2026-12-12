using System;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Movement feedback of the hero (final polish): footsteps (sound cue per step, a dust puff at the foot when
    /// running), jump take-off dust, landing dust scaled by the fall speed with a small camera bump on hard landings,
    /// and a dust burst plus whoosh when rolling. Steps follow the distance covered on the ground (stride grows with
    /// speed), so they stay in time with the walk/run/sprint clips. Sounds go out as <see cref="SoundCues"/> (the audio
    /// system picks the clips); particles are pooled by <see cref="FxPool"/>. Reads PlayerMotor only.
    /// </summary>
    public sealed class MovementFx : MonoBehaviour
    {
        [SerializeField] private GameObject stepDust;
        [SerializeField] private GameObject landDust;
        [SerializeField] private GameObject rollDust;
        [SerializeField] private Transform footLeft;
        [SerializeField] private Transform footRight;
        [SerializeField, Tooltip("Stride (m per step) at a walk and at a sprint.")] private Vector2 stride = new Vector2(0.62f, 1.85f);
        [SerializeField] private float sprintSpeed = 7f;
        [SerializeField, Tooltip("Running dust from this speed (m/s).")] private float dustSpeed = 3.6f;

        private PlayerMotor _motor;
        private Action _onJump, _onDodge;
        private Action<float> _onLand;
        private float _distance;
        private bool _left;
        private Vector3 _lastPos;

        /// <summary>Footsteps raised so far (tests).</summary>
        public int Steps { get; private set; }

        public int Landings { get; private set; }

        public void Configure(GameObject step, GameObject land, GameObject roll, Transform leftFoot, Transform rightFoot)
        {
            stepDust = step;
            landDust = land;
            rollDust = roll;
            footLeft = leftFoot;
            footRight = rightFoot;
        }

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _onJump = OnJump;
            _onDodge = OnDodge;
            _onLand = OnLand;
        }

        private void OnEnable()
        {
            if (_motor != null)
            {
                _motor.Jumped += _onJump;
                _motor.DodgeStarted += _onDodge;
                _motor.Landed += _onLand;
            }

            _lastPos = transform.position;
            _distance = 0f;
        }

        private void OnDisable()
        {
            if (_motor == null) return;
            _motor.Jumped -= _onJump;
            _motor.DodgeStarted -= _onDodge;
            _motor.Landed -= _onLand;
        }

        private void Update()
        {
            if (_motor == null) return;
            var pos = transform.position;
            var delta = pos - _lastPos;
            _lastPos = pos;
            delta.y = 0f;
            var moved = delta.magnitude;
            if (moved > 2f) return; // teleport
            var speed = _motor.PlanarVelocity.magnitude;
            if (!_motor.IsGrounded || _motor.IsDodging || speed < 0.4f)
            {
                _distance = Mathf.Min(_distance, 0.3f); // first step comes quickly after starting to move
                return;
            }

            _distance += moved;
            var s = Mathf.Lerp(stride.x, stride.y, Mathf.InverseLerp(1.25f, sprintSpeed, speed));
            if (_distance < s) return;
            _distance -= s;
            Step(speed);
        }

        private void Step(float speed)
        {
            _left = !_left;
            var foot = _left ? footLeft : footRight;
            var at = foot != null ? foot.position : transform.position;
            at.y = transform.position.y + 0.04f;
            SoundCues.PlayAt(SoundCueIds.Footstep, at);
            Steps++;
            if (speed >= dustSpeed) FxPool.Play(stepDust, at, -transform.forward, 0.7f);
        }

        private void OnJump()
        {
            SoundCues.PlayAt(SoundCueIds.Jump, transform.position);
            FxPool.Play(stepDust, transform.position + Vector3.up * 0.04f, -transform.forward, 0.7f);
        }

        private void OnLand(float fallSpeed)
        {
            Landings++;
            var p = transform.position + Vector3.up * 0.04f;
            SoundCues.PlayAt(SoundCueIds.Land, p);
            var dust = FxPool.Play(landDust, p, transform.forward, 0.9f);
            var hard = Mathf.InverseLerp(5f, 14f, fallSpeed);
            if (dust != null) dust.transform.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.35f, hard);
            if (hard > 0.15f) CameraShake.Add(0.012f + 0.03f * hard, 0.14f);
            _distance = 0f;
        }

        private void OnDodge()
        {
            SoundCues.PlayAt(SoundCueIds.Roll, transform.position);
            FxPool.Play(rollDust, transform.position + Vector3.up * 0.05f, -transform.forward, 0.9f);
        }
    }
}
