using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Test stand-in for Player &amp; Combat: a capsule with a CharacterController moved by Player/Move relative to
    /// the camera. Debug: <b>F8</b> kills the player; after 2 s it emulates the death coordinator by asking
    /// IWorldProgress.TryGetRespawnPoint and calling Respawn. Not the real hero.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class StubPlayerCharacter : MonoBehaviour, IPlayerCharacter
    {
        [SerializeField] private float speed = 5.5f;
        [SerializeField] private float gravity = 25f;
        [SerializeField] private float turnDegreesPerSecond = 720f;
        [SerializeField] private Transform cameraTransform;
        [SerializeField, Tooltip("Optional: emulates the death/retry coordinator in test scenes.")]
        private InterfaceRef<IWorldProgress> worldProgress;
        [SerializeField] private float respawnDelay = 2f;

        private CharacterController _cc;
        private InputAction _move;
        private float _verticalSpeed;
        private VitalsSnapshot _vitals = new VitalsSnapshot(100f, 100f, 100f, 100f);
        private bool _dead;
        private float _respawnAt;

        public Transform Root => transform;
        public VitalsSnapshot Vitals => _vitals;
        public bool IsDead => _dead;

        /// <summary>Tests: how many times <see cref="Teleport"/> actually moved the player.</summary>
        public int TeleportCount { get; private set; }
        public event Action<VitalsSnapshot> VitalsChanged;
        public event Action Died;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _move = InputSystem.actions != null ? InputSystem.actions.FindAction("Player/Move") : null;
            if (_move == null)
            {
                _move = new InputAction("Move", InputActionType.Value);
                _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            }

            if (!_move.enabled) _move.Enable();
        }

        private void Update()
        {
            if (_dead)
            {
                if (Time.time >= _respawnAt && worldProgress.Value != null && worldProgress.Value.TryGetRespawnPoint(out var p, out var r)) Respawn(p, r);
                return;
            }

            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                Die();
                return;
            }

            var input = _move.ReadValue<Vector2>();
            var cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            var fwd = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            var right = cam != null ? Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized : Vector3.right;
            var dir = Vector3.ClampMagnitude(fwd * input.y + right * input.x, 1f);

            _verticalSpeed = _cc.isGrounded ? -2f : _verticalSpeed - gravity * Time.deltaTime;
            _cc.Move((dir * speed + Vector3.up * _verticalSpeed) * Time.deltaTime);
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnDegreesPerSecond * Time.deltaTime);
        }

        public void Die()
        {
            if (_dead) return;
            _dead = true;
            _vitals = new VitalsSnapshot(0f, 100f, _vitals.Mana, 100f);
            VitalsChanged?.Invoke(_vitals);
            _respawnAt = Time.time + respawnDelay;
            Debug.Log("[StubPlayer] died (F8).");
            Died?.Invoke();
        }

        /// <summary>
        /// IPlayerCharacter.Teleport: moves the living player (floor travel, save load) without changing HP/MP and
        /// without raising VitalsChanged; clears the fall speed and syncs physics so the CharacterController does not
        /// snap back. Ignored while dead (only the death coordinator's Respawn revives).
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (_dead)
            {
                Debug.Log("[StubPlayer] teleport ignored: the player is dead.");
                return;
            }

            transform.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();
            _verticalSpeed = 0f;
            TeleportCount++;
        }

        /// <summary>Tests and debug: sets current HP/MP (like taking damage or casting) and raises VitalsChanged.</summary>
        public void DebugSetVitals(float health, float mana)
        {
            if (_dead) return;
            _vitals = new VitalsSnapshot(Mathf.Clamp(health, 0f, _vitals.MaxHealth), _vitals.MaxHealth, Mathf.Clamp(mana, 0f, _vitals.MaxMana), _vitals.MaxMana);
            VitalsChanged?.Invoke(_vitals);
            if (_vitals.Health <= 0f) Die();
        }

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            if (_cc != null) _cc.enabled = true;
            _dead = false;
            _vitals = new VitalsSnapshot(100f, 100f, 100f, 100f);
            VitalsChanged?.Invoke(_vitals);
            Debug.Log($"[StubPlayer] respawned at {position}.");
        }
    }
}
