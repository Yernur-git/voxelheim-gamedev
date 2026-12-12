using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>Feeds the generated animator controller (PlayerHero.controller) from motor, combat and vitals.</summary>
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int MoveAnimSpeedId = Animator.StringToHash("MoveAnimSpeed");
        public static readonly int GroundedId = Animator.StringToHash("Grounded");
        public static readonly int DeadId = Animator.StringToHash("Dead");
        public static readonly int JumpId = Animator.StringToHash("Jump");
        public static readonly int AttackId = Animator.StringToHash("Attack");
        public static readonly int DodgeId = Animator.StringToHash("Dodge");
        public static readonly int CastId = Animator.StringToHash("Cast");
        public static readonly int HitId = Animator.StringToHash("Hit");
        public const string LocomotionState = "Locomotion";

        [SerializeField] private Animator animator;

        private PlayerMotor _motor;
        private PlayerVitals _vitals;
        private MeleeAttacker _melee;
        private SpellCaster _caster;

        public Animator Animator
        {
            get => animator;
            set => animator = value;
        }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            _motor = GetComponent<PlayerMotor>();
            _vitals = GetComponent<PlayerVitals>();
            _melee = GetComponent<MeleeAttacker>();
            _caster = GetComponent<SpellCaster>();
        }

        private void OnEnable()
        {
            if (_motor != null)
            {
                _motor.Jumped += OnJumped;
                _motor.DodgeStarted += OnDodge;
            }

            if (_vitals != null)
            {
                _vitals.Damaged += OnDamaged;
                _vitals.Died += OnDied;
                _vitals.Respawned += OnRespawned;
            }

            if (_melee != null) _melee.SwingStarted += OnSwing;
            if (_caster != null) _caster.CastStarted += OnCast;
        }

        private void OnDisable()
        {
            if (_motor != null)
            {
                _motor.Jumped -= OnJumped;
                _motor.DodgeStarted -= OnDodge;
            }

            if (_vitals != null)
            {
                _vitals.Damaged -= OnDamaged;
                _vitals.Died -= OnDied;
                _vitals.Respawned -= OnRespawned;
            }

            if (_melee != null) _melee.SwingStarted -= OnSwing;
            if (_caster != null) _caster.CastStarted -= OnCast;
        }

        private void Update()
        {
            if (animator == null || _motor == null) return;
            var speed = _motor.NormalizedSpeed;
            animator.SetFloat(SpeedId, Mathf.Clamp01(speed), 0.08f, Time.deltaTime);
            animator.SetFloat(MoveAnimSpeedId, Mathf.Max(1f, speed));
            var grounded = _motor.IsGrounded;
            animator.SetBool(GroundedId, grounded);
            if (grounded) animator.ResetTrigger(JumpId);
        }

        private void OnJumped() => Trigger(JumpId);
        private void OnDodge() => Trigger(DodgeId);
        private void OnSwing(WeaponInfo weapon) => Trigger(AttackId);
        private void OnCast(SpellDefinition spell) => Trigger(CastId);

        private void OnDamaged(DamageRequest request, DamageResult result)
        {
            if (result.Killed || _vitals == null || !_vitals.IsAlive) return;
            Trigger(HitId);
        }

        private void OnDied()
        {
            if (animator != null) animator.SetBool(DeadId, true);
        }

        private void OnRespawned()
        {
            if (animator == null) return;
            animator.SetBool(DeadId, false);
            animator.ResetTrigger(HitId);
            animator.ResetTrigger(AttackId);
            animator.Play(LocomotionState, 0, 0f);
        }

        private void Trigger(int id)
        {
            if (animator != null && animator.isActiveAndEnabled) animator.SetTrigger(id);
        }
    }
}
