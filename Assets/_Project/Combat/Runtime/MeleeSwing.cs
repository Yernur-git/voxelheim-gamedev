using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// One melee swing: every target can be hit at most once while the swing is active, even if the
    /// hit check runs on several frames.
    /// </summary>
    public sealed class MeleeSwing
    {
        private readonly HashSet<IDamageable> _hit = new HashSet<IDamageable>();

        public bool Active { get; private set; }
        public int HitCount => _hit.Count;

        public void Begin()
        {
            _hit.Clear();
            Active = true;
        }

        public void End()
        {
            Active = false;
            _hit.Clear();
        }

        /// <summary>
        /// Hits the target if the swing is active, the target is a valid enemy and it was not hit by this
        /// swing yet. Returns false (no damage) otherwise.
        /// </summary>
        public bool TryHit(IDamageable target, CombatTeam attackerTeam, in DamageRequest request, out DamageResult result)
        {
            result = DamageResult.Ignored;
            if (!Active || !MeleeRules.CanTarget(target, attackerTeam)) return false;
            if (!_hit.Add(target)) return false;
            result = target.ApplyDamage(request);
            return true;
        }
    }

    public static class MeleeRules
    {
        public static bool CanTarget(IDamageable target, CombatTeam attackerTeam)
        {
            return target != null && target.IsAlive && !DamageRules.IsSameTeam(attackerTeam, target.Team);
        }

        /// <summary>Horizontal range + arc test. Points very close to the attacker always count.</summary>
        public static bool IsInArc(Vector3 origin, Vector3 forward, Vector3 point, float range, float halfAngleDegrees)
        {
            var to = point - origin;
            to.y = 0f;
            var distance = to.magnitude;
            if (distance > range) return false;
            if (distance < 0.35f) return true;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) return true;
            return Vector3.Angle(forward, to) <= halfAngleDegrees;
        }
    }
}
