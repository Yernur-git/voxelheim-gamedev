using System;
using Voxelheim.Core;

namespace Voxelheim.Enemies
{
    /// <summary>
    /// Plain C# health rules of an enemy (team Enemy): ignores hits from its own team and after death,
    /// applies <see cref="IDamageFormula.Mitigate"/>, never goes below 0 and reports the kill exactly once.
    /// </summary>
    public sealed class EnemyHealthModel
    {
        private CharacterStats _stats;

        public EnemyHealthModel(in CharacterStats stats)
        {
            Reset(stats);
        }

        public CombatTeam Team => CombatTeam.Enemy;
        public float Health { get; private set; }
        public float MaxHealth => _stats.MaxHealth;
        public bool IsAlive => Health > 0f;
        public CharacterStats Stats => _stats;

        /// <summary>Raised after a hit that removed health but did not kill.</summary>
        public event Action<DamageResult> Damaged;

        /// <summary>Raised once, by the killing hit.</summary>
        public event Action Died;

        public void Reset(in CharacterStats stats)
        {
            _stats = stats;
            Health = stats.MaxHealth > 0f ? stats.MaxHealth : 1f;
        }

        public DamageResult Apply(in DamageRequest request, IDamageFormula formula)
        {
            if (!IsAlive || request.SourceTeam == CombatTeam.Enemy) return DamageResult.Ignored;

            var amount = formula != null ? formula.Mitigate(request.Amount, request.Type, _stats) : request.Amount;
            if (float.IsNaN(amount) || amount <= 0f) return new DamageResult(0f, false);

            var applied = amount < Health ? amount : Health;
            Health -= applied;
            if (Health <= 0f)
            {
                Health = 0f;
                var killed = new DamageResult(applied, true);
                Died?.Invoke();
                return killed;
            }

            var result = new DamageResult(applied, false);
            Damaged?.Invoke(result);
            return result;
        }
    }
}
