using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>
    /// Anything that can take damage: the player (Player &amp; Combat) and enemies (Enemy &amp; Progression).
    /// Implementations apply <see cref="IDamageFormula.Mitigate"/>, never go below zero health, and
    /// report death exactly once (through their owner's death event).
    /// <para>Placement rule: the component sits on the character's root object (for the player, the
    /// object of <see cref="IPlayerCharacter.Root"/>); hit colliders are that object or its children.
    /// Attackers find it with <see cref="Damageables.Find"/>, never with a cross-system type.</para>
    /// </summary>
    public interface IDamageable
    {
        CombatTeam Team { get; }
        bool IsAlive { get; }

        /// <summary>Returns <see cref="DamageResult.Ignored"/> when dead or when the source is on the same team.</summary>
        DamageResult ApplyDamage(in DamageRequest request);
    }

    /// <summary>The one agreed way to get the <see cref="IDamageable"/> behind a collider or a root transform.</summary>
    public static class Damageables
    {
        /// <summary>
        /// The <see cref="IDamageable"/> on <paramref name="hit"/> or its nearest parent (hit colliders are
        /// children of the character root), or null. Works for a collider, a transform or any component.
        /// </summary>
        public static IDamageable Find(Component hit)
        {
            return hit == null ? null : hit.GetComponentInParent<IDamageable>();
        }

        /// <summary>
        /// Same as <see cref="Find"/>, but returns null for a dead target or one on <paramref name="attackerTeam"/>,
        /// so attackers can skip invalid targets before building a <see cref="DamageRequest"/>.
        /// </summary>
        public static IDamageable FindHostile(Component hit, CombatTeam attackerTeam)
        {
            var target = Find(hit);
            if (target == null || !target.IsAlive) return null;
            if (attackerTeam != CombatTeam.Neutral && target.Team == attackerTeam) return null;
            return target;
        }
    }
}
