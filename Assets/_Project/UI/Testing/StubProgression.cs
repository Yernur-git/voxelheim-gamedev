using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>
    /// Test stand-in for Enemy &amp; Progression's <see cref="IProgression"/> (3 races, simple XP curve).
    /// Also an <see cref="ISaveParticipant"/> for the character section, to exercise the save order.
    /// The real stats and balance belong to Enemy &amp; Progression.
    /// </summary>
    public sealed class StubProgression : MonoBehaviour, IProgression, ISaveParticipant
    {
        private static readonly RaceInfo[] RaceList =
        {
            new RaceInfo("race.human", "race.human.name", new CharacterStats(100f, 60f, 10f, 8f, 1.0f, 5f)),
            // Race damage bonuses as in Docs/STORY_AND_CONTENT.md (elf: magic +20 %, physical −20 %; orc: the reverse).
            new RaceInfo("race.elf", "race.elf.name", new CharacterStats(80f, 90f, 7f, 13f, 1.1f, 3f, -0.2f, 0.2f)),
            new RaceInfo("race.orc", "race.orc.name", new CharacterStats(130f, 40f, 14f, 4f, 0.95f, 7f, 0.2f, -0.2f)),
        };

        [SerializeField] private string raceId = "race.human";
        [SerializeField, Min(1)] private int level = 1;
        [SerializeField, Min(0)] private int xp;
        [SerializeField, Min(1)] private int maxLevel = 10;

        private readonly HashSet<string> _grants = new HashSet<string>();

        public IReadOnlyList<RaceInfo> Races => RaceList;
        public ProgressionSnapshot Snapshot => new ProgressionSnapshot(raceId, level, xp, XpToNext(level));
        public CharacterStats CurrentStats => StatsFor(raceId, level);

        public event Action<CharacterStats> StatsChanged;
        public event Action<ProgressionSnapshot> ProgressionChanged;
        public event Action<int> LeveledUp;

        public bool TryStartNewCharacter(string newRaceId)
        {
            if (Array.FindIndex(RaceList, r => r.RaceId == newRaceId) < 0) return false;
            raceId = newRaceId;
            level = 1;
            xp = 0;
            _grants.Clear();
            RaiseAll();
            return true;
        }

        public bool TryGrantXp(int amount, string grantId)
        {
            if (amount <= 0 || string.IsNullOrEmpty(grantId) || !_grants.Add(grantId)) return false;
            xp += amount;
            while (level < maxLevel && xp >= XpToNext(level))
            {
                xp -= XpToNext(level);
                level++;
                LeveledUp?.Invoke(level);
            }

            if (level >= maxLevel) xp = 0;
            RaiseAll();
            return true;
        }

        /// <summary>For screenshots and manual tests.</summary>
        public void DebugSet(string newRaceId, int newLevel, int newXp)
        {
            raceId = newRaceId;
            level = Mathf.Clamp(newLevel, 1, maxLevel);
            xp = Mathf.Max(0, newXp);
            RaiseAll();
        }

        private int XpToNext(int currentLevel) => currentLevel >= maxLevel ? 0 : 100 + (currentLevel - 1) * 50;

        private static CharacterStats StatsFor(string id, int lvl)
        {
            var index = Array.FindIndex(RaceList, r => r.RaceId == id);
            var b = RaceList[index < 0 ? 0 : index].BaseStats;
            var bonus = lvl - 1;
            return new CharacterStats(b.MaxHealth + 10f * bonus, b.MaxMana + 5f * bonus, b.PhysicalPower + bonus,
                b.MagicPower + bonus, b.MoveSpeedMultiplier, b.Defense + 0.5f * bonus, b.PhysicalDamageBonus, b.MagicDamageBonus);
        }

        private void RaiseAll()
        {
            StatsChanged?.Invoke(CurrentStats);
            ProgressionChanged?.Invoke(Snapshot);
        }

        // ---- ISaveParticipant (character section) ----

        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;

        public void ResetForNewGame()
        {
            raceId = RaceList[0].RaceId;
            level = 1;
            xp = 0;
            _grants.Clear();
            RaiseAll();
        }

        public void WriteTo(SaveData data)
        {
            data.character.raceId = raceId;
            data.character.level = level;
            data.character.xp = xp;
        }

        public void ReadFrom(SaveData data)
        {
            raceId = Array.FindIndex(RaceList, r => r.RaceId == data.character.raceId) >= 0 ? data.character.raceId : RaceList[0].RaceId;
            level = Mathf.Clamp(data.character.level, 1, maxLevel);
            xp = Mathf.Max(0, data.character.xp);
            RaiseAll();
        }
    }
}
