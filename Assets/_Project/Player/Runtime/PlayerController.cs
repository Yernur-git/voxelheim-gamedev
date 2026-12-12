using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Voxelheim.Combat;

namespace Voxelheim.Player
{
    /// <summary>
    /// Reads the project-wide Player actions (same actions for keyboard/mouse, gamepad and the mobile
    /// on-screen controls) and drives the motor, melee, spells and potions. Keeps gameplay logic in the
    /// other components; this class only routes input.
    /// </summary>
    [RequireComponent(typeof(PlayerMotor), typeof(PlayerVitals))]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField, Tooltip("Optional. Empty = the project-wide actions (InputSystem.actions).")]
        private InputActionAsset actionsOverride;
        [SerializeField] private ThirdPersonCamera cameraRig;
        [SerializeField] private CombatTuning tuning;
        [SerializeField, Tooltip("PC: lock the cursor on click so the mouse turns the camera; Pause unlocks it.")]
        private bool lockCursorOnClick = true;

        private PlayerMotor _motor;
        private PlayerVitals _vitals;
        private MeleeAttacker _melee;
        private SpellCaster _caster;
        private PotionUser _potions;
        private CombatSlots _slots;
        private InputAction _move, _jump, _sprint, _slot1, _slot2, _dodge, _healthPotion, _manaPotion, _pause;
        private float _busyUntil;

        public ThirdPersonCamera CameraRig
        {
            get => cameraRig;
            set => cameraRig = value;
        }

        private CombatTuning Tuning => tuning != null ? tuning : (tuning = CombatTuning.CreateDefault());

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _vitals = GetComponent<PlayerVitals>();
            _melee = GetComponent<MeleeAttacker>();
            _caster = GetComponent<SpellCaster>();
            _potions = GetComponent<PotionUser>();
            _slots = GetComponent<CombatSlots>();
        }

        private void OnEnable()
        {
            var asset = actionsOverride != null ? actionsOverride : InputSystem.actions;
            if (asset == null)
            {
                Debug.LogWarning("PlayerController: no input actions (project-wide actions are not set).", this);
                return;
            }

            _move = asset.FindAction(PlayerInputNames.Move, false);
            _jump = asset.FindAction(PlayerInputNames.Jump, false);
            _sprint = asset.FindAction(PlayerInputNames.Sprint, false);
            _slot1 = asset.FindAction(PlayerInputNames.CombatSlot1, false);
            _slot2 = asset.FindAction(PlayerInputNames.CombatSlot2, false);
            _dodge = asset.FindAction(PlayerInputNames.Dodge, false);
            _healthPotion = asset.FindAction(PlayerInputNames.UseHealthPotion, false);
            _manaPotion = asset.FindAction(PlayerInputNames.UseManaPotion, false);
            _pause = asset.FindAction(PlayerInputNames.Pause, false);
            if (actionsOverride != null) actionsOverride.FindActionMap(PlayerInputNames.Map, false)?.Enable();
        }

        private void OnDisable()
        {
            if (_motor != null) _motor.SetMoveInput(Vector2.zero);
            if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
        }

        private void Update()
        {
            UpdateCursor();

            if (!_vitals.IsAlive)
            {
                _motor.SetMoveInput(Vector2.zero);
                _motor.SetSprint(false);
                return;
            }

            _motor.SetMoveInput(_move != null ? _move.ReadValue<Vector2>() : Vector2.zero);
            _motor.SetSprint(_sprint != null && _sprint.IsPressed());
            if (Pressed(_jump)) _motor.RequestJump();

            var now = Time.time;
            var free = now >= _busyUntil && !_motor.IsDodging && (_caster == null || !_caster.IsCasting);

            if (Pressed(_dodge) && now >= _busyUntil) _motor.TryDodge();

            // Two active combat slots: each holds a weapon or a spell and acts at once when pressed.
            // Presses are read every frame (also while busy) so a press during a swing is not queued.
            var slot1 = Pressed(_slot1) | (_slots != null && _slots.ConsumeRequest(0));
            var slot2 = Pressed(_slot2) | (_slots != null && _slots.ConsumeRequest(1));
            if (free && _slots != null && Time.timeScale > 0f && (slot1 || slot2)) UseSlot(slot1 ? 0 : 1);

            if (_potions != null)
            {
                // Same IConsumableUser path as the inventory screen and quick slots.
                if (Pressed(_healthPotion)) _potions.TryUseConsumable(CombatIds.HealthPotion, out _);
                if (Pressed(_manaPotion)) _potions.TryUseConsumable(CombatIds.ManaPotion, out _);
            }
        }

        private void UseSlot(int slot)
        {
            var aim = cameraRig != null ? cameraRig.PlanarForward : transform.forward;
            switch (_slots.TryUse(slot, aim))
            {
                case SlotUseResult.Attacked:
                    Lock(Tuning.AttackLockTime);
                    break;
                case SlotUseResult.CastAimed:
                    _motor.FaceDirection(aim);
                    Lock(Tuning.CastLockTime);
                    break;
                case SlotUseResult.CastSelf:
                    Lock(Tuning.CastLockTime);
                    break;
            }
        }

        private void Lock(float seconds)
        {
            _busyUntil = Time.time + seconds;
            _motor.SlowUntil(_busyUntil);
        }

        private void UpdateCursor()
        {
            if (!lockCursorOnClick || Touchscreen.current != null || Application.isMobilePlatform) return;
            if (Pressed(_pause))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            var mouse = Mouse.current;
            if (Cursor.lockState != CursorLockMode.Locked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                var overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (!overUi)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private static bool Pressed(InputAction action) => action != null && action.WasPressedThisFrame();
    }
}
