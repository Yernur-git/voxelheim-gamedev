using System;
using System.Collections.Generic;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>Stat multipliers granted by one faction (1.0 = no change).</summary>
    [Serializable]
    public struct FactionModifier
    {
        public string factionId;
        public float defenseMultiplier;

        /// <summary>"+X% damage" is applied to physical and magic power, so every attack formula benefits.</summary>
        public float damageMultiplier;

        public FactionModifier(string factionId, float defenseMultiplier, float damageMultiplier)
        {
            this.factionId = factionId;
            this.defenseMultiplier = defenseMultiplier;
            this.damageMultiplier = damageMultiplier;
        }
    }

    /// <summary>
    /// Plain C# lookup of faction modifiers. Unknown or null faction (not chosen yet) changes nothing.
    /// Iron Order: defense × 1.15. Wildborn: physical and magic power × 1.15.
    /// </summary>
    public sealed class FactionModifiers
    {
        public const string IronOrder = "faction.iron_order";
        public const string Wildborn = "faction.wildborn";

        private readonly Dictionary<string, FactionModifier> _byId = new Dictionary<string, FactionModifier>(StringComparer.Ordinal);

        public FactionModifiers(IEnumerable<FactionModifier> modifiers)
        {
            if (modifiers == null) return;
            foreach (var m in modifiers)
            {
                if (string.IsNullOrEmpty(m.factionId)) continue;
                _byId[m.factionId] = m;
            }
        }

        /// <summary>The GDD defaults (used when no data asset is assigned, and by tests).</summary>
        public static FactionModifiers CreateDefault()
        {
            return new FactionModifiers(DefaultEntries());
        }

        public static FactionModifier[] DefaultEntries()
        {
            return new[]
            {
                new FactionModifier(IronOrder, 1.15f, 1f),
                new FactionModifier(Wildborn, 1f, 1.15f),
            };
        }

        public bool TryGet(string factionId, out FactionModifier modifier)
        {
            if (string.IsNullOrEmpty(factionId))
            {
                modifier = default;
                return false;
            }

            return _byId.TryGetValue(factionId, out modifier);
        }

        public CharacterStats Apply(in CharacterStats stats, string factionId)
        {
            if (!TryGet(factionId, out var m)) return stats;
            var def = m.defenseMultiplier > 0f ? m.defenseMultiplier : 1f;
            var dmg = m.damageMultiplier > 0f ? m.damageMultiplier : 1f;
            return new CharacterStats(
                stats.MaxHealth,
                stats.MaxMana,
                stats.PhysicalPower * dmg,
                stats.MagicPower * dmg,
                stats.MoveSpeedMultiplier,
                stats.Defense * def,
                stats.PhysicalDamageBonus,   // the race bonus is not multiplied by the faction (no double counting)
                stats.MagicDamageBonus);
        }
    }
}
