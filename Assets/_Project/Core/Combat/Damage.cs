using System;
using UnityEngine;

namespace Voxelheim.Core
{
    public enum DamageType
    {
        Physical = 0,
        Magic = 1,
    }

    /// <summary>Who may hurt whom. Hit validation ignores targets on the attacker's own team.</summary>
    public enum CombatTeam
    {
        Neutral = 0,
        Player = 1,
        Enemy = 2,
    }

    /// <summary>
    /// A request to deal damage. Amount is the attacker's outgoing damage, already computed with
    /// <see cref="IDamageFormula.ComputeOutgoing"/>; the receiver applies mitigation with
    /// <see cref="IDamageFormula.Mitigate"/>.
    /// </summary>
    public readonly struct DamageRequest
    {
        public readonly float Amount;
        public readonly DamageType Type;
        public readonly CombatTeam SourceTeam;

        /// <summary>The attacking object, for hit reactions and aggro. May be null (traps, environment).</summary>
        public readonly GameObject Source;

        public DamageRequest(float amount, DamageType type, CombatTeam sourceTeam, GameObject source)
        {
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Damage must be a finite, non-negative number.");
            }

            Amount = amount;
            Type = type;
            SourceTeam = sourceTeam;
            Source = source;
        }
    }

    public readonly struct DamageResult
    {
        /// <summary>Health actually removed after mitigation (0 when ignored).</summary>
        public readonly float Applied;

        /// <summary>True only for the hit that caused the death. Later hits on a dead target return Ignored.</summary>
        public readonly bool Killed;

        public DamageResult(float applied, bool killed)
        {
            Applied = applied;
            Killed = killed;
        }

        public static DamageResult Ignored => default;
    }
}
