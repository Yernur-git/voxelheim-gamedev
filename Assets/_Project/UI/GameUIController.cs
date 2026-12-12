using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Voxelheim.Core;
using Object = UnityEngine.Object;
using Voxelheim.Items;
using Voxelheim.Persistence;
using Voxelheim.Services;

namespace Voxelheim.UI
{
    public enum UIState
    {
        MainMenu = 0,
        RaceSelect,
        Settings,
        Hud,
        Inventory,
        Vendor,
        Pause,
        FactionChoice,

        /// <summary>Death screen (losses + Retry), shown by the death coordinator.</summary>
        Death,

        /// <summary>NPC conversation over the HUD (<see cref="IDialogueScreen"/>), opened by World.</summary>
        Dialogue,

        /// <summary>Victory screen, shown once after <see cref="IWorldProgress.GameCompleted"/> (live event only).</summary>
        Victory,
    }

    /// <summary>
    /// Root of the game UI: owns the screen state machine, reads other systems only through Core
    /// interfaces (wired with <see cref="InterfaceRef{T}"/>) and calls their public commands.
    /// Implements <see cref="IVendorScreen"/> for World's blacksmith and <see cref="IDialogueScreen"/> for World's NPCs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameUIController : MonoBehaviour, IVendorScreen, IDialogueScreen
    {
        /// <summary>Vendor used by the test-scene Shop button.</summary>
        public const string DefaultVendorNpcId = "npc.blacksmith";

        [Header("Systems (Core interfaces)")]
        [SerializeField] private InterfaceRef<IInventory> inventory;
        [SerializeField] private InterfaceRef<IPlayerCharacter> player;
        [SerializeField] private InterfaceRef<IProgression> progression;
        [SerializeField] private InterfaceRef<IWorldProgress> world;
        [SerializeField, Tooltip("Player & Combat: uses potions (\"Use\" in the inventory).")]
        private InterfaceRef<IConsumableUser> consumableUser;
        [SerializeField, Tooltip("Player & Combat: the two active combat slots (HUD buttons, inventory assignment).")]
        private InterfaceRef<ICombatSlots> combatSlots;
        [SerializeField, Tooltip("World & Quests: the one-time faction choice (dialogue opened on FactionChoiceRequested).")]
        private InterfaceRef<IFactionChoice> factionChoice;
        [SerializeField, Tooltip("World & Quests: minimap data of the current area (HUD minimap, top-right).")]
        private InterfaceRef<IWorldMap> worldMap;
        [SerializeField, Tooltip("UI & Services: voluntary rewarded offers (revive, vendor bonuses). Optional: when empty, the " +
                                 "first IRewardedOffers in the loaded scenes is used; without one the offer buttons stay hidden.")]
        private InterfaceRef<IRewardedOffers> rewardedOffers;

        [Header("UI & Services")]
        [SerializeField] private SaveCoordinatorBehaviour saveCoordinator;
        [SerializeField] private LocalizationProvider localization;
        [SerializeField] private GameSettingsService settings;
        [SerializeField] private ItemCatalog itemCatalog;

        [Header("Screens")]
        [SerializeField] private MainMenuScreen mainMenu;
        [SerializeField] private RaceSelectScreen raceSelect;
        [SerializeField] private SettingsScreen settingsScreen;
        [SerializeField] private HudScreen hud;
        [SerializeField] private InventoryScreen inventoryScreen;
        [SerializeField] private VendorScreen vendorScreen;
        [SerializeField] private PauseScreen pauseScreen;
        [SerializeField] private FactionChoiceScreen factionChoiceScreen;
        [SerializeField, Tooltip("Death/retry screen, driven by DeathCoordinatorBehaviour.")]
        private DeathScreen deathScreen;
        [SerializeField, Tooltip("NPC dialogue panel (IDialogueScreen).")]
        private DialogueScreen dialogueScreen;
        [SerializeField, Tooltip("Victory screen, opened after IWorldProgress.GameCompleted.")]
        private VictoryScreen victoryScreen;
        [SerializeField] private MessageBanner banner;

        [Header("Behaviour")]
        [SerializeField, Tooltip("Time.timeScale = 0 while inventory, vendor, pause, faction choice, dialogue, death, victory or in-game settings are open.")]
        private bool pauseTimeInMenus = true;

        [SerializeField, Min(0f), Tooltip("Real-time seconds between GameCompleted and the victory screen (the boss death plays first).")]
        private float victoryDelay = 2f;

        [SerializeField, Tooltip("Shows a Shop button on the HUD (test scenes). In the game the blacksmith calls TryOpenVendor().")]
        private bool showVendorButton;

        private IInventory _inventory;
        private IPlayerCharacter _player;
        private IProgression _progression;
        private IWorldProgress _world;
        private IConsumableUser _consumableUser;
        private ICombatSlots _combatSlots;
        private IFactionChoice _factionChoice;
        private IWorldMap _worldMap;
        private IRewardedOffers _offers;
        private Object _offersObject;
        private bool _offersSearched;
        private bool _startingAdventure;
        private UIInputBindings _input;
        private bool _initialized;
        private bool _subscribed;
        private bool _started;
        private bool _factionChoicePending;
        private string _vendorNpcId;
        private DialogueInfo _dialogue;
        private int _dialogueLine;
        private int _dialogueOpenFrame = -1;
        private int _dialogueInputCloseFrame = -1;
        private bool _victoryPending;
        private float _victoryDueTime;
        private UIState _settingsReturnState = UIState.MainMenu;
        private readonly List<ItemStack> _deathLosses = new List<ItemStack>();

        public event Action<UIState> StateChanged;

        /// <summary>The Retry button of the death screen was pressed (the death coordinator respawns the player).</summary>
        public event Action RetryRequested;

        /// <summary>Raised with the vendor NPC ID when the trade screen closes.</summary>
        public event Action<string> VendorClosed;

        /// <summary><see cref="IDialogueScreen"/>: raised once with the NPC ID when an opened dialogue closes.</summary>
        public event Action<string> DialogueClosed;

        public UIState State { get; private set; } = UIState.MainMenu;

        public IInventory Inventory => _inventory;
        public IPlayerCharacter Player => _player;
        public IProgression Progression => _progression;
        public IWorldProgress World => _world;
        public IConsumableUser ConsumableUser => _consumableUser;
        public ICombatSlots CombatSlots => _combatSlots;
        public IFactionChoice FactionChoice => _factionChoice;
        public IWorldMap WorldMap => _worldMap;
        public bool IsVendorOpen => State == UIState.Vendor;
        public bool IsDialogueOpen => State == UIState.Dialogue;

        /// <summary>The open conversation, or null.</summary>
        public DialogueInfo CurrentDialogue => IsDialogueOpen ? _dialogue : null;

        /// <summary>Index of the shown line of <see cref="CurrentDialogue"/>.</summary>
        public int DialogueLineIndex => _dialogueLine;

        /// <summary>True between a live GameCompleted and the victory screen.</summary>
        public bool IsVictoryPending => _victoryPending;

        /// <summary>The NPC whose trade screen is open, or null.</summary>
        public string CurrentVendorNpcId => IsVendorOpen ? _vendorNpcId : null;
        public GameSettingsService Settings => settings;
        public LocalizationService Localization => localization != null ? localization.Service : null;
        public string CurrentLanguage => Localization != null ? Localization.Language : Languages.English;
        public bool HasValidSave => saveCoordinator != null && saveCoordinator.HasValidSave;

        /// <summary>True while a game is running (started or loaded and not ended with "exit to menu").</summary>
        public bool IsSessionActive => saveCoordinator != null && saveCoordinator.IsSessionActive;

        /// <summary>Settings opened from the pause menu (in game) rather than from the main menu.</summary>
        public bool IsInGameSettings => State == UIState.Settings && _settingsReturnState != UIState.MainMenu;

        /// <summary>True between "Start adventure" and the end of the menu stage's start transition.</summary>
        public bool IsStartingAdventure => _startingAdventure;

        /// <summary>
        /// The rewarded offers (<see cref="IRewardedOffers"/>): the wired reference, otherwise the first implementation
        /// found in the loaded scenes (searched once, again after it was destroyed). Null when there is none.
        /// </summary>
        public IRewardedOffers RewardedOffers
        {
            get
            {
                if (_offers != null && (_offersObject == null || _offersObject)) return _offers;
                _offers = rewardedOffers.Value;
                _offersObject = _offers as Object;
                if (_offers != null) return _offers;
                if (_offersSearched && _offersObject == null && !Application.isPlaying) return null;
                _offersSearched = true;
                foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (behaviour is IRewardedOffers found)
                    {
                        _offers = found;
                        _offersObject = behaviour;
                        return found;
                    }
                }

                return null;
            }
        }

        /// <summary>Tests and previews: uses these offers instead of searching the scene.</summary>
        public void SetRewardedOffers(IRewardedOffers offers)
        {
            _offers = offers;
            _offersObject = offers as Object;
            _offersSearched = true;
        }
        public bool ShowQuitButton => !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer;
        public bool ShowVendorButton => showVendorButton;

        // ---- lifecycle ----------------------------------------------------------------------

        private void Awake() => Initialize();

        private void OnEnable()
        {
            Initialize();
            Subscribe();
            MenuStage.CurrentChanged += OnMenuStageChanged;
            if (_input == null) _input = new UIInputBindings();
        }

        /// <summary>The camp scene loads asynchronously: when its stage appears, it gets the shot of the current menu.</summary>
        private void OnMenuStageChanged()
        {
            var stage = MenuStage.Current;
            if (stage == null) return;
            if (State == UIState.MainMenu) stage.ShowTitle();
            else if (State == UIState.RaceSelect) stage.ShowRaceSelect();
        }

        private void Start()
        {
            if (_started) return;
            _started = true;
            ShowMainMenu();
        }

        private void OnDisable()
        {
            MenuStage.CurrentChanged -= OnMenuStageChanged;
            Unsubscribe();
            _input?.Dispose();
            _input = null;
            if (Application.isPlaying) Time.timeScale = 1f;
        }

        /// <summary>Resolves references and binds screens. Idempotent; also used by edit-mode previews.</summary>
        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            _inventory = inventory.Value;
            _player = player.Value;
            _progression = progression.Value;
            _world = world.Value;
            _consumableUser = consumableUser.Value;
            _combatSlots = combatSlots.Value;
            _factionChoice = factionChoice.Value;
            _worldMap = worldMap.Value;

            if (localization != null)
            {
                foreach (var text in GetComponentsInChildren<LocalizedText>(true)) text.Bind(localization);
            }

            foreach (var screen in Screens()) screen?.Bind(this);
            if (banner != null) banner.Hide();
        }

        private UIScreen[] Screens() => new UIScreen[]
            { mainMenu, raceSelect, settingsScreen, hud, inventoryScreen, vendorScreen, pauseScreen, factionChoiceScreen, deathScreen, dialogueScreen, victoryScreen };

        private void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            if (_inventory != null)
            {
                _inventory.InventoryChanged += OnInventoryChanged;
                _inventory.EquipmentChanged += OnInventoryChanged;
            }

            if (_player != null) _player.VitalsChanged += OnVitalsChanged;
            if (_progression != null) _progression.ProgressionChanged += OnProgressionChanged;
            if (_world != null)
            {
                _world.ObjectiveChanged += OnObjectiveChanged;
                _world.GameCompleted += OnGameCompleted;
            }

            if (_factionChoice != null) _factionChoice.FactionChoiceRequested += OnFactionChoiceRequested;
            if (Localization != null) Localization.LanguageChanged += OnLanguageChanged;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            _subscribed = false;
            if (_inventory != null)
            {
                _inventory.InventoryChanged -= OnInventoryChanged;
                _inventory.EquipmentChanged -= OnInventoryChanged;
            }

            if (_player != null) _player.VitalsChanged -= OnVitalsChanged;
            if (_progression != null) _progression.ProgressionChanged -= OnProgressionChanged;
            if (_world != null)
            {
                _world.ObjectiveChanged -= OnObjectiveChanged;
                _world.GameCompleted -= OnGameCompleted;
            }

            if (_factionChoice != null) _factionChoice.FactionChoiceRequested -= OnFactionChoiceRequested;
            if (localization != null) Localization.LanguageChanged -= OnLanguageChanged;
        }

        private void OnInventoryChanged()
        {
            if (hud != null && hud.IsVisible) hud.RefreshGold();
            if (inventoryScreen != null && inventoryScreen.IsVisible) inventoryScreen.Refresh();
            if (vendorScreen != null && vendorScreen.IsVisible) vendorScreen.Refresh();
        }

        private void OnVitalsChanged(VitalsSnapshot _)
        {
            if (hud != null && hud.IsVisible) hud.RefreshVitals();
        }

        private void OnProgressionChanged(ProgressionSnapshot _)
        {
            if (hud != null && hud.IsVisible) hud.RefreshProgression();
        }

        private void OnObjectiveChanged(ObjectiveInfo _)
        {
            if (hud != null && hud.IsVisible) hud.RefreshObjective();
        }

        private void OnLanguageChanged(string _) => RefreshVisible();

        public void RefreshVisible()
        {
            foreach (var screen in Screens())
            {
                if (screen != null && screen.IsVisible) screen.Refresh();
            }
        }

        private void Update()
        {
            ResumeTimeAfterRevive();
            if (_victoryPending) TryShowPendingVictory(Time.unscaledTime);
            if (_input == null) return;

            if (_input.PausePressed) OnBackOrPause();
            else if (State == UIState.Dialogue)
            {
                // The Interact press that opened the dialogue (same frame) does not skip its first line.
                if (_input.AdvancePressed && Time.frameCount != _dialogueOpenFrame)
                {
                    AdvanceDialogue();
                    // World also sees this Interact press: it must not reopen the conversation in the same frame.
                    if (State != UIState.Dialogue) _dialogueInputCloseFrame = Time.frameCount;
                }
            }
            else if (_input.InventoryPressed)
            {
                if (State == UIState.Hud) OpenInventory();
                else if (State == UIState.Inventory) CloseOverlay();
            }
            else if (State == UIState.Hud && hud != null)
            {
                // Player & Combat uses the slots and potions on these keys; the HUD only shows the feedback.
                if (_input.CombatSlot1Pressed) hud.NotifySlotKey(0);
                if (_input.CombatSlot2Pressed) hud.NotifySlotKey(1);
                if (_input.HealthPotionPressed) hud.FlashPotion(0);
                if (_input.ManaPotionPressed) hud.FlashPotion(1);
            }
        }

        private void OnBackOrPause()
        {
            switch (State)
            {
                case UIState.Hud: OpenPause(); break;
                case UIState.Pause: Resume(); break;
                case UIState.Inventory:
                case UIState.Vendor: CloseOverlay(); break;
                case UIState.Settings: CloseSettings(); break;
                case UIState.RaceSelect: ShowMainMenu(); break;
                case UIState.FactionChoice: CloseFactionChoice(); break;
                case UIState.Dialogue: CloseDialogue(); break;
                case UIState.Victory: ContinueExploring(); break;
            }
        }

        // ---- state machine ------------------------------------------------------------------

        public void ShowState(UIState state)
        {
            Initialize();

            // A faction choice requested while another menu was open is shown when the player is back on the HUD.
            if (state == UIState.Hud && _factionChoicePending)
            {
                _factionChoicePending = false;
                if (_factionChoice != null && _factionChoice.IsAwaitingFactionChoice) state = UIState.FactionChoice;
            }

            // Back in the menus: a victory that was not shown yet belongs to the session that ended.
            if (state == UIState.MainMenu || state == UIState.RaceSelect) _victoryPending = false;

            var previous = State;
            var closedVendorId = previous == UIState.Vendor && state != UIState.Vendor ? _vendorNpcId : null;
            if (closedVendorId != null) _vendorNpcId = null;
            // Only a dialogue opened with TryOpenDialogue reports its close (a bare ShowState(Dialogue) has no NPC).
            var dialogueClosed = previous == UIState.Dialogue && state != UIState.Dialogue && _dialogue != null;
            var closedDialogueNpcId = dialogueClosed ? _dialogue.NpcId : null;
            if (dialogueClosed) _dialogue = null;
            State = state;
            var inGameSettings = state == UIState.Settings && _settingsReturnState != UIState.MainMenu;

            SetVisible(mainMenu, state == UIState.MainMenu || (state == UIState.Settings && !inGameSettings));
            SetVisible(raceSelect, state == UIState.RaceSelect);
            SetVisible(hud, state == UIState.Hud || state == UIState.Inventory || state == UIState.Vendor ||
                            state == UIState.Pause || state == UIState.FactionChoice || state == UIState.Death ||
                            state == UIState.Dialogue || state == UIState.Victory || inGameSettings);
            SetVisible(inventoryScreen, state == UIState.Inventory);
            SetVisible(vendorScreen, state == UIState.Vendor);
            SetVisible(pauseScreen, state == UIState.Pause);
            SetVisible(settingsScreen, state == UIState.Settings);
            SetVisible(factionChoiceScreen, state == UIState.FactionChoice);
            SetVisible(deathScreen, state == UIState.Death);
            SetVisible(dialogueScreen, state == UIState.Dialogue);
            SetVisible(victoryScreen, state == UIState.Victory);

            if (Application.isPlaying)
            {
                // The death screen pauses too: enemies must not keep acting while the player reads the losses.
                var paused = pauseTimeInMenus && (state == UIState.Inventory || state == UIState.Vendor ||
                                                  state == UIState.Pause || state == UIState.FactionChoice ||
                                                  state == UIState.Death || state == UIState.Dialogue ||
                                                  state == UIState.Victory || inGameSettings);
                Time.timeScale = paused ? 0f : 1f;
            }

            if (previous != state || state == UIState.MainMenu)
            {
                // The 3D camp behind the menus (menu scene; null in the game world and in tests).
                var stage = MenuStage.Current;
                if (stage != null)
                {
                    if (state == UIState.MainMenu) stage.ShowTitle();
                    else if (state == UIState.RaceSelect) stage.ShowRaceSelect();
                }
            }

            StateChanged?.Invoke(state);
            if (closedVendorId != null) VendorClosed?.Invoke(closedVendorId);
            // Last, so World can open a follow-up (faction choice, trade) from the handler: the UI is on the HUD again.
            if (dialogueClosed) DialogueClosed?.Invoke(closedDialogueNpcId);
        }

        private static void SetVisible(UIScreen screen, bool visible)
        {
            if (screen != null) screen.SetVisible(visible);
        }

        public void ShowMainMenu() => ShowState(UIState.MainMenu);

        public void BeginNewGame() => ShowState(UIState.RaceSelect);

        /// <summary>
        /// "Start adventure": with the menu camp loaded, its start transition plays first (the race select stays on screen,
        /// its buttons disabled), then the game starts as <see cref="ConfirmRace"/>; without a camp it starts at once.
        /// </summary>
        public void StartAdventure(string raceId)
        {
            if (string.IsNullOrEmpty(raceId) || _startingAdventure || State != UIState.RaceSelect) return;
            var stage = MenuStage.Current;
            if (stage == null || !Application.isPlaying)
            {
                ConfirmRace(raceId);
                return;
            }

            if (stage.IsTransitioning) return; // a camera move is still running: the tap is ignored, never doubled

            _startingAdventure = true;
            if (raceSelect != null) raceSelect.Refresh();
            var done = false;
            stage.PlayStartTransition(() =>
            {
                if (done) return;
                done = true;
                _startingAdventure = false;
                if (State == UIState.RaceSelect) ConfirmRace(raceId);
            });
        }

        public void ConfirmRace(string raceId)
        {
            if (string.IsNullOrEmpty(raceId)) return;
            // The race is started right after Progression's reset and before the player's reset, so the new character
            // starts with the chosen race's full HP/MP (not the default race's values clamped to the new maximum).
            var started = true;
            Action startRace = () => started = _progression == null || _progression.TryStartNewCharacter(raceId);
            if (saveCoordinator != null) saveCoordinator.StartNewGame(startRace);
            else startRace();
            if (!started)
            {
                ShowMessage(Loc("ui.race.start_failed", "Could not start with this race."), true);
                return;
            }

            if (saveCoordinator != null) saveCoordinator.SaveGame();
            ShowState(UIState.Hud);
        }

        public void ContinueGame()
        {
            if (saveCoordinator == null)
            {
                ShowState(UIState.RaceSelect);
                return;
            }

            var result = saveCoordinator.LoadGame();
            switch (result.Outcome)
            {
                case SaveLoadOutcome.Loaded:
                    ShowState(UIState.Hud);
                    break;
                case SaveLoadOutcome.LoadedFromBackup:
                    ShowState(UIState.Hud);
                    ShowMessage(Loc("ui.menu.loaded_backup", "The latest save was damaged, the previous one was loaded."), true);
                    break;
                case SaveLoadOutcome.NewGameNoSave:
                    ShowState(UIState.RaceSelect);
                    ShowMessage(Loc("ui.menu.no_save", "No saved game found. Starting a new game."), true);
                    break;
                default:
                    ShowState(UIState.RaceSelect);
                    ShowMessage(Loc("ui.menu.load_failed", "The save file was damaged. It was kept as a copy and a new game was started."), true);
                    break;
            }
        }

        /// <summary>
        /// Settings → Save → Start over (after the confirmation): from the main menu the race selection; in game the
        /// running session ends without saving (the last save stays until the new character overwrites it) and the race
        /// selection opens.
        /// </summary>
        public void StartOver()
        {
            if (State != UIState.Settings) return;
            if (IsInGameSettings && saveCoordinator != null) saveCoordinator.EndSession();
            _settingsReturnState = UIState.MainMenu;
            if (settings != null) settings.Save();
            ShowState(UIState.RaceSelect);
        }

        /// <summary>The save can be deleted only from the main menu settings (never under a running game).</summary>
        public bool CanDeleteSave => State == UIState.Settings && !IsInGameSettings && saveCoordinator != null &&
                                     saveCoordinator.Coordinator.HasAnySaveFile();

        /// <summary>Settings → Save → Delete save (after the confirmation): removes the save and its backup.</summary>
        public bool DeleteSave()
        {
            if (!CanDeleteSave) return false;
            var ok = saveCoordinator.DeleteSave();
            ShowMessage(ok ? Loc("ui.settings.save_deleted", "The save was deleted.") : Loc("ui.settings.delete_failed", "The save could not be deleted."), !ok);
            RefreshVisible();
            return ok;
        }

        /// <summary>
        /// Death screen → Revive (rewarded): shows the ad through <see cref="IRewardedOffers"/>; when the reward is granted
        /// the pending death ends and the HUD returns. Without a granted reward nothing changes (Retry still works).
        /// </summary>
        public void ClaimRevive()
        {
            var offers = RewardedOffers;
            if (State != UIState.Death || offers == null || !offers.CanOffer(RewardedPlacement.Revive)) return;
            offers.Claim(RewardedPlacement.Revive, granted =>
            {
                if (!granted)
                {
                    ShowMessage(Loc("ui.offer.not_granted", "No reward this time."), true);
                    if (deathScreen != null && deathScreen.IsVisible) deathScreen.Refresh();
                    return;
                }

                var death = GetComponent<DeathCoordinatorBehaviour>();
                if (death == null || !death.NotifyRevived()) HideDeathScreen();
                // The ad service may restore its pre-ad time scale (0: the death screen paused) after this callback.
                _resumeTimeFrames = 2;
                ShowMessage(Loc("ui.offer.revived", "You are back on your feet!"), false);
            });
        }

        private int _resumeTimeFrames;

        /// <summary>A frame or two after a granted revive: the HUD is open, so the game must run (unless a menu pauses it).</summary>
        private void ResumeTimeAfterRevive()
        {
            if (_resumeTimeFrames <= 0) return;
            _resumeTimeFrames--;
            if (State == UIState.Hud && Time.timeScale == 0f) Time.timeScale = 1f;
        }

        /// <summary>Vendor → a rewarded bonus (gold or a potion), granted by the offer service.</summary>
        public void ClaimVendorOffer(RewardedPlacement placement)
        {
            var offers = RewardedOffers;
            if (State != UIState.Vendor || offers == null || !offers.CanOffer(placement)) return;
            offers.Claim(placement, granted =>
            {
                ShowMessage(granted ? Loc("ui.offer.granted", "Reward received!") : Loc("ui.offer.not_granted", "No reward this time."), !granted);
                if (vendorScreen != null && vendorScreen.IsVisible) vendorScreen.Refresh();
            });
        }

        public void OpenSettings()
        {
            _settingsReturnState = State == UIState.Settings ? _settingsReturnState : State;
            ShowState(UIState.Settings);
        }

        public void CloseSettings()
        {
            if (settings != null) settings.Save();
            ShowState(_settingsReturnState == UIState.Settings ? UIState.MainMenu : _settingsReturnState);
        }

        public void OpenInventory()
        {
            if (State == UIState.Hud || State == UIState.Vendor) ShowState(UIState.Inventory);
        }

        /// <summary>Shop button of the test scene: the blacksmith's trade screen.</summary>
        public void OpenVendor() => TryOpenVendor(DefaultVendorNpcId);

        /// <summary>
        /// <see cref="IVendorScreen"/>: opens the trade screen for a vendor NPC. False (nothing changes) for an invalid
        /// NPC ID or when the player is not on the plain HUD (main menu, another menu or dialogue is open).
        /// </summary>
        public bool TryOpenVendor(string vendorNpcId)
        {
            Initialize();
            if (!StableId.IsValid(vendorNpcId, StableId.Npc) || State != UIState.Hud) return false;
            _vendorNpcId = vendorNpcId;
            ShowState(UIState.Vendor);
            return true;
        }

        public void OpenPause()
        {
            if (State == UIState.Hud) ShowState(UIState.Pause);
        }

        public void Resume() => ShowState(UIState.Hud);

        public void CloseOverlay() => ShowState(UIState.Hud);

        // ---- faction choice -----------------------------------------------------------------

        private void OnFactionChoiceRequested()
        {
            if (State == UIState.Hud) OpenFactionChoice();
            else if (IsInGame(State)) _factionChoicePending = true;
        }

        private static bool IsInGame(UIState state)
        {
            return state == UIState.Inventory || state == UIState.Vendor || state == UIState.Pause || state == UIState.Settings ||
                   state == UIState.Death || state == UIState.Dialogue || state == UIState.Victory;
        }

        /// <summary>Shows the faction dialogue. False when no choice is pending or the player is not on the HUD.</summary>
        public bool OpenFactionChoice()
        {
            Initialize();
            if (_factionChoice == null || !_factionChoice.IsAwaitingFactionChoice || State != UIState.Hud) return false;
            ShowState(UIState.FactionChoice);
            return true;
        }

        /// <summary>Join button: sends the choice once; the dialogue closes on success.</summary>
        public void ChooseFaction(string factionId)
        {
            if (State != UIState.FactionChoice || _factionChoice == null || string.IsNullOrEmpty(factionId)) return;
            if (!_factionChoice.TryChooseFaction(factionId))
            {
                ShowMessage(Loc("ui.faction.choice_failed", "The faction could not be joined."), true);
                if (!_factionChoice.IsAwaitingFactionChoice) ShowState(UIState.Hud);
                return;
            }

            ShowState(UIState.Hud);
            ShowMessage(Format("ui.faction.joined", "You joined: {0}", FactionName(factionId)), false);
        }

        /// <summary>"Not now": closes the dialogue; World offers the choice again (e.g. when talking to the elder).</summary>
        public void CloseFactionChoice()
        {
            if (State == UIState.FactionChoice) ShowState(UIState.Hud);
        }

        private string FactionName(string factionId)
        {
            if (_factionChoice != null)
            {
                foreach (var faction in _factionChoice.Factions)
                {
                    if (faction.FactionId == factionId) return Loc(faction.NameKey, factionId);
                }
            }

            return Loc(LocalizationKeys.NameOf(factionId), factionId);
        }

        // ---- NPC dialogue (IDialogueScreen) ---------------------------------------------------

        /// <summary>
        /// <see cref="IDialogueScreen"/>: shows the conversation from its first line and pauses game time. False (nothing
        /// changes) when the dialogue has no lines or the player is not on the plain HUD (another overlay or menu is open).
        /// </summary>
        public bool TryOpenDialogue(DialogueInfo dialogue)
        {
            Initialize();
            if (dialogue == null || dialogue.Lines == null || dialogue.Lines.Count == 0 || State != UIState.Hud) return false;
            // Closed by Interact this frame: World's handler of the same press must not start the talk again.
            if (Application.isPlaying && _dialogueInputCloseFrame == Time.frameCount) return false;
            _dialogue = dialogue;
            _dialogueLine = 0;
            _dialogueOpenFrame = Time.frameCount;
            ShowState(UIState.Dialogue);
            return true;
        }

        /// <summary>Next button, tap anywhere, Interact or Submit: the next line, or closes after the last one.</summary>
        public void AdvanceDialogue()
        {
            if (State != UIState.Dialogue) return;
            var count = _dialogue != null ? _dialogue.Lines.Count : 0;
            if (_dialogueLine + 1 < count)
            {
                _dialogueLine++;
                if (dialogueScreen != null && dialogueScreen.IsVisible) dialogueScreen.Refresh();
                return;
            }

            ShowState(UIState.Hud);
        }

        /// <summary>Skips the rest of the conversation (Esc / Back). <see cref="DialogueClosed"/> is raised once.</summary>
        public void CloseDialogue()
        {
            if (State == UIState.Dialogue) ShowState(UIState.Hud);
        }

        // ---- victory --------------------------------------------------------------------------

        private void OnGameCompleted()
        {
            // Only the live event of a running game: loading a completed save (main menu, race select) shows nothing.
            var inGameSettings = State == UIState.Settings && _settingsReturnState != UIState.MainMenu;
            var playing = State == UIState.Hud || State == UIState.FactionChoice || inGameSettings ||
                          (IsInGame(State) && State != UIState.Settings);
            if (!playing || State == UIState.Victory) return;
            _victoryPending = true;
            _victoryDueTime = Time.unscaledTime + victoryDelay;
        }

        /// <summary>
        /// Opens the pending victory screen once its delay has passed (real time, <paramref name="unscaledNow"/>) and the
        /// player is on the plain HUD; otherwise it stays pending (shown after the open menu or dialogue closes).
        /// </summary>
        public bool TryShowPendingVictory(float unscaledNow)
        {
            if (!_victoryPending || unscaledNow < _victoryDueTime || State != UIState.Hud) return false;
            _victoryPending = false;
            ShowState(UIState.Victory);
            return true;
        }

        /// <summary>"Continue exploring": back to the HUD, the world stays open.</summary>
        public void ContinueExploring()
        {
            if (State == UIState.Victory) ShowState(UIState.Hud);
        }

        /// <summary>Display name of the current race (Progression's table), or empty.</summary>
        public string RaceName()
        {
            if (_progression == null) return string.Empty;
            var raceId = _progression.Snapshot.RaceId;
            if (string.IsNullOrEmpty(raceId)) return string.Empty;
            var races = _progression.Races;
            if (races != null)
            {
                for (var i = 0; i < races.Count; i++)
                {
                    if (races[i].RaceId == raceId) return Loc(races[i].NameKey, raceId);
                }
            }

            return Loc(LocalizationKeys.NameOf(raceId), raceId);
        }

        /// <summary>Display name of the chosen faction, or null when none is chosen.</summary>
        public string ChosenFactionName()
        {
            var factionId = _world != null ? _world.FactionId : null;
            if (string.IsNullOrEmpty(factionId) && _factionChoice != null) factionId = _factionChoice.FactionId;
            return string.IsNullOrEmpty(factionId) ? null : FactionName(factionId);
        }

        // ---- death / retry --------------------------------------------------------------------

        /// <summary>Resources lost by the latest death (shown on the death screen).</summary>
        public IReadOnlyList<ItemStack> DeathLosses => _deathLosses;

        /// <summary>
        /// Shows the death screen with the resources the penalty removed. Called by the death coordinator only
        /// (it already applied the penalty once); the UI only displays the result.
        /// </summary>
        public void ShowDeathScreen(IReadOnlyList<ItemStack> losses)
        {
            Initialize();
            _deathLosses.Clear();
            if (losses != null) _deathLosses.AddRange(losses);
            ShowState(UIState.Death);
        }

        /// <summary>Retry button. Does nothing unless the death screen is open; the coordinator answers with <see cref="HideDeathScreen"/>.</summary>
        public void RequestRetry()
        {
            if (State == UIState.Death) RetryRequested?.Invoke();
        }

        /// <summary>Back to the HUD after the player was respawned (or the game was loaded).</summary>
        public void HideDeathScreen()
        {
            if (State == UIState.Death) ShowState(UIState.Hud);
        }

        /// <summary>"Resources lost:" and one line per item, or "No resources were lost.", in the current language.</summary>
        public string DeathLossText()
        {
            if (_deathLosses.Count == 0) return Loc("ui.death.no_loss", "No resources were lost.");
            var text = new StringBuilder(Loc("ui.death.lost", "Resources lost:"));
            foreach (var loss in _deathLosses)
            {
                text.Append('\n').Append(Format("ui.death.loss_line", "{0}: -{1}", ItemName(loss.ItemId), loss.Quantity));
            }

            return text.ToString();
        }

        public void SaveFromPause()
        {
            var ok = saveCoordinator != null && saveCoordinator.SaveGame();
            ShowMessage(ok ? Loc("ui.pause.saved", "Game saved.") : Loc("ui.pause.save_failed", "Could not save the game."), !ok);
        }

        public void SaveAndExitToMenu()
        {
            if (saveCoordinator != null)
            {
                if (!saveCoordinator.SaveGame())
                {
                    ShowMessage(Loc("ui.pause.save_failed", "Could not save the game."), true);
                    return;
                }

                saveCoordinator.EndSession();
            }

            ShowState(UIState.MainMenu);
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            if (Application.isPlaying) UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---- inventory helpers --------------------------------------------------------------

        /// <summary>
        /// Asks the player (<see cref="IConsumableUser"/>) to use a potion: the player calls TryConsume and applies the
        /// effect; the UI only shows the answer. Returns the result (<see cref="ConsumableUseResult.NoInventory"/> when
        /// no consumable user is wired).
        /// </summary>
        public ConsumableUseResult RequestUseConsumable(string itemId)
        {
            Initialize();
            if (string.IsNullOrEmpty(itemId)) return ConsumableUseResult.InventoryRefused;
            var result = ConsumableUseResult.NoInventory;
            var inventoryResult = InventoryResult.InvalidItem;
            if (_consumableUser != null) result = _consumableUser.TryUseConsumable(itemId, out inventoryResult);
            ShowMessage(ConsumableMessage(itemId, result, inventoryResult, out var isError), isError);
            return result;
        }

        /// <summary>The player-facing text for a potion use answer.</summary>
        public string ConsumableMessage(string itemId, ConsumableUseResult result, InventoryResult inventoryResult, out bool isError)
        {
            isError = result != ConsumableUseResult.Used;
            switch (result)
            {
                case ConsumableUseResult.Used:
                    return Format("ui.inventory.used", "Used: {0}", ItemName(itemId));
                case ConsumableUseResult.Dead:
                    return Loc("ui.inventory.use_dead", "You cannot use items while defeated.");
                case ConsumableUseResult.AlreadyFull:
                    // AlreadyFull is per item (Consumables.WouldRestore): name the part that is full.
                    if (TryGetItem(itemId, out var potion))
                    {
                        var effect = potion.Consumable;
                        if (effect.RestoreHealth > 0f && effect.RestoreMana <= 0f)
                            return Loc("ui.inventory.use_full_health", "Your health is already full.");
                        if (effect.RestoreMana > 0f && effect.RestoreHealth <= 0f)
                            return Loc("ui.inventory.use_full_mana", "Your mana is already full.");
                    }

                    return Loc("ui.inventory.use_full", "Your health and mana are already full.");
                case ConsumableUseResult.InventoryRefused:
                    if (inventoryResult == InventoryResult.NotEnoughItems)
                        return Format("ui.inventory.none_left", "You have no {0} left.", ItemName(itemId));
                    var reason = ResultMessage(inventoryResult);
                    return string.IsNullOrEmpty(reason) ? Loc("ui.inventory.cannot_use", "This item cannot be used right now.") : reason;
                default:
                    return Loc("ui.inventory.cannot_use", "This item cannot be used right now.");
            }
        }

        public bool TryGetItem(string itemId, out ItemDefinition definition)
        {
            definition = null;
            return itemCatalog != null && itemCatalog.TryGetDefinition(itemId, out definition);
        }

        public string ItemName(string itemId)
        {
            return TryGetItem(itemId, out var definition) ? Loc(definition.NameKey, definition.DefaultName) : Loc(LocalizationKeys.NameOf(itemId), itemId);
        }

        public Sprite ItemIcon(string itemId) => TryGetItem(itemId, out var definition) ? definition.Icon : null;

        public string ResultMessage(InventoryResult result)
        {
            switch (result)
            {
                case InventoryResult.InvalidItem: return Loc("ui.error.invalid_item", "Unknown item.");
                case InventoryResult.InvalidQuantity: return Loc("ui.error.invalid_quantity", "Invalid quantity.");
                case InventoryResult.InventoryFull: return Loc("ui.error.inventory_full", "Your inventory is full.");
                case InventoryResult.NotEnoughItems: return Loc("ui.error.not_enough_items", "Not enough items.");
                case InventoryResult.NotEnoughGold: return Loc("ui.error.not_enough_gold", "Not enough gold.");
                case InventoryResult.NotEquippable: return Loc("ui.error.not_equippable", "This item cannot be equipped.");
                case InventoryResult.NotConsumable: return Loc("ui.error.not_consumable", "This item cannot be used.");
                case InventoryResult.NotSellable: return Loc("ui.error.not_sellable", "The vendor does not trade this item.");
                default: return string.Empty;
            }
        }

        // ---- text helpers -------------------------------------------------------------------

        public string Loc(string key, string fallback)
        {
            var service = Localization;
            return service != null ? service.Get(key, fallback) : (string.IsNullOrEmpty(fallback) ? key : fallback);
        }

        public string Format(string key, string fallbackPattern, params object[] args)
        {
            var service = Localization;
            if (service != null) return service.Format(key, fallbackPattern, args);
            try
            {
                return string.Format(fallbackPattern ?? key, args);
            }
            catch (FormatException)
            {
                return fallbackPattern ?? key;
            }
        }

        public void ShowMessage(string message, bool isError) => ShowMessage(message, isError, true);

        /// <summary><paramref name="sound"/> false: no error cue (the caller plays its own, e.g. not enough mana).</summary>
        public void ShowMessage(string message, bool isError, bool sound)
        {
            if (banner != null && !string.IsNullOrEmpty(message)) banner.Show(message, isError, sound);
        }

        // ---- edit-mode preview (screenshots) ------------------------------------------------

        /// <summary>For editor screenshots: selects an item on the inventory screen.</summary>
        public void PreviewSelectItem(string itemId)
        {
            if (inventoryScreen != null) inventoryScreen.Select(itemId);
        }

        /// <summary>For editor screenshots and tests: selects a faction card on the open faction dialogue.</summary>
        public void PreviewSelectFaction(string factionId)
        {
            if (factionChoiceScreen != null && factionChoiceScreen.IsVisible) factionChoiceScreen.Select(factionId);
        }

        /// <summary>For editor screenshots: performs a vendor purchase through the screen (shows its message).</summary>
        public void PreviewVendorBuy(string itemId)
        {
            if (vendorScreen != null) vendorScreen.Buy(itemId);
        }
    }
}
