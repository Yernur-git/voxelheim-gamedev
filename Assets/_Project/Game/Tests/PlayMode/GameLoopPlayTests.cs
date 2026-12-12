#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Dungeons;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Items;
using Voxelheim.Persistence;
using Voxelheim.Player;
using Voxelheim.Progression;
using Voxelheim.Quests;
using Voxelheim.Services;
using Voxelheim.UI;
using Voxelheim.World;
using Object = UnityEngine.Object;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Stage 3, phase B: the whole game loop in the release scene Game.unity with every real system and no stub.
    /// Input goes through a virtual gamepad/keyboard (the same actions the mobile buttons and the keyboard drive); UI
    /// buttons are clicked through the EventSystem; the save file is redirected to a temp directory (the real save
    /// and settings files are checked to be untouched). Screenshots: Logs/Screenshots/game-*.png (1280x720).
    /// Teleports (IPlayerCharacter.Teleport) only replace walking long distances; each interaction itself is one
    /// Interact press picked by InteractionFocus.
    /// </summary>
    public partial class GameLoopPlayTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Game.unity";
        private const string FloorPath = "Assets/_Project/Dungeons/Scenes/Ruins_Floor1.unity";
        private const string Orc = "race.orc";
        private const string HealthPotion = "item.potion_health";

        /// <summary>One full playthrough per race; the factions alternate so both faction quests are played.</summary>
        public static readonly string[] RaceRuns =
        {
            "race.orc|faction.iron_order", "race.elf|faction.wildborn", "race.human|faction.iron_order",
            // The elf as a mage: buys the magic staff before the ruins and fights with magic damage only (+20 % for elves).
            "race.elf|faction.wildborn|magic",
        };

        private string _race = Orc;
        private string _faction = WorldIds.IronOrder;

        private GameUIController _ui;
        private DeathCoordinatorBehaviour _death;
        private SaveCoordinatorBehaviour _save;
        private LocalizationProvider _loc;
        private InventoryComponent _inv;
        private ProgressionService _prog;
        private EncounterManager _enc;
        private WorldProgress _world;
        private InteractionFocus _focus;
        private FloorTravel _travel;
        private PlayerVitals _player;
        private PlayerMotor _motor;
        private SpellCaster _caster;
        private CombatSlots _slots;
        private bool _magic; // the mage run: magic staff, magic damage
        private MeleeAttacker _melee;
        private Camera _cam;
        private MobileControlsVisibility _mobile;
        private Gamepad _pad;
        private Keyboard _kb;
        private string _savePath;

        private readonly List<string> _soft = new List<string>();
        private readonly List<string> _errors = new List<string>();
        private readonly List<string> _warnings = new List<string>();
        private readonly List<EnemyDefeatedInfo> _defeated = new List<EnemyDefeatedInfo>();
        private readonly List<string> _shots = new List<string>();
        private int _step;

        // ------------------------------------------------------------------ the test

        [UnityTest, Timeout(1800000)]
        public IEnumerator Full_game_loop_in_Game_unity([ValueSource(nameof(RaceRuns))] string run)
        {
            _race = run.Split('|')[0];
            _faction = run.Split('|')[1];
            _magic = run.EndsWith("|magic", StringComparison.Ordinal);
            _soft.Clear();
            _errors.Clear();
            _warnings.Clear();
            _defeated.Clear();
            _shots.Clear();
            _step = 0;
            _xpByType = null;
            Log($"run: {_race} with {_faction}");
            var settings = InputSystem.settings;
            var updateMode = settings.updateMode;
            var background = settings.backgroundBehavior;
            var editorBehaviour = settings.editorInputBehaviorInPlayMode;
            var asyncCompile = ShaderUtil.allowAsyncCompilation;
            var tempDir = Path.Combine(Path.GetTempPath(), "VoxelheimGameLoop_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var realFiles = new[] { SaveCoordinator.DefaultFileName, SaveCoordinator.DefaultFileName + ".bak", "voxelheim_settings.json" }
                .Select(f => new FileStamp(Path.Combine(Application.persistentDataPath, f))).ToList();
            string startLanguage = null;
            var mobileMode = MobileControlsVisibility.Mode.Auto;

            Application.logMessageReceived += OnLog;
            try
            {
                // A batch-mode editor has no focused game view: queued events reach the actions only with these settings
                // (restored in finally, as in Player's InteractTapPlayTests).
                settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                _pad = InputSystem.AddDevice<Gamepad>("GameLoopTestPad");
                _kb = InputSystem.AddDevice<Keyboard>("GameLoopTestKeyboard");
                ShaderUtil.allowAsyncCompilation = false;

                yield return LoadScene(tempDir);
                startLanguage = _loc.Language;
                mobileMode = Field<MobileControlsVisibility.Mode>(_mobile, "mode");

                yield return NewGameAndRace();
                yield return Movement();
                yield return TalkToElderAndAcceptQuest();
                yield return CombatSlotsStep();
                yield return FightGoblins();
                yield return GatherResources();
                yield return TradeAndPotion();
                yield return ChooseFaction();
                yield return FactionQuest();
                yield return ScoutOpensTheRuins();
                yield return PrepareForTheRuins();
                yield return Dungeon();
                yield return SaveChangeAndLoad();
                yield return DeathAndRetry();

                Log($"screenshots: {string.Join(", ", _shots)}");
                Log($"warnings ({_warnings.Count}): {string.Join(" | ", _warnings.Distinct())}");
                Assert.IsEmpty(_errors, "no error log or exception during the loop");
                Assert.IsEmpty(_soft, "integration problems found on the way:\n" + string.Join("\n", _soft));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                if (_save != null) _save.EndSession(); // no save on quit into the deleted temp directory
                if (_mobile != null) _mobile.SetMode(mobileMode);
                if (_loc != null && startLanguage != null) _loc.Service.SetLanguage(startLanguage);
                Time.timeScale = 1f;
                if (_pad != null) InputSystem.RemoveDevice(_pad);
                if (_kb != null) InputSystem.RemoveDevice(_kb);
                settings.updateMode = updateMode;
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorBehaviour;
                ShaderUtil.allowAsyncCompilation = asyncCompile;
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch (IOException)
                {
                }
            }

            foreach (var stamp in realFiles) Assert.IsTrue(stamp.Unchanged(), "real user file untouched: " + stamp.Path);
        }

        // ------------------------------------------------------------------ steps

        /// <summary>
        /// Unloads Game.unity after each test: later PlayMode tests build their objects in the active scene, and a
        /// leftover hero with goblins nearby could die there, open the death screen and stop time (Time.timeScale = 0).
        /// </summary>
        [UnityTearDown]
        public IEnumerator UnloadGameScene()
        {
            Time.timeScale = 1f;
            Time.captureFramerate = 0;
            UILayoutMode.ForceTouch = null;
            var game = SceneManager.GetSceneByPath(ScenePath);
            if (!game.IsValid() || !game.isLoaded) yield break;
            var empty = SceneManager.CreateScene("AfterGameTest" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            // A test that fails inside the ruins leaves its additive floor scene loaded: unload it with the game.
            for (var n = 1; n <= 3; n++)
            {
                var floor = SceneManager.GetSceneByPath(GameSceneBuilderFloor(n));
                if (floor.IsValid() && floor.isLoaded) yield return SceneManager.UnloadSceneAsync(floor);
            }

            yield return SceneManager.UnloadSceneAsync(game);
        }

        private IEnumerator LoadScene(string tempDir)
        {
            Step("load Game.unity");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            _ui = Single<GameUIController>();
            _death = Single<DeathCoordinatorBehaviour>();
            _save = Single<SaveCoordinatorBehaviour>();
            _loc = Single<LocalizationProvider>();
            _inv = Single<InventoryComponent>();
            _prog = Single<ProgressionService>();
            _enc = Single<EncounterManager>();
            _world = Single<WorldProgress>();
            _focus = Single<InteractionFocus>();
            _travel = Single<FloorTravel>();
            _player = Single<PlayerVitals>();
            _motor = _player.GetComponent<PlayerMotor>();
            _caster = _player.GetComponent<SpellCaster>();
            _slots = _player.GetComponent<CombatSlots>();
            _melee = _player.GetComponent<MeleeAttacker>();
            Assert.IsNotNull(_slots, "the hero has the two combat slots");
            _mobile = Single<MobileControlsVisibility>();
            _cam = Single<Camera>();
            Assert.AreEqual(0, Object.FindObjectsByType<MonoBehaviour>().Count(b => b != null && IsTestType(b.GetType())), "no stub in the running scene");

            // Test save slot: an absolute file name wins in Path.Combine; the coordinator is rebuilt on next use.
            _savePath = Path.Combine(tempDir, "game_loop_save.json");
            SetField(_save, "saveFileName", _savePath);
            SetField(_save, "_coordinator", null);
            Assert.AreEqual(_savePath, _save.Coordinator.SavePath);
            Assert.IsFalse(_save.HasValidSave);
            _enc.EnemyDefeated += info => _defeated.Add(info);
            Log($"save redirected to {_savePath}");
        }

        private IEnumerator NewGameAndRace()
        {
            Step("1 new game (main menu -> New Game)");
            Assert.AreEqual(UIState.MainMenu, _ui.State, "the game starts in the main menu");
            Click(Field<Button>(Field<MainMenuScreen>(_ui, "mainMenu"), "newGameButton"));
            Assert.AreEqual(UIState.RaceSelect, _ui.State);

            Step("2 race selection through the UI");
            var raceScreen = Field<RaceSelectScreen>(_ui, "raceSelect");
            var races = _prog.Races.Select(r => r.RaceId).ToList();
            var index = races.IndexOf(_race);
            Assert.GreaterOrEqual(index, 0, _race + " offered");
            yield return null;
            var card = raceScreen.GetComponentsInChildren<RaceCardView>(true).Single(c => c.name == "RaceCard" + index);
            Click(card.Button);
            Assert.AreEqual(_race, raceScreen.SelectedRaceId);
            Click(Field<Button>(raceScreen, "confirmButton"));
            yield return null;

            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(_save.IsSessionActive);
            Assert.IsTrue(File.Exists(_savePath), "ConfirmRace saved the new game");
            var snap = _prog.Snapshot;
            Assert.AreEqual(_race, snap.RaceId);
            Assert.AreEqual(1, snap.Level);
            Assert.AreEqual(0, snap.Xp);
            Assert.AreEqual(_race, _prog.State.RaceId);
            Assert.AreEqual(60, _inv.Gold, "starting gold");
            Assert.AreEqual("item.sword", _inv.EquippedWeaponId);
            Assert.AreEqual(2, _inv.GetCount(HealthPotion));
            Assert.AreEqual(WorldIds.MainQuest, _world.CurrentObjective.QuestId);
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnVillageStart, out var start));
            Assert.Less(Flat(_player.transform.position - start.position), 0.3f, "player at spawn.village_start");

            var v = _player.Vitals;
            var stats = _prog.CurrentStats;
            Log($"{_race} vitals after New Game: HP {v.Health}/{v.MaxHealth}, MP {v.Mana}/{v.MaxMana}; race stats {stats.MaxHealth}/{stats.MaxMana}");
            Assert.AreEqual(stats.MaxHealth, v.MaxHealth, "max HP follows the race");
            Assert.AreEqual(stats.MaxMana, v.MaxMana, "max MP follows the race");
            Soft(Mathf.Approximately(v.Health, v.MaxHealth) && Mathf.Approximately(v.Mana, v.MaxMana),
                $"a new {_race} must start with full HP/MP, got HP {v.Health}/{v.MaxHealth}, MP {v.Mana}/{v.MaxMana}");

            // Race balance (Docs/STORY_AND_CONTENT.md): human ±0, elf magic +20 % / physical -20 %, orc the opposite.
            var physical = _race == Orc ? 0.2f : _race == "race.elf" ? -0.2f : 0f;
            Assert.AreEqual(physical, stats.PhysicalDamageBonus, 1e-4f, "physical damage bonus of " + _race);
            Assert.AreEqual(-physical, stats.MagicDamageBonus, 1e-4f, "magic damage bonus of " + _race);
            Assert.AreEqual(1f + physical, stats.DamageMultiplier(DamageType.Physical), 1e-4f);
            var look = _player.GetComponent<HeroAppearance>();
            Assert.IsNotNull(look, "the hero shows its race");
            Assert.AreEqual(_race, look.RaceId, "the hero model shows the chosen race");
            if (_race != "race.human") Assert.IsTrue(look.RaceLooks.Any(l => l.raceId == _race && l.parts.Count > 0), "a race look exists for " + _race);
            Log($"{_race} look changes: {look.LookChanges}");

            yield return Shot("game-village-hud-ru", Languages.Russian, true);
        }

        private IEnumerator Movement()
        {
            Step("3 movement by input (left stick)");
            var before = _player.transform.position;
            InputSystem.QueueStateEvent(_pad, new GamepadState { leftStick = new Vector2(0f, 1f) });
            InputSystem.Update();
            yield return new WaitForSecondsRealtime(1.2f);
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            InputSystem.Update();
            yield return new WaitForSecondsRealtime(0.3f);
            var moved = Flat(_player.transform.position - before);
            Log($"moved {moved:F2} m in 1.2 s");
            Assert.Greater(moved, 2f, "the stick moves the hero");
        }

        private IEnumerator TalkToElderAndAcceptQuest()
        {
            Step("4 NPC: elder through InteractionFocus + one Interact press");
            var elder = Npc(WorldIds.Elder);
            var main = Quest(WorldIds.MainQuest);
            Assert.AreEqual(0, main.StepIndex);
            yield return PlaceNear(elder.transform, 2f);
            yield return WaitFor(() => _focus.CurrentInteractable == elder, 3f, "focus on the elder");
            yield return Tap(GamepadButton.North);
            yield return null;
            Assert.AreEqual(1, main.StepIndex, "one press = one talk: talk_elder done, village_threat active");
            var line = elder.GetComponentsInChildren<WorldLabel>(true).Select(l => l.CurrentText).FirstOrDefault(t => t.Length > 12) ?? string.Empty;
            Log($"elder line: '{line}'");
            Assert.IsNotEmpty(line, "the elder says the quest line");
            StringAssert.DoesNotContain("npc.elder.line", line, "localized line, not a key");
            yield return FinishDialogue(WorldIds.Elder, 4, "game-dialogue-elder-ru", Languages.Russian);
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(1f, Time.timeScale, "game time runs again after the conversation");

            Step("5 quest accepted, HUD tracker");
            var objective = _world.CurrentObjective;
            Assert.AreEqual(WorldIds.MainQuest, objective.QuestId);
            var hudText = HudText("objectiveText");
            Log($"HUD objective: '{hudText}'");
            StringAssert.Contains(_ui.Loc(objective.TextKey, objective.TextKey), hudText);
            StringAssert.Contains($"{objective.Current}/{objective.Required}", hudText);
            Assert.AreNotEqual(objective.TextKey, _ui.Loc(objective.TextKey, objective.TextKey), "objective text is localized");
            yield return Shot("game-npc-quest-ru", Languages.Russian, false);
        }

        /// <summary>
        /// Two active combat slots: defaults (equipped weapon + Fireball), HUD buttons with icons, slot 2 on key 2,
        /// slot 1 on the touch button (pointer down), then Heal assigned to slot 2 in the inventory (used by the
        /// later heals on RB). Keys 1 / 2 replace Attack / Fireball / Heal; no other button does it.
        /// </summary>
        private IEnumerator CombatSlotsStep()
        {
            Step("5b combat slots: defaults, key 2, touch slot 1, assign Heal in the inventory");
            Assert.AreEqual(CombatSlotKind.Weapon, _slots.GetState(0).Kind, "slot 1 starts with the weapon");
            Assert.AreEqual(CombatIds.Fireball, _slots.GetState(1).Id, "slot 2 starts with Fireball");
            var hud = Field<HudScreen>(_ui, "hud");
            var views = hud.GetComponentsInChildren<CombatSlotView>(true);
            Assert.AreEqual(2, views.Length, "two HUD slot buttons");
            Assert.IsTrue(views.All(v => v.isActiveAndEnabled), "slot buttons visible on the HUD");

            yield return new WaitForSecondsRealtime(0.6f);
            var mana = _player.Vitals.Mana;
            yield return TapKey(Key.Digit2);
            yield return WaitFor(() => _player.Vitals.Mana < mana, 2f, "key 2 casts the slot-2 Fireball");
            Assert.Greater(_slots.GetState(1).CooldownRemaining, 0f, "slot 2 shows the Fireball cooldown");
            yield return Shot("game-hud-slots-ru", Languages.Russian, true);
            yield return WaitFor(() => !_caster.IsCasting, 3f, "cast finished");
            yield return new WaitForSecondsRealtime(0.4f);

            ExecuteEvents.Execute(views.First(v => Field<int>(v, "slot") == 0).gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerDownHandler);
            yield return WaitFor(() => _melee.CooldownRemaining > 0f, 2f, "the touch button of slot 1 swings the weapon");

            _ui.OpenInventory();
            yield return null;
            var screen = Field<InventoryScreen>(_ui, "inventoryScreen");
            Assert.IsTrue(_slots.KnownSpellIds.Contains(CombatIds.Heal), "Heal is a known spell");
            Field<Button[]>(screen, "categoryTabs")[(int)InventoryCategory.Spells].onClick.Invoke();
            yield return null;
            Assert.AreEqual(InventoryCategory.Spells, screen.Category, "the Spells tab lists the known spells");
            var heal = screen.CellOf(CombatIds.Heal);
            Assert.GreaterOrEqual(heal, 0, "Heal has a cell in the Spells tab");
            Field<ItemSlotView[]>(screen, "slots")[heal].Button.onClick.Invoke();
            yield return null;
            var assign = Field<Button[]>(screen, "assignButtons");
            Assert.IsTrue(assign[1].gameObject.activeInHierarchy && assign[1].interactable, "'To slot 2' offered for Heal");
            // Tap-to-assign (the touch path): with Heal selected, a tap on combat slot 2 puts it there.
            Field<ItemSlotView[]>(screen, "combatSlotViews")[1].Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(CombatIds.Heal, _slots.GetState(1).Id, "Heal assigned to slot 2 from the inventory");
            Assert.IsFalse(assign[1].interactable, "'In slot 2' once assigned");
            // The 3D hero lives on the Character page of the inventory (Items / Character / Progression).
            // CharacterPreview builds the model one frame after it is shown (two frames from here).
            screen.ShowPage(InventoryPage.Character);
            var preview = screen.GetComponentInChildren<CharacterPreview>(true);
            yield return null;
            yield return null;
            Assert.IsTrue(preview != null && preview.HasModel, "the inventory shows the 3D hero");
            Assert.AreEqual(1, Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.targetTexture == null && c.enabled),
                "only the main camera renders to the screen");
            yield return Shot("game-inventory-slots-ru", Languages.Russian, false);
            screen.ShowPage(InventoryPage.Items);
            _ui.Resume();
            yield return null;
            Assert.AreEqual(UIState.Hud, _ui.State);
        }

        private IEnumerator FightGoblins()
        {
            Step("6 combat: goblins of spawn.forest_edge via EncounterManager, melee by input");
            var zone = Zone(WorldIds.SpawnForestEdge);
            var main = Quest(WorldIds.MainQuest);
            var defeatIndex = ObjectiveIndex(main, ObjectiveType.Defeat);
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnForestEdge, out var edge));
            yield return Place(edge.position, edge.position + edge.forward);
            yield return WaitFor(() => zone.ActiveCount >= 1, 15f, "goblins from the spawn zone");

            var xpBefore = TotalXp();
            var killed = new List<string>();
            var end = Time.realtimeSinceStartup + 150f;
            var targetFrame = Field<HudScreen>(_ui, "hud").TargetFrame;
            Assert.IsNotNull(targetFrame, "the HUD has the enemy target frame");
            string targetSeen = null;
            var watching = true;
            IEnumerator WatchTarget()
            {
                while (watching)
                {
                    var t = targetFrame.Target;
                    if (t != null && targetSeen == null && targetFrame.GetComponentInChildren<Text>() != null)
                        targetSeen = $"{t.DefaultName} lv {t.Level} hp {t.Health:0}/{t.MaxHealth:0}";
                    yield return null;
                }
            }

            _ui.StartCoroutine(WatchTarget());
            while (killed.Count < 3)
            {
                Assert.Less(Time.realtimeSinceStartup, end, "three goblins killed in time");
                var id = zone.ActiveEncounterIds.Where(i => !_defeated.Any(d => d.EncounterId == i))
                    .OrderBy(i => Enemy(i) != null ? Flat(Enemy(i).Position - _player.transform.position) : 999f).FirstOrDefault();
                if (id == null)
                {
                    yield return null;
                    continue;
                }

                Assert.IsTrue(EncounterIds.IsEncounterId(id), "spawn zone id is <baseId>#<n>: " + id);
                yield return Kill(id, 40f);
                // A sword swing may hit (and kill) more than one goblin: count every defeated goblin.
                killed = _defeated.Where(d => d.EnemyTypeId == WorldIds.GoblinRaider).Select(d => d.EncounterId).ToList();
                var count = main.GetCount(defeatIndex);
                Log($"killed {id}; goblins defeated so far: {string.Join(", ", killed)}; quest kill count {count}");
                Assert.AreEqual(Math.Min(killed.Count, 3), count, "each defeated goblin counts once");
            }

            watching = false;
            Log("target frame showed: " + targetSeen);
            Assert.IsNotNull(targetSeen, "name, level and health shown above the goblin being fought");
            StringAssert.Contains("lv 1", targetSeen, "goblin display level");
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(3, main.GetCount(defeatIndex), "no double count after the kills");
            Assert.AreEqual(killed.Count, killed.Distinct().Count());

            Step("7 XP once per encounter id");
            var events = _defeated.Where(d => killed.Contains(d.EncounterId)).ToList();
            Assert.AreEqual(killed.Count, events.Count, "EnemyDefeated once per encounter");
            foreach (var e in events)
            {
                Assert.AreEqual(25, e.XpGranted, "goblin XP");
                Assert.IsTrue(_prog.State.HasGranted(e.EncounterId));
                Assert.IsFalse(_prog.TryGrantXp(25, e.EncounterId), "a second grant for the same encounter is refused");
            }

            Assert.AreEqual(_defeated.Where(d => d.EnemyTypeId == WorldIds.GoblinRaider).Sum(d => d.XpGranted), TotalXp() - xpBefore,
                "XP grew by exactly the granted amounts");
            Log($"XP after goblins: level {_prog.Snapshot.Level}, xp {_prog.Snapshot.Xp}, total {TotalXp()}");
        }

        private IEnumerator GatherResources()
        {
            Step("8 gathering from real resource nodes (one press = one gather)");
            var main = Quest(WorldIds.MainQuest);
            var gatherIndex = ObjectiveIndex(main, ObjectiveType.Gather);
            var nodes = Object.FindObjectsByType<ResourceNode>().OrderBy(n => n.Logic.ItemId).ThenBy(n => n.name).ToList();
            Assert.AreEqual(7, nodes.Count, "3 wood, 2 stone, 2 iron nodes");
            foreach (var node in nodes)
            {
                yield return DefendAndHeal(4f);
                yield return PlaceNear(node.transform, 1.4f);
                while (node.Logic.IsAvailable)
                {
                    yield return WaitFor(() => _focus.CurrentInteractable == node, 3f, "focus on " + node.name);
                    var before = _inv.GetCount(node.Logic.ItemId);
                    var questBefore = main.StepIndex == 1 ? main.GetCount(gatherIndex) : -1;
                    yield return Tap(GamepadButton.North);
                    yield return null;
                    Assert.AreEqual(before + 1, _inv.GetCount(node.Logic.ItemId), $"one gather from {node.name}");
                    if (questBefore >= 0 && node.Logic.ItemId == WorldIds.Wood && main.StepIndex == 1)
                        Assert.AreEqual(Math.Min(questBefore + 1, 3), main.GetCount(gatherIndex));
                }
            }

            Log($"inventory after gathering: {Items()}");
            Assert.AreEqual(6, _inv.GetCount(WorldIds.Wood));
            Assert.AreEqual(4, _inv.GetCount(WorldIds.Stone));
            Assert.AreEqual(4, _inv.GetCount(WorldIds.IronOre));
            Assert.AreEqual(2, main.StepIndex, "wood and goblins done: return to the elder");
        }

        private IEnumerator TradeAndPotion()
        {
            Step("9 trade: blacksmith -> IVendorScreen; buy and sell");
            var smith = Npc(WorldIds.Blacksmith);
            yield return DefendAndHeal(6f);
            yield return PlaceNear(smith.transform, 2f);
            yield return WaitFor(() => _focus.CurrentInteractable == smith, 3f, "focus on the blacksmith");
            yield return Tap(GamepadButton.North);
            yield return null;
            Assert.AreEqual(UIState.Vendor, _ui.State, "the blacksmith opened the trade screen");
            Assert.AreEqual(WorldIds.Blacksmith, _ui.CurrentVendorNpcId);
            Assert.AreEqual(0f, Time.timeScale, "time paused while trading");

            var vendor = Field<VendorScreen>(_ui, "vendorScreen");
            var gold = _inv.Gold;
            var potions = _inv.GetCount(HealthPotion);
            vendor.Buy(HealthPotion);
            Assert.AreEqual(gold - 15, _inv.Gold, "health potion costs 15");
            Assert.AreEqual(potions + 1, _inv.GetCount(HealthPotion));
            var stone = _inv.GetCount(WorldIds.Stone);
            vendor.Sell(WorldIds.Stone);
            Assert.AreEqual(gold - 15 + 2, _inv.Gold, "stone sells for 2");
            Assert.AreEqual(stone - 1, _inv.GetCount(WorldIds.Stone));
            Log($"trade: gold {gold} -> {_inv.Gold}, potions {potions} -> {_inv.GetCount(HealthPotion)}, stone {stone} -> {_inv.GetCount(WorldIds.Stone)}");
            yield return Shot("game-vendor-ru", Languages.Russian, false);
            _ui.CloseOverlay();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(1f, Time.timeScale);

            Step("9b potion at full HP is refused and not consumed");
            yield return HealToFull(60f);
            potions = _inv.GetCount(HealthPotion);
            yield return Tap(GamepadButton.DpadUp); // UseHealthPotion
            yield return null;
            Assert.AreEqual(potions, _inv.GetCount(HealthPotion), "quick-slot potion at full HP not consumed");
            var result = _ui.RequestUseConsumable(HealthPotion);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, result);
            Assert.AreEqual(potions, _inv.GetCount(HealthPotion), "inventory potion at full HP not consumed");
        }

        private IEnumerator ChooseFaction()
        {
            Step("10 faction: elder -> FactionChoiceRequested -> UI dialogue -> choice");
            var elder = Npc(WorldIds.Elder);
            var main = Quest(WorldIds.MainQuest);
            var xpBefore = TotalXp();
            var gold = _inv.Gold;
            yield return PlaceNear(elder.transform, 2f);
            yield return WaitFor(() => _focus.CurrentInteractable == elder, 3f, "focus on the elder");
            var requested = 0;
            Action onRequested = () => requested++;
            _world.FactionChoiceRequested += onRequested;
            yield return Tap(GamepadButton.North);
            yield return null;
            Assert.AreEqual(0, requested, "the choice waits for the elder's words");
            yield return FinishDialogue(WorldIds.Elder, 4);
            _world.FactionChoiceRequested -= onRequested;
            Assert.AreEqual(1, requested, "FactionChoiceRequested raised once");
            Assert.AreEqual(UIState.FactionChoice, _ui.State, "the UI faction dialogue opened");
            Assert.IsTrue(_world.IsAwaitingFactionChoice);

            // The temporary keys 1/2 must not choose anything any more.
            yield return TapKey(Key.Digit1);
            yield return TapKey(Key.Digit2);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.IsNull(_world.FactionId, "keys 1/2 do not choose a faction");
            Assert.AreEqual(UIState.FactionChoice, _ui.State);

            yield return Shot("game-faction-kk", Languages.Kazakh, false);

            var screen = Field<FactionChoiceScreen>(_ui, "factionChoiceScreen");
            var factionIndex = _world.Factions.Select(f => f.FactionId).ToList().IndexOf(_faction);
            Assert.GreaterOrEqual(factionIndex, 0);
            var card = screen.GetComponentsInChildren<RaceCardView>(true).Single(c => c.name == "FactionCard" + factionIndex);
            Click(card.Button);
            Assert.AreEqual(_faction, screen.SelectedFactionId);
            Click(Field<Button>(screen, "confirmButton"));
            yield return null;

            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(_faction, _world.FactionId);
            Assert.AreEqual(_faction, _prog.State.FactionId, "Progression follows IFactionState");
            Assert.IsTrue(main.IsCompleted, "main quest completed");
            Assert.IsFalse(_world.State.IsRuinsUnlocked, "the faction quest and the scout come first");
            Assert.AreEqual(gold + 50, _inv.Gold, "quest gold reward once");
            Assert.AreEqual(100, TotalXp() - xpBefore, "quest XP reward once");
            Assert.IsTrue(_prog.State.HasGranted(WorldIds.MainQuest));
            Assert.GreaterOrEqual(_prog.Snapshot.Level, 2, "level-up reached (75 + 100 XP)");
            StringAssert.Contains(_prog.Snapshot.Level.ToString(), HudText("levelText"));
            Assert.IsFalse(_world.TryChooseFaction(_faction == WorldIds.IronOrder ? WorldIds.Wildborn : WorldIds.IronOrder), "the faction is chosen once");
            Log($"faction {_world.FactionId}; level {_prog.Snapshot.Level}, xp {_prog.Snapshot.Xp}; gold {_inv.Gold}; next objective {_world.CurrentObjective.QuestId}");
            SwitchLanguage(Languages.Russian);
        }

        private IEnumerator Dungeon()
        {
            Step("11 dungeon: ruins entrance -> FloorTravel -> floor 1 (raiders and skeletons)");
            var entrance = Single<DungeonEntrance>();
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnRuinsEntrance, out var ruins));
            yield return HealToFull(60f);
            yield return Place(ruins.position, entrance.transform.position);
            yield return WaitFor(() => _focus.CurrentInteractable == entrance, 3f, "focus on the ruins entrance");
            Assert.AreEqual(WorldIds.Floor1, entrance.TargetFloorId);
            var v = _player.Vitals;
            yield return Tap(GamepadButton.North);
            yield return WaitForFloor(WorldIds.Floor1);
            var floor = _travel.ActiveFloor;
            Assert.AreEqual(WorldIds.CheckpointRuinsEntrance, _world.State.CheckpointId);
            Assert.IsTrue(SceneManager.GetSceneByPath(FloorPath).isLoaded);
            Assert.AreEqual(v.Health, _player.Vitals.Health, "travel keeps HP");
            Assert.GreaterOrEqual(_player.Vitals.Mana, v.Mana - 0.01f, "travel keeps MP (regen only)");
            Assert.AreEqual(0, Object.FindObjectsByType<MonoBehaviour>().Count(b => b != null && IsTestType(b.GetType())), "no floor test rig in the game");
            yield return Shot("game-dungeon-hud-ru", Languages.Russian, false);

            var gold = _inv.Gold;
            var mana = _inv.GetCount(WorldIds.ManaPotion);
            yield return ClearFloor(floor, WorldIds.Floor1, 4, null);
            var types = floor.RequiredEncounterIds.Select(i => _defeated.First(d => d.EncounterId == i).EnemyTypeId).Distinct().OrderBy(t => t).ToList();
            CollectionAssert.AreEqual(new[] { WorldIds.GoblinRaider, WorldIds.SkeletonGuard }, types, "floor 1 mixes raiders and skeletons");
            Assert.AreEqual(gold + 40, _inv.Gold, "floor 1 reward gold");
            Assert.AreEqual(mana + 1, _inv.GetCount(WorldIds.ManaPotion), "floor 1 reward mana potion");
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_2", _world.CurrentObjective.TextKey);

            Step("11b save inside the floor -> load -> respawn point");
            _ui.OpenPause();
            _ui.SaveFromPause();
            _ui.Resume();
            StringAssert.Contains("\"hasPosition\": false", File.ReadAllText(_savePath).Replace("\"hasPosition\":false", "\"hasPosition\": false"),
                "a save inside a floor stores no position");
            _ui.ContinueGame();
            yield return WaitFor(() => !SceneManager.GetSceneByPath(FloorPath).isLoaded, 10f, "floor scene unloaded after the load");
            Assert.IsFalse(_travel.IsInFloor);
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.CheckpointRuinsEntrance, out var checkpoint));
            Assert.Less(Flat(_player.transform.position - checkpoint.position), 0.5f, "loaded at checkpoint.ruins_entrance");
            AssertCameraBehindPlayer("after loading a save made inside the floor");
            Assert.IsTrue(_world.State.IsFloorCleared(WorldIds.Floor1), "cleared floor stays cleared");
            Assert.AreEqual(gold + 40, _inv.Gold, "the floor reward is not granted again by a load");

            Step("11c the entrance now leads to floor 2; leave by the exit stairs, then a new run");
            yield return WaitFor(() => _focus.CurrentInteractable == entrance, 3f, "focus on the ruins entrance again");
            Assert.AreEqual(WorldIds.Floor2, entrance.TargetFloorId, "the first floor that is not cleared");
            yield return Tap(GamepadButton.North);
            yield return WaitForFloor(WorldIds.Floor2);
            floor = _travel.ActiveFloor;
            var firstRun = floor.RequiredEncounterIds.ToList();
            yield return WaitFor(() => firstRun.All(i => _enc.IsActive(i)), 10f, "floor 2 enemies to spawn");
            var exit = Field<Transform>(floor, "exitPoint");
            yield return null;
            _player.Teleport(exit.position, exit.rotation);
            yield return WaitFor(() => !_travel.IsInFloor, 5f, "exit stairs");
            yield return WaitFor(() => !SceneManager.GetSceneByPath(GameSceneBuilderFloor(2)).isLoaded, 10f, "floor 2 scene unloaded");
            Assert.Less(Flat(_player.transform.position - ruins.position), 0.5f, "back in the village at spawn.ruins_entrance");
            Assert.IsFalse(firstRun.Any(i => _enc.IsActive(i)), "leaving returns the floor's enemies without rewards");
            Assert.IsFalse(_world.State.IsFloorCleared(WorldIds.Floor2));

            Step("11d floor 2: skeletons, goblin shamans and the warchief (mini-boss)");
            yield return HealToFull(60f);
            yield return WaitFor(() => _focus.CurrentInteractable == entrance, 3f, "focus on the ruins entrance");
            yield return Tap(GamepadButton.North);
            yield return WaitForFloor(WorldIds.Floor2);
            floor = _travel.ActiveFloor;
            CollectionAssert.IsEmpty(floor.RequiredEncounterIds.Intersect(firstRun), "a new run asks for new encounter IDs");
            gold = _inv.Gold;
            yield return ClearFloor(floor, WorldIds.Floor2, 5, "game-boss-warchief-ru");
            Assert.AreEqual(gold + 80, _inv.Gold, "floor 2 reward gold");
            Assert.AreEqual(1, _inv.GetCount(WorldIds.RuneStaff), "floor 2 reward: rune staff");
            if (_magic) yield return EquipMagicWeapon(WorldIds.RuneStaff); // the mage takes the stronger staff to the guardian
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_3", _world.CurrentObjective.TextKey);
            Assert.IsTrue(_ui.WorldMap.Markers.Any(m => m.Kind == MapMarkerKind.Stairs && m.Id == WorldIds.Floor3), "minimap: the stairs down");

            Step("11e stairs down -> floor 3: shamans and the Ruins Guardian (final boss)");
            yield return HealToFull(60f);
            var next = Field<Transform>(floor, "nextFloorPoint");
            _player.Teleport(next.position, next.rotation);
            yield return WaitForFloor(WorldIds.Floor3);
            floor = _travel.ActiveFloor;
            var completed = 0;
            Action onCompleted = () => completed++;
            _world.GameCompleted += onCompleted;
            yield return ClearFloor(floor, WorldIds.Floor3, 3, "game-boss-guardian-ru");
            _world.GameCompleted -= onCompleted;
            Assert.AreEqual(1, completed, "GameCompleted once");
            Assert.IsTrue(_world.IsGameCompleted);
            Assert.IsTrue(Quest(WorldIds.RuinsQuest).IsCompleted, "the ruins quest is completed");
            yield return WaitFor(() => !Object.FindObjectsByType<EnemyController>().Any(e => e != null && e.isActiveAndEnabled && e.Health != null &&
                    e.Health.IsAlive && e.EncounterId != null && e.EncounterId.StartsWith(WorldIds.Floor3 + ".", StringComparison.Ordinal)),
                3f, "the guardian's adds to leave with it");

            Step("12 victory screen");
            yield return WaitFor(() => _ui.State == UIState.Victory, 8f, "the victory screen");
            Assert.AreEqual(0f, Time.timeScale, "game time paused on the victory screen");
            var victory = Field<VictoryScreen>(_ui, "victoryScreen");
            Assert.IsNotEmpty(victory.SummaryText);
            Log("victory summary: " + victory.SummaryText.Replace("\n", " / "));
            yield return Shot("game-victory-kk", Languages.Kazakh, false);
            yield return Shot("game-victory-ru", Languages.Russian, false);
            Click(victory.ContinueButton);
            yield return null;
            Assert.AreEqual(UIState.Hud, _ui.State, "continue exploring after the victory");
            Assert.AreEqual(1f, Time.timeScale);

            Step("12b back up the far stairs, the elder's last words");
            var up = Field<Transform>(floor, "nextFloorPoint");
            _player.Teleport(up.position, up.rotation);
            yield return WaitFor(() => !_travel.IsInFloor, 5f, "the stairs up");
            yield return WaitFor(() => !SceneManager.GetSceneByPath(GameSceneBuilderFloor(3)).isLoaded, 10f, "floor 3 scene unloaded");
            Assert.Less(Flat(_player.transform.position - ruins.position), 0.5f, "back at spawn.ruins_entrance");
            Assert.AreEqual(WorldIds.Floor3, entrance.TargetFloorId, "all cleared: the entrance leads to the last floor");
            yield return TalkTo(WorldIds.Elder, 3, "game-dialogue-victory-ru", Languages.Russian);
            Assert.AreEqual(UIState.Hud, _ui.State, "the victory screen is shown only once");
        }

        private static string GameSceneBuilderFloor(int n) => $"Assets/_Project/Dungeons/Scenes/Ruins_Floor{n}.unity";

        // ------------------------------------------------------------------ story (Docs/STORY_AND_CONTENT.md)

        /// <summary>Clicks a whole NPC conversation through with the dialogue panel's Next button.</summary>
        private IEnumerator FinishDialogue(string npcId, int expectedLines, string shot = null, string language = null)
        {
            yield return WaitFor(() => _ui.State == UIState.Dialogue, 3f, "the dialogue of " + npcId);
            var dialogue = _ui.CurrentDialogue;
            Assert.IsNotNull(dialogue);
            Assert.AreEqual(npcId, dialogue.NpcId);
            Assert.AreEqual(expectedLines, dialogue.Lines.Count, "lines of the conversation with " + npcId);
            Assert.AreEqual(0f, Time.timeScale, "game time is paused while talking");
            var screen = Field<DialogueScreen>(_ui, "dialogueScreen");
            if (shot != null) yield return Shot(shot, language, false);
            for (var i = 0; i < expectedLines; i++)
            {
                Assert.AreEqual(UIState.Dialogue, _ui.State, $"line {i + 1} of {expectedLines} shown");
                Assert.AreEqual(i, _ui.DialogueLineIndex);
                Assert.IsNotEmpty(screen.LineText);
                StringAssert.DoesNotContain(".line.", screen.LineText, "localized line, not a key");
                Assert.IsNotEmpty(screen.SpeakerText);
                Click(screen.NextButton);
                yield return null;
            }

            Assert.AreNotEqual(UIState.Dialogue, _ui.State, "the conversation closed after its last line");
            Log($"dialogue with {npcId}: {expectedLines} lines");
        }

        private IEnumerator TalkTo(string npcId, int expectedLines, string shot = null, string language = null)
        {
            var npc = Npc(npcId);
            yield return DefendAndHeal(6f);
            yield return PlaceNear(npc.transform, 2f);
            yield return WaitFor(() => _focus.CurrentInteractable == npc, 3f, "focus on " + npcId);
            yield return Tap(GamepadButton.North);
            yield return null;
            yield return FinishDialogue(npcId, expectedLines, shot, language);
        }

        /// <summary>One gather press on an available node of <paramref name="itemId"/> (waits for regrowth if all are depleted).</summary>
        private IEnumerator GatherOne(string itemId)
        {
            var nodes = Object.FindObjectsByType<ResourceNode>().Where(n => n.Logic.ItemId == itemId).ToList();
            yield return WaitFor(() => nodes.Any(n => n.Logic.IsAvailable), 70f, itemId + " node to regrow");
            var node = nodes.First(n => n.Logic.IsAvailable);
            yield return DefendAndHeal(5f);
            yield return PlaceNear(node.transform, 1.4f);
            yield return WaitFor(() => _focus.CurrentInteractable == node, 3f, "focus on " + node.name);
            var before = _inv.GetCount(itemId);
            yield return Tap(GamepadButton.North);
            yield return null;
            Assert.AreEqual(before + 1, _inv.GetCount(itemId), "one gather from " + node.name);
        }

        private IEnumerator FactionQuest()
        {
            var leaderId = WorldIds.FactionLeader(_faction);
            var questId = WorldIds.FactionQuest(_faction);
            Step($"10b faction quest {questId}: {leaderId} -> dialogue -> objectives -> reward");
            var quest = Quest(questId);
            Assert.AreEqual(questId, _world.CurrentObjective.QuestId, "the faction quest follows the main quest");
            Assert.IsNull(_world.State.Quests.Find(WorldIds.FactionQuest(_faction == WorldIds.IronOrder ? WorldIds.Wildborn : WorldIds.IronOrder)),
                "the other faction's quest never starts");
            Assert.IsFalse(_world.State.IsRuinsUnlocked, "the ruins wait for the scout");

            var map = _ui.WorldMap;
            Assert.IsNotNull(map, "the HUD reads IWorldMap");
            Assert.IsTrue(map.TryGetObjectiveTarget(out var target));
            Assert.Less(Flat(target - Npc(leaderId).transform.position), 0.5f, "the minimap points at the faction leader");

            yield return TalkTo(leaderId, 4, "game-dialogue-leader-kk", Languages.Kazakh);
            Assert.AreEqual(1, quest.StepIndex, "quest accepted");
            SwitchLanguage(Languages.Russian);

            if (_faction == WorldIds.IronOrder)
            {
                for (var i = 0; i < 3; i++) yield return GatherOne(WorldIds.IronOre);
                Assert.AreEqual(3, quest.GetCount(0), "3 iron ore counted");
                for (var i = 0; i < 2; i++) yield return GatherOne(WorldIds.Stone);
            }
            else
            {
                var zone = Zone(WorldIds.SpawnForestEdge);
                Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnForestEdge, out var edge));
                yield return Place(edge.position, edge.position + edge.forward);
                var end = Time.realtimeSinceStartup + 150f;
                while (quest.StepIndex == 1 && quest.GetCount(0) < 3)
                {
                    Assert.Less(Time.realtimeSinceStartup, end, "three raiders hunted in time");
                    var id = zone.ActiveEncounterIds.Where(i => !_defeated.Any(d => d.EncounterId == i))
                        .OrderBy(i => Enemy(i) != null ? Flat(Enemy(i).Position - _player.transform.position) : 999f).FirstOrDefault();
                    if (id == null)
                    {
                        yield return null;
                        continue;
                    }

                    yield return Kill(id, 40f);
                }

                for (var i = 0; i < 2; i++) yield return GatherOne(WorldIds.Wood);
            }

            Assert.AreEqual(2, quest.StepIndex, "objectives done: return to " + leaderId);
            var gold = _inv.Gold;
            var xp = TotalXp();
            var rewardItem = _faction == WorldIds.IronOrder ? WorldIds.KnightSword : WorldIds.HunterAxe;
            Assert.AreEqual(0, _inv.GetCount(rewardItem));
            yield return TalkTo(leaderId, 2);
            Assert.IsTrue(quest.IsCompleted);
            Assert.AreEqual(1, _inv.GetCount(rewardItem), "the faction weapon reward");
            Assert.AreEqual(gold + 60, _inv.Gold, "faction quest gold once");
            Assert.AreEqual(120, TotalXp() - xp, "faction quest XP once");
            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(rewardItem), "the reward weapon can be equipped");
            Assert.AreEqual(rewardItem, _inv.EquippedWeaponId);
            yield return null;
            Assert.AreEqual(rewardItem, _slots.GetState(0).Id, "combat slot 1 follows the newly equipped weapon");
            Log($"faction quest done: {rewardItem} equipped; level {_prog.Snapshot.Level}; gold {_inv.Gold}");
        }

        /// <summary>
        /// What a player does before the ruins: spend the faction reward on health potions at the blacksmith
        /// (through the trade screen, 15 gold each, keeping 30 gold), so the bosses are fought with potions at hand.
        /// </summary>
        private IEnumerator PrepareForTheRuins()
        {
            if (_magic)
            {
                Step("10d prepare for the ruins as a mage: the magic staff and potions from the blacksmith");
                yield return BuyMagicStaff();
                if (_inv.Gold >= 15) yield return BuyHealthPotions(8, 0);
                yield break;
            }

            Step("10d prepare for the ruins: health potions from the blacksmith");
            yield return BuyHealthPotions(8, 30);
        }

        /// <summary>The mage's choice: the faction gold buys the magic staff (110) at the blacksmith; it goes to combat slot 1.</summary>
        private IEnumerator BuyMagicStaff()
        {
            var smith = Npc(WorldIds.Blacksmith);
            yield return PlaceNear(smith.transform, 2f);
            yield return WaitFor(() => _focus.CurrentInteractable == smith, 3f, "focus on the blacksmith");
            yield return Tap(GamepadButton.North);
            yield return null;
            Assert.AreEqual(UIState.Vendor, _ui.State, "the blacksmith opened the trade screen");
            var gold = _inv.Gold;
            Field<VendorScreen>(_ui, "vendorScreen").Buy(CombatIds.Staff);
            Assert.AreEqual(gold - 110, _inv.Gold, "the magic staff costs 110");
            Assert.AreEqual(1, _inv.GetCount(CombatIds.Staff));
            _ui.CloseOverlay();
            yield return EquipMagicWeapon(CombatIds.Staff);
        }

        private IEnumerator EquipMagicWeapon(string itemId)
        {
            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(itemId), itemId + " can be equipped");
            yield return null;
            Assert.AreEqual(itemId, _slots.GetState(0).Id, "combat slot 1 follows the staff");
            Assert.IsTrue(_inv.TryGetEquippedWeapon(out var weapon));
            Assert.AreEqual(DamageType.Magic, weapon.DamageType, itemId + " deals magic damage");
            Log($"mage: {itemId} equipped (magic {weapon.BaseDamage}, range {weapon.Range}); gold {_inv.Gold}");
        }

        /// <summary>Walks to the blacksmith and buys health potions through the trade screen up to <paramref name="target"/>.</summary>
        private IEnumerator BuyHealthPotions(int target, int keepGold)
        {
            var smith = Npc(WorldIds.Blacksmith);
            yield return PlaceNear(smith.transform, 2f);
            yield return WaitFor(() => _focus.CurrentInteractable == smith, 3f, "focus on the blacksmith");
            yield return Tap(GamepadButton.North);
            yield return null;
            Assert.AreEqual(UIState.Vendor, _ui.State, "the blacksmith opened the trade screen");
            var vendor = Field<VendorScreen>(_ui, "vendorScreen");
            var bought = 0;
            while (_inv.GetCount(HealthPotion) < target && _inv.Gold >= 15 + keepGold)
            {
                var gold = _inv.Gold;
                var potions = _inv.GetCount(HealthPotion);
                vendor.Buy(HealthPotion);
                Assert.AreEqual(gold - 15, _inv.Gold, "health potion costs 15");
                Assert.AreEqual(potions + 1, _inv.GetCount(HealthPotion));
                bought++;
            }

            Assert.Greater(bought, 0, "the faction reward pays for potions");
            _ui.CloseOverlay();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Log($"prepared: bought {bought} health potions, now {_inv.GetCount(HealthPotion)}; gold {_inv.Gold}");
        }

        private IEnumerator ScoutOpensTheRuins()
        {
            Step("10c scout at the ruins gate opens the ruins; minimap");
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.talk_scout", _world.CurrentObjective.TextKey);
            var entrance = Single<DungeonEntrance>();
            Assert.IsFalse(entrance.CanInteract, "sealed until the scout's briefing");
            var map = _ui.WorldMap;
            var ids = map.Markers.Select(m => m.Id).ToList();
            foreach (var npc in new[] { WorldIds.Elder, WorldIds.Blacksmith, WorldIds.Captain, WorldIds.Ranger, WorldIds.Scout })
                CollectionAssert.Contains(ids, npc, "minimap marker of " + npc);
            Assert.IsTrue(map.Markers.Any(m => m.Kind == MapMarkerKind.Dungeon), "minimap marker of the ruins");
            Assert.IsTrue(map.Markers.Any(m => m.Kind == MapMarkerKind.Vendor && m.Id == WorldIds.Blacksmith));
            Assert.IsTrue(map.TryGetObjectiveTarget(out var target));
            Assert.Less(Flat(target - Npc(WorldIds.Scout).transform.position), 0.5f, "the minimap points at the scout");
            var minimap = Field<HudScreen>(_ui, "hud").Minimap;
            Assert.IsNotNull(minimap, "the HUD has the minimap");
            Assert.IsTrue(minimap.isActiveAndEnabled, "the minimap is visible on the HUD");
            Assert.IsNotNull(map.MapTexture, "baked overworld picture");

            yield return TalkTo(WorldIds.Scout, 5, "game-dialogue-scout-ru", Languages.Russian);
            Assert.IsTrue(_world.State.IsRuinsUnlocked);
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_1", _world.CurrentObjective.TextKey);
            Assert.IsTrue(map.TryGetObjectiveTarget(out target));
            Assert.Less(Flat(target - entrance.transform.position), 0.5f, "the minimap points at the ruins");
            yield return Shot("game-minimap-ru", Languages.Russian, false);
        }

        private Dictionary<string, int> _xpByType;

        private int XpOf(string enemyTypeId)
        {
            if (_xpByType == null)
            {
                _xpByType = new Dictionary<string, int>();
                foreach (var guid in AssetDatabase.FindAssets("t:EnemyDefinition", new[] { "Assets/_Project" }))
                {
                    var def = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                    if (def != null) _xpByType[def.Id] = def.XpReward;
                }
            }

            Assert.IsTrue(_xpByType.TryGetValue(enemyTypeId, out var xp), "enemy definition of " + enemyTypeId);
            return xp;
        }

        /// <summary>Kills every required enemy of the running floor (bosses last) and checks XP, gate and quest.</summary>
        private IEnumerator ClearFloor(DungeonFloor floor, string floorId, int expectedEnemies, string bossShot)
        {
            var ids = floor.RequiredEncounterIds.ToList();
            Log($"{floorId} encounter ids: {string.Join(", ", ids)}");
            Assert.AreEqual(expectedEnemies, ids.Count, floorId + " required enemies");
            var pattern = new Regex("^" + Regex.Escape(floorId) + @"\.[a-z]+(_\d+)?#\d+$");
            foreach (var id in ids) Assert.IsTrue(pattern.IsMatch(id), "<floorId>.<slot>#<run>: " + id);
            Assert.AreEqual(1, ids.Select(i => i.Substring(i.IndexOf('#'))).Distinct().Count(), "one run sequence");
            yield return WaitFor(() => ids.All(i => _enc.IsActive(i)), 10f, floorId + " enemies to spawn");

            var bosses = ids.Where(i => Boss(i) != null).ToList();
            var order = ids.Except(bosses).OrderBy(i => Flat(Enemy(i).Position - _player.transform.position)).Concat(bosses).ToList();
            var xpBefore = TotalXp();
            foreach (var id in order)
            {
                if (bosses.Contains(id))
                {
                    var boss = Boss(id);
                    // Like a player: step back to the floor entry and heal up before the boss fight.
                    yield return Place(floor.EntryPose.position, Enemy(id).Position);
                    yield return HealToFull(60f);
                    Log($"boss {id}: final={boss.IsFinalBoss} hp {boss.Health:0}/{boss.MaxHealth:0}, hero HP {_player.Vitals.Health:0}/{_player.Vitals.MaxHealth:0}, potions {_inv.GetCount(HealthPotion)}");
                    yield return PlaceNear(Enemy(id).transform, 4f);
                    yield return WaitFor(() => Field<HudScreen>(_ui, "hud").BossBar.IsShown, 6f, "the boss bar of " + id);
                    if (bossShot != null) yield return Shot(bossShot, Languages.Russian, false);
                    var potionsBefore = _inv.GetCount(HealthPotion);
                    var started = Time.realtimeSinceStartup;
                    yield return Kill(id, 240f);
                    Log($"boss {id} defeated by the {(_magic ? "mage " : "")}{_race} in {Time.realtimeSinceStartup - started:F1} s, " +
                        $"potions used {potionsBefore - _inv.GetCount(HealthPotion)}, hero HP {_player.Vitals.Health:0}/{_player.Vitals.MaxHealth:0}");
                }
                else yield return Kill(id, 90f);
            }

            yield return WaitFor(() => _world.State.IsFloorCleared(floorId), 5f, floorId + " cleared");
            yield return WaitFor(() => floor.IsGateOpen, 5f, floorId + " gate open");
            var events = _defeated.Where(d => ids.Contains(d.EncounterId)).ToList();
            Assert.AreEqual(ids.Count, events.Count, "each required enemy defeated once");
            foreach (var e in events)
            {
                Assert.AreEqual(XpOf(e.EnemyTypeId), e.XpGranted, "XP of " + e.EnemyTypeId);
                Assert.IsFalse(_prog.TryGrantXp(e.XpGranted, e.EncounterId), "a second grant for " + e.EncounterId + " is refused");
            }

            // Summoned adds of the guardian give their own XP: count every defeat since the floor started.
            var since = _defeated.Where(d => d.EncounterId.StartsWith(floorId + ".", StringComparison.Ordinal) && !ids.Contains(d.EncounterId)).Sum(d => d.XpGranted);
            // Clearing the last floor also completes the ruins quest (its XP reward, granted once by World).
            var questXp = floorId == WorldIds.Floor3 ? Quest(WorldIds.RuinsQuest).Definition.RewardXp : 0;
            Assert.AreEqual(events.Sum(e => e.XpGranted) + since + questXp, TotalXp() - xpBefore, "XP once per enemy (+ the ruins quest)");
            Log($"{floorId} cleared: level {_prog.Snapshot.Level}, HP {_player.Vitals.Health:0}/{_player.Vitals.MaxHealth:0}");
        }

        private IBossTarget Boss(string encounterId)
        {
            var enemy = Enemy(encounterId);
            return enemy != null ? enemy.GetComponentInParent<IBossTarget>() ?? enemy.GetComponentInChildren<IBossTarget>() : null;
        }

        private IEnumerator WaitForFloor(string floorId)
        {
            yield return WaitFor(() => _travel.IsInFloor && _travel.ActiveFloorId == floorId && !_travel.IsBusy, 20f, floorId + " to load");
            yield return null;
            Assert.AreEqual(floorId, _world.CurrentFloorId);
            var floor = _travel.ActiveFloor;
            Assert.IsNotNull(floor);
            Assert.Less(Flat(_player.transform.position - floor.EntryPose.position), 1f, "player at the floor entry");
            Assert.AreEqual(floorId + ".name", _ui.WorldMap.AreaNameKey, "the minimap shows the floor");
        }

        private IEnumerator SaveChangeAndLoad()
        {
            Step("12 SaveGame (pause menu)");
            if (_inv.GetCount(HealthPotion) == 0)
            {
                Log("no health potion left after the ruins: buying one for the save/load check");
                yield return BuyHealthPotions(1, 0);
            }

            yield return HealToFull(60f);
            var before = File.GetLastWriteTimeUtc(_savePath);
            _ui.OpenPause();
            _ui.SaveFromPause();
            _ui.Resume();
            Assert.Greater(File.GetLastWriteTimeUtc(_savePath), before, "save written");
            var saved = Capture();
            Log("saved state: " + saved);

            Step("13 change the state, then LoadGame");
            InputSystem.QueueStateEvent(_pad, new GamepadState { leftStick = new Vector2(1f, 0f) });
            InputSystem.Update();
            yield return new WaitForSecondsRealtime(0.8f);
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            InputSystem.Update();
            _player.ApplyDamage(new DamageRequest(30f, DamageType.Physical, CombatTeam.Enemy, null));
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Tap(GamepadButton.DpadUp); // drink a potion
            yield return null;
            Assert.IsTrue(_slots.TryAssign(1, CombatIds.Fireball), "slot 2 changed after the save");
            var changed = Capture();
            Assert.AreNotEqual(saved.Slots, changed.Slots);
            Log("changed state: " + changed);
            Assert.Greater(Flat(changed.Position - saved.Position), 1f, "moved after the save");
            Assert.AreEqual(saved.Potions - 1, changed.Potions, "a potion was spent after the save");

            _ui.ContinueGame();
            yield return null;
            yield return null;
            var loaded = Capture();
            Log("loaded state: " + loaded);
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.Less(Flat(loaded.Position - saved.Position), 0.15f, "position restored");
            Assert.AreEqual(saved.Items, loaded.Items, "inventory restored");
            Assert.AreEqual(saved.Gold, loaded.Gold, "gold restored");
            Assert.AreEqual(saved.Weapon, loaded.Weapon);
            Assert.AreEqual(saved.Race, loaded.Race, "race restored");
            Assert.AreEqual(saved.Level, loaded.Level, "level restored");
            Assert.AreEqual(saved.Xp, loaded.Xp, "XP restored");
            Assert.AreEqual(saved.Quests, loaded.Quests, "quest state restored");
            Assert.AreEqual(saved.Faction, loaded.Faction, "faction restored");
            Assert.AreEqual(_faction, _prog.State.FactionId, "faction modifiers restored");
            Assert.AreEqual(saved.Cleared, loaded.Cleared, "cleared floor restored");
            Assert.AreEqual(saved.Checkpoint, loaded.Checkpoint);
            Assert.AreEqual(saved.Sequence, loaded.Sequence, "encounter sequence restored");
            Assert.IsTrue(_prog.State.HasGranted(WorldIds.MainQuest), "grantedXpIds restored (quest reward)");
            Assert.IsFalse(_prog.TryGrantXp(100, WorldIds.MainQuest), "the quest XP cannot be granted again after a load");
            Assert.AreEqual(saved.Health, loaded.Health, 0.01f, "HP restored");
            Assert.AreEqual(saved.Slots, loaded.Slots, "combat slot assignments restored");
            AssertCameraBehindPlayer("after LoadGame");
            yield return Shot("game-after-load-ru", Languages.Russian, false);
        }

        private IEnumerator DeathAndRetry()
        {
            Step("14 death via IDamageable -> death screen -> 30% resources -> save -> Retry");
            var counts = new[] { WorldIds.Wood, WorldIds.Stone, WorldIds.IronOre }.ToDictionary(i => i, i => _inv.GetCount(i));
            var expected = counts.ToDictionary(c => c.Key, c => (int)Math.Floor(c.Value * 0.3));
            var gold = _inv.Gold;
            var saveTime = File.GetLastWriteTimeUtc(_savePath);
            Log("resources before death: " + string.Join(", ", counts.Select(c => $"{c.Key} {c.Value} (-{expected[c.Key]})")));

            _player.ApplyDamage(new DamageRequest(100000f, DamageType.Physical, CombatTeam.Enemy, null));
            yield return WaitFor(() => _ui.State == UIState.Death, 3f, "death screen");
            Assert.IsFalse(_player.IsAlive);
            Assert.IsTrue(_death.Coordinator.IsAwaitingRetry);
            Assert.AreEqual(1, _death.Coordinator.DeathsHandled);
            Assert.AreEqual(0f, Time.timeScale, "game time is paused on the death screen (enemies stop acting)");
            foreach (var c in counts) Assert.AreEqual(c.Value - expected[c.Key], _inv.GetCount(c.Key), "30% of " + c.Key + " lost");
            Assert.AreEqual(gold, _inv.Gold, "gold is not a resource");
            var losses = _death.Coordinator.LastLosses.ToDictionary(l => l.ItemId, l => l.Quantity);
            foreach (var e in expected.Where(e => e.Value > 0)) Assert.AreEqual(e.Value, losses[e.Key]);
            Assert.AreEqual(expected.Count(e => e.Value > 0), losses.Count);
            Assert.Greater(File.GetLastWriteTimeUtc(_savePath), saveTime, "the game was saved after the death");

            var deathScreen = Field<DeathScreen>(_ui, "deathScreen");
            yield return Shot("game-death-kk", Languages.Kazakh, false);
            foreach (var e in expected.Where(e => e.Value > 0)) StringAssert.Contains(_ui.ItemName(e.Key), deathScreen.LossText, "loss line for " + e.Key);
            Log("death screen text: " + deathScreen.LossText.Replace("\n", " / "));

            yield return new WaitForSecondsRealtime(1f);
            _player.ApplyDamage(new DamageRequest(50f, DamageType.Physical, CombatTeam.Enemy, null));
            yield return null;
            Assert.AreEqual(1, _death.Coordinator.DeathsHandled, "the penalty is applied once");
            foreach (var c in counts) Assert.AreEqual(c.Value - expected[c.Key], _inv.GetCount(c.Key), "no second loss of " + c.Key);

            Click(deathScreen.RetryButton);
            yield return WaitFor(() => _player.IsAlive, 3f, "respawn after Retry");
            yield return null;
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(1f, Time.timeScale, "game time runs again after Retry");
            AssertCameraBehindPlayer("after Retry");
            var v = _player.Vitals;
            Assert.AreEqual(v.MaxHealth, v.Health, "full HP after Retry");
            Assert.AreEqual(v.MaxMana, v.Mana, "full MP after Retry");
            Assert.AreEqual(WorldIds.CheckpointRuinsEntrance, _world.State.RespawnPointId);
            Assert.IsTrue(_world.TryGetSpawnPose(_world.State.RespawnPointId, out var respawn));
            Assert.Less(Flat(_player.transform.position - respawn.position), 0.5f, "respawned at checkpoint.ruins_entrance");
            Assert.IsFalse(_death.Coordinator.IsAwaitingRetry);
            SwitchLanguage(Languages.Russian);
        }

        // ------------------------------------------------------------------ combat helpers

        private EnemyController Enemy(string encounterId) =>
            Object.FindObjectsByType<EnemyController>().FirstOrDefault(e => e != null && e.isActiveAndEnabled && e.EncounterId == encounterId);

        private IEnumerator Kill(string encounterId, float timeout)
        {
            var end = Time.realtimeSinceStartup + timeout;
            var started = Time.realtimeSinceStartup;
            var swings = 0;
            var hits = 0;
            var dealt = 0f;
            var hpStart = _player.Vitals.Health;
            Action<IDamageable, DamageResult> onHit = (_, r) =>
            {
                hits++;
                dealt += r.Applied;
            };
            _melee.TargetHit += onHit;
            try
            {
                while (!_defeated.Any(d => d.EncounterId == encounterId))
                {
                    yield return KillStep(encounterId, end);
                    swings++;
                }
            }
            finally
            {
                _melee.TargetHit -= onHit;
            }

            Log($"killed {encounterId} in {Time.realtimeSinceStartup - started:F1} s: {swings} presses, {hits} weapon hits, " +
                $"{dealt:0} damage ({(hits > 0 ? dealt / hits : 0f):0.0} per hit); hero HP {hpStart:0} -> {_player.Vitals.Health:0}");
        }

        private IEnumerator KillStep(string encounterId, float end)
        {
            Assert.IsTrue(_player.IsAlive, "player alive while fighting " + encounterId);
            Assert.Less(Time.realtimeSinceStartup, end, "killed " + encounterId + " in time");
            var enemy = Enemy(encounterId);
            if (enemy == null || !enemy.Health.IsAlive)
            {
                yield return null;
                yield break;
            }

            yield return HealIfNeeded();
            // Stand just outside the enemy's body: 1.1 m for normal enemies, more for the scaled-up bosses.
            var agent = enemy.GetComponent<NavMeshAgent>();
            var bodyRadius = agent != null ? agent.radius * Mathf.Abs(enemy.transform.lossyScale.x) : 0.35f;
            var standOff = 1.1f + Mathf.Max(0f, bodyRadius - 0.35f);
            var to = enemy.Position - _player.transform.position;
            to.y = 0f;
            // The mage opens from range and only closes in when out of reach; it never steps back from an enemy
            // (a teleporting retreat would make the magic run easier than a real player has it).
            var replace = _magic
                ? to.magnitude > standOff + 3.5f
                : to.magnitude > standOff + 0.4f || to.magnitude < standOff - 0.7f;
            if (_magic) standOff += 3f;
            if (replace)
            {
                var dir = to.sqrMagnitude > 0.01f ? to.normalized : _player.transform.forward;
                yield return Place(enemy.Position - dir * standOff, enemy.Position);
            }

            _motor.FaceDirection(enemy.Position - _player.transform.position);
            yield return Tap(GamepadButton.West);
            yield return new WaitForSecondsRealtime(0.25f);
        }

        /// <summary>Kills goblins that came closer than <paramref name="radius"/> and heals, so the next step starts safe.</summary>
        private IEnumerator DefendAndHeal(float radius)
        {
            for (var guard = 0; guard < 6; guard++)
            {
                var near = Object.FindObjectsByType<EnemyController>()
                    .Where(e => e != null && e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive && !string.IsNullOrEmpty(e.EncounterId))
                    .FirstOrDefault(e => Flat(e.Position - _player.transform.position) < radius);
                if (near == null) break;
                Log("defending against " + near.EncounterId);
                yield return Kill(near.EncounterId, 40f);
            }

            yield return HealIfNeeded();
        }

        private IEnumerator HealIfNeeded()
        {
            var v = _player.Vitals;
            if (v.Health >= v.MaxHealth * 0.5f) yield break;
            if (!_caster.IsCasting && _caster.HealCooldownRemaining <= 0f && v.Mana >= _caster.Heal.ManaCost)
            {
                yield return Tap(GamepadButton.RightShoulder); // combat slot 2 = Heal (assigned in the inventory)
                yield return new WaitForSecondsRealtime(0.5f);
            }
            else if (v.Health < v.MaxHealth * 0.35f && _inv.GetCount(HealthPotion) > 0)
            {
                yield return Tap(GamepadButton.DpadUp); // UseHealthPotion
                Log($"emergency potion at HP {v.Health}/{v.MaxHealth}");
            }
        }

        private IEnumerator HealToFull(float timeout)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (_player.Vitals.Health < _player.Vitals.MaxHealth)
            {
                Assert.Less(Time.realtimeSinceStartup, end, "healed to full HP in time");
                var v = _player.Vitals;
                if (!_caster.IsCasting && _caster.HealCooldownRemaining <= 0f && v.Mana >= _caster.Heal.ManaCost)
                {
                    yield return Tap(GamepadButton.RightShoulder); // combat slot 2 = Heal
                }

                yield return new WaitForSecondsRealtime(0.4f);
            }
        }

        // ------------------------------------------------------------------ movement / input helpers

        private IEnumerator PlaceNear(Transform target, float distance)
        {
            var from = _player.transform.position - target.position;
            from.y = 0f;
            if (from.sqrMagnitude < 0.01f) from = Vector3.back;
            yield return Place(target.position + from.normalized * distance, target.position);
        }

        private IEnumerator Place(Vector3 target, Vector3 lookAt)
        {
            var pos = NavMesh.SamplePosition(target, out var hit, 4f, NavMesh.AllAreas) ? hit.position : target;
            var dir = lookAt - pos;
            dir.y = 0f;
            var rot = dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : _player.transform.rotation;
            _player.Teleport(pos, rot);
            yield return null;
            yield return null;
        }

        private IEnumerator Tap(GamepadButton button)
        {
            InputSystem.QueueStateEvent(_pad, new GamepadState().WithButton(button));
            InputSystem.Update();
            yield return null; // exactly one frame sees WasPressedThisFrame
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            InputSystem.Update();
        }

        private IEnumerator TapKey(Key key)
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(key));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            InputSystem.Update();
        }

        private static void Click(Button button)
        {
            Assert.IsNotNull(button);
            Assert.IsTrue(button.isActiveAndEnabled && button.interactable, button.name + " is clickable");
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        }

        /// <summary>After a teleport/respawn/load the orbit camera must look at the player's back, not at the face.</summary>
        private void AssertCameraBehindPlayer(string when)
        {
            var toPlayer = _player.transform.position - _cam.transform.position;
            toPlayer.y = 0f;
            var dot = Vector3.Dot(toPlayer.normalized, _player.transform.forward);
            Log($"camera {when}: dot(camera->player, player forward) = {dot:F3}");
            Assert.Greater(dot, 0.9f, "camera is behind the player " + when);
        }

        private static IEnumerator WaitFor(Func<bool> condition, float timeout, string what)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
            }
        }

        // ------------------------------------------------------------------ screenshots

        /// <summary>
        /// Renders the game camera with the screen-space canvases placed in front of it (UITestSceneBuilder.Shot technique),
        /// 1280x720, into Logs/Screenshots. Everything is restored in the same frame.
        /// </summary>
        private IEnumerator Shot(string name, string language, bool showMobileControls)
        {
            var previousMode = Field<MobileControlsVisibility.Mode>(_mobile, "mode");
            SwitchLanguage(language);
            _ui.RefreshVisible();
            if (showMobileControls) _mobile.SetMode(MobileControlsVisibility.Mode.AlwaysShow);
            yield return null;
            yield return null;

            if (_race != Orc) name += "-" + _race.Substring(_race.IndexOf('.') + 1);
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Screenshots"));
            Directory.CreateDirectory(dir);
            var canvases = Object.FindObjectsByType<Canvas>()
                .Where(c => c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && c.isActiveAndEnabled)
                .OrderBy(c => c.sortingOrder).ToList();
            var saved = canvases.Select(c => new CanvasState(c)).ToList();
            try
            {
                for (var i = 0; i < canvases.Count; i++) PlaceCanvasInFrontOf(canvases[i], _cam, 0.3f - 0.02f * i);
                Render(dir, name, true);
            }
            finally
            {
                foreach (var s in saved) s.Restore();
                _cam.ResetAspect();
            }

            if (showMobileControls) _mobile.SetMode(previousMode);
            _shots.Add(name + ".png");
        }

        /// <summary>
        /// Changes the game language. A banner shown before the switch keeps its old text (players change the language in
        /// the settings screen, never with a banner on screen), so it is hidden to keep each screenshot in one language.
        /// </summary>
        private void SwitchLanguage(string language)
        {
            if (_loc.Language == language) return;
            foreach (var banner in _ui.GetComponentsInChildren<MessageBanner>(true)) banner.Hide();
            _loc.Service.SetLanguage(language);
        }

        private static void PlaceCanvasInFrontOf(Canvas canvas, Camera camera, float distance)
        {
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = (RectTransform)canvas.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(1920f, 1080f);
            var height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            rect.localScale = Vector3.one * (height / 1080f);
            rect.SetPositionAndRotation(camera.transform.position + camera.transform.forward * distance, camera.transform.rotation);
        }

        private void Render(string dir, string name, bool warmUp)
        {
            const int width = 1280;
            const int height = 720;
            Canvas.ForceUpdateCanvases();
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previousTarget = _cam.targetTexture;
            _cam.targetTexture = target;
            _cam.aspect = (float)width / height;
            if (warmUp) _cam.Render(); // shader variants compile synchronously on the first render
            _cam.Render();
            _cam.targetTexture = previousTarget;

            var previousActive = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), texture.EncodeToPNG());
            Object.Destroy(texture);
        }

        private sealed class CanvasState
        {
            private readonly Canvas _canvas;
            private readonly RenderMode _mode;
            private readonly Camera _camera;
            private readonly bool _scalerEnabled;
            private readonly Vector2 _pivot, _size;
            private readonly Vector3 _scale, _position;
            private readonly Quaternion _rotation;

            public CanvasState(Canvas canvas)
            {
                _canvas = canvas;
                _mode = canvas.renderMode;
                _camera = canvas.worldCamera;
                var scaler = canvas.GetComponent<CanvasScaler>();
                _scalerEnabled = scaler != null && scaler.enabled;
                var rect = (RectTransform)canvas.transform;
                _pivot = rect.pivot;
                _size = rect.sizeDelta;
                _scale = rect.localScale;
                _position = rect.position;
                _rotation = rect.rotation;
            }

            public void Restore()
            {
                var rect = (RectTransform)_canvas.transform;
                rect.pivot = _pivot;
                rect.sizeDelta = _size;
                rect.localScale = _scale;
                rect.SetPositionAndRotation(_position, _rotation);
                _canvas.renderMode = _mode;
                _canvas.worldCamera = _camera;
                var scaler = _canvas.GetComponent<CanvasScaler>();
                if (scaler != null) scaler.enabled = _scalerEnabled;
            }
        }

        // ------------------------------------------------------------------ state capture

        private sealed class State
        {
            public Vector3 Position;
            public string Items, Weapon, Race, Quests, Faction, Cleared, Checkpoint, Slots;
            public int Gold, Level, Xp, Sequence, Potions;
            public float Health, Mana;

            public override string ToString() =>
                $"pos {Position:F2}; items [{Items}]; gold {Gold}; weapon {Weapon}; {Race} L{Level} xp {Xp}; HP {Health} MP {Mana}; " +
                $"quests [{Quests}]; faction {Faction}; cleared {Cleared}; checkpoint {Checkpoint}; seq {Sequence}; slots [{Slots}]";
        }

        private State Capture()
        {
            var snap = _prog.Snapshot;
            var world = _world.State;
            return new State
            {
                Position = _player.transform.position,
                Items = Items(),
                Gold = _inv.Gold,
                Weapon = _inv.EquippedWeaponId,
                Race = snap.RaceId,
                Level = snap.Level,
                Xp = snap.Xp,
                Health = _player.Vitals.Health,
                Mana = _player.Vitals.Mana,
                Potions = _inv.GetCount(HealthPotion),
                Quests = string.Join("; ", world.Quests.Quests.Select(q =>
                    $"{q.QuestId} step {q.StepIndex} done {q.IsCompleted} counts {string.Join("/", Enumerable.Range(0, QuestProgress.MaxObjectivesPerStep).Select(q.GetCount))}")),
                Faction = world.FactionId,
                Cleared = world.HighestClearedFloorId,
                Checkpoint = world.CheckpointId,
                Sequence = world.NextEncounterSequence,
                Slots = $"{_slots.GetState(0).Id} | {_slots.GetState(1).Id}",
            };
        }

        private string Items() => string.Join(", ", _inv.Items.OrderBy(i => i.ItemId).Select(i => $"{i.ItemId} x{i.Quantity}"));

        private int TotalXp()
        {
            var snap = _prog.Snapshot;
            return _prog.State.Curve.TotalXpForLevel(snap.Level) + snap.Xp;
        }

        private QuestProgress Quest(string questId)
        {
            var q = _world.State.Quests.Find(questId);
            Assert.IsNotNull(q, questId);
            return q;
        }

        private static int ObjectiveIndex(QuestProgress quest, ObjectiveType type)
        {
            var step = quest.CurrentStep;
            Assert.IsNotNull(step);
            for (var i = 0; i < step.Objectives.Count; i++)
            {
                if (step.Objectives[i].Type == type) return i;
            }

            Assert.Fail($"no {type} objective in {quest.QuestId} step {quest.StepIndex}");
            return -1;
        }

        private EnemySpawnZone Zone(string spawnId) => Object.FindObjectsByType<EnemySpawnZone>().Single(z => z.SpawnId == spawnId);

        private NpcInteractable Npc(string npcId) => Object.FindObjectsByType<NpcInteractable>().Single(n => n.NpcId == npcId);

        private string HudText(string field)
        {
            var hud = Field<HudScreen>(_ui, "hud");
            return Field<Text>(hud, field).text;
        }

        // ------------------------------------------------------------------ misc

        private static T Single<T>() where T : Object
        {
            var all = Object.FindObjectsByType<T>();
            Assert.AreEqual(1, all.Length, $"exactly one {typeof(T).Name} in the running game");
            return all[0];
        }

        private static bool IsTestType(Type type)
        {
            var ns = type.Namespace ?? string.Empty;
            return ns.EndsWith(".Testing", StringComparison.Ordinal) || type.Name.StartsWith("Stub", StringComparison.Ordinal) ||
                   type.Name == "PlayerTestDebugKeys" || type.Name == "StandaloneTestRig";
        }

        private static FieldInfo FieldInfoOf(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f != null) return f;
            }

            Assert.Fail($"{type.Name}.{name} not found");
            return null;
        }

        private static T Field<T>(object owner, string name) => (T)FieldInfoOf(owner.GetType(), name).GetValue(owner);

        private static void SetField(object owner, string name, object value) => FieldInfoOf(owner.GetType(), name).SetValue(owner, value);

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private void Step(string what)
        {
            _step++;
            Log($"STEP {_step}: {what}");
        }

        private static void Log(string message) => Debug.Log("GAME_LOOP " + message);

        private void Soft(bool ok, string problem)
        {
            if (ok) return;
            _soft.Add(problem);
            Debug.Log("GAME_LOOP SOFT_FAIL " + problem);
        }

        private void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Warning) _warnings.Add(condition);
            else if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errors.Add(condition);
        }

        private sealed class FileStamp
        {
            public readonly string Path;
            private readonly bool _exists;
            private readonly DateTime _time;
            private readonly long _length;

            public FileStamp(string path)
            {
                Path = path;
                _exists = File.Exists(path);
                if (!_exists) return;
                _time = File.GetLastWriteTimeUtc(path);
                _length = new FileInfo(path).Length;
            }

            public bool Unchanged()
            {
                if (!_exists) return !File.Exists(Path);
                return File.Exists(Path) && File.GetLastWriteTimeUtc(Path) == _time && new FileInfo(Path).Length == _length;
            }
        }
    }
}
#endif
