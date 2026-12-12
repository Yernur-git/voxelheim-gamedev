using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>
    /// Scene adapter for <see cref="ProgressionState"/>: implements <see cref="IProgression"/> (and so
    /// <see cref="IPlayerStatsProvider"/>) and <see cref="ISaveParticipant"/> (character section).
    /// Wire it with <c>InterfaceRef&lt;IProgression&gt;</c> / <c>InterfaceRef&lt;IPlayerStatsProvider&gt;</c>
    /// and register it with the save coordinator. Reads the chosen faction through
    /// <c>InterfaceRef&lt;IFactionState&gt;</c> (World &amp; Quests, or a stub in test scenes).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProgressionService : MonoBehaviour, IProgression, ISaveParticipant
    {
        [SerializeField] private RaceDefinition[] races = Array.Empty<RaceDefinition>();
        [SerializeField] private LevelTable levelTable;
        [SerializeField, Tooltip("Optional; GDD defaults are used when empty.")]
        private FactionModifierTable factionModifiers;
        [SerializeField] private InterfaceRef<IFactionState> factionState;
        [SerializeField] private string defaultRaceId = ProgressionState.DefaultRaceId;

        private ProgressionState _state;

        /// <summary>Built lazily so other components may subscribe in their OnEnable before our Awake.</summary>
        public ProgressionState State => _state ??= CreateState();

        private ProgressionState CreateState()
        {
            var infos = new List<RaceInfo>(races.Length);
            foreach (var race in races)
            {
                if (race == null) continue;
                if (!race.HasValidId)
                {
                    Debug.LogError($"ProgressionService: race asset '{race.name}' has an invalid id '{race.Id}'.", this);
                    continue;
                }

                infos.Add(race.ToRaceInfo());
            }

            var curve = levelTable != null ? levelTable.CreateCurve() : new LevelCurve(new[] { 100, 150, 200, 250, 300, 350, 400, 450, 500 }, new StatBlock(10f, 5f, 1f, 1f, 0f, 1f));
            var factions = factionModifiers != null ? factionModifiers.CreateLookup() : FactionModifiers.CreateDefault();
            return new ProgressionState(infos, curve, factions, defaultRaceId);
        }

        private void OnEnable()
        {
            var source = factionState.Value;
            if (factionState.IsAssigned && source == null)
            {
                Debug.LogError("ProgressionService: the faction state reference does not implement IFactionState.", this);
            }

            State.BindFactionSource(source);
        }

        private void OnDisable()
        {
            _state?.UnbindFactionSource();
        }

        // IProgression / IPlayerStatsProvider
        public CharacterStats CurrentStats => State.CurrentStats;
        public IReadOnlyList<RaceInfo> Races => State.Races;
        public ProgressionSnapshot Snapshot => State.Snapshot;

        public event Action<CharacterStats> StatsChanged
        {
            add => State.StatsChanged += value;
            remove => State.StatsChanged -= value;
        }

        public event Action<ProgressionSnapshot> ProgressionChanged
        {
            add => State.ProgressionChanged += value;
            remove => State.ProgressionChanged -= value;
        }

        public event Action<int> LeveledUp
        {
            add => State.LeveledUp += value;
            remove => State.LeveledUp -= value;
        }

        public bool TryStartNewCharacter(string raceId) => State.TryStartNewCharacter(raceId);
        public bool TryGrantXp(int amount, string grantId) => State.TryGrantXp(amount, grantId);

        // ISaveParticipant
        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;
        public void ResetForNewGame() => State.ResetForNewGame();
        public void WriteTo(SaveData data) => State.WriteTo(data);
        public void ReadFrom(SaveData data) => State.ReadFrom(data);
    }
}
