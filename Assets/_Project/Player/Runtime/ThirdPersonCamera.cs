using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Free third-person orbit camera (no Cinemachine). Look comes from the Player/Look action (mouse delta
    /// or gamepad stick) and from the mobile <see cref="TouchLookArea"/>. A sphere cast keeps the camera in
    /// front of walls. Characters (colliders on a Rigidbody: enemies, bosses, projectiles) never pull the camera in,
    /// so a pack or a large boss behind the hero does not press the camera into the hero's head; when one stands in the
    /// line of sight the camera rises over it instead, and a wall right behind the hero (a boss fight at a closed gate)
    /// lifts the camera over the hero's shoulder instead of pressing it into the head (see <see cref="Lift"/>).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 pivotOffset = new Vector3(0f, 1.45f, 0f);
        [SerializeField] private float distance = 4.6f;
        [SerializeField] private float minDistance = 0.8f;
        [SerializeField] private float collisionRadius = 0.25f;
        [SerializeField] private float minPitch = -30f;
        [SerializeField] private float maxPitch = 70f;
        [SerializeField] private float startPitch = 16f;
        [SerializeField, Tooltip("Degrees per mouse pixel.")] private float mouseSensitivity = 0.12f;
        [SerializeField, Tooltip("Degrees per second at full stick.")] private float gamepadSensitivity = 160f;
        [SerializeField, Tooltip("Degrees per pixel of a 1080p-high screen.")] private float touchSensitivity = 0.2f;
        [SerializeField] private TouchLookArea touchLookArea;
        [SerializeField, Tooltip("Mouse look only while the cursor is locked (PC).")] private bool mouseLookNeedsLockedCursor = true;

        [Header("Obstacles (optional smoothing)")]
        [SerializeField, Tooltip("Off: the camera snaps in front of an obstacle and backs out at a constant speed. " +
                                 "On: it slides in quickly but smoothly, eases back out after a short delay and ignores thin " +
                                 "poles (tree trunks), which an occlusion fader handles instead.")]
        private bool smoothObstacles;
        [SerializeField, Tooltip("Seconds to close most of the gap when an obstacle comes between camera and hero.")]
        private float pullInTime = 0.1f;
        [SerializeField, Tooltip("Seconds to ease back out once the way is clear.")]
        private float pushOutTime = 0.45f;
        [SerializeField, Tooltip("Pause before easing back out (no pumping past a row of obstacles).")]
        private float pushOutDelay = 0.6f;
        [SerializeField, Tooltip("Capsule colliders thinner than this radius (m) do not pull the camera in.")]
        private float thinObstacleRadius = 0.5f;
        [SerializeField, Tooltip("Radius of a wider look-ahead probe: obstacles it touches start the slide in early, " +
                                 "before the camera itself would touch them.")]
        private float anticipationRadius = 1.3f;
        [SerializeField, Tooltip("Top speed (m/s) of easing back out.")]
        private float pushOutSpeed = 2f;
        [SerializeField, Tooltip("How far (m) the sliding camera may trail behind an obstacle that cut in suddenly. " +
                                 "Back faces are culled, so for a few frames the view looks through the obstacle " +
                                 "instead of snapping.")]
        private float maxObstacleLag = 5f;

        [Header("Characters")]
        [SerializeField, Tooltip("Extra pitch (degrees) while a character stands between camera and hero: the camera " +
                                 "looks over a large boss instead of sliding into the hero.")]
        private float maxCharacterLift = 22f;
        [SerializeField, Tooltip("Degrees per second the camera rises over / settles back (characters and walls).")]
        private float characterLiftSpeed = 45f;

        [Header("Walls close behind the hero")]
        [SerializeField, Tooltip("Extra pitch (degrees) when a wall right behind the hero leaves almost no room: the camera " +
                                 "rises and looks down over the hero's shoulder instead of pressing into the head.")]
        private float maxWallLift = 35f;
        [SerializeField, Tooltip("Free distance (m) below which the wall lift starts; full lift at the minimum distance.")]
        private float wallLiftStartDistance = 2.5f;

        private readonly RaycastHit[] _hits = new RaycastHit[12];
        private float _lift;
        private InputAction _look;
        private float _yaw;
        private float _pitch;
        private float _currentDistance;
        private float _clearSince;
        private float _clock; // unscaled seconds as the camera has counted them (see FrameDeltaTime)
        private float _lastAllowed, _lastWanted;
        private bool _initialized;
        private float _sensitivity = ControlSettings.DefaultCameraSensitivity;

        public Transform Target
        {
            get => target;
            set
            {
                target = value;
                if (isActiveAndEnabled) SubscribeToTarget();
            }
        }

        public TouchLookArea TouchLookArea
        {
            get => touchLookArea;
            set => touchLookArea = value;
        }

        public float Yaw => _yaw;

        /// <summary>Current camera distance from the pivot (after obstacle handling).</summary>
        public float CurrentDistance => _currentDistance;

        /// <summary>
        /// Extra pitch (degrees) applied right now: over a character in the line of sight, or up and over the shoulder
        /// when a wall close behind the hero leaves no room.
        /// </summary>
        public float Lift => _lift;

        /// <summary>Last obstacle limits (narrow probe, wide probe) for tests and debugging.</summary>
        public Vector2 LastObstacleProbe => new Vector2(_lastAllowed, _lastWanted);

        /// <summary>World point the camera orbits (the target plus the pivot offset).</summary>
        public Vector3 Pivot => target != null ? target.position + pivotOffset : transform.position;

        /// <summary>Horizontal camera forward (aiming spells).</summary>
        public Vector3 PlanarForward => Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;

        /// <summary>
        /// Unscaled frame time for camera motion: keeps running while the game is paused (timeScale 0) and follows
        /// the fixed step when Unity runs at a fixed capture frame rate (Time.captureFramerate: tests, video capture),
        /// where Time.unscaledDeltaTime would still be wall-clock time and the camera would lag behind the game.
        /// </summary>
        public static float FrameDeltaTime => Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;

        /// <summary>Look speed multiplier in effect (<see cref="ControlSettings.CameraSensitivity"/>).</summary>
        public float Sensitivity => _sensitivity;

        private void OnEnable()
        {
            ControlSettings.Changed += OnControlSettingsChanged;
            OnControlSettingsChanged();
            var actions = InputSystem.actions;
            _look = actions != null ? actions.FindAction(PlayerInputNames.Look, false) : null;
            SubscribeToTarget();
            if (!_initialized) SnapBehindTarget();
        }

        private void OnDisable()
        {
            ControlSettings.Changed -= OnControlSettingsChanged;
            UnsubscribeFromTarget();
        }

        private void OnControlSettingsChanged() => _sensitivity = ControlSettings.CameraSensitivity;

        private PlayerVitals _subscribedVitals;

        // A teleport (floor travel, respawn, save load) puts the camera behind the player again; otherwise
        // the orbit keeps the old yaw and can end up facing the player.
        private void SubscribeToTarget()
        {
            var vitals = target != null ? target.GetComponentInParent<PlayerVitals>() : null;
            if (vitals == _subscribedVitals) return;
            UnsubscribeFromTarget();
            _subscribedVitals = vitals;
            if (_subscribedVitals != null) _subscribedVitals.Teleported += SnapBehindTarget;
        }

        private void UnsubscribeFromTarget()
        {
            if (_subscribedVitals != null) _subscribedVitals.Teleported -= SnapBehindTarget;
            _subscribedVitals = null;
        }

        /// <summary>Puts the camera behind the target immediately (start, respawn, edit-mode previews).</summary>
        public void SnapBehindTarget()
        {
            if (target == null) return;
            _yaw = target.eulerAngles.y;
            _pitch = startPitch;
            _lift = 0f;
            _currentDistance = distance;
            _initialized = true;
            UpdateTransform(0f, true);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            var dt = FrameDeltaTime;
            _clock += dt;
            ReadLook(dt);
            UpdateTransform(dt, false);
        }

        private void ReadLook(float dt)
        {
            var delta = Vector2.zero;
            if (_look != null)
            {
                var value = _look.ReadValue<Vector2>();
                var control = _look.activeControl;
                if (control != null && value.sqrMagnitude > 0f)
                {
                    if (control.device is Pointer)
                    {
                        if (!mouseLookNeedsLockedCursor || Cursor.lockState == CursorLockMode.Locked)
                            delta += value * mouseSensitivity;
                    }
                    else
                    {
                        delta += value * (gamepadSensitivity * dt);
                    }
                }
            }

            if (touchLookArea != null)
            {
                var scale = Screen.height > 0 ? 1080f / Screen.height : 1f;
                delta += touchLookArea.ConsumeDelta() * (touchSensitivity * scale);
            }

            delta *= _sensitivity; // the player's camera sensitivity (settings), for mouse, stick and touch alike
            _yaw += delta.x;
            _pitch = Mathf.Clamp(_pitch - delta.y, minPitch, maxPitch);
        }

        private void UpdateTransform(float dt, bool snap)
        {
            var pivot = target.position + pivotOffset;

            // A character in the unlifted line of sight, or a wall close behind the hero, raises the camera. Both are
            // measured along the unlifted line, so the lift does not pump once the camera already looks over them.
            var unlifted = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.back;
            var liftGoal = CharacterBlocks(pivot, unlifted) ? maxCharacterLift : 0f;
            if (maxWallLift > 0f && wallLiftStartDistance > minDistance)
            {
                var room = Probe(pivot, unlifted, collisionRadius);
                liftGoal = Mathf.Max(liftGoal, maxWallLift * Mathf.Clamp01((wallLiftStartDistance - room) / (wallLiftStartDistance - minDistance)));
            }

            _lift = snap ? liftGoal : Mathf.MoveTowards(_lift, liftGoal, characterLiftSpeed * dt);
            var rotation = Quaternion.Euler(Mathf.Min(maxPitch, _pitch + _lift), _yaw, 0f);
            var back = rotation * Vector3.back;

            var allowed = Probe(pivot, back, collisionRadius);
            var wanted = smoothObstacles && anticipationRadius > collisionRadius
                ? Mathf.Min(allowed, Mathf.Max(minDistance, Probe(pivot, back, anticipationRadius)))
                : allowed;
            _lastAllowed = allowed;
            _lastWanted = wanted;
            if (!smoothObstacles)
            {
                _currentDistance = snap || allowed < _currentDistance
                    ? allowed
                    : Mathf.MoveTowards(_currentDistance, allowed, 5f * dt);
            }
            else if (snap)
            {
                _currentDistance = allowed;
                _clearSince = _clock;
            }
            else if ((dt = Mathf.Min(dt, 1f / 30f)) <= 0f)
            {
                // hitch guard above: after a long frame the camera eases on instead of jumping the whole way
            }
            else if (wanted < _currentDistance - 0.01f)
            {
                // the wide probe sees the obstacle coming: exponential slide in; the narrow probe bounds how far
                // the camera may trail behind an obstacle that cut in suddenly
                _currentDistance = Mathf.Lerp(_currentDistance, wanted, 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, pullInTime)));
                _currentDistance = Mathf.Min(_currentDistance, allowed + Mathf.Max(collisionRadius * 0.8f, maxObstacleLag));
                _clearSince = _clock;
            }
            else if (_clock - _clearSince >= pushOutDelay)
            {
                var eased = Mathf.Lerp(_currentDistance, wanted, 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, pushOutTime)));
                _currentDistance = Mathf.Min(eased, _currentDistance + pushOutSpeed * dt);
            }

            transform.SetPositionAndRotation(pivot + back * _currentDistance, rotation);
        }

        /// <summary>Free distance along `back` for a sphere of `radius` (thin poles skipped when smoothing).</summary>
        private float Probe(Vector3 pivot, Vector3 back, float radius)
        {
            var allowed = distance;
            var count = Physics.SphereCastNonAlloc(pivot, radius, back, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null || col.transform.IsChildOf(target)) continue;
                if (_hits[i].distance <= 0f) continue; // started inside a collider
                if (IsCharacter(col)) continue; // enemies and bosses never pull the camera in
                if (smoothObstacles && col is CapsuleCollider capsule && capsule.radius < thinObstacleRadius) continue;
                allowed = Mathf.Min(allowed, _hits[i].distance);
            }

            return Mathf.Max(minDistance, allowed);
        }

        // Characters and projectiles move on a (kinematic) Rigidbody; the level geometry is static.
        private bool IsCharacter(Collider col) =>
            col.attachedRigidbody != null && !col.attachedRigidbody.transform.IsChildOf(target);

        private bool CharacterBlocks(Vector3 pivot, Vector3 back)
        {
            if (maxCharacterLift <= 0f) return false;
            var count = Physics.SphereCastNonAlloc(pivot, collisionRadius, back, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null || col.transform.IsChildOf(target) || _hits[i].distance <= 0f) continue;
                if (IsCharacter(col)) return true;
            }

            return false;
        }
    }
}
