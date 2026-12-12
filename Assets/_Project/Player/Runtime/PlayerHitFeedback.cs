using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>Flash + small knockback when the player is hit.</summary>
    public sealed class PlayerHitFeedback : MonoBehaviour
    {
        [SerializeField] private CombatTuning tuning;

        private PlayerVitals _vitals;
        private PlayerMotor _motor;
        private HitFlash _flash;

        private void Awake()
        {
            _vitals = GetComponent<PlayerVitals>();
            _motor = GetComponent<PlayerMotor>();
            _flash = GetComponent<HitFlash>();
        }

        private void OnEnable()
        {
            if (_vitals != null) _vitals.Damaged += OnDamaged;
        }

        private void OnDisable()
        {
            if (_vitals != null) _vitals.Damaged -= OnDamaged;
        }

        private void OnDamaged(DamageRequest request, DamageResult result)
        {
            if (_flash != null) _flash.Flash();
            if (_motor == null || request.Source == null) return;
            var away = transform.position - request.Source.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) return;
            var speed = tuning != null ? tuning.KnockbackSpeed : 4f;
            _motor.AddKnockback(away.normalized * speed);
        }
    }
}
