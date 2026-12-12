using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Player.Testing
{
    /// <summary>
    /// TEST STUB of Enemy &amp; Progression's <see cref="IDamageFormula"/>: power adds percent damage,
    /// defense mitigates with a capped percentage.
    /// </summary>
    public sealed class StubDamageFormula : MonoBehaviour, IDamageFormula
    {
        [SerializeField, Range(0f, 0.9f)] private float maxMitigation = 0.6f;

        public float ComputeOutgoing(in CharacterStats attacker, float baseDamage, DamageType type)
        {
            var power = type == DamageType.Magic ? attacker.MagicPower : attacker.PhysicalPower;
            return Mathf.Max(0f, baseDamage * (1f + Mathf.Max(0f, power) / 100f));
        }

        public float Mitigate(float incomingDamage, DamageType type, in CharacterStats defender)
        {
            var reduction = Mathf.Min(maxMitigation, Mathf.Max(0f, defender.Defense) / (Mathf.Max(0f, defender.Defense) + 100f));
            return Mathf.Max(0f, incomingDamage * (1f - reduction));
        }
    }
}
