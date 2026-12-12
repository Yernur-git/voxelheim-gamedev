using System;
using System.Collections.Generic;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>
    /// Plain C# level rules: level cap, XP needed for each level-up and the fixed stat gain per level.
    /// Level L (1-based) needs <c>XpToNext(L)</c> XP inside that level to reach L+1; at the cap it is 0.
    /// Stats at level L = race base + gain * (L - 1). Deterministic, no randomness.
    /// </summary>
    public sealed class LevelCurve
    {
        private readonly int[] _xpToNext;

        public int MaxLevel { get; }
        public StatBlock GainPerLevel { get; }

        /// <param name="xpToNext">XP for 1→2, 2→3, ... (length = max level - 1, every value &gt; 0).</param>
        public LevelCurve(IReadOnlyList<int> xpToNext, StatBlock gainPerLevel)
        {
            if (xpToNext == null || xpToNext.Count == 0) throw new ArgumentException("At least one XP threshold is required.", nameof(xpToNext));
            _xpToNext = new int[xpToNext.Count];
            for (var i = 0; i < xpToNext.Count; i++)
            {
                if (xpToNext[i] <= 0) throw new ArgumentOutOfRangeException(nameof(xpToNext), xpToNext[i], "XP thresholds must be positive.");
                _xpToNext[i] = xpToNext[i];
            }

            MaxLevel = _xpToNext.Length + 1;
            GainPerLevel = gainPerLevel;
        }

        /// <summary>XP needed inside <paramref name="level"/> to reach the next level; 0 at (or above) the cap.</summary>
        public int XpToNext(int level)
        {
            if (level < 1) level = 1;
            return level >= MaxLevel ? 0 : _xpToNext[level - 1];
        }

        /// <summary>Total XP from level 1 / 0 XP to reach <paramref name="level"/>.</summary>
        public int TotalXpForLevel(int level)
        {
            var total = 0;
            for (var l = 1; l < level && l < MaxLevel; l++) total += _xpToNext[l - 1];
            return total;
        }

        public int ClampLevel(int level)
        {
            return level < 1 ? 1 : level > MaxLevel ? MaxLevel : level;
        }

        /// <summary>Race base stats plus the per-level gains (faction modifiers are applied later). Race damage bonuses are kept as they are.</summary>
        public CharacterStats StatsAtLevel(in CharacterStats raceBase, int level)
        {
            var steps = ClampLevel(level) - 1;
            var g = GainPerLevel;
            return new CharacterStats(
                raceBase.MaxHealth + g.maxHealth * steps,
                raceBase.MaxMana + g.maxMana * steps,
                raceBase.PhysicalPower + g.physicalPower * steps,
                raceBase.MagicPower + g.magicPower * steps,
                raceBase.MoveSpeedMultiplier + g.moveSpeedMultiplier * steps,
                raceBase.Defense + g.defense * steps,
                raceBase.PhysicalDamageBonus,   // race bonus: carried unchanged, never scaled by level
                raceBase.MagicDamageBonus);
        }
    }
}
