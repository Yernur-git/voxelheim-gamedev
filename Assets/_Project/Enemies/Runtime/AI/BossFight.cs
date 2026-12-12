using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Enemies.AI
{
    /// <summary>
    /// One later phase of a boss fight (phase 2, 3…), entered once when health drops to
    /// <see cref="HealthFraction"/> of the maximum or below. Multipliers replace the previous phase's values.
    /// </summary>
    [Serializable]
    public struct BossPhase
    {
        [SerializeField, Range(0f, 1f), Tooltip("Entered at or below this fraction of max health.")]
        private float healthFraction;
        [SerializeField, Min(0), Tooltip("Adds summoned once when this phase starts.")]
        private int summonCount;
        [SerializeField, Tooltip("The telegraphed slam (or leap slam) is used from this phase on.")]
        private bool slamEnabled;
        [SerializeField, Tooltip("Visible enrage (tint change, pulse).")]
        private bool enraged;
        [SerializeField, Min(0.1f)] private float attackSpeedMultiplier;
        [SerializeField, Min(0.1f)] private float moveSpeedMultiplier;
        [SerializeField, Min(0f)] private float damageMultiplier;

        public BossPhase(float healthFraction, int summonCount = 0, bool slamEnabled = false, bool enraged = false,
            float attackSpeedMultiplier = 1f, float moveSpeedMultiplier = 1f, float damageMultiplier = 1f)
        {
            this.healthFraction = healthFraction;
            this.summonCount = summonCount;
            this.slamEnabled = slamEnabled;
            this.enraged = enraged;
            this.attackSpeedMultiplier = attackSpeedMultiplier;
            this.moveSpeedMultiplier = moveSpeedMultiplier;
            this.damageMultiplier = damageMultiplier;
        }

        public float HealthFraction => healthFraction;
        public int SummonCount => summonCount < 0 ? 0 : summonCount;
        public bool SlamEnabled => slamEnabled;
        public bool Enraged => enraged;
        public float AttackSpeedMultiplier => attackSpeedMultiplier > 0.1f ? attackSpeedMultiplier : 1f;
        public float MoveSpeedMultiplier => moveSpeedMultiplier > 0.1f ? moveSpeedMultiplier : 1f;
        public float DamageMultiplier => damageMultiplier > 0f ? damageMultiplier : 1f;
    }

    /// <summary>
    /// Plain C# phase logic of a boss or mini-boss (no Unity scene calls, fully unit-tested):
    /// <list type="bullet">
    /// <item>Phase starts at 1; each <see cref="BossPhase"/> threshold fires exactly once, in order (a big hit that
    /// crosses two thresholds enters both). The phase never goes backwards, healing does not undo it.</item>
    /// <item>Summons are queued on phase entry and taken by the driver with <see cref="TakePendingSummons"/>;
    /// after <see cref="Kill"/> nothing is summoned and the queue is dropped.</item>
    /// <item><see cref="Enraged"/> is raised once per life.</item>
    /// <item>The slam is ready right away when a slam phase starts, then every <see cref="SlamCooldown"/> seconds.</item>
    /// </list>
    /// </summary>
    public sealed class BossFight
    {
        private readonly BossPhase[] _phases;
        private float _nextSlamTime;
        private int _pendingSummons;

        /// <param name="phases">Phases 2, 3… in order (thresholds descending).</param>
        public BossFight(IReadOnlyList<BossPhase> phases, float slamCooldown)
        {
            if (phases == null) throw new ArgumentNullException(nameof(phases));
            _phases = new BossPhase[phases.Count];
            for (var i = 0; i < _phases.Length; i++)
            {
                if (i > 0 && phases[i].HealthFraction > phases[i - 1].HealthFraction)
                {
                    throw new ArgumentException("Boss phase thresholds must be in descending order.", nameof(phases));
                }

                _phases[i] = phases[i];
            }

            SlamCooldown = Math.Max(0.5f, slamCooldown);
            Reset();
        }

        /// <summary>1-based current phase.</summary>
        public int Phase { get; private set; }

        public int PhaseCount => _phases.Length + 1;
        public bool IsDead { get; private set; }
        public bool IsEnraged { get; private set; }
        public float SlamCooldown { get; }

        /// <summary>True from the first phase that enables the slam on.</summary>
        public bool SlamEnabled { get; private set; }

        public float AttackSpeedMultiplier => Phase > 1 ? _phases[Phase - 2].AttackSpeedMultiplier : 1f;
        public float MoveSpeedMultiplier => Phase > 1 ? _phases[Phase - 2].MoveSpeedMultiplier : 1f;
        public float DamageMultiplier => Phase > 1 ? _phases[Phase - 2].DamageMultiplier : 1f;

        /// <summary>Adds waiting to be summoned (0 after death).</summary>
        public int PendingSummons => IsDead ? 0 : _pendingSummons;

        /// <summary>Raised with the new phase number (2, 3…), once per phase.</summary>
        public event Action<int> PhaseEntered;

        /// <summary>Raised once when the first enraged phase starts.</summary>
        public event Action Enraged;

        /// <summary>New life (spawn / reuse from the pool).</summary>
        public void Reset()
        {
            Phase = 1;
            IsDead = false;
            IsEnraged = false;
            SlamEnabled = false;
            _pendingSummons = 0;
            _nextSlamTime = float.NegativeInfinity;
        }

        /// <summary>Call after every hit that did not kill. Ignored after death and for invalid values.</summary>
        public void OnHealthChanged(float health, float maxHealth)
        {
            if (IsDead || !(maxHealth > 0f) || float.IsNaN(health)) return;
            var fraction = health / maxHealth;
            while (Phase - 1 < _phases.Length && fraction <= _phases[Phase - 1].HealthFraction)
            {
                var spec = _phases[Phase - 1];
                Phase++;
                _pendingSummons += spec.SummonCount;
                if (spec.SlamEnabled && !SlamEnabled)
                {
                    SlamEnabled = true;
                    _nextSlamTime = float.NegativeInfinity; // first slam right away
                }

                PhaseEntered?.Invoke(Phase);
                if (spec.Enraged && !IsEnraged)
                {
                    IsEnraged = true;
                    Enraged?.Invoke();
                }
            }
        }

        /// <summary>Death: no more phases, slams or summons.</summary>
        public void Kill()
        {
            IsDead = true;
            _pendingSummons = 0;
        }

        /// <summary>Returns and clears the queued summons (0 when dead).</summary>
        public int TakePendingSummons()
        {
            if (IsDead)
            {
                _pendingSummons = 0;
                return 0;
            }

            var n = _pendingSummons;
            _pendingSummons = 0;
            return n;
        }

        /// <summary>
        /// True (and the cooldown starts) when a slam may begin now: alive, slam phase reached, cooldown over and the
        /// target within <paramref name="maxDistance"/>.
        /// </summary>
        public bool TryStartSlam(float now, float targetDistance, float maxDistance)
        {
            if (IsDead || !SlamEnabled || now < _nextSlamTime || !(targetDistance <= maxDistance)) return false;
            _nextSlamTime = now + SlamCooldown;
            return true;
        }
    }
}
