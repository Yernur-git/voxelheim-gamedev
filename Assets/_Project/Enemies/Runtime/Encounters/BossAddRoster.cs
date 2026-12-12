using System.Collections.Generic;
using Voxelheim.Core;

namespace Voxelheim.Enemies.Encounters
{
    /// <summary>
    /// Internal to Enemy &amp; Progression: lets a boss bring adds into its fight through the same encounter
    /// bookkeeping (pool, XP once per encounter ID, EnemyDefeated). Implemented by <see cref="EncounterCore"/> and
    /// <see cref="EncounterManager"/>. Not a Core contract: World never sees it.
    /// </summary>
    public interface IEnemySummoner
    {
        /// <summary>
        /// Like <see cref="IEnemyEncounters.TryActivate"/>, but not limited by the global active cap (a boss summons a
        /// small, bounded number of adds). Returns the spawned actor.
        /// </summary>
        bool TrySummon(in EncounterRequest request, out IEncounterActor actor);

        bool IsActive(string encounterId);

        /// <summary>Back to the pool without any reward.</summary>
        void Dismiss(string encounterId);
    }

    /// <summary>
    /// Plain C# list of the adds a boss has summoned in the current life. Add encounter IDs are built from the boss's
    /// ID: boss <c>floor.ruins_3.guardian#12</c> → <c>floor.ruins_3.guardian_add_1#12</c>, <c>_add_2</c>… (unique per run
    /// because the run sequence is). When the boss dies or leaves, <see cref="DismissAll"/> returns the adds that are
    /// still alive to the pool without XP; adds killed before that were rewarded normally, once.
    /// </summary>
    public sealed class BossAddRoster
    {
        public const string AddSuffix = "_add_";

        private readonly List<string> _ids = new List<string>(8);

        /// <summary>Adds summoned in this life (also counts adds that died or failed to spawn).</summary>
        public int SummonedCount { get; private set; }

        public IReadOnlyList<string> Ids => _ids;

        /// <summary>
        /// Encounter ID of add number <paramref name="index"/> (1-based). Falls back to "&lt;bossId&gt;.add_&lt;n&gt;"
        /// (accepted by the encounter manager with a warning) when the boss ID is not in the EncounterIds format.
        /// </summary>
        public static string AddId(string bossEncounterId, int index)
        {
            if (EncounterIds.TryParse(bossEncounterId, out var baseId, out var sequence))
            {
                var addBase = baseId + AddSuffix + index;
                if (StableId.IsValid(addBase)) return EncounterIds.Create(addBase, sequence);
            }

            return (bossEncounterId ?? "boss") + ".add_" + index;
        }

        /// <summary>Reserves the next add ID (rare: only on phase changes).</summary>
        public string Next(string bossEncounterId)
        {
            SummonedCount++;
            var id = AddId(bossEncounterId, SummonedCount);
            _ids.Add(id);
            return id;
        }

        /// <summary>Adds that are still active (alive) right now.</summary>
        public int CountActive(IEnemySummoner summoner)
        {
            if (summoner == null) return 0;
            var n = 0;
            for (var i = 0; i < _ids.Count; i++)
            {
                if (summoner.IsActive(_ids[i])) n++;
            }

            return n;
        }

        /// <summary>Returns every still-active add to the pool without reward and starts a new life.</summary>
        public int DismissAll(IEnemySummoner summoner)
        {
            var dismissed = 0;
            if (summoner != null)
            {
                for (var i = 0; i < _ids.Count; i++)
                {
                    if (!summoner.IsActive(_ids[i])) continue;
                    summoner.Dismiss(_ids[i]);
                    dismissed++;
                }
            }

            Clear();
            return dismissed;
        }

        public void Clear()
        {
            _ids.Clear();
            SummonedCount = 0;
        }
    }
}
