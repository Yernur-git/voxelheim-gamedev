using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat.Testing
{
    /// <summary>
    /// Test target for the player's attacks: team Enemy, flashes and wobbles away from the hit, tips over
    /// when "killed" and resets itself (after death, and after a while without hits).
    /// </summary>
    public sealed class TrainingDummy : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1f)] private float maxHealth = 120f;
        [SerializeField] private float defense;
        [SerializeField] private CombatTeam team = CombatTeam.Enemy;
        [SerializeField] private InterfaceRef<IDamageFormula> damageFormula;
        [SerializeField, Tooltip("Seconds lying down before standing up again with full health.")]
        private float resetAfterDeath = 2.5f;
        [SerializeField, Tooltip("Seconds without hits before health refills.")]
        private float resetWhenIdle = 6f;
        [SerializeField, Tooltip("Pivot that wobbles and tips over (the visible dummy).")]
        private Transform visual;
        [SerializeField, Tooltip("Health bar fill; its local X scale follows the health fraction.")]
        private Transform healthFill;
        [SerializeField] private float wobbleDegrees = 18f;

        private VitalsModel _vitals;
        private IDamageFormula _formula;
        private HitFlash _flash;
        private float _lastHitTime = float.NegativeInfinity;
        private float _diedAt;
        private float _wobble;
        private Vector3 _wobbleAxis = Vector3.right;
        private Quaternion _visualRest = Quaternion.identity;

        public event Action<DamageRequest, DamageResult> Damaged;

        public CombatTeam Team => team;
        public bool IsAlive => Vitals.IsAlive;
        public float Health => Vitals.Health;
        public float MaxHealth => Vitals.MaxHealth;
        public int HitCount { get; private set; }
        public float TotalDamageTaken { get; private set; }

        private VitalsModel Vitals => _vitals ??= new VitalsModel(maxHealth, 0f);

        public void SetFormula(IDamageFormula formula) => _formula = formula;

        private void Awake()
        {
            _formula ??= damageFormula.Value;
            _flash = GetComponent<HitFlash>();
            if (visual != null) _visualRest = visual.localRotation;
        }

        public DamageResult ApplyDamage(in DamageRequest request)
        {
            _formula ??= damageFormula.Value;
            var stats = new CharacterStats(maxHealth, 0f, 0f, 0f, 1f, defense);
            var result = DamageRules.Apply(request, team, Vitals, _formula, stats);
            if (DamageRules.ShouldIgnore(request, team, true) || (result.Applied <= 0f && !result.Killed)) return result;

            HitCount++;
            TotalDamageTaken += result.Applied;
            _lastHitTime = Time.time;
            if (result.Killed) _diedAt = Time.time;

            if (_flash != null) _flash.Flash();
            var away = request.Source != null ? transform.position - request.Source.transform.position : -transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-4f) _wobbleAxis = Vector3.Cross(Vector3.up, away.normalized);
            _wobble = 1f;

            Damaged?.Invoke(request, result);
            return result;
        }

        /// <summary>Full health, standing.</summary>
        public void ResetDummy()
        {
            Vitals.Revive();
            _wobble = 0f;
            if (visual != null) visual.localRotation = _visualRest;
            UpdateHealthBar();
        }

        private void Update()
        {
            var now = Time.time;
            if (!Vitals.IsAlive)
            {
                if (now - _diedAt >= resetAfterDeath) ResetDummy();
            }
            else if (Vitals.Health < Vitals.MaxHealth && now - _lastHitTime >= resetWhenIdle)
            {
                Vitals.Revive();
            }

            if (visual != null)
            {
                var axisLocal = transform.InverseTransformDirection(_wobbleAxis);
                Quaternion pose;
                if (!Vitals.IsAlive)
                {
                    var t = Mathf.Clamp01((now - _diedAt) / 0.35f);
                    pose = Quaternion.AngleAxis(80f * t, axisLocal);
                }
                else
                {
                    _wobble = Mathf.MoveTowards(_wobble, 0f, Time.deltaTime * 3f);
                    var angle = wobbleDegrees * _wobble * Mathf.Cos((1f - _wobble) * 14f);
                    pose = Quaternion.AngleAxis(angle, axisLocal);
                }

                visual.localRotation = pose * _visualRest;
            }

            UpdateHealthBar();
        }

        private void UpdateHealthBar()
        {
            if (healthFill == null) return;
            var s = healthFill.localScale;
            s.x = Mathf.Max(0.0001f, Vitals.Health / Vitals.MaxHealth);
            healthFill.localScale = s;
        }
    }
}
