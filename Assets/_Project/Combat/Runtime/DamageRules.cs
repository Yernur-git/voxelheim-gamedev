using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>Receiver-side damage rules shared by the player and the training dummies.</summary>
    public static class DamageRules
    {
        /// <summary>Same-team hits are ignored; Neutral sources (traps) may hit Neutral targets.</summary>
        public static bool IsSameTeam(CombatTeam source, CombatTeam target)
        {
            return source == target && target != CombatTeam.Neutral;
        }

        public static bool ShouldIgnore(in DamageRequest request, CombatTeam targetTeam, bool targetAlive)
        {
            return !targetAlive || IsSameTeam(request.SourceTeam, targetTeam);
        }

        /// <summary>Applies mitigation (if a formula is given) and removes health. Returns Ignored for dead or same-team.</summary>
        public static DamageResult Apply(in DamageRequest request, CombatTeam targetTeam, VitalsModel vitals,
            IDamageFormula formula, in CharacterStats defender)
        {
            if (vitals == null || ShouldIgnore(request, targetTeam, vitals.IsAlive)) return DamageResult.Ignored;

            var amount = formula != null ? formula.Mitigate(request.Amount, request.Type, defender) : request.Amount;
            if (float.IsNaN(amount) || amount < 0f) amount = 0f;
            return vitals.TakeDamage(amount);
        }

        /// <summary>Outgoing damage of an attack; without a formula the base damage is used.</summary>
        public static float Outgoing(IDamageFormula formula, in CharacterStats attacker, float baseDamage, DamageType type)
        {
            var amount = formula != null ? formula.ComputeOutgoing(attacker, baseDamage, type) : baseDamage;
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount < 0f) return 0f;
            return amount;
        }
    }
}
