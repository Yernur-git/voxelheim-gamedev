namespace Voxelheim.Core
{
    /// <summary>
    /// Derived combat stats of a character (race + level + faction + equipment as decided by
    /// Enemy &amp; Progression). Enemies use the same struct for their own stats.
    /// </summary>
    public readonly struct CharacterStats
    {
        public readonly float MaxHealth;
        public readonly float MaxMana;
        public readonly float PhysicalPower;
        public readonly float MagicPower;

        /// <summary>1.0 = normal speed.</summary>
        public readonly float MoveSpeedMultiplier;

        public readonly float Defense;

        /// <summary>
        /// Race damage bonus for physical attacks as a fraction: +0.2 = +20 %, -0.2 = -20 %, 0 = none (also for
        /// <c>default</c>). Applied exactly once, by <see cref="IDamageFormula.ComputeOutgoing"/>, on top of the
        /// outgoing damage; level gains and faction modifiers never change it.
        /// </summary>
        public readonly float PhysicalDamageBonus;

        /// <summary>Race damage bonus for magic attacks (same rules as <see cref="PhysicalDamageBonus"/>).</summary>
        public readonly float MagicDamageBonus;

        public CharacterStats(float maxHealth, float maxMana, float physicalPower, float magicPower,
            float moveSpeedMultiplier, float defense)
            : this(maxHealth, maxMana, physicalPower, magicPower, moveSpeedMultiplier, defense, 0f, 0f)
        {
        }

        public CharacterStats(float maxHealth, float maxMana, float physicalPower, float magicPower,
            float moveSpeedMultiplier, float defense, float physicalDamageBonus, float magicDamageBonus)
        {
            MaxHealth = maxHealth;
            MaxMana = maxMana;
            PhysicalPower = physicalPower;
            MagicPower = magicPower;
            MoveSpeedMultiplier = moveSpeedMultiplier;
            Defense = defense;
            PhysicalDamageBonus = physicalDamageBonus;
            MagicDamageBonus = magicDamageBonus;
        }

        /// <summary>
        /// Multiplier of the race bonus for one damage type: 1 + bonus, never below 0
        /// (NaN/infinite bonuses count as no bonus).
        /// </summary>
        public float DamageMultiplier(DamageType type)
        {
            var bonus = type == DamageType.Magic ? MagicDamageBonus : PhysicalDamageBonus;
            if (float.IsNaN(bonus) || float.IsInfinity(bonus)) return 1f;
            var m = 1f + bonus;
            return m < 0f ? 0f : m;
        }

        /// <summary>The same stats with other race damage bonuses (used by the progression stat pipeline).</summary>
        public CharacterStats WithDamageBonuses(float physicalDamageBonus, float magicDamageBonus)
        {
            return new CharacterStats(MaxHealth, MaxMana, PhysicalPower, MagicPower, MoveSpeedMultiplier, Defense,
                physicalDamageBonus, magicDamageBonus);
        }

        public override string ToString()
        {
            var s = $"HP {MaxHealth}, MP {MaxMana}, Phys {PhysicalPower}, Mag {MagicPower}, Speed x{MoveSpeedMultiplier}, Def {Defense}";
            if (PhysicalDamageBonus != 0f || MagicDamageBonus != 0f) s += $", PhysDmg {PhysicalDamageBonus:+0%;-0%}, MagDmg {MagicDamageBonus:+0%;-0%}";
            return s;
        }
    }
}
