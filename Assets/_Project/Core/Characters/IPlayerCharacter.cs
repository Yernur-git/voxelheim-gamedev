using System;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>Read-only view of the player's current HP/MP for HUD, AI and coordinators.</summary>
    public readonly struct VitalsSnapshot
    {
        public readonly float Health;
        public readonly float MaxHealth;
        public readonly float Mana;
        public readonly float MaxMana;

        public VitalsSnapshot(float health, float maxHealth, float mana, float maxMana)
        {
            Health = health;
            MaxHealth = maxHealth;
            Mana = mana;
            MaxMana = maxMana;
        }

        public bool IsAlive => Health > 0f;
        public float HealthFraction => MaxHealth > 0f ? Health / MaxHealth : 0f;
        public float ManaFraction => MaxMana > 0f ? Mana / MaxMana : 0f;
    }

    /// <summary>
    /// The player character. Implemented by Player &amp; Combat, which is the only system that changes
    /// current HP/MP. When max HP/MP change, current values are clamped, never refilled.
    /// </summary>
    public interface IPlayerCharacter
    {
        /// <summary>Root transform: camera target, enemy target, minimap marker.</summary>
        Transform Root { get; }

        VitalsSnapshot Vitals { get; }
        event Action<VitalsSnapshot> VitalsChanged;

        /// <summary>Raised exactly once per life. Death handling (penalty, screen, save) is done by the death coordinator.</summary>
        event Action Died;

        /// <summary>Called only by the death/retry coordinator: revive with full HP/MP at the given pose.</summary>
        void Respawn(Vector3 position, Quaternion rotation);

        /// <summary>
        /// Moves the living player to a pose (floor travel, save load) without changing HP/MP or raising
        /// <see cref="VitalsChanged"/>. The implementation clears movement velocity and syncs its
        /// CharacterController/physics, so the player cannot snap back. Ignored while dead: use <see cref="Respawn"/>.
        /// </summary>
        void Teleport(Vector3 position, Quaternion rotation);
    }
}
