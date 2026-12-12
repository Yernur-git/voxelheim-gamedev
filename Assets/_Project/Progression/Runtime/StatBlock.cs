using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>
    /// Serializable twin of <see cref="CharacterStats"/> for data assets (the Core struct is read-only
    /// and therefore not serialized by Unity). Used for race base stats and per-level gains.
    /// </summary>
    [Serializable]
    public struct StatBlock
    {
        [Min(0f)] public float maxHealth;
        [Min(0f)] public float maxMana;
        [Min(0f)] public float physicalPower;
        [Min(0f)] public float magicPower;
        [Tooltip("1.0 = normal speed. For per-level gains this is added (usually 0).")]
        public float moveSpeedMultiplier;
        [Min(0f)] public float defense;

        public StatBlock(float maxHealth, float maxMana, float physicalPower, float magicPower,
            float moveSpeedMultiplier, float defense)
        {
            this.maxHealth = maxHealth;
            this.maxMana = maxMana;
            this.physicalPower = physicalPower;
            this.magicPower = magicPower;
            this.moveSpeedMultiplier = moveSpeedMultiplier;
            this.defense = defense;
        }

        public CharacterStats ToCharacterStats()
        {
            return new CharacterStats(maxHealth, maxMana, physicalPower, magicPower, moveSpeedMultiplier, defense);
        }

        public static StatBlock From(in CharacterStats s)
        {
            return new StatBlock(s.MaxHealth, s.MaxMana, s.PhysicalPower, s.MagicPower, s.MoveSpeedMultiplier, s.Defense);
        }
    }
}
