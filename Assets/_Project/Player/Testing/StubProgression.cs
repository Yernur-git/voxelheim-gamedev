using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Player.Testing
{
    /// <summary>
    /// TEST STUB of Enemy &amp; Progression's <see cref="IProgression"/> (an <see cref="IPlayerStatsProvider"/>):
    /// GDD race stats, switchable race, no real levelling. Not for release scenes.
    /// </summary>
    public sealed class StubProgression : MonoBehaviour, IProgression
    {
        [SerializeField] private string raceId = "race.human";
        [SerializeField, Min(1)] private int level = 1;

        private static readonly RaceInfo[] RaceTable =
        {
            new RaceInfo("race.human", "race.human.name", new CharacterStats(100f, 100f, 15f, 15f, 1.00f, 10f)),
            new RaceInfo("race.elf", "race.elf.name", new CharacterStats(80f, 150f, 12f, 25f, 1.20f, 5f)),
            new RaceInfo("race.orc", "race.orc.name", new CharacterStats(130f, 60f, 20f, 8f, 0.85f, 15f)),
        };

        private readonly HashSet<string> _grants = new HashSet<string>();
        private int _xp;

        public event Action<CharacterStats> StatsChanged;
        public event Action<ProgressionSnapshot> ProgressionChanged;
        public event Action<int> LeveledUp;

        public IReadOnlyList<RaceInfo> Races => RaceTable;
        public ProgressionSnapshot Snapshot => new ProgressionSnapshot(raceId, level, _xp, 100);
        public CharacterStats CurrentStats => Find(raceId).BaseStats;

        public bool TryStartNewCharacter(string newRaceId)
        {
            if (!IsKnown(newRaceId)) return false;
            raceId = newRaceId;
            level = 1;
            _xp = 0;
            _grants.Clear();
            StatsChanged?.Invoke(CurrentStats);
            ProgressionChanged?.Invoke(Snapshot);
            return true;
        }

        public bool TryGrantXp(int amount, string grantId)
        {
            if (amount <= 0 || string.IsNullOrEmpty(grantId) || !_grants.Add(grantId)) return false;
            _xp += amount;
            while (_xp >= 100)
            {
                _xp -= 100;
                level++;
                LeveledUp?.Invoke(level);
            }

            ProgressionChanged?.Invoke(Snapshot);
            return true;
        }

        private static bool IsKnown(string id)
        {
            foreach (var r in RaceTable)
            {
                if (r.RaceId == id) return true;
            }

            return false;
        }

        private static RaceInfo Find(string id)
        {
            foreach (var r in RaceTable)
            {
                if (r.RaceId == id) return r;
            }

            return RaceTable[0];
        }
    }
}
