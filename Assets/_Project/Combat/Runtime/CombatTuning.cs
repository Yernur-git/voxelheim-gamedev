using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Tuning of the player's melee and mana rules. Weapon damage/range/cooldown come from the
    /// equipped item (<see cref="WeaponInfo"/>, owned by UI &amp; Services); this asset only holds how a
    /// swing is resolved. Read-only at runtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Combat/Combat Tuning", fileName = "CombatTuning")]
    public sealed class CombatTuning : ScriptableObject
    {
        [Header("Melee swing")]
        [SerializeField, Range(10f, 180f), Tooltip("Half angle of the hit arc in front of the attacker.")]
        private float arcHalfAngle = 70f;
        [SerializeField, Tooltip("Seconds after the swing starts when hits begin to count.")]
        private float hitWindowStart = 0.15f;
        [SerializeField, Tooltip("Seconds after the swing starts when the hit window closes.")]
        private float hitWindowEnd = 0.36f;
        [SerializeField, Tooltip("Height of the hit sphere centre above the attacker's feet.")]
        private float hitHeight = 0.9f;
        [SerializeField, Tooltip("Lower bound for any weapon cooldown.")]
        private float minAttackInterval = 0.3f;
        [SerializeField, Tooltip("Seconds the attacker cannot start another action after a swing.")]
        private float attackLockTime = 0.42f;
        [SerializeField, Tooltip("Seconds the caster cannot start another action after a cast.")]
        private float castLockTime = 0.45f;

        [Header("Unarmed (no weapon equipped)")]
        [SerializeField] private float unarmedDamage = 6f;
        [SerializeField] private float unarmedRange = 1.4f;
        [SerializeField] private float unarmedCooldown = 0.6f;

        [Header("Mana regeneration")]
        [SerializeField, Tooltip("No damage dealt or taken for this long = out of combat.")]
        private float outOfCombatDelay = 5f;
        [SerializeField] private float manaRegenPerSecond = 6f;

        [Header("Hit reaction")]
        [SerializeField, Tooltip("Knockback speed applied to a hit target (m/s).")]
        private float knockbackSpeed = 4f;

        public float ArcHalfAngle => arcHalfAngle;
        public float HitWindowStart => hitWindowStart;
        public float HitWindowEnd => Mathf.Max(hitWindowStart, hitWindowEnd);
        public float HitHeight => hitHeight;
        public float MinAttackInterval => minAttackInterval;
        public float AttackLockTime => attackLockTime;
        public float CastLockTime => castLockTime;
        public float OutOfCombatDelay => outOfCombatDelay;
        public float ManaRegenPerSecond => manaRegenPerSecond;
        public float KnockbackSpeed => knockbackSpeed;

        public WeaponInfo Unarmed => new WeaponInfo(null, unarmedDamage, DamageType.Physical, unarmedRange, unarmedCooldown);

        /// <summary>Defaults for components that have no tuning asset assigned (tests, quick setups).</summary>
        public static CombatTuning CreateDefault()
        {
            var tuning = CreateInstance<CombatTuning>();
            tuning.name = "CombatTuning (defaults)";
            tuning.hideFlags = HideFlags.DontSave;
            return tuning;
        }
    }
}
