using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;
using Voxelheim.UI.Testing;

namespace Voxelheim.UI.Tests
{
    /// <summary>Math and allocation helpers of the final UI polish (no scene).</summary>
    public class UIPolishHelperTests
    {
        [Test]
        public void Round_minimap_keeps_points_inside_the_circle()
        {
            var inside = new Vector2(0.6f, 0.55f);
            Assert.IsFalse(MinimapMath.ClampToCircle(ref inside, 0.07f));
            Assert.AreEqual(new Vector2(0.6f, 0.55f), inside);

            var corner = new Vector2(1f, 1f);
            Assert.IsTrue(MinimapMath.ClampToCircle(ref corner, 0.07f));
            Assert.AreEqual(0.43f, (corner - new Vector2(0.5f, 0.5f)).magnitude, 0.0001f);
            Assert.AreEqual(corner.x, corner.y, 0.0001f, "moved towards the centre along its direction");
            Assert.IsTrue(MinimapMath.IsInsideCircle(corner));

            var broken = new Vector2(float.NaN, 0.2f);
            Assert.IsTrue(MinimapMath.ClampToCircle(ref broken, 0.07f));
            Assert.AreEqual(new Vector2(0.5f, 0.5f), broken);
        }

        [Test]
        public void Cached_numbers_are_reused()
        {
            Assert.AreEqual("42", UINumbers.Get(42));
            Assert.AreSame(UINumbers.Get(42), UINumbers.Get(42), "no new string per frame");
            Assert.AreEqual("-3", UINumbers.Get(-3));
            Assert.AreEqual("123456", UINumbers.Get(123456));
        }

        [Test]
        public void Rarity_follows_the_item_kind()
        {
            Assert.AreEqual(ItemRarity.Common, ItemRarities.Of(Item(ItemCategory.Resource, 2)));
            Assert.AreEqual(ItemRarity.Uncommon, ItemRarities.Of(Item(ItemCategory.Consumable, 15)));
            Assert.AreEqual(ItemRarity.Rare, ItemRarities.Of(Item(ItemCategory.Weapon, 60)));
            Assert.AreEqual(ItemRarity.Epic, ItemRarities.Of(Item(ItemCategory.Weapon, 0)), "quest rewards cannot be bought");
        }

        private static ItemDefinition Item(ItemCategory category, int buyPrice)
        {
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            var so = new SerializedObject(item);
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("buyPrice").intValue = buyPrice;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }
    }

    /// <summary>The polished screens in the generated UITest scene (edit mode; nothing is written to disk).</summary>
    public class UIPolishSceneTests
    {
        private const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";
        private Scene _scene;
        private GameUIController _ui;
        private InventoryComponent _inventory;
        private StubProgression _progression;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Assert.IsTrue(_scene.IsValid(), "Build the UI test scene first (Voxelheim > UI > Build UI Test Scene).");
            foreach (var root in _scene.GetRootGameObjects())
            {
                if (_ui == null) _ui = root.GetComponentInChildren<GameUIController>(true);
                if (_inventory == null) _inventory = root.GetComponentInChildren<InventoryComponent>(true);
                if (_progression == null) _progression = root.GetComponentInChildren<StubProgression>(true);
            }

            Assert.IsNotNull(_ui);
            Assert.IsNotNull(_inventory);
            _ui.Initialize();
            _inventory.ResetForNewGame();
        }

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid()) EditorSceneManager.CloseScene(_scene, true);
        }

        private GameObject Find(string name)
        {
            foreach (var t in _ui.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t.gameObject;
            }

            Assert.Fail("No object named " + name);
            return null;
        }

        private static GameObject FindUnder(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t.gameObject;
            }

            Assert.Fail("No object named " + name + " under " + root.name);
            return null;
        }

        private InventoryScreen Inventory => Find("Inventory").GetComponent<InventoryScreen>();

        [Test]
        public void Inventory_has_three_pages()
        {
            _ui.ShowState(UIState.Hud);
            _ui.OpenInventory();
            var screen = Inventory;
            Assert.AreEqual(InventoryPage.Items, screen.Page);
            Assert.IsTrue(Find("PageItems").activeSelf);
            Assert.IsFalse(Find("PageCharacter").activeSelf);

            screen.ShowPage(InventoryPage.Character);
            Assert.IsTrue(Find("PageCharacter").activeSelf);
            Assert.IsFalse(Find("PageItems").activeSelf);
            Assert.IsNotNull(Find("PageCharacter").GetComponentInChildren<CharacterPreview>(true), "rotatable hero preview");

            screen.ShowPage(InventoryPage.Progression);
            Assert.IsTrue(Find("PageProgression").activeSelf);
            Assert.IsFalse(Find("PageCharacter").activeSelf);
        }

        [Test]
        public void Progression_page_shows_the_level_curve_from_the_level_table()
        {
            var curve = Inventory.LevelCurve;
            Assert.IsNotNull(curve);
            Assert.Greater(curve.Length, 3);
            foreach (var xp in curve) Assert.Greater(xp, 0);
            for (var i = 0; i < curve.Length; i++) Assert.IsNotNull(Find("Bar" + i).GetComponent<Image>());
        }

        [Test]
        public void Drop_needs_two_presses_and_removes_the_whole_stack()
        {
            Assert.AreEqual(InventoryResult.Success, _inventory.TryAdd("item.wood", 12));
            _ui.ShowState(UIState.Hud);
            _ui.OpenInventory();
            var screen = Inventory;
            screen.Select("item.wood");
            var drop = (Button)new SerializedObject(screen).FindProperty("dropButton").objectReferenceValue;
            Assert.IsNotNull(drop);
            Assert.IsTrue(drop.gameObject.activeSelf);

            drop.onClick.Invoke();
            Assert.AreEqual(12, _inventory.GetCount("item.wood"), "the first press only asks");
            drop.onClick.Invoke();
            Assert.AreEqual(0, _inventory.GetCount("item.wood"));
        }

        [Test]
        public void The_equipped_weapon_cannot_be_dropped()
        {
            _ui.ShowState(UIState.Hud);
            _ui.OpenInventory();
            var equipped = _inventory.EquippedWeaponId;
            Assert.IsFalse(string.IsNullOrEmpty(equipped));
            var screen = Inventory;
            screen.Select(equipped); // the equipped weapon selects the weapon slot
            var drop = (Button)new SerializedObject(screen).FindProperty("dropButton").objectReferenceValue;
            Assert.IsFalse(drop.gameObject.activeSelf);
            Assert.AreEqual(equipped, _inventory.EquippedWeaponId);
        }

        [Test]
        public void Start_over_asks_for_confirmation_first()
        {
            _ui.ShowState(UIState.MainMenu);
            _ui.OpenSettings();
            var settings = _ui.GetComponentInChildren<SettingsScreen>(true);
            settings.ShowTab(SettingsScreen.Tab.Save);
            Assert.IsFalse(settings.IsConfirming);
            Assert.IsFalse(FindUnder(settings.transform, "Confirm").activeSelf);

            settings.RequestStartOver();
            Assert.IsTrue(settings.IsConfirming);
            Assert.IsTrue(FindUnder(settings.transform, "Confirm").activeSelf);
            Assert.AreEqual(UIState.Settings, _ui.State, "nothing happens before Yes");

            settings.Cancel();
            Assert.IsFalse(settings.IsConfirming);
            Assert.IsFalse(FindUnder(settings.transform, "Confirm").activeSelf);
            Assert.AreEqual(UIState.Settings, _ui.State);
        }

        [Test]
        public void Hud_notifications_show_xp_level_up_and_pickups()
        {
            _ui.ShowState(UIState.Hud);
            var notifications = Find("Hud").GetComponent<HudScreen>().Notifications;
            Assert.IsNotNull(notifications);
            notifications.HideAll();

            notifications.ShowXp(35);
            StringAssert.Contains("35", notifications.LastXpText);
            notifications.ShowLevelUp(4);
            Assert.IsTrue(notifications.LevelBannerVisible);
            notifications.ShowPickup("item.wood", 3);
            Assert.AreEqual(1, notifications.ActiveToasts);
            StringAssert.Contains(_ui.ItemName("item.wood"), notifications.ToastText(0));
            notifications.ShowDamage(0.3f);
            notifications.Tick(0.05f); // the edge fades in
            Assert.Greater(notifications.EdgeAlpha, 0f);

            notifications.HideAll();
            Assert.IsFalse(notifications.LevelBannerVisible);
            Assert.AreEqual(0, notifications.ActiveToasts);
        }

        [Test]
        public void Damage_edge_sits_behind_the_hud_widgets()
        {
            var edge = Find("DamageEdge").transform;
            Assert.AreEqual("Hud", edge.parent.name);
            Assert.AreEqual(0, edge.GetSiblingIndex());
            Assert.IsFalse(edge.GetComponent<Image>().raycastTarget);
        }

        private sealed class FakeStage : IMenuStage
        {
            public readonly System.Collections.Generic.List<string> Calls = new System.Collections.Generic.List<string>();
            public void ShowTitle() => Calls.Add("title");
            public void ShowRaceSelect() => Calls.Add("race");
            public void FocusRace(string raceId) => Calls.Add("focus:" + raceId);
            public void PlayStartTransition(System.Action done) => Calls.Add("start");
            public bool IsTransitioning => false;
            public event System.Action<string> RaceClicked;
            public void Click(string raceId) => RaceClicked?.Invoke(raceId);
        }

        [Test]
        public void Menus_drive_the_menu_camp_stage()
        {
            var stage = new FakeStage();
            MenuStage.Register(stage);
            try
            {
                _ui.ShowState(UIState.MainMenu);
                CollectionAssert.Contains(stage.Calls, "title");
                _ui.BeginNewGame();
                CollectionAssert.Contains(stage.Calls, "race");
                var race = _ui.GetComponentInChildren<RaceSelectScreen>(true);
                race.Select("race.orc");
                Assert.AreEqual("focus:race.orc", stage.Calls[stage.Calls.Count - 1]);
                stage.Calls.Clear();
                _ui.ShowMainMenu(); // Back
                CollectionAssert.AreEqual(new[] { "title" }, stage.Calls);
            }
            finally
            {
                MenuStage.Unregister(stage);
            }
        }

        [Test]
        public void Test_scene_settings_never_use_the_players_file()
        {
            var service = Object.FindObjectsByType<Voxelheim.Services.GameSettingsService>(FindObjectsInactive.Include)[0];
            Assert.AreNotEqual(Application.persistentDataPath, service.Directory);
            StringAssert.StartsWith(Application.temporaryCachePath, service.Directory);
        }

        [Test]
        public void Rewarded_buttons_hide_without_an_offer_service()
        {
            _ui.SetRewardedOffers(null);
            _ui.ShowState(UIState.Hud);
            foreach (var button in _ui.GetComponentsInChildren<RewardedOfferButton>(true))
            {
                button.Refresh();
                Assert.IsFalse(button.IsShown, button.name + " is hidden when no ad can be offered");
            }
        }
    }
}
