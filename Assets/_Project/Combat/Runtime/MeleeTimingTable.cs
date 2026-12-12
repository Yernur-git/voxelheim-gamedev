using System;
using UnityEngine;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Optional per-weapon hit windows for <see cref="MeleeAttacker"/>: each weapon's animation reaches
    /// the target at a different moment (a sword whips in fast, an axe needs a long wind-up), so damage
    /// is applied when the weapon actually connects. Weapons missing from the table (and attackers with no
    /// table) use the hit window of <see cref="CombatTuning"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Combat/Melee Timing Table", fileName = "MeleeTimingTable")]
    public sealed class MeleeTimingTable : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("Weapon item id (CombatIds.Sword ...).")] public string weaponId;
            [Tooltip("Seconds after the swing starts when hits begin to count (the impact frame of the animation).")]
            public float hitWindowStart;
            [Tooltip("Seconds after the swing starts when the hit window closes.")]
            public float hitWindowEnd;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public int Count => entries?.Length ?? 0;

        public bool TryGet(string weaponId, out float start, out float end)
        {
            start = end = 0f;
            if (string.IsNullOrEmpty(weaponId) || entries == null) return false;
            foreach (var e in entries)
            {
                if (e.weaponId != weaponId) continue;
                start = Mathf.Max(0f, e.hitWindowStart);
                end = Mathf.Max(start, e.hitWindowEnd);
                return true;
            }

            return false;
        }

        /// <summary>For editor builders and tests.</summary>
        public void SetEntries(params Entry[] values) => entries = values ?? Array.Empty<Entry>();
    }
}
