using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Feeds the extra parameters of the Animation &amp; Combat Polish hero controller and adds the
    /// procedural layer on top of the clips. Works next to the game's PlayerAnimationDriver (which still
    /// sets Speed, Grounded, Dead and the triggers); reads PlayerMotor, MeleeAttacker and SpellCaster
    /// only (no gameplay changes).
    ///
    /// Parameters: MoveSpeed (planar m/s, damped), LocoRate (playback rate that keeps the feet planted
    /// between the authored clip speeds), VerticalSpeed (jump arc pose), AttackClip (combo clip, see
    /// <see cref="AttackClipIndex"/>), Spell (0 fireball, 1 heal).
    /// Combos (final polish): swings that follow each other within <see cref="ComboWindow"/> chain through the
    /// weapon's clips - sword A, B, C (C = the finisher), axe A, B, staff cast A (bolt), B (wave) - then start over.
    /// Only the clip changes; when and how hard a swing hits stays MeleeAttacker's.
    /// Procedural: the model pivot leans with acceleration, banks into turns and follows the root's yaw
    /// with a short lag (turns read as turns, not snaps); the cape swings on two damped springs.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class HeroAnimationPolish : MonoBehaviour
    {
        public static readonly int MoveSpeedId = Animator.StringToHash("MoveSpeed");
        public static readonly int LocoRateId = Animator.StringToHash("LocoRate");
        public static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
        public static readonly int AttackClipId = Animator.StringToHash("AttackClip");
        public static readonly int SpellId = Animator.StringToHash("Spell");

        [SerializeField] private Animator animator;
        [SerializeField, Tooltip("Parent of the model: leans, banks and lags in yaw (its origin is at the feet).")]
        private Transform pivot;
        [SerializeField] private Transform cape;
        [SerializeField] private Transform capeHem;

        [Header("Clip speeds (m/s) the locomotion blend tree thresholds use")]
        [SerializeField] private float walkClipSpeed = 1.25f;
        [SerializeField] private float sprintClipSpeed = 7f;

        [Header("Lean and bank")]
        [SerializeField, Tooltip("Degrees of forward lean per m/s² of forward acceleration.")] private float leanPerAccel = 0.55f;
        [SerializeField] private float maxLean = 9f;
        [SerializeField, Tooltip("Degrees of bank per (deg/s x m/s) of turning.")] private float bankFactor = 0.0042f;
        [SerializeField] private float maxBank = 13f;
        [SerializeField, Tooltip("Seconds for the model to catch up with the root's yaw.")] private float yawLag = 0.055f;

        [Header("Cape")]
        [SerializeField] private float capeStiffness = 150f;
        [SerializeField] private float capeDamping = 13f;

        private PlayerMotor _motor;
        private MeleeAttacker _melee;
        private SpellCaster _caster;
        /// <summary>Clips per weapon family: sword 3 (A, B, finisher C), axe 2, staff 2.</summary>
        public static readonly int[] ComboLength = { 3, 2, 2 };
        private static readonly int[] ComboFirstClip = { 0, 3, 5 };

        /// <summary>Seconds after a swing within which the next swing continues the combo.</summary>
        public const float ComboWindow = 1.15f;

        private int _comboKind = -1;
        private int _comboStep;
        private float _lastSwingAt = float.NegativeInfinity;
        private Vector3 _lastVelocity;
        private float _lastYaw;
        private float _visualYawOffset;
        private float _lean;
        private float _bank;
        private Vector2 _cape1, _cape1Vel, _cape2, _cape2Vel;
        private Vector3 _lastCapePos;
        private bool _hasLast;

        public Transform Pivot => pivot;

        /// <summary>Step of the last swing in its combo (0 = first).</summary>
        public int ComboStep => _comboStep;

        /// <summary>The last swing was a heavy one: the sword finisher (step C) or any axe swing.</summary>
        public bool LastSwingHeavy => IsHeavy(_comboKind, _comboStep);

        public static bool IsHeavy(int kind, int step) => kind == 1 || (kind == 0 && step == ComboLength[0] - 1);

        /// <summary>AttackClip value: sword 0-2, axe 3-4, staff 5-6.</summary>
        public static int AttackClipIndex(int kind, int step)
        {
            kind = Mathf.Clamp(kind, 0, 2);
            return ComboFirstClip[kind] + Mathf.Abs(step) % ComboLength[kind];
        }

        /// <summary>Next combo step given the previous swing (pure; tests).</summary>
        public static int NextComboStep(int previousKind, int previousStep, float secondsSincePrevious, int kind)
        {
            if (kind != previousKind || secondsSincePrevious > ComboWindow) return 0;
            return (previousStep + 1) % ComboLength[Mathf.Clamp(kind, 0, 2)];
        }

        public void Configure(Animator anim, Transform modelPivot, Transform capeTop, Transform capeBottom)
        {
            animator = anim;
            pivot = modelPivot;
            cape = capeTop;
            capeHem = capeBottom;
        }

        private System.Action<WeaponInfo> _onSwing;
        private System.Action<SpellDefinition> _onCast;
        private System.Action _onDodge;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _melee = GetComponent<MeleeAttacker>();
            _caster = GetComponent<SpellCaster>();
            _onSwing = OnSwing;
            _onCast = OnCast;
            _onDodge = SnapYaw;
        }

        private void OnEnable()
        {
            if (_melee != null) _melee.SwingStarted += _onSwing;
            if (_caster != null) _caster.CastStarted += _onCast;
            if (_motor != null) _motor.DodgeStarted += _onDodge;
            _hasLast = false;
        }

        private void OnDisable()
        {
            if (_melee != null) _melee.SwingStarted -= _onSwing;
            if (_caster != null) _caster.CastStarted -= _onCast;
            if (_motor != null) _motor.DodgeStarted -= _onDodge;
        }

        /// <summary>
        /// Attack clip family of a weapon: axe 1, staff 2, otherwise sword 0. Variants (item.hunter_axe, item.rune_staff,
        /// item.knight_sword) use their base weapon's clips: the id ends with the family name.
        /// </summary>
        public static int WeaponKind(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return 0;
            if (itemId == CombatIds.Axe || itemId.EndsWith("_axe", System.StringComparison.Ordinal)) return 1;
            if (itemId == CombatIds.Staff || itemId.EndsWith("_staff", System.StringComparison.Ordinal)) return 2;
            return 0;
        }

        private void OnSwing(WeaponInfo weapon)
        {
            if (animator == null) return;
            var kind = WeaponKind(weapon.ItemId);
            var now = Time.time;
            _comboStep = NextComboStep(_comboKind, _comboStep, now - _lastSwingAt, kind);
            _comboKind = kind;
            _lastSwingAt = now;
            animator.SetInteger(AttackClipId, AttackClipIndex(kind, _comboStep));
        }

        private void OnCast(SpellDefinition spell)
        {
            if (animator != null) animator.SetInteger(SpellId, spell != null && spell.Kind == SpellKind.SelfHeal ? 1 : 0);
        }

        private void SnapYaw() => _visualYawOffset = 0f;

        private void Update()
        {
            if (animator == null || _motor == null) return;
            var dt = Time.deltaTime;
            var v = _motor.PlanarVelocity.magnitude;
            animator.SetFloat(MoveSpeedId, v, 0.05f, dt);
            float rate;
            if (v < 0.05f) rate = 1f;
            else if (v < walkClipSpeed) rate = Mathf.Clamp(v / walkClipSpeed, 0.6f, 1f);
            else if (v > sprintClipSpeed) rate = v / sprintClipSpeed;
            else rate = 1f;
            animator.SetFloat(LocoRateId, rate);
            animator.SetFloat(VerticalSpeedId, _motor.IsGrounded ? 0f : _motor.VerticalVelocity, 0.04f, dt);
        }

        private void LateUpdate()
        {
            var dt = Time.deltaTime;
            if (dt <= 0f || pivot == null || _motor == null) return;
            var yaw = transform.eulerAngles.y;
            var vel = _motor.PlanarVelocity;
            if (!_hasLast)
            {
                _lastYaw = yaw;
                _lastVelocity = vel;
                _lastCapePos = cape != null ? cape.position : transform.position;
                _hasLast = true;
            }

            // yaw lag: the model trails a snapping root by a few hundredths of a second
            var dYaw = Mathf.DeltaAngle(_lastYaw, yaw);
            _visualYawOffset = Mathf.Clamp(_visualYawOffset - dYaw, -70f, 70f);
            _visualYawOffset *= Mathf.Exp(-dt / Mathf.Max(0.005f, yawLag));
            var yawRate = dYaw / dt;

            // lean with forward acceleration, bank into turns (only while really moving on the ground)
            var accel = (vel - _lastVelocity) / dt;
            var fwdAccel = Vector3.Dot(accel, transform.forward);
            var speed = vel.magnitude;
            var grounded = _motor.IsGrounded && !_motor.IsDodging;
            var leanTarget = grounded ? Mathf.Clamp(fwdAccel * leanPerAccel, -maxLean, maxLean) : 0f;
            var bankTarget = grounded ? Mathf.Clamp(-yawRate * speed * bankFactor, -maxBank, maxBank) : 0f;
            _lean = Mathf.Lerp(_lean, leanTarget, 1f - Mathf.Exp(-dt / 0.09f));
            _bank = Mathf.Lerp(_bank, bankTarget, 1f - Mathf.Exp(-dt / 0.08f));
            pivot.localRotation = Quaternion.Euler(0f, _visualYawOffset, 0f) * Quaternion.Euler(_lean, 0f, _bank);

            UpdateCape(dt, vel);
            _lastYaw = yaw;
            _lastVelocity = vel;
        }

        private void UpdateCape(float dt, Vector3 planar)
        {
            if (cape == null) return;
            var pos = cape.position;
            var worldVel = (pos - _lastCapePos) / dt;
            _lastCapePos = pos;
            if (worldVel.sqrMagnitude > 400f) worldVel = planar; // teleports
            var local = transform.InverseTransformDirection(worldVel);
            // x: swing back (deg), y: swing sideways (deg)
            var target = new Vector2(Mathf.Clamp(local.z * 9f - local.y * 5f + 4f, -4f, 75f), Mathf.Clamp(-local.x * 7f, -35f, 35f));
            Spring(ref _cape1, ref _cape1Vel, target, capeStiffness, capeDamping, dt);
            Spring(ref _cape2, ref _cape2Vel, _cape1 * 0.55f + new Vector2(local.z * 2f, 0f), capeStiffness * 0.7f, capeDamping * 0.8f, dt);
            var right = transform.right;
            var fwd = transform.forward;
            cape.rotation = Quaternion.AngleAxis(_cape1.x, right) * Quaternion.AngleAxis(_cape1.y, fwd) * cape.rotation;
            if (capeHem != null) capeHem.rotation = Quaternion.AngleAxis(_cape2.x, right) * Quaternion.AngleAxis(_cape2.y, fwd) * capeHem.rotation;
        }

        private static void Spring(ref Vector2 x, ref Vector2 v, Vector2 target, float k, float c, float dt)
        {
            dt = Mathf.Min(dt, 0.05f);
            var a = (target - x) * k - v * c;
            v += a * dt;
            x += v * dt;
        }
    }
}
