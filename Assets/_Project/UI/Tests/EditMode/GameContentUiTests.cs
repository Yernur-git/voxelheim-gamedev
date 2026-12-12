using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;
using Voxelheim.Services;
using Voxelheim.UI.Testing;

namespace Voxelheim.UI.Tests
{
    /// <summary>
    /// Stage 6 UI in the generated UITest scene (edit mode, no save file is written): the NPC dialogue panel
    /// (<see cref="IDialogueScreen"/>), the victory screen, the minimap, the boss bar and the race damage bonuses.
    /// Time scale and real-time delays are covered by the play mode smoke test.
    /// </summary>
    public class GameContentUiTests
    {
        private const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";
        private Scene _scene;
        private GameUIController _ui;
        private StubPlayerCharacter _player;
        private StubWorldProgress _world;
        private StubWorldMap _map;
        private LocalizationProvider _localization;
        private readonly List<ICombatTarget> _registered = new List<ICombatTarget>();

        [SetUp]
        public void SetUp()
        {
            UILayoutMode.ForceTouch = false;
            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Assert.IsTrue(_scene.IsValid(), "Build the UI test scene first (Voxelheim > UI > Stage 6).");
            foreach (var root in _scene.GetRootGameObjects())
            {
                if (_ui == null) _ui = root.GetComponentInChildren<GameUIController>(true);
                if (_player == null) _player = root.GetComponentInChildren<StubPlayerCharacter>(true);
                if (_world == null) _world = root.GetComponentInChildren<StubWorldProgress>(true);
                if (_map == null) _map = root.GetComponentInChildren<StubWorldMap>(true);
                if (_localization == null) _localization = root.GetComponentInChildren<LocalizationProvider>(true);
            }

            Assert.IsNotNull(_ui);
            Assert.IsNotNull(_player);
            Assert.IsNotNull(_world);
            Assert.IsNotNull(_map, "the stage 6 migration adds a StubWorldMap to the test scene");
            _ui.Initialize();
            // Edit mode never calls OnEnable on an opened scene: subscribe to the stubs' events (GameCompleted, ...)
            // the way OnEnable does in play mode; TearDown unsubscribes.
            SubscriptionMethod("Subscribe").Invoke(_ui, null);
        }

        private static MethodInfo SubscriptionMethod(string name) =>
            typeof(GameUIController).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new System.MissingMethodException(nameof(GameUIController), name);

        [TearDown]
        public void TearDown()
        {
            if (_ui != null) SubscriptionMethod("Unsubscribe").Invoke(_ui, null);
            foreach (var target in _registered) CombatTargets.Unregister(target);
            _registered.Clear();
            UILayoutMode.ForceTouch = null;
            if (_localization != null) _localization.Service.SetLanguage(Languages.English);
            if (_scene.IsValid()) EditorSceneManager.CloseScene(_scene, true);
        }

        // ---- dialogue (IDialogueScreen) -------------------------------------------------------------

        private static DialogueInfo Elder(int lines = 3)
        {
            var list = new List<DialogueLine>();
            for (var i = 0; i < lines; i++) list.Add(new DialogueLine("npc.elder.name", i == 1 ? "ui.victory.epilogue" : "ui.debug.sample_objective"));
            return new DialogueInfo("npc.elder", list);
        }

        [Test]
        public void Dialogue_opens_only_from_the_plain_hud()
        {
            IDialogueScreen screen = _ui;
            _ui.ShowState(UIState.Hud);
            Assert.IsFalse(screen.TryOpenDialogue(null));
            Assert.IsFalse(screen.TryOpenDialogue(new DialogueInfo("npc.elder", new DialogueLine[0])), "no lines");
            Assert.AreEqual(UIState.Hud, _ui.State);

            Assert.IsTrue(screen.TryOpenDialogue(Elder()));
            Assert.IsTrue(screen.IsDialogueOpen);
            Assert.AreEqual(UIState.Dialogue, _ui.State);
            Assert.IsTrue(Find("Dialogue").activeSelf);
            Assert.IsTrue(Find("Hud").activeSelf, "HUD stays behind the panel");
            Assert.IsFalse(screen.TryOpenDialogue(Elder()), "already open");

            _ui.OpenInventory();
            _ui.OpenPause();
            Assert.IsFalse(_ui.TryOpenVendor("npc.blacksmith"));
            Assert.AreEqual(UIState.Dialogue, _ui.State, "no other overlay opens over the dialogue");
            _ui.CloseDialogue();

            foreach (var state in new[] { UIState.Pause, UIState.Inventory, UIState.MainMenu, UIState.RaceSelect, UIState.Death, UIState.Victory })
            {
                _ui.ShowState(UIState.Hud);
                _ui.ShowState(state);
                Assert.IsFalse(screen.TryOpenDialogue(Elder()), state.ToString());
                Assert.AreEqual(state, _ui.State);
            }

            _ui.ShowState(UIState.Hud);
            Assert.IsTrue(_ui.TryOpenVendor("npc.blacksmith"));
            Assert.IsFalse(screen.TryOpenDialogue(Elder()), "not over the trade screen");
        }

        [Test]
        public void Dialogue_advances_line_by_line_and_reports_its_close_once()
        {
            var closed = new List<string>();
            IDialogueScreen screen = _ui;
            screen.DialogueClosed += closed.Add;
            _ui.ShowState(UIState.Hud);
            Assert.IsTrue(screen.TryOpenDialogue(Elder()));

            var panel = Find("Dialogue").GetComponent<DialogueScreen>();
            Assert.AreEqual(_ui.Loc("npc.elder.name", "npc.elder.name"), panel.SpeakerText);
            Assert.AreEqual(_ui.Loc("ui.debug.sample_objective", "?"), panel.LineText);
            Assert.AreEqual("Next", panel.NextLabel);
            Assert.AreEqual("1 / 3", FindIn("Dialogue", "Progress").GetComponent<Text>().text);

            panel.NextButton.onClick.Invoke();
            Assert.AreEqual(1, _ui.DialogueLineIndex);
            Assert.AreEqual(_ui.Loc("ui.victory.epilogue", "?"), panel.LineText);

            panel.TapCatcher.onClick.Invoke(); // a tap anywhere advances too
            Assert.AreEqual(2, _ui.DialogueLineIndex);
            Assert.AreEqual("Close", panel.NextLabel, "the last line closes");
            CollectionAssert.IsEmpty(closed);

            panel.NextButton.onClick.Invoke();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.IsFalse(screen.IsDialogueOpen);
            Assert.IsNull(_ui.CurrentDialogue);
            CollectionAssert.AreEqual(new[] { "npc.elder" }, closed, "closed once with the NPC ID");

            panel.NextButton.onClick.Invoke();
            _ui.AdvanceDialogue();
            _ui.CloseDialogue();
            _ui.ShowState(UIState.Hud);
            Assert.AreEqual(1, closed.Count, "no second close event");
        }

        [Test]
        public void Dialogue_skip_or_death_closes_it_once()
        {
            var closed = new List<string>();
            _ui.DialogueClosed += closed.Add;
            _ui.ShowState(UIState.Hud);

            Assert.IsTrue(_ui.TryOpenDialogue(Elder()));
            _ui.CloseDialogue(); // Esc / Back skips the rest
            CollectionAssert.AreEqual(new[] { "npc.elder" }, closed);

            Assert.IsTrue(_ui.TryOpenDialogue(new DialogueInfo("npc.scout", new[] { new DialogueLine("", "ui.debug.sample_objective") })));
            Assert.IsFalse(FindIn("Dialogue", "Speaker").activeSelf, "narrator line: no speaker name");
            Assert.AreEqual("Close", Find("Dialogue").GetComponent<DialogueScreen>().NextLabel, "a single line closes at once");
            _ui.ShowDeathScreen(new ItemStack[0]);
            Assert.AreEqual(UIState.Death, _ui.State);
            CollectionAssert.AreEqual(new[] { "npc.elder", "npc.scout" }, closed, "leaving the dialogue any way reports it once");
            _ui.HideDeathScreen();
            Assert.AreEqual(2, closed.Count);
        }

        [Test]
        public void Dialogue_closed_handler_can_open_the_trade_screen()
        {
            _ui.DialogueClosed += npcId => Assert.IsTrue(_ui.TryOpenVendor("npc.blacksmith"), "the UI is back on the HUD when World is told");
            _ui.ShowState(UIState.Hud);
            Assert.IsTrue(_ui.TryOpenDialogue(Elder(1)));
            _ui.AdvanceDialogue();
            Assert.AreEqual(UIState.Vendor, _ui.State);
        }

        [Test]
        public void Dialogue_text_follows_the_language()
        {
            _ui.ShowState(UIState.Hud);
            Assert.IsTrue(_ui.TryOpenDialogue(Elder(2)));
            var panel = Find("Dialogue").GetComponent<DialogueScreen>();
            _localization.Service.SetLanguage(Languages.Russian);
            _ui.RefreshVisible();
            Assert.AreEqual("Далее", panel.NextLabel);
            Assert.AreEqual(_ui.Loc("ui.debug.sample_objective", "?"), panel.LineText);
            _localization.Service.SetLanguage(Languages.Kazakh);
            _ui.RefreshVisible();
            Assert.AreEqual("Әрі қарай", panel.NextLabel);
        }

        // ---- victory -------------------------------------------------------------------------------

        [Test]
        public void Victory_opens_after_the_live_game_completed_event_and_its_delay()
        {
            _ui.ShowState(UIState.Hud);
            _world.CompleteGame();
            Assert.IsTrue(_ui.IsVictoryPending);
            Assert.IsFalse(_ui.TryShowPendingVictory(Time.unscaledTime), "the boss death plays first (delay)");
            Assert.AreEqual(UIState.Hud, _ui.State);

            Assert.IsTrue(_ui.TryShowPendingVictory(Time.unscaledTime + 5f));
            Assert.AreEqual(UIState.Victory, _ui.State);
            Assert.IsTrue(Find("Victory").activeSelf);
            Assert.IsTrue(Find("Hud").activeSelf, "the HUD stays behind");
            Assert.IsFalse(_ui.IsVictoryPending);
            Assert.AreEqual("Victory!", FindIn("Victory", "Title").GetComponent<Text>().text);

            var screen = Find("Victory").GetComponent<VictoryScreen>();
            StringAssert.Contains(_ui.RaceName(), screen.SummaryText);
            StringAssert.Contains("Level: " + _ui.Progression.Snapshot.Level, screen.SummaryText);
            StringAssert.Contains("Faction: none", screen.SummaryText);

            Assert.IsFalse(_ui.TryOpenDialogue(Elder()), "no dialogue over the victory screen");
            screen.ContinueButton.onClick.Invoke();
            Assert.AreEqual(UIState.Hud, _ui.State, "continue exploring");
            Assert.IsFalse(_ui.TryShowPendingVictory(Time.unscaledTime + 100f), "shown once");
        }

        [Test]
        public void Victory_shows_the_faction_and_follows_the_language()
        {
            _world.SetFaction("faction.wildborn");
            _ui.ShowState(UIState.Hud);
            _world.CompleteGame();
            _ui.TryShowPendingVictory(Time.unscaledTime + 5f);
            var screen = Find("Victory").GetComponent<VictoryScreen>();
            StringAssert.Contains("Faction: " + _ui.Loc("faction.wildborn.name", "faction.wildborn"), screen.SummaryText);

            _localization.Service.SetLanguage(Languages.Kazakh);
            _ui.RefreshVisible();
            Assert.AreEqual("Жеңіс!", FindIn("Victory", "Title").GetComponent<Text>().text);
            StringAssert.Contains("Деңгей: ", screen.SummaryText);
        }

        [Test]
        public void Victory_waits_until_the_open_menu_closes()
        {
            _ui.ShowState(UIState.Hud);
            _ui.OpenInventory();
            _world.CompleteGame();
            Assert.IsFalse(_ui.TryShowPendingVictory(Time.unscaledTime + 5f), "not over the inventory");
            Assert.AreEqual(UIState.Inventory, _ui.State);
            _ui.CloseOverlay();
            Assert.IsTrue(_ui.TryShowPendingVictory(Time.unscaledTime + 5f));
            Assert.AreEqual(UIState.Victory, _ui.State);
        }

        [Test]
        public void Victory_is_not_shown_for_a_completed_save_loaded_from_the_menu()
        {
            _ui.ShowState(UIState.MainMenu);
            _world.CompleteGame(); // raised while loading: the menu is still open
            Assert.IsFalse(_ui.IsVictoryPending);
            _world.SetCompletedWithoutEvent(true);
            _ui.ShowState(UIState.Hud);
            Assert.IsFalse(_ui.TryShowPendingVictory(Time.unscaledTime + 100f));
            Assert.AreEqual(UIState.Hud, _ui.State);

            // A pending victory belongs to the session: exiting to the menu drops it.
            _world.SetCompletedWithoutEvent(false);
            _world.CompleteGame();
            Assert.IsTrue(_ui.IsVictoryPending);
            _ui.ShowState(UIState.MainMenu);
            Assert.IsFalse(_ui.IsVictoryPending);
        }

        [Test]
        public void Victory_main_menu_button_exits_to_the_menu()
        {
            // No save file in edit mode tests: without a save coordinator SaveAndExitToMenu only changes the screen.
            var so = new SerializedObject(_ui);
            so.FindProperty("saveCoordinator").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();

            _ui.ShowState(UIState.Hud);
            _world.CompleteGame();
            _ui.TryShowPendingVictory(Time.unscaledTime + 5f);
            Find("Victory").GetComponent<VictoryScreen>().MainMenuButton.onClick.Invoke();
            Assert.AreEqual(UIState.MainMenu, _ui.State);
            Assert.IsFalse(Find("Victory").activeSelf);
        }

        // ---- boss bar ------------------------------------------------------------------------------

        [Test]
        public void Boss_bar_shows_the_engaged_boss_and_hides_otherwise()
        {
            _ui.ShowState(UIState.Hud);
            var hud = Find("Hud").GetComponent<HudScreen>();
            var bar = hud.BossBar;
            Assert.IsNotNull(bar);
            bar.Tick(Time.time);
            Assert.IsFalse(bar.IsShown, "no boss: hidden");

            var boss = Register(new StubBossTarget { LabelPosition = _player.Root.position + new Vector3(0f, 2f, 6f), Health = 1500f, MaxHealth = 2000f });
            bar.Tick(Time.time);
            Assert.IsTrue(bar.IsShown);
            Assert.AreSame(boss, bar.Boss);
            Assert.AreEqual(_ui.Loc(boss.NameKey, boss.DefaultName), bar.NameLabel);
            Assert.AreEqual("Phase 1", bar.PhaseLabel);
            Assert.AreEqual(0.75f, bar.Fill, 1e-4f);
            Assert.AreEqual("1500 / 2000", FindIn("BossBar", "BossValue").GetComponent<Text>().text);

            boss.Phase = 2;
            boss.Health = 500f;
            bar.Tick(Time.time);
            Assert.AreEqual("Phase 2", bar.PhaseLabel);
            Assert.AreEqual(0.25f, bar.Fill, 1e-4f);

            _ui.OpenPause();
            bar.Tick(Time.time);
            Assert.IsFalse(bar.IsShown, "hidden under menus");
            _ui.Resume();

            boss.IsEngaged = false;
            bar.Tick(Time.time);
            Assert.IsFalse(bar.IsShown, "not engaged and not hit recently");
            boss.LastDamagedTime = Time.time;
            bar.Tick(Time.time);
            Assert.IsTrue(bar.IsShown, "recently hit");

            boss.Health = 0f;
            bar.Tick(Time.time);
            Assert.IsFalse(bar.IsShown, "dead");
        }

        [Test]
        public void Target_frame_never_draws_a_boss()
        {
            _ui.ShowState(UIState.Hud);
            Register(new StubBossTarget { LabelPosition = _player.Root.position + new Vector3(0f, 2f, 6f) });
            var frame = Find("TargetFrame").GetComponent<HudTargetFrame>();
            typeof(HudTargetFrame).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(frame, null);
            Assert.IsFalse(frame.Target is IBossTarget, "the boss has the wide bar");
        }

        // ---- minimap -------------------------------------------------------------------------------

        [Test]
        public void Minimap_draws_markers_player_objective_and_area_name()
        {
            _ui.ShowState(UIState.Hud);
            var minimap = Find("Hud").GetComponent<HudScreen>().Minimap;
            Assert.IsNotNull(minimap);
            Assert.AreSame(_map, _ui.WorldMap);
            Assert.IsTrue(minimap.transform.IsChildOf(Find("MinimapSlot").transform));

            _player.Root.SetPositionAndRotation(new Vector3(20f, 0f, 0f), Quaternion.LookRotation(Vector3.right));
            minimap.Tick(0f);
            Assert.AreEqual(4, minimap.VisibleMarkerCount);
            Assert.AreEqual(_ui.Loc("ui.debug.sample_area", "?"), minimap.AreaName);
            Assert.IsNull(minimap.MapImage.texture, "no picture: plain plate");

            var size = minimap.MapImage.rectTransform.sizeDelta;
            Assert.Greater(size.x, 150f, "readable size");
            Assert.AreEqual(size.x, size.y, 0.01f, "square bounds keep a square map");
            var expected = MinimapMath.NormalizedToLocal(MinimapMath.WorldToNormalized(_map.Bounds, _player.Root.position), size);
            Assert.AreEqual(expected.x, minimap.PlayerArrow.anchoredPosition.x, 0.3f);
            Assert.AreEqual(expected.y, minimap.PlayerArrow.anchoredPosition.y, 0.3f);
            Assert.AreEqual(270f, minimap.PlayerArrow.localEulerAngles.z, 0.5f, "facing east: the arrow turns clockwise");

            Assert.IsTrue(minimap.ObjectiveMarker.gameObject.activeSelf);
            var objective = MinimapMath.NormalizedToLocal(MinimapMath.WorldToNormalized(_map.Bounds, new Vector3(5f, 0f, 12f)), size);
            Assert.AreEqual(objective.x, minimap.ObjectiveMarker.rectTransform.anchoredPosition.x, 0.3f);

            // MapChanged: markers rebuilt from the pool (one outside the area is not drawn), objective off-map → on the edge.
            _map.SetMarkers(new[]
            {
                new MapMarker("npc.scout", MapMarkerKind.QuestGiver, new Vector3(0f, 0f, 30f)),
                new MapMarker("floor.ruins_3", MapMarkerKind.Boss, new Vector3(500f, 0f, 0f)),
            });
            _map.SetObjective(new Vector3(400f, 0f, 0f));
            minimap.Tick(0f);
            Assert.AreEqual(1, minimap.VisibleMarkerCount);
            var markerViews = 0;
            foreach (Transform child in FindIn("Minimap", "Markers").transform)
                if (child.name.StartsWith("Marker") && child.name != "MarkerTemplate") markerViews++;
            Assert.AreEqual(4, markerViews, "pooled: no new views");
            var edge = minimap.ObjectiveMarker.rectTransform.anchoredPosition;
            Assert.Less(edge.x, size.x * 0.5f, "kept inside the map");
            Assert.Greater(edge.x, size.x * 0.3f, "on the east edge");
            Assert.AreEqual(0f, edge.y, 0.5f);

            _map.SetObjective(null);
            minimap.Tick(0f);
            Assert.IsFalse(minimap.ObjectiveMarker.gameObject.activeSelf);
        }

        [Test]
        public void Minimap_is_hidden_without_a_world_map()
        {
            var so = new SerializedObject(_ui);
            so.FindProperty("worldMap").FindPropertyRelative("target").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
            var fresh = Object.Instantiate(_ui.gameObject).GetComponent<GameUIController>();
            try
            {
                fresh.Initialize();
                fresh.ShowState(UIState.Hud);
                var minimap = fresh.GetComponentInChildren<HudScreen>(true).Minimap;
                minimap.Tick(0f);
                Assert.IsNull(fresh.WorldMap);
                Assert.IsFalse(minimap.transform.Find("View").gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(fresh.gameObject);
            }
        }

        // ---- race select ---------------------------------------------------------------------------

        [Test]
        public void Race_cards_show_damage_bonuses_and_nothing_for_zero()
        {
            _ui.ShowState(UIState.RaceSelect);
            var human = Stats("race.human");
            var elf = Stats("race.elf");
            var orc = Stats("race.orc");
            StringAssert.DoesNotContain("damage", human, "human: no bonus line");
            StringAssert.Contains("Magic damage: <color=#6BE38C>+20%</color>", elf);
            StringAssert.Contains("Physical damage: <color=#E2483D>−20%</color>", elf);
            StringAssert.Contains("Physical damage: <color=#6BE38C>+20%</color>", orc);
            StringAssert.Contains("Magic damage: <color=#E2483D>−20%</color>", orc);

            _localization.Service.SetLanguage(Languages.Russian);
            _ui.RefreshVisible();
            StringAssert.Contains("Магический урон: ", Stats("race.elf"));
            _localization.Service.SetLanguage(Languages.Kazakh);
            _ui.RefreshVisible();
            StringAssert.Contains("Сиқырлы зақым: ", Stats("race.elf"));
        }

        [TestCase(0.2f, "+20%")]
        [TestCase(-0.2f, "−20%")]
        [TestCase(0.15f, "+15%")]
        [TestCase(0f, null)]
        [TestCase(0.004f, null)]
        [TestCase(float.NaN, null)]
        public void Bonus_text_formats_percent_with_sign(float bonus, string expected)
        {
            Assert.AreEqual(expected, RaceSelectScreen.BonusText(bonus));
        }

        // ---- helpers ---------------------------------------------------------------------------------

        private StubBossTarget Register(StubBossTarget boss)
        {
            CombatTargets.Register(boss);
            _registered.Add(boss);
            return boss;
        }

        private string Stats(string raceId)
        {
            var races = _ui.Progression.Races;
            for (var i = 0; i < races.Count; i++)
            {
                if (races[i].RaceId == raceId) return FindIn("RaceCard" + i, "Stats").GetComponent<Text>().text;
            }

            Assert.Fail("No race " + raceId);
            return null;
        }

        private GameObject FindIn(string parentName, string name)
        {
            foreach (var t in Find(parentName).GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t.gameObject;
            }

            Assert.Fail($"No UI object named {name} under {parentName}");
            return null;
        }

        private GameObject Find(string name)
        {
            foreach (var t in _ui.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t.gameObject;
            }

            Assert.Fail("No UI object named " + name);
            return null;
        }
    }

    /// <summary>The stage 6 weapons in the item catalog (run the Stage 6 migration / item builder first).</summary>
    public class NewItemsTests
    {
        private const string CatalogPath = "Assets/_Project/Items/Data/ItemCatalog.asset";

        [TestCase("item.knight_sword", 16f, DamageType.Physical, 0.6f, 30)]
        [TestCase("item.hunter_axe", 26f, DamageType.Physical, 1.0f, 30)]
        [TestCase("item.rune_staff", 20f, DamageType.Magic, 0.9f, 40)]
        public void Reward_weapons_are_in_the_catalog_and_not_sold_by_the_vendor(string id, float damage, DamageType type, float cooldown, int sell)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(CatalogPath);
            Assert.IsNotNull(catalog);
            Assert.IsTrue(catalog.TryGetDefinition(id, out var item), id);
            Assert.AreEqual(ItemCategory.Weapon, item.Category);
            Assert.AreEqual(0, item.BuyPrice, "never sold by the vendor");
            Assert.AreEqual(sell, item.SellPrice);
            Assert.AreEqual(damage, item.Weapon.BaseDamage, 1e-4f);
            Assert.AreEqual(type, item.Weapon.DamageType);
            Assert.AreEqual(cooldown, item.Weapon.Cooldown, 1e-4f);
            Assert.Greater(item.Weapon.Range, 1.5f);
            Assert.IsNotNull(item.Icon, id + " icon");
            Assert.IsNotNull(catalog.CreateLookup().TryGet(id, out var spec) ? spec : null, "valid spec");

            var service = new LocalizationService();
            service.LoadAllFromResources();
            foreach (var language in new[] { Languages.English, Languages.Russian, Languages.Kazakh })
            {
                service.SetLanguage(language);
                Assert.AreNotEqual(item.NameKey, service.Get(item.NameKey, item.NameKey), $"{id} name in {language}");
                Assert.AreNotEqual(item.DescriptionKey, service.Get(item.DescriptionKey, item.DescriptionKey), $"{id} desc in {language}");
            }
        }
    }
}
