using System;
using UnityEngine;

namespace Voxelheim.Player
{
    /// <summary>
    /// CharacterController movement: camera-relative walk/sprint, jump, gravity, dodge roll with a short
    /// invulnerability window and cooldown, knockback. Speeds are multiplied by
    /// CharacterStats.MoveSpeedMultiplier (read from <see cref="PlayerVitals"/>). Input comes from
    /// <see cref="PlayerController"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField, Tooltip("Camera used for camera-relative movement (defaults to Camera.main).")]
        private Transform cameraTransform;
        [SerializeField] private float walkSpeed = 4.5f;
        [SerializeField] private float sprintSpeed = 7f;
        [SerializeField] private float acceleration = 30f;
        [SerializeField] private float turnSpeed = 720f;
        [SerializeField] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -24f;
        [SerializeField, Range(0f, 1f), Tooltip("Speed factor while attacking or casting.")]
        private float actionMoveFactor = 0.3f;
        [SerializeField, Tooltip("Grace time for jumping after walking off a ledge.")]
        private float coyoteTime = 0.12f;
        [SerializeField] private DodgeSettings dodge = DodgeSettings.Default;

        private CharacterController _controller;
        private PlayerVitals _vitals;
        private DodgeState _dodge;
        private Vector2 _moveInput;
        private bool _sprint;
        private float _jumpRequestedAt = float.NegativeInfinity;
        private Vector3 _planarVelocity;
        private float _verticalVelocity;
        private Vector3 _dodgeDirection;
        private Vector3 _knockback;
        private float _slowUntil;
        private float _lastGroundedAt = float.NegativeInfinity;
        private bool _wasGroundedRaw = true;
        private float _leftGroundAt;
        private float _fallSpeed;

        public event Action Jumped;
        public event Action DodgeStarted;

        /// <summary>
        /// Touched the ground after at least <see cref="MinAirTimeForLanding"/> in the air (jumps, falls off ledges);
        /// the argument is the downward speed at the moment of impact (m/s, positive). Presentation only (dust, sound).
        /// </summary>
        public event Action<float> Landed;

        public const float MinAirTimeForLanding = 0.18f;

        public bool IsGrounded => Time.time - _lastGroundedAt <= coyoteTime;
        public bool IsDodging => Dodge.IsDodging(Time.time);
        public bool IsInvulnerable => Dodge.IsInvulnerable(Time.time);
        public float DodgeCooldownRemaining => Dodge.CooldownRemaining(Time.time);
        public Vector3 PlanarVelocity => _planarVelocity;
        public float VerticalVelocity => _verticalVelocity;
        public Vector3 Knockback => _knockback;
        public float WalkSpeed => walkSpeed * SpeedMultiplier;

        /// <summary>0 = standing, 1 = running at walk speed, above 1 when sprinting.</summary>
        public float NormalizedSpeed => WalkSpeed > 0.01f ? _planarVelocity.magnitude / WalkSpeed : 0f;

        public Transform CameraTransform
        {
            get => cameraTransform;
            set => cameraTransform = value;
        }

        public float SpeedMultiplier
        {
            get
            {
                var m = _vitals != null ? _vitals.Stats.MoveSpeedMultiplier : 1f;
                return float.IsNaN(m) || m <= 0.05f ? 1f : Mathf.Min(m, 3f);
            }
        }

        private DodgeState Dodge => _dodge ??= new DodgeState(dodge);

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _vitals = GetComponent<PlayerVitals>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        }

        public void SetMoveInput(Vector2 input) => _moveInput = Vector2.ClampMagnitude(input, 1f);
        public void SetSprint(bool sprint) => _sprint = sprint;
        public void RequestJump() => _jumpRequestedAt = Time.time;

        /// <summary>Slows movement until the given time (attacks and casts).</summary>
        public void SlowUntil(float time) => _slowUntil = Mathf.Max(_slowUntil, time);

        public bool TryDodge()
        {
            if (!IsAlive || !Dodge.TryStart(Time.time)) return false;
            var wish = CameraRelative(_moveInput);
            _dodgeDirection = wish.sqrMagnitude > 0.01f ? wish.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_dodgeDirection);
            DodgeStarted?.Invoke();
            return true;
        }

        public void AddKnockback(Vector3 velocity)
        {
            velocity.y = 0f;
            _knockback += velocity;
        }

        public void FaceDirection(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(direction.normalized);
        }

        /// <summary>Moves the character instantly (teleport, respawn, load). Resets velocity (vertical too), knockback, a pending jump and dodge.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            var controller = _controller != null ? _controller : GetComponent<CharacterController>();
            var wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
            if (wasEnabled) controller.enabled = true;
            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _knockback = Vector3.zero;
            _jumpRequestedAt = float.NegativeInfinity;
            _wasGroundedRaw = true; // a teleport is not a landing
            _fallSpeed = 0f;
            Dodge.Reset();
            Physics.SyncTransforms();
        }

        public Vector3 CameraRelative(Vector2 input)
        {
            if (input.sqrMagnitude < 1e-4f) return Vector3.zero;
            // Without a camera the input is world-relative (using the hero's own yaw would make it spin).
            var yaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            return rotation * new Vector3(input.x, 0f, input.y);
        }

        private bool IsAlive => _vitals == null || _vitals.IsAlive;

        private void Update()
        {
            var dt = Time.deltaTime;
            if (dt <= 0f) return;
            var now = Time.time;
            var alive = IsAlive;

            if (_controller.isGrounded) _lastGroundedAt = now;

            if (Dodge.IsDodging(now))
            {
                _planarVelocity = _dodgeDirection * (dodge.speed * SpeedMultiplier);
            }
            else
            {
                var wish = alive ? CameraRelative(_moveInput) : Vector3.zero;
                var speed = (_sprint ? sprintSpeed : walkSpeed) * SpeedMultiplier;
                if (now < _slowUntil) speed *= actionMoveFactor;
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, wish * speed, acceleration * dt);

                if (alive && wish.sqrMagnitude > 1e-4f && now >= _slowUntil)
                {
                    var target = Quaternion.LookRotation(wish.normalized);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
                }
            }

            var grounded = _controller.isGrounded;
            if (grounded && _verticalVelocity < 0f) _verticalVelocity = -2f;

            var wantsJump = now - _jumpRequestedAt <= 0.15f;
            if (alive && wantsJump && IsGrounded && !Dodge.IsDodging(now) && _verticalVelocity <= 0f)
            {
                _verticalVelocity = Mathf.Sqrt(2f * -gravity * jumpHeight);
                _jumpRequestedAt = float.NegativeInfinity;
                _lastGroundedAt = float.NegativeInfinity;
                Jumped?.Invoke();
            }

            _verticalVelocity += gravity * dt;
            _knockback = Vector3.MoveTowards(_knockback, Vector3.zero, 18f * dt);

            var motion = (_planarVelocity + _knockback + Vector3.up * _verticalVelocity) * dt;
            if (!_controller.isGrounded) _fallSpeed = Mathf.Max(_fallSpeed, -_verticalVelocity);
            _controller.Move(motion);
            TrackLanding(now);
        }

        private void TrackLanding(float now)
        {
            var groundedRaw = _controller.isGrounded;
            if (_wasGroundedRaw && !groundedRaw)
            {
                _leftGroundAt = now;
                _fallSpeed = 0f;
            }
            else if (!_wasGroundedRaw && groundedRaw)
            {
                if (now - _leftGroundAt >= MinAirTimeForLanding) Landed?.Invoke(_fallSpeed);
                _fallSpeed = 0f;
            }

            _wasGroundedRaw = groundedRaw;
        }

        private void OnValidate()
        {
            if (_dodge != null) _dodge.Settings = dodge;
        }
    }
}
