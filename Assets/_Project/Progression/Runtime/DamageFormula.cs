using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>Tunable constants of <see cref="DamageFormula"/>.</summary>
    [Serializable]
    public struct DamageFormulaSettings
    {
        [Tooltip("Outgoing physical damage = base + PhysicalPower × this.")]
        [Min(0f)] public float physicalPowerScaling;

        [Tooltip("Outgoing magic damage = base + MagicPower × this.")]
        [Min(0f)] public float magicPowerScaling;

        [Tooltip("K in defense / (defense + K). Defense equal to K blocks 50% (before the cap).")]
        [Min(0.01f)] public float defenseConstant;

        [Tooltip("Largest fraction of damage that defense can block (0.75 = at least 25% always gets through).")]
        [Range(0f, 0.95f)] public float maxMitigation;

        [Tooltip("Share of defense that counts against magic damage (armour protects less against spells).")]
        [Range(0f, 1f)] public float magicDefenseFactor;

        public static DamageFormulaSettings Default => new DamageFormulaSettings
        {
            physicalPowerScaling = 1f,
            magicPowerScaling = 1f,
            defenseConstant = 50f,
            maxMitigation = 0.75f,
            magicDefenseFactor = 0.5f,
        };
    }

    /// <summary>
    /// The single damage formula of the game (plain C#, used by player and enemy attacks alike).
    /// <para><b>Outgoing</b> (attacker side):
    /// <c>out = max(0, (base + power × scaling) × (1 + raceBonus))</c>, where power is <c>PhysicalPower</c> for physical
    /// and <c>MagicPower</c> for magic attacks (faction "+15% damage" is already inside these powers) and raceBonus is
    /// <see cref="CharacterStats.PhysicalDamageBonus"/> / <see cref="CharacterStats.MagicDamageBonus"/> (elf magic +20 %,
    /// orc physical +20 %; 0 for humans and enemies). The bonus is applied once, only here.</para>
    /// <para><b>Mitigation</b> (defender side):
    /// <c>effDef = max(0, Defense) × (magic ? magicDefenseFactor : 1)</c>;
    /// <c>blocked = min(maxMitigation, effDef / (effDef + K))</c>;
    /// <c>result = max(0, incoming × (1 − blocked))</c>.</para>
    /// <para>Defaults: scaling 1, K = 50, cap 75 %, magic counts half of the defense.
    /// Example: human (Def 10) takes 10 physical → blocked 10/60 = 16.7 % → 8.33.
    /// NaN, infinity and negative inputs give 0 (never negative, never NaN).</para>
    /// </summary>
    public sealed class DamageFormula : IDamageFormula
    {
        private readonly DamageFormulaSettings _settings;

        public DamageFormula() : this(DamageFormulaSettings.Default)
        {
        }

        public DamageFormula(DamageFormulaSettings settings)
        {
            if (!(settings.defenseConstant > 0f)) settings.defenseConstant = DamageFormulaSettings.Default.defenseConstant;
            settings.maxMitigation = Mathf.Clamp(Sanitize(settings.maxMitigation), 0f, 0.95f);
            settings.magicDefenseFactor = Mathf.Clamp01(Sanitize(settings.magicDefenseFactor));
            settings.physicalPowerScaling = Sanitize(settings.physicalPowerScaling);
            settings.magicPowerScaling = Sanitize(settings.magicPowerScaling);
            _settings = settings;
        }

        public DamageFormulaSettings Settings => _settings;

        public float ComputeOutgoing(in CharacterStats attacker, float baseDamage, DamageType type)
        {
            var power = type == DamageType.Magic
                ? Sanitize(attacker.MagicPower) * _settings.magicPowerScaling
                : Sanitize(attacker.PhysicalPower) * _settings.physicalPowerScaling;
            // The race bonus (elf magic +20 %, orc physical +20 %...) is applied here and only here.
            return Sanitize((Sanitize(baseDamage) + power) * attacker.DamageMultiplier(type));
        }

        public float Mitigate(float incomingDamage, DamageType type, in CharacterStats defender)
        {
            var incoming = Sanitize(incomingDamage);
            if (incoming <= 0f) return 0f;
            return Sanitize(incoming * (1f - BlockedFraction(type, defender)));
        }

        /// <summary>Fraction of damage blocked by the defender, in [0, maxMitigation].</summary>
        public float BlockedFraction(DamageType type, in CharacterStats defender)
        {
            var defense = Sanitize(defender.Defense);
            if (type == DamageType.Magic) defense *= _settings.magicDefenseFactor;
            if (defense <= 0f) return 0f;
            var fraction = defense / (defense + _settings.defenseConstant);
            return Mathf.Min(_settings.maxMitigation, fraction);
        }

        /// <summary>Negative, NaN and infinite values become 0.</summary>
        private static float Sanitize(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? 0f : value;
        }
    }
}
