using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Test stand-in for Enemy &amp; Progression: XP once per grantId (SHARED_CONTRACTS rule 3), with a call log.
    /// As a save participant (first phase) it writes the persistent grant IDs (<see cref="XpGrantIds.IsPersistent"/>:
    /// quest IDs, not encounter IDs) to <see cref="CharacterSaveData.grantedXpIds"/> and restores them on load, so a
    /// quest reward stays once-only after loading.
    /// </summary>
    public sealed class StubProgression : MonoBehaviour, IProgression, ISaveParticipant
    {
        private static readonly CharacterStats HumanStats = new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f);

        private readonly HashSet<string> _granted = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<RaceInfo> _races = new List<RaceInfo>
        {
            new RaceInfo("race.human", "race.human.name", HumanStats),
            new RaceInfo("race.elf", "race.elf.name", new CharacterStats(80f, 150f, 12f, 25f, 1.2f, 5f)),
            new RaceInfo("race.orc", "race.orc.name", new CharacterStats(130f, 60f, 20f, 8f, 0.85f, 15f)),
        };

        private string _race = "race.human";
        private int _level = 1;
        private int _xp;

        /// <summary>Every TryGrantXp call as "grantId:amount -> granted/refused".</summary>
        public readonly List<string> CallLog = new List<string>();

        public int TotalXpGranted { get; private set; }
        public bool HasGranted(string grantId) => grantId != null && _granted.Contains(grantId);
        public IReadOnlyList<RaceInfo> Races => _races;
        public ProgressionSnapshot Snapshot => new ProgressionSnapshot(_race, _level, _xp, _level >= 10 ? 0 : 100);
        public CharacterStats CurrentStats => HumanStats;

        public event Action<CharacterStats> StatsChanged;
        public event Action<ProgressionSnapshot> ProgressionChanged;
        public event Action<int> LeveledUp;

        public bool TryStartNewCharacter(string raceId)
        {
            if (_races.FindIndex(r => r.RaceId == raceId) < 0) return false;
            _race = raceId;
            _level = 1;
            _xp = 0;
            _granted.Clear();
            ProgressionChanged?.Invoke(Snapshot);
            StatsChanged?.Invoke(CurrentStats);
            return true;
        }

        public bool TryGrantXp(int amount, string grantId)
        {
            var ok = amount > 0 && !string.IsNullOrEmpty(grantId) && _granted.Add(grantId);
            CallLog.Add($"{grantId}:{amount} -> {(ok ? "granted" : "refused")}");
            if (!ok) return false;
            TotalXpGranted += amount;
            _xp += amount;
            while (_level < 10 && _xp >= 100)
            {
                _xp -= 100;
                _level++;
                LeveledUp?.Invoke(_level);
            }

            ProgressionChanged?.Invoke(Snapshot);
            return true;
        }

        // ------------------------------------------------------------------ ISaveParticipant
        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;

        public void ResetForNewGame()
        {
            _race = "race.human";
            _level = 1;
            _xp = 0;
            _granted.Clear();
            ProgressionChanged?.Invoke(Snapshot);
        }

        public void WriteTo(SaveData data)
        {
            var c = data.character ??= new CharacterSaveData();
            c.raceId = _race;
            c.level = _level;
            c.xp = _xp;
            c.grantedXpIds ??= new List<string>();
            c.grantedXpIds.Clear();
            foreach (var id in _granted)
            {
                if (XpGrantIds.IsPersistent(id)) c.grantedXpIds.Add(id);
            }

            c.grantedXpIds.Sort(StringComparer.Ordinal);
        }

        public void ReadFrom(SaveData data)
        {
            var c = data?.character;
            if (c == null)
            {
                ResetForNewGame();
                return;
            }

            _race = _races.FindIndex(r => r.RaceId == c.raceId) >= 0 ? c.raceId : "race.human";
            _level = Mathf.Clamp(c.level, 1, 10);
            _xp = Mathf.Max(0, c.xp);
            _granted.Clear();
            if (c.grantedXpIds != null)
            {
                foreach (var id in c.grantedXpIds)
                {
                    if (XpGrantIds.IsPersistent(id)) _granted.Add(id);
                }
            }

            ProgressionChanged?.Invoke(Snapshot);
        }
    }
}
