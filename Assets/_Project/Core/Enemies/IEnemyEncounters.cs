using System;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>World &amp; Quests asks Enemy &amp; Progression to spawn/activate one enemy.</summary>
    public readonly struct EncounterRequest
    {
        /// <summary>
        /// Unique per spawned enemy within a save, built with <see cref="EncounterIds"/>: "spawn.forest_edge#17",
        /// "floor.ruins_1.guard_2#18". Used to count kills and rewards once.
        /// </summary>
        public readonly string EncounterId;

        public readonly string EnemyTypeId;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        public EncounterRequest(string encounterId, string enemyTypeId, Vector3 position, Quaternion rotation)
        {
            EncounterId = encounterId;
            EnemyTypeId = enemyTypeId;
            Position = position;
            Rotation = rotation;
        }
    }

    public readonly struct EnemyDefeatedInfo
    {
        public readonly string EncounterId;
        public readonly string EnemyTypeId;
        public readonly Vector3 Position;

        /// <summary>XP already granted by progression, for display only. Listeners must not grant it again.</summary>
        public readonly int XpGranted;

        public EnemyDefeatedInfo(string encounterId, string enemyTypeId, Vector3 position, int xpGranted)
        {
            EncounterId = encounterId;
            EnemyTypeId = enemyTypeId;
            Position = position;
            XpGranted = xpGranted;
        }
    }

    /// <summary>
    /// Enemy spawning, pooling and death notifications. Implemented by Enemy &amp; Progression.
    /// <para>The implementation also registers as an <see cref="ISaveParticipant"/>
    /// (<see cref="SaveLoadPhase.CharacterAndProgression"/>, writes nothing): on new game and on load it returns every
    /// enemy to the pool and forgets defeated IDs, before World &amp; Quests reads its section and spawns again.</para>
    /// </summary>
    public interface IEnemyEncounters
    {
        /// <summary>Raised once per encounter ID, after XP has been granted.</summary>
        event Action<EnemyDefeatedInfo> EnemyDefeated;

        /// <summary>
        /// False if the enemy type is unknown, the active cap is reached, or the ID is already active or was defeated
        /// in this session (IDs are never reused; see <see cref="EncounterIds"/>).
        /// </summary>
        bool TryActivate(in EncounterRequest request);

        /// <summary>Returns the enemy to the pool without any reward (area unload, floor reset).</summary>
        void Deactivate(string encounterId);

        bool IsActive(string encounterId);
    }
}
