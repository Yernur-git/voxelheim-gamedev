using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Plain C# health/mana pools with the shared rules: max changes clamp current values and never
    /// refill them, heals and mana are capped at max, death is reported exactly once per life.
    /// </summary>
    public sealed class VitalsModel
    {
        public float Health { get; private set; }
        public float MaxHealth { get; private set; }
        public float Mana { get; private set; }
        public float MaxMana { get; private set; }
        public bool IsAlive => !_dead;

        /// <summary>Any value changed.</summary>
        public event Action Changed;

        /// <summary>Raised once, on the hit that brings health to zero.</summary>
        public event Action Died;

        private bool _dead;

        public VitalsModel(float maxHealth, float maxMana)
        {
            MaxHealth = SanitizeMax(maxHealth, 1f);
            MaxMana = SanitizeMax(maxMana, 0f);
            Health = MaxHealth;
            Mana = MaxMana;
        }

        public VitalsSnapshot Snapshot => new VitalsSnapshot(Health, MaxHealth, Mana, MaxMana);

        /// <summary>New maximums (stats changed). Current values are clamped, never refilled.</summary>
        public void SetMaximums(float maxHealth, float maxMana)
        {
            MaxHealth = SanitizeMax(maxHealth, 1f);
            MaxMana = SanitizeMax(maxMana, 0f);
            Health = Mathf.Min(Health, MaxHealth);
            Mana = Mathf.Min(Mana, MaxMana);
            Changed?.Invoke();
        }

        /// <summary>Removes health (already mitigated). Dead targets ignore damage.</summary>
        public DamageResult TakeDamage(float amount)
        {
            if (_dead) return DamageResult.Ignored;
            if (float.IsNaN(amount) || amount <= 0f) return new DamageResult(0f, false);

            var applied = Mathf.Min(Health, amount);
            Health -= applied;
            if (Health <= 0f)
            {
                Health = 0f;
                _dead = true;
                Changed?.Invoke();
                Died?.Invoke();
                return new DamageResult(applied, true);
            }

            Changed?.Invoke();
            return new DamageResult(applied, false);
        }

        /// <summary>Returns the health actually restored (capped at max; 0 when dead).</summary>
        public float Heal(float amount)
        {
            if (_dead || float.IsNaN(amount) || amount <= 0f) return 0f;
            var gained = Mathf.Min(amount, MaxHealth - Health);
            if (gained <= 0f) return 0f;
            Health += gained;
            Changed?.Invoke();
            return gained;
        }

        /// <summary>Returns the mana actually restored (capped at max; 0 when dead).</summary>
        public float RestoreMana(float amount)
        {
            if (_dead || float.IsNaN(amount) || amount <= 0f) return 0f;
            var gained = Mathf.Min(amount, MaxMana - Mana);
            if (gained <= 0f) return 0f;
            Mana += gained;
            Changed?.Invoke();
            return gained;
        }

        public bool CanSpendMana(float cost) => !_dead && cost >= 0f && Mana >= cost;

        public bool TrySpendMana(float cost)
        {
            if (!CanSpendMana(cost)) return false;
            Mana -= cost;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Back to life with full health and mana (respawn, new game).</summary>
        public void Revive()
        {
            _dead = false;
            Health = MaxHealth;
            Mana = MaxMana;
            Changed?.Invoke();
        }

        /// <summary>
        /// Loads saved values, clamped to the current maximums. A saved health of zero or less (saved
        /// while dead) or an invalid number gives a safe start with full health and mana.
        /// </summary>
        public void Restore(float health, float mana)
        {
            if (!(health > 0f) || float.IsInfinity(health))
            {
                Revive();
                return;
            }

            _dead = false;
            Health = Mathf.Min(health, MaxHealth);
            Mana = float.IsNaN(mana) || float.IsInfinity(mana) ? MaxMana : Mathf.Clamp(mana, 0f, MaxMana);
            Changed?.Invoke();
        }

        private static float SanitizeMax(float value, float min)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return min;
            return Mathf.Max(min, value);
        }
    }
}
