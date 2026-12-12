using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>
    /// Plain C# core of progression: race, level, XP, idempotent XP grants, faction modifiers, derived
    /// stats and the character save section. <see cref="ProgressionService"/> is the thin MonoBehaviour
    /// adapter that wires it into a scene.
    /// <para>Rules: XP is granted at most once per grant ID; one grant can give several levels; the level
    /// cap discards extra XP; stats = faction(race base + gain × (level − 1)); <see cref="StatsChanged"/> is
    /// raised only when the stats really change (level-up, race, faction, load).</para>
    /// </summary>
    public sealed class ProgressionState : IProgression, ISaveParticipant
    {
        public const string DefaultRaceId = "race.human";

        private readonly List<RaceInfo> _races;
        private readonly Dictionary<string, RaceInfo> _raceById = new Dictionary<string, RaceInfo>(StringComparer.Ordinal);
        private readonly LevelCurve _curve;
        private readonly FactionModifiers _factions;
        private readonly string _defaultRaceId;
        private readonly HashSet<string> _grantedIds = new HashSet<string>(StringComparer.Ordinal);

        private string _raceId;
        private int _level = 1;
        private int _xp;
        private string _factionId;
        private CharacterStats _stats;
        private IFactionState _factionSource;

        public ProgressionState(IReadOnlyList<RaceInfo> races, LevelCurve curve, FactionModifiers factions, string defaultRaceId = DefaultRaceId)
        {
            if (races == null || races.Count == 0) throw new ArgumentException("At least one race is required.", nameof(races));
            _curve = curve ?? throw new ArgumentNullException(nameof(curve));
            _factions = factions ?? FactionModifiers.CreateDefault();

            _races = new List<RaceInfo>(races.Count);
            foreach (var race in races)
            {
                if (string.IsNullOrEmpty(race.RaceId) || _raceById.ContainsKey(race.RaceId)) continue;
                _raceById.Add(race.RaceId, race);
                _races.Add(race);
            }

            if (_races.Count == 0) throw new ArgumentException("No race has a valid, unique ID.", nameof(races));
            _defaultRaceId = defaultRaceId != null && _raceById.ContainsKey(defaultRaceId) ? defaultRaceId : _races[0].RaceId;
            _raceId = _defaultRaceId;
            Recompute(false);
        }

        // ------------------------------------------------------------------ IPlayerStatsProvider / IProgression

        public CharacterStats CurrentStats => _stats;
        public event Action<CharacterStats> StatsChanged;

        public IReadOnlyList<RaceInfo> Races => _races;
        public ProgressionSnapshot Snapshot => new ProgressionSnapshot(_raceId, _level, _xp, _curve.XpToNext(_level));

        public event Action<ProgressionSnapshot> ProgressionChanged;
        public event Action<int> LeveledUp;

        public string RaceId => _raceId;
        public int Level => _level;
        public int MaxLevel => _curve.MaxLevel;
        public string FactionId => _factionId;
        public LevelCurve Curve => _curve;

        public bool TryStartNewCharacter(string raceId)
        {
            if (string.IsNullOrEmpty(raceId) || !_raceById.ContainsKey(raceId)) return false;
            _raceId = raceId;
            _level = 1;
            _xp = 0;
            _grantedIds.Clear();
            Recompute(true);
            ProgressionChanged?.Invoke(Snapshot);
            return true;
        }

        /// <summary>
        /// Adds XP once per <paramref name="grantId"/>. Returns false (and changes nothing) for a repeated or
        /// empty grant ID or a non-positive amount. At the level cap the grant is accepted (true, ID recorded)
        /// but the XP is discarded. Several level-ups in one grant raise <see cref="LeveledUp"/> once per level.
        /// </summary>
        public bool TryGrantXp(int amount, string grantId)
        {
            if (amount <= 0 || string.IsNullOrEmpty(grantId)) return false;
            if (!_grantedIds.Add(grantId)) return false;
            if (_level >= _curve.MaxLevel) return true;

            var startLevel = _level;
            // long: a huge grant can never overflow.
            long xp = (long)_xp + amount;
            while (_level < _curve.MaxLevel && xp >= _curve.XpToNext(_level))
            {
                xp -= _curve.XpToNext(_level);
                _level++;
            }

            _xp = _level >= _curve.MaxLevel ? 0 : (int)xp;

            if (_level != startLevel)
            {
                Recompute(true);
                for (var l = startLevel + 1; l <= _level; l++) LeveledUp?.Invoke(l);
            }

            ProgressionChanged?.Invoke(Snapshot);
            return true;
        }

        public bool HasGranted(string grantId)
        {
            return !string.IsNullOrEmpty(grantId) && _grantedIds.Contains(grantId);
        }

        // ------------------------------------------------------------------ factions

        /// <summary>Applies the stat modifiers of a faction (null = no faction yet).</summary>
        public void SetFaction(string factionId)
        {
            if (string.Equals(_factionId, factionId, StringComparison.Ordinal)) return;
            _factionId = factionId;
            Recompute(true);
        }

        /// <summary>Follows an <see cref="IFactionState"/> (reads it now, then listens to FactionChanged).</summary>
        public void BindFactionSource(IFactionState source)
        {
            if (ReferenceEquals(_factionSource, source)) return;
            UnbindFactionSource();
            _factionSource = source;
            if (_factionSource == null) return;
            _factionSource.FactionChanged += SetFaction;
            SetFaction(_factionSource.FactionId);
        }

        public void UnbindFactionSource()
        {
            if (_factionSource != null) _factionSource.FactionChanged -= SetFaction;
            _factionSource = null;
        }

        // ------------------------------------------------------------------ ISaveParticipant

        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;

        public void ResetForNewGame()
        {
            _raceId = _defaultRaceId;
            _level = 1;
            _xp = 0;
            _grantedIds.Clear();
            Recompute(true);
            ProgressionChanged?.Invoke(Snapshot);
        }

        /// <summary>
        /// Writes race, level, the XP collected inside the current level and the persistent grant IDs
        /// (<see cref="XpGrantIds.IsPersistent"/>: quest IDs and other one-off rewards), sorted ordinally so
        /// the file is stable. Encounter IDs are never written: they are unique per save by construction.
        /// </summary>
        public void WriteTo(SaveData data)
        {
            if (data == null) return;
            data.character ??= new CharacterSaveData();
            data.character.raceId = _raceId;
            data.character.level = _level;
            data.character.xp = _xp;

            var ids = data.character.grantedXpIds ??= new List<string>();
            ids.Clear();
            foreach (var id in _grantedIds)
            {
                if (XpGrantIds.IsPersistent(id)) ids.Add(id);
            }

            ids.Sort(StringComparer.Ordinal);
        }

        /// <summary>
        /// Reads the character section. Bad values fall back safely: unknown race → default race,
        /// level clamped to [1, cap], XP clamped inside the level. The grant history is replaced by the saved
        /// persistent grant IDs (a missing list means none), so a quest reward granted before saving is refused
        /// again after loading.
        /// </summary>
        public void ReadFrom(SaveData data)
        {
            var c = data?.character;
            if (c == null)
            {
                ResetForNewGame();
                return;
            }

            if (string.IsNullOrEmpty(c.raceId) || !_raceById.ContainsKey(c.raceId))
            {
                Debug.LogWarning($"Progression: unknown race '{c.raceId}' in save, using {_defaultRaceId}.");
                _raceId = _defaultRaceId;
            }
            else
            {
                _raceId = c.raceId;
            }

            _level = _curve.ClampLevel(c.level);
            var toNext = _curve.XpToNext(_level);
            _xp = toNext <= 0 ? 0 : Mathf.Clamp(c.xp, 0, toNext - 1);
            _grantedIds.Clear();
            if (c.grantedXpIds != null)
            {
                foreach (var id in c.grantedXpIds)
                {
                    // Encounter IDs are never saved; ignore them (and empties) if a file contains them anyway.
                    if (XpGrantIds.IsPersistent(id)) _grantedIds.Add(id);
                }
            }

            Recompute(true);
            ProgressionChanged?.Invoke(Snapshot);
        }

        // ------------------------------------------------------------------ stats

        private void Recompute(bool notify)
        {
            var race = _raceById[_raceId];
            var stats = _factions.Apply(_curve.StatsAtLevel(race.BaseStats, _level), _factionId);
            var changed = !SameStats(stats, _stats);
            _stats = stats;
            if (notify && changed) StatsChanged?.Invoke(_stats);
        }

        public static bool SameStats(in CharacterStats a, in CharacterStats b)
        {
            return a.MaxHealth.Equals(b.MaxHealth) && a.MaxMana.Equals(b.MaxMana)
                   && a.PhysicalPower.Equals(b.PhysicalPower) && a.MagicPower.Equals(b.MagicPower)
                   && a.MoveSpeedMultiplier.Equals(b.MoveSpeedMultiplier) && a.Defense.Equals(b.Defense)
                   && a.PhysicalDamageBonus.Equals(b.PhysicalDamageBonus) && a.MagicDamageBonus.Equals(b.MagicDamageBonus);
        }
    }
}
