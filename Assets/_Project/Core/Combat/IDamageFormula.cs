namespace Voxelheim.Core
{
    /// <summary>
    /// The single damage/defense formula. Owned and implemented by Enemy &amp; Progression;
    /// used the same way by player and enemy attacks so balance lives in one place (and in data).
    /// </summary>
    public interface IDamageFormula
    {
        /// <summary>Outgoing damage of an attack: attacker stats + base damage of the weapon or spell.</summary>
        float ComputeOutgoing(in CharacterStats attacker, float baseDamage, DamageType type);

        /// <summary>Damage left after the defender's mitigation. Never negative.</summary>
        float Mitigate(float incomingDamage, DamageType type, in CharacterStats defender);
    }
}
