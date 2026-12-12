using System;
using System.Collections.Generic;

namespace Voxelheim.Core
{
    /// <summary>Current stats of the player. Player &amp; Combat depends only on this, not on progression internals.</summary>
    public interface IPlayerStatsProvider
    {
        CharacterStats CurrentStats { get; }
        event Action<CharacterStats> StatsChanged;
    }

    /// <summary>A race the player can pick at New Game (for the race selection screen).</summary>
    public readonly struct RaceInfo
    {
        public readonly string RaceId;

        /// <summary>Localization key of the display name.</summary>
        public readonly string NameKey;

        public readonly CharacterStats BaseStats;

        public RaceInfo(string raceId, string nameKey, CharacterStats baseStats)
        {
            RaceId = raceId;
            NameKey = nameKey;
            BaseStats = baseStats;
        }
    }

    public readonly struct ProgressionSnapshot
    {
        public readonly string RaceId;
        public readonly int Level;

        /// <summary>XP collected inside the current level.</summary>
        public readonly int Xp;

        /// <summary>XP needed to reach the next level; 0 at the level cap.</summary>
        public readonly int XpToNextLevel;

        public ProgressionSnapshot(string raceId, int level, int xp, int xpToNextLevel)
        {
            RaceId = raceId;
            Level = level;
            Xp = xp;
            XpToNextLevel = xpToNextLevel;
        }

        public bool IsMaxLevel => XpToNextLevel <= 0;
    }

    /// <summary>
    /// Race, XP and level. Implemented by Enemy &amp; Progression, the only system that grants XP.
    /// Faction stat modifiers are applied here, reading <see cref="IFactionState"/>.
    /// </summary>
    public interface IProgression : IPlayerStatsProvider
    {
        IReadOnlyList<RaceInfo> Races { get; }
        ProgressionSnapshot Snapshot { get; }

        event Action<ProgressionSnapshot> ProgressionChanged;

        /// <summary>Raised with the new level.</summary>
        event Action<int> LeveledUp;

        /// <summary>New game only: sets the race and resets level/XP. False for an unknown race ID.</summary>
        bool TryStartNewCharacter(string raceId);

        /// <summary>
        /// Grants XP once per grantId (encounter ID, quest ID...). A repeated grantId returns false and
        /// grants nothing, so a reward can never be counted twice. Persistent grant IDs
        /// (<see cref="XpGrantIds.IsPersistent"/>) are saved in <see cref="CharacterSaveData.grantedXpIds"/>.
        /// </summary>
        bool TryGrantXp(int amount, string grantId);
    }

    /// <summary>Which XP grant IDs must be saved so a reward stays once-only after loading.</summary>
    public static class XpGrantIds
    {
        /// <summary>
        /// True for one-off rewards (quest IDs, any StableId) that must go to <see cref="CharacterSaveData.grantedXpIds"/>.
        /// False for encounter IDs ("&lt;baseId&gt;#&lt;n&gt;"): they are unique per save by construction
        /// (<see cref="WorldSaveData.nextEncounterSequence"/>), so storing every kill would only grow the file.
        /// False for an empty ID.
        /// </summary>
        public static bool IsPersistent(string grantId)
        {
            return !string.IsNullOrEmpty(grantId) && !EncounterIds.IsEncounterId(grantId);
        }
    }
}
