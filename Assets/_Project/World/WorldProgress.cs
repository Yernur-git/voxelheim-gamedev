using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Quests;

namespace Voxelheim.World
{
    /// <summary>
    /// Scene component that owns World &amp; Quests state (<see cref="WorldState"/>) and exposes it through
    /// <see cref="IWorldProgress"/> / <see cref="IFactionChoice"/> (which extends <see cref="IFactionState"/>) and the save
    /// section through <see cref="ISaveParticipant"/>. Listens to <see cref="IEnemyEncounters.EnemyDefeated"/> for quest
    /// kill counts.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class WorldProgress : MonoBehaviour, IWorldProgress, IFactionChoice, ISaveParticipant
    {
        [Header("Other systems (Core interfaces)")]
        [SerializeField] private InterfaceRef<IInventory> inventory;
        [SerializeField] private InterfaceRef<IProgression> progression;
        [SerializeField] private InterfaceRef<IEnemyEncounters> encounters;
        [SerializeField] private InterfaceRef<IPlayerCharacter> player;

        [Header("Data")]
        [SerializeField] private List<QuestDefinition> quests = new List<QuestDefinition>();
        [SerializeField] private string firstQuestId = WorldIds.MainQuest;
        [SerializeField] private List<SpawnPoint> spawnPoints = new List<SpawnPoint>();
        [SerializeField] private FloorTravel floorTravel;
        [SerializeField, Tooltip("UI & Services' language source (LocalizationProvider). World's labels and NPC lines follow it; " +
                                 "empty = the language field below.")]
        private InterfaceRef<ILanguageSource> languageSource;
        [SerializeField, Tooltip("en, ru or kk — only for World's own world-space labels, used while no language source is wired.")]
        private string language = "en";
        [SerializeField, Tooltip("Font of World's world-space labels (Noto Sans from Assets/_Project/Shared/Fonts). " +
                                 "Empty = built-in LegacyRuntime fallback.")]
        private Font labelFont;
        [SerializeField, Tooltip("Test scenes: start a new game in Awake. The save coordinator may call ReadFrom later.")]
        private bool startNewGameOnAwake = true;

        private WorldState _state;
        private WorldText _text;
        private IEnemyEncounters _subscribedEncounters;
        private IPlayerCharacter _subscribedPlayer;
        private ILanguageSource _languageOverride;
        private bool _hasLanguageOverride;
        private ILanguageSource _subscribedLanguage;
        private bool _started;

        public WorldState State
        {
            get
            {
                if (_state == null)
                {
                    _state = new WorldState(quests, firstQuestId);
                    _state.BindRewards(progression.Value, inventory.Value);
                }

                return _state;
            }
        }

        /// <summary>The language source in use (inspector reference or <see cref="SetLanguageSource"/>), or null.</summary>
        public ILanguageSource LanguageSource => _hasLanguageOverride ? _languageOverride : languageSource.Value;

        /// <summary>The wired source's language when it is supported, otherwise the <c>language</c> field (stage-2 behaviour).</summary>
        public string Language
        {
            get
            {
                var source = LanguageSource;
                if (source != null && LanguageCodes.IsSupported(source.Language)) return source.Language;
                return string.IsNullOrEmpty(language) ? LanguageCodes.English : language;
            }
        }

        /// <summary>World's text table in the current <see cref="Language"/> (reloaded after a language change).</summary>
        public WorldText Text
        {
            get
            {
                var current = Language;
                if (_text == null || _text.Language != current) _text = WorldText.Load(current);
                return _text;
            }
        }

        /// <summary>Raised after the game language changed: World's labels and prompts re-read their texts.</summary>
        public event Action TextChanged;

        public Font LabelFont => labelFont;
        public IInventory Inventory => inventory.Value;
        public IPlayerCharacter Player => player.Value;
        public IEnemyEncounters Encounters => encounters.Value;

        private void Awake()
        {
            if (startNewGameOnAwake && !_started) ResetForNewGame();
        }

        private void OnEnable()
        {
            _subscribedEncounters = encounters.Value;
            if (_subscribedEncounters != null) _subscribedEncounters.EnemyDefeated += OnEnemyDefeated;
            else Debug.LogWarning("WorldProgress: no IEnemyEncounters assigned; kill objectives will not count.", this);
            _subscribedPlayer = player.Value;
            if (_subscribedPlayer != null) _subscribedPlayer.Died += OnPlayerDied;
            State.QuestCompleted += LogQuestCompleted;
            State.FloorCleared += LogFloorCleared;
            SubscribeLanguage();
        }

        private void OnDisable()
        {
            if (_subscribedEncounters != null) _subscribedEncounters.EnemyDefeated -= OnEnemyDefeated;
            if (_subscribedPlayer != null) _subscribedPlayer.Died -= OnPlayerDied;
            _subscribedEncounters = null;
            _subscribedPlayer = null;
            State.QuestCompleted -= LogQuestCompleted;
            State.FloorCleared -= LogFloorCleared;
            UnsubscribeLanguage();
        }

        /// <summary>Explicit wiring (tests, runtime). Replaces the inspector reference; null = use the language field.</summary>
        public void SetLanguageSource(ILanguageSource source)
        {
            UnsubscribeLanguage();
            _languageOverride = source;
            _hasLanguageOverride = true;
            if (isActiveAndEnabled || !Application.isPlaying) SubscribeLanguage();
            OnLanguageChanged(Language);
        }

        private void SubscribeLanguage()
        {
            var source = LanguageSource;
            if (source == null || ReferenceEquals(source, _subscribedLanguage)) return;
            UnsubscribeLanguage();
            source.LanguageChanged += OnLanguageChanged;
            _subscribedLanguage = source;
        }

        private void UnsubscribeLanguage()
        {
            if (_subscribedLanguage == null) return;
            _subscribedLanguage.LanguageChanged -= OnLanguageChanged;
            _subscribedLanguage = null;
        }

        private void OnLanguageChanged(string _)
        {
            _text = null;
            TextChanged?.Invoke();
        }

        private void OnEnemyDefeated(EnemyDefeatedInfo info)
        {
            if (State.ReportEnemyDefeated(info)) Debug.Log($"[World] defeated {info.EnemyTypeId} ({info.EncounterId}).");
        }

        // A death inside a floor: the floor stays loaded behind the death screen and is left (without a teleport) when the
        // death coordinator asks TryGetRespawnPoint on Retry; a cleared floor stays cleared (HighestClearedFloorId).
        private void OnPlayerDied() => Debug.Log("[World] player died; respawn point: " + State.RespawnPointId);
        private static void LogQuestCompleted(string id) => Debug.Log("[World] quest completed: " + id);
        private static void LogFloorCleared(string id) => Debug.Log("[World] floor cleared: " + id);

        // ------------------------------------------------------------------ IFactionState / IWorldProgress
        public string FactionId => State.FactionId;
        public event Action<string> FactionChanged { add => State.FactionChanged += value; remove => State.FactionChanged -= value; }

        public ObjectiveInfo CurrentObjective => State.CurrentObjective;
        public event Action<ObjectiveInfo> ObjectiveChanged { add => State.ObjectiveChanged += value; remove => State.ObjectiveChanged -= value; }

        public event Action<string> QuestCompleted { add => State.QuestCompleted += value; remove => State.QuestCompleted -= value; }

        public string CurrentFloorId => State.CurrentFloorId;
        public event Action<string> FloorCleared { add => State.FloorCleared += value; remove => State.FloorCleared -= value; }

        public bool IsGameCompleted => State.IsGameCompleted;
        public event Action GameCompleted { add => State.GameCompleted += value; remove => State.GameCompleted -= value; }

        public event Action<ItemStack> ResourceCollected { add => State.ResourceCollected += value; remove => State.ResourceCollected -= value; }

        /// <summary>
        /// Pose for the death/retry coordinator: the reached checkpoint, otherwise the village start.
        /// If the player died inside a dungeon floor, that floor is unloaded first (the pose is in the overworld).
        /// </summary>
        public bool TryGetRespawnPoint(out Vector3 position, out Quaternion rotation)
        {
            if (floorTravel != null && floorTravel.IsInFloor) floorTravel.ExitFloor(teleportPlayer: false);
            if (TryGetSpawnPose(State.RespawnPointId, out var pose) || TryGetSpawnPose(WorldIds.SpawnVillageStart, out pose))
            {
                position = pose.position;
                rotation = pose.rotation;
                return true;
            }

            position = transform.position;
            rotation = transform.rotation;
            return false;
        }

        public bool TryGetSpawnPose(string id, out Pose pose)
        {
            foreach (var p in spawnPoints)
            {
                if (p != null && p.Id == id)
                {
                    pose = p.Pose;
                    return true;
                }
            }

            pose = default;
            return false;
        }

        // ------------------------------------------------------------------ IFactionChoice
        public bool IsAwaitingFactionChoice => State.IsAwaitingFactionChoice;
        public IReadOnlyList<FactionInfo> Factions => State.Factions;
        public event Action FactionChoiceRequested { add => State.FactionChoiceRequested += value; remove => State.FactionChoiceRequested -= value; }

        /// <summary>
        /// The faction choice: the only way to choose (UI &amp; Services' dialogue, opened on <see cref="FactionChoiceRequested"/>,
        /// calls it). False when no choice is pending, the ID is unknown or a faction is already chosen; on success
        /// FactionChanged is raised once.
        /// </summary>
        public bool TryChooseFaction(string factionId)
        {
            var ok = State.TryChooseFaction(factionId);
            Debug.Log(ok ? "[World] faction chosen: " + factionId : "[World] faction choice refused: " + factionId);
            return ok;
        }

        // ------------------------------------------------------------------ ISaveParticipant
        public SaveLoadPhase Phase => SaveLoadPhase.WorldAndQuests;

        public void ResetForNewGame()
        {
            _started = true;
            LeaveFloorForLoad();
            State.ResetForNewGame();
        }

        public void WriteTo(SaveData data) => State.WriteTo(data.world);

        public void ReadFrom(SaveData data)
        {
            _started = true;
            LeaveFloorForLoad();
            State.ReadFrom(data?.world);
        }

        // A load or new game while the player is inside a floor: the floor scene is transient and not part of the save,
        // so it is unloaded first (no teleport; the save coordinator places the player at TryGetRespawnPoint afterwards).
        private void LeaveFloorForLoad()
        {
            if (floorTravel != null && floorTravel.IsInFloor) floorTravel.ExitFloor(teleportPlayer: false);
        }
    }
}
