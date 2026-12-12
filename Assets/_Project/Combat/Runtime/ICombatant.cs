using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Whoever owns a <see cref="MeleeAttacker"/>, <see cref="SpellCaster"/> or <see cref="PotionUser"/>
    /// (the player). Internal to Player &amp; Combat, not a Core contract.
    /// </summary>
    public interface ICombatant
    {
        CombatTeam Team { get; }
        CharacterStats Stats { get; }
        bool IsAlive { get; }

        /// <summary>Own colliders are under this transform and are never hit by own attacks.</summary>
        Transform Root { get; }

        /// <summary>Mutable HP/MP of the owner (spend mana, heal).</summary>
        VitalsModel CombatVitals { get; }

        /// <summary>Called after a hit landed; puts the owner in combat (stops mana regen).</summary>
        void NotifyDamageDealt(in DamageResult result);
    }
}
