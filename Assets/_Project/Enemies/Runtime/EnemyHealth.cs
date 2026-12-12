using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Enemies
{
    /// <summary>
    /// <see cref="IDamageable"/> of an enemy (team Enemy). Thin wrapper around <see cref="EnemyHealthModel"/>:
    /// mitigation through <see cref="IDamageFormula.Mitigate"/>, death reported once. Hit/Death animations are
    /// played by <see cref="EnemyController"/>, which listens to <see cref="Damaged"/> and <see cref="Died"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyHealth : MonoBehaviour, IDamageable
    {
        private readonly EnemyHealthModel _model = new EnemyHealthModel(new CharacterStats(1f, 0f, 0f, 0f, 1f, 0f));
        private IDamageFormula _formula;

        public CombatTeam Team => CombatTeam.Enemy;
        public bool IsAlive => _model.IsAlive;
        public float Health => _model.Health;
        public float MaxHealth => _model.MaxHealth;

        public event Action<DamageResult> Damaged
        {
            add => _model.Damaged += value;
            remove => _model.Damaged -= value;
        }

        public event Action Died
        {
            add => _model.Died += value;
            remove => _model.Died -= value;
        }

        /// <summary>Full health with the given stats (called on every spawn from the pool).</summary>
        public void ResetHealth(in CharacterStats stats, IDamageFormula formula)
        {
            _formula = formula;
            _model.Reset(stats);
        }

        public DamageResult ApplyDamage(in DamageRequest request)
        {
            if (!isActiveAndEnabled) return DamageResult.Ignored;
            return _model.Apply(request, _formula);
        }
    }
}
