using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    public enum SpellKind
    {
        /// <summary>Pooled projectile that damages the first enemy it hits (Fireball).</summary>
        Projectile = 0,

        /// <summary>Restores the caster's health, capped at max (Healing).</summary>
        SelfHeal = 1,
    }

    /// <summary>Spell tuning data (mana cost, cooldown, power). Read-only at runtime.</summary>
    [CreateAssetMenu(menuName = "Voxelheim/Combat/Spell", fileName = "Spell")]
    public sealed class SpellDefinition : GameDefinition
    {
        public const string Category = StableId.Spell;

        [SerializeField] private string nameKey = "spell.fireball.name";
        [SerializeField, Tooltip("Icon of the combat slot and the inventory spell list.")]
        private Sprite icon;
        [SerializeField] private SpellKind kind = SpellKind.Projectile;
        [SerializeField, Min(0f)] private float manaCost = 20f;
        [SerializeField, Min(0f)] private float cooldown = 1.2f;
        [SerializeField, Min(0f), Tooltip("Base damage (projectile) or base heal amount (self heal).")]
        private float power = 30f;
        [SerializeField, Min(0f), Tooltip("Self heal only: extra heal per point of MagicPower.")]
        private float magicPowerScaling = 0.5f;
        [SerializeField] private DamageType damageType = DamageType.Magic;
        [SerializeField, Min(0f), Tooltip("Delay between the cast start and the release (projectile spawn / heal).")]
        private float releaseDelay = 0.25f;

        [Header("Projectile")]
        [SerializeField, Min(0.1f)] private float projectileSpeed = 16f;
        [SerializeField, Min(0.1f)] private float projectileLifetime = 2f;
        [SerializeField, Min(0.05f)] private float projectileRadius = 0.3f;

        public override string IdCategory => StableId.Spell;
        public string NameKey => nameKey;
        public Sprite Icon => icon;
        public SpellKind Kind => kind;
        public float ManaCost => manaCost;
        public float Cooldown => cooldown;
        public float Power => power;
        public float MagicPowerScaling => magicPowerScaling;
        public DamageType DamageType => damageType;
        public float ReleaseDelay => releaseDelay;
        public float ProjectileSpeed => projectileSpeed;
        public float ProjectileLifetime => projectileLifetime;
        public float ProjectileRadius => projectileRadius;
    }

    public enum CastResult
    {
        Success = 0,
        InvalidSpell,
        Dead,
        Busy,
        OnCooldown,
        NotEnoughMana,
    }

    /// <summary>Pure cast rules: alive, cooldown ready, enough mana; spends mana and starts the cooldown.</summary>
    public static class SpellRules
    {
        public static CastResult Check(float manaCost, VitalsModel vitals, Cooldown cooldown, float now)
        {
            if (vitals == null || cooldown == null) return CastResult.InvalidSpell;
            if (!vitals.IsAlive) return CastResult.Dead;
            if (!cooldown.IsReady(now)) return CastResult.OnCooldown;
            if (!vitals.CanSpendMana(manaCost)) return CastResult.NotEnoughMana;
            return CastResult.Success;
        }

        /// <summary>On success the mana is spent and the cooldown started; otherwise nothing changes.</summary>
        public static CastResult TryBegin(float manaCost, float cooldownSeconds, VitalsModel vitals, Cooldown cooldown, float now)
        {
            var check = Check(manaCost, vitals, cooldown, now);
            if (check != CastResult.Success) return check;
            vitals.TrySpendMana(manaCost);
            cooldown.TryUse(now, cooldownSeconds);
            return CastResult.Success;
        }

        public static float HealAmount(float power, float magicPowerScaling, in CharacterStats caster)
        {
            return Mathf.Max(0f, power + Mathf.Max(0f, caster.MagicPower) * magicPowerScaling);
        }
    }
}
