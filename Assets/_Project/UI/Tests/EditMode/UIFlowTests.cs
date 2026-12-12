using System.Collections.Generic;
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
    /// Opens the generated UITest scene additively and drives the real UI wiring in edit mode
    /// (no save files are written: only Save/Continue touch the disk and they are not used here).
    /// </summary>
    public class UIFlowTests
    {
        private const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";
        private Scene _scene;
        private GameUIController _ui;
        private InventoryComponent _inventory;
        private StubPlayerCharacter _player;
        private LocalizationProvider _localization;
        private StubFactionChoice _faction;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Assert.IsTrue(_scene.IsValid(), "Build the UI test scene first (Voxelheim > UI > Build UI Test Scene).");
            foreach (var root in _scene.GetRootGameObjects())
            {
                if (_ui == null) _ui = root.GetComponentInChildren<GameUIController>(true);
                if (_inventory == null) _inventory = root.GetComponentInChildren<InventoryComponent>(true);
                if (_player == null) _player = root.GetComponentInChildren<StubPlayerCharacter>(true);
                if (_localization == null) _localization = root.GetComponentInChildren<LocalizationProvider>(true);
                if (_faction == null) _faction = root.GetComponentInChildren<StubFactionChoice>(true);
            }

            Assert.IsNotNull(_ui);
            Assert.IsNotNull(_inventory);
            Assert.IsNotNull(_player);
            Assert.IsNotNull(_faction);
            _ui.Initialize();
            _inventory.ResetForNewGame();
            _faction.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid()) EditorSceneManager.CloseScene(_scene, true);
        }

        [Test]
        public void Scene_wires_the_real_systems_and_stubs()
        {
            Assert.AreSame(_inventory, _ui.Inventory);
            Assert.IsNotNull(_ui.Player);
            Assert.IsNotNull(_ui.Progression);
            Assert.IsNotNull(_ui.World);
            Assert.AreSame(_player, _ui.ConsumableUser, "potions go through the player (IConsumableUser)");
            Assert.AreSame(_faction, _ui.FactionChoice);
            Assert.IsNotNull(_ui.Localization);
            Assert.AreEqual(60, _inventory.Gold, "starting kit gold");
            Assert.AreEqual("item.sword", _inventory.EquippedWeaponId, "starting kit weapon");
        }

        [Test]
        public void States_show_the_right_screens()
        {
            _ui.ShowState(UIState.MainMenu);
            Assert.IsTrue(Find("MainMenu").activeSelf);
            Assert.IsFalse(Find("Hud").activeSelf);

            _ui.ShowState(UIState.Hud);
            _ui.OpenInventory();
            Assert.AreEqual(UIState.Inventory, _ui.State);
            Assert.IsTrue(Find("Hud").activeSelf, "HUD stays behind the inventory");
            Assert.IsTrue(Find("Inventory").activeSelf);

            _ui.CloseOverlay();
            _ui.OpenPause();
            Assert.AreEqual(UIState.Pause, _ui.State);
            _ui.OpenSettings();
            _ui.CloseSettings();
            Assert.AreEqual(UIState.Pause, _ui.State, "settings return to the pause screen");
            _ui.Resume();
            Assert.AreEqual(UIState.Hud, _ui.State);
        }

        [Test]
        public void Vendor_failure_keeps_state_and_success_trades()
        {
            _ui.ShowState(UIState.Hud);
            _ui.OpenVendor();
            Assert.AreEqual(UIState.Vendor, _ui.State);

            _ui.PreviewVendorBuy("item.axe"); // 90 > 60
            Assert.AreEqual(60, _inventory.Gold);
            Assert.AreEqual(0, _inventory.GetCount("item.axe"));
            Assert.AreEqual("Not enough gold.", BannerText());

            _ui.PreviewVendorBuy("item.potion_health");
            Assert.AreEqual(45, _inventory.Gold);
            Assert.AreEqual(3, _inventory.GetCount("item.potion_health"));
        }

        // ---- potions (IConsumableUser) ----------------------------------------------------------

        [Test]
        public void Use_potion_goes_through_the_player_and_is_capped()
        {
            var restored = new List<float>();
            _player.ConsumableUsed += (id, effect) => restored.Add(effect.RestoreHealth);
            _player.SetVitals(50f, 10f);
            Assert.AreEqual(ConsumableUseResult.Used, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(1, _inventory.GetCount("item.potion_health"));
            Assert.AreEqual(90f, _player.Vitals.Health);
            Assert.AreEqual("Used: " + _ui.ItemName("item.potion_health"), BannerText());

            Assert.AreEqual(ConsumableUseResult.Used, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(0, _inventory.GetCount("item.potion_health"));
            Assert.AreEqual(100f, _player.Vitals.Health, "capped at max HP");
            CollectionAssert.AreEqual(new[] { 40f, 10f }, restored, "ConsumableUsed reports what was restored after capping");
        }

        [Test]
        public void Potion_when_none_left_says_so_and_changes_nothing()
        {
            _player.SetVitals(10f, 10f);
            _inventory.TryRemove("item.potion_health", _inventory.GetCount("item.potion_health"));
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(10f, _player.Vitals.Health);
            Assert.AreEqual("You have no " + _ui.ItemName("item.potion_health") + " left.", BannerText());
        }

        [Test]
        public void Potion_when_full_is_refused_and_kept()
        {
            _player.SetVitals(100f, 60f);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(2, _inventory.GetCount("item.potion_health"));
            Assert.AreEqual("Your health is already full.", BannerText());
        }

        [Test]
        public void Health_potion_at_full_hp_is_kept_even_when_mana_is_missing()
        {
            _inventory.TryAdd("item.potion_mana", 1);
            _player.SetVitals(100f, 5f);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(2, _inventory.GetCount("item.potion_health"), "not consumed");
            Assert.AreEqual(5f, _player.Vitals.Mana, "a health potion never restores mana");
            Assert.AreEqual("Your health is already full.", BannerText());

            _player.SetVitals(20f, 60f);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, _ui.RequestUseConsumable("item.potion_mana"));
            Assert.AreEqual(1, _inventory.GetCount("item.potion_mana"), "not consumed");
            Assert.AreEqual(20f, _player.Vitals.Health);
            Assert.AreEqual("Your mana is already full.", BannerText());
        }

        [Test]
        public void Potion_while_dead_is_refused_and_kept()
        {
            _player.SetVitals(0f, 10f);
            Assert.AreEqual(ConsumableUseResult.Dead, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(2, _inventory.GetCount("item.potion_health"));
            Assert.AreEqual(0f, _player.Vitals.Health);
            Assert.AreEqual("You cannot use items while defeated.", BannerText());
        }

        [Test]
        public void Potion_without_inventory_shows_cannot_use()
        {
            _player.SetVitals(10f, 10f);
            _player.SetInventoryForTests(null);
            Assert.AreEqual(ConsumableUseResult.NoInventory, _ui.RequestUseConsumable("item.potion_health"));
            Assert.AreEqual(2, _inventory.GetCount("item.potion_health"));
            Assert.AreEqual("This item cannot be used right now.", BannerText());
        }

        [TestCase("item.sword", "This item cannot be used.")]
        [TestCase("item.no_such_item", "Unknown item.")]
        public void Non_potion_shows_the_inventory_reason(string itemId, string expected)
        {
            _player.SetVitals(10f, 10f);
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, _ui.RequestUseConsumable(itemId));
            Assert.AreEqual(expected, BannerText());
            Assert.AreEqual(10f, _player.Vitals.Health);
        }

        [Test]
        public void Every_result_has_a_message()
        {
            foreach (ConsumableUseResult result in System.Enum.GetValues(typeof(ConsumableUseResult)))
            {
                foreach (InventoryResult inventoryResult in System.Enum.GetValues(typeof(InventoryResult)))
                {
                    var text = _ui.ConsumableMessage("item.potion_mana", result, inventoryResult, out var isError);
                    Assert.IsFalse(string.IsNullOrEmpty(text), $"{result}/{inventoryResult}");
                    Assert.AreEqual(result != ConsumableUseResult.Used, isError);
                }
            }
        }

        // ---- trade (IVendorScreen) -------------------------------------------------------------

        [Test]
        public void Vendor_opens_for_an_npc_and_reports_its_close()
        {
            var closed = new List<string>();
            IVendorScreen vendor = _ui;
            vendor.VendorClosed += closed.Add;
            _ui.ShowState(UIState.Hud);

            Assert.IsTrue(vendor.TryOpenVendor("npc.blacksmith"));
            Assert.IsTrue(vendor.IsVendorOpen);
            Assert.AreEqual("npc.blacksmith", _ui.CurrentVendorNpcId);
            Assert.IsTrue(Find("Vendor").activeSelf);
            Assert.IsFalse(vendor.TryOpenVendor("npc.blacksmith"), "already open");
            CollectionAssert.IsEmpty(closed);

            _ui.CloseOverlay();
            Assert.IsFalse(vendor.IsVendorOpen);
            Assert.IsNull(_ui.CurrentVendorNpcId);
            CollectionAssert.AreEqual(new[] { "npc.blacksmith" }, closed, "closed once with the NPC ID");

            _ui.CloseOverlay();
            Assert.AreEqual(1, closed.Count, "no second close event");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("blacksmith")]
        [TestCase("item.sword")]
        [TestCase("NPC.Blacksmith")]
        public void Vendor_refuses_an_invalid_npc_id(string npcId)
        {
            _ui.ShowState(UIState.Hud);
            Assert.IsFalse(_ui.TryOpenVendor(npcId));
            Assert.AreEqual(UIState.Hud, _ui.State);
        }

        [TestCase(UIState.Pause)]
        [TestCase(UIState.Inventory)]
        [TestCase(UIState.MainMenu)]
        [TestCase(UIState.RaceSelect)]
        [TestCase(UIState.Settings)]
        public void Vendor_cannot_open_over_another_screen(UIState state)
        {
            _ui.ShowState(UIState.Hud);
            _ui.ShowState(state);
            Assert.IsFalse(_ui.TryOpenVendor("npc.blacksmith"));
            Assert.AreEqual(state, _ui.State);
            Assert.IsFalse(_ui.IsVendorOpen);
        }

        [Test]
        public void Vendor_sell_still_trades_through_the_inventory()
        {
            _inventory.TryAdd("item.wood", 5);
            _ui.ShowState(UIState.Hud);
            Assert.IsTrue(_ui.TryOpenVendor("npc.blacksmith"));
            Button sellWood = null;
            foreach (var row in _ui.GetComponentsInChildren<VendorRowView>(false))
            {
                var name = row.transform.Find("Name").GetComponent<Text>().text;
                if (row.name.StartsWith("SellRow") && name.StartsWith(_ui.ItemName("item.wood"))) sellWood = row.Button;
            }

            Assert.IsNotNull(sellWood, "wood is listed for sale");
            sellWood.onClick.Invoke();
            Assert.AreEqual(4, _inventory.GetCount("item.wood"));
            Assert.AreEqual(62, _inventory.Gold);
        }

        // ---- faction choice (IFactionChoice) ---------------------------------------------------

        [Test]
        public void Faction_dialogue_lists_factions_and_calls_TryChooseFaction_once()
        {
            _faction.OfferChoice();
            _ui.ShowState(UIState.Hud);
            Assert.IsTrue(_ui.OpenFactionChoice());
            Assert.AreEqual(UIState.FactionChoice, _ui.State);
            Assert.IsTrue(Find("FactionChoice").activeSelf);
            Assert.IsTrue(Find("Hud").activeSelf, "HUD stays behind the dialogue");

            var iron = Find("FactionCard0");
            var wild = Find("FactionCard1");
            Assert.AreEqual(_ui.Loc("faction.iron_order.name", "faction.iron_order"), iron.transform.Find("Name").GetComponent<Text>().text);
            Assert.AreEqual(_ui.Loc("faction.wildborn.desc", string.Empty), wild.transform.Find("Description").GetComponent<Text>().text);

            var confirm = FindIn("FactionChoice", "Confirm").GetComponent<Button>();
            Assert.IsFalse(confirm.interactable, "nothing selected yet");
            confirm.onClick.Invoke();
            Assert.AreEqual(0, _faction.ChooseCalls);

            wild.GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(confirm.interactable);
            confirm.onClick.Invoke();
            Assert.AreEqual(1, _faction.ChooseCalls);
            Assert.AreEqual("faction.wildborn", _faction.FactionId);
            Assert.AreEqual(UIState.Hud, _ui.State, "closes on success");
            Assert.AreEqual("You joined: " + _ui.Loc("faction.wildborn.name", "faction.wildborn"), BannerText());

            // A second tap or a late call never reaches the world again.
            confirm.onClick.Invoke();
            _ui.ChooseFaction("faction.iron_order");
            Assert.AreEqual(1, _faction.ChooseCalls);
            Assert.IsFalse(_ui.OpenFactionChoice(), "the choice is no longer pending");
        }

        [Test]
        public void Faction_dialogue_refuses_when_not_awaiting()
        {
            _faction.RaiseRequestOnly();
            _ui.ShowState(UIState.Hud);
            Assert.IsFalse(_ui.OpenFactionChoice());
            Assert.AreEqual(UIState.Hud, _ui.State);
            _ui.ChooseFaction("faction.wildborn");
            Assert.AreEqual(0, _faction.ChooseCalls);
            Assert.IsNull(_faction.FactionId);
        }

        [Test]
        public void Faction_dialogue_can_be_postponed_and_blocks_the_vendor()
        {
            _faction.OfferChoice();
            _ui.ShowState(UIState.Hud);
            _ui.OpenPause();
            Assert.IsFalse(_ui.OpenFactionChoice(), "not over the pause screen");
            _ui.Resume();
            Assert.IsTrue(_ui.OpenFactionChoice());
            Assert.IsFalse(_ui.TryOpenVendor("npc.blacksmith"), "vendor cannot open over the dialogue");

            FindIn("FactionChoice", "Later").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(0, _faction.ChooseCalls);
            Assert.IsTrue(_faction.IsAwaitingFactionChoice);
            Assert.IsTrue(_ui.OpenFactionChoice(), "offered again later");
        }

        [Test]
        public void Faction_refused_by_the_world_shows_a_message()
        {
            _faction.OfferChoice();
            _ui.ShowState(UIState.Hud);
            _ui.OpenFactionChoice();
            _ui.ChooseFaction("faction.unknown");
            Assert.AreEqual(1, _faction.ChooseCalls);
            Assert.AreEqual(UIState.FactionChoice, _ui.State, "still pending: the dialogue stays open");
            Assert.AreEqual("The faction could not be joined.", BannerText());
        }

        // ---- font ------------------------------------------------------------------------------

        [Test]
        public void Every_text_uses_noto_sans_in_scene_and_prefab()
        {
            var regular = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Regular.ttf");
            var bold = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Bold.ttf");
            Assert.IsNotNull(regular);
            Assert.IsNotNull(bold);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/GameUI.prefab");
            Assert.IsNotNull(prefab);

            foreach (var root in new[] { _ui.gameObject, prefab })
            {
                var texts = root.GetComponentsInChildren<Text>(true);
                Assert.Greater(texts.Length, 70);
                foreach (var text in texts)
                {
                    var isBold = text.fontStyle == FontStyle.Bold || text.fontStyle == FontStyle.BoldAndItalic;
                    Assert.AreEqual(isBold ? bold : regular, text.font, $"{root.name}: {text.name} ({text.fontStyle})");
                }
            }
        }

        [Test]
        public void Prefab_has_the_faction_dialogue_wired()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/GameUI.prefab");
            var screen = prefab.GetComponentInChildren<FactionChoiceScreen>(true);
            Assert.IsNotNull(screen);
            Assert.IsFalse(screen.gameObject.activeSelf, "hidden at start");
            var so = new SerializedObject(prefab.GetComponent<GameUIController>());
            Assert.AreEqual(screen, so.FindProperty("factionChoiceScreen").objectReferenceValue);
            var safe = screen.transform.parent;
            Assert.Greater(safe.Find("Messages").GetSiblingIndex(), screen.transform.GetSiblingIndex(), "messages draw over the dialogue");
        }

        // ---- death / retry ----------------------------------------------------------------------

        [Test]
        public void Prefab_has_the_death_screen_and_coordinator_wired()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/GameUI.prefab");
            var screen = prefab.GetComponentInChildren<DeathScreen>(true);
            Assert.IsNotNull(screen);
            Assert.IsFalse(screen.gameObject.activeSelf, "hidden at start");
            var controller = prefab.GetComponent<GameUIController>();
            Assert.AreEqual(screen, new SerializedObject(controller).FindProperty("deathScreen").objectReferenceValue);
            Assert.IsNotNull(screen.RetryButton);
            Assert.Greater(screen.transform.parent.Find("Messages").GetSiblingIndex(), screen.transform.GetSiblingIndex());

            var death = prefab.GetComponent<DeathCoordinatorBehaviour>();
            Assert.IsNotNull(death, "the death coordinator sits next to the controller");
            var so = new SerializedObject(death);
            Assert.AreEqual(controller, so.FindProperty("ui").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("itemCatalog").objectReferenceValue);
        }

        [Test]
        public void Death_applies_the_penalty_once_shows_it_and_retry_respawns()
        {
            var death = _ui.GetComponent<DeathCoordinatorBehaviour>();
            Assert.IsNotNull(death);
            var saves = 0;
            death.SetSaveForTests(() =>
            {
                saves++;
                return true;
            });
            death.Initialize();
            var respawnPoint = Object.FindObjectsByType<StubWorldProgress>(FindObjectsInactive.Include)[0].transform.position;

            _inventory.TryAdd("item.wood", 10);
            _inventory.TryAdd("item.iron_ore", 3);
            _ui.ShowState(UIState.Hud);
            _player.SetVitals(10f, 10f);
            _player.TakeDamage15(); // HP 0: Died

            Assert.AreEqual(UIState.Death, _ui.State);
            Assert.IsTrue(Find("Death").activeSelf);
            Assert.IsTrue(Find("Hud").activeSelf, "HUD stays behind the death screen");
            Assert.AreEqual(7, _inventory.GetCount("item.wood"), "floor(10 * 0.3) = 3 lost");
            Assert.AreEqual(3, _inventory.GetCount("item.iron_ore"), "floor(3 * 0.3) = 0 lost");
            Assert.AreEqual(2, _inventory.GetCount("item.potion_health"), "potions are kept");
            Assert.AreEqual("item.sword", _inventory.EquippedWeaponId, "equipment is kept");
            Assert.AreEqual(1, saves, "saved once after the penalty");
            var screen = Find("Death").GetComponent<DeathScreen>();
            Assert.AreEqual("Resources lost:\n" + _ui.ItemName("item.wood") + ": -3", screen.LossText);

            _ui.OpenInventory();
            _ui.OpenPause();
            Assert.IsFalse(_ui.TryOpenVendor("npc.blacksmith"));
            Assert.AreEqual(UIState.Death, _ui.State, "no other screen opens over the death screen");

            screen.RetryButton.onClick.Invoke();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.IsTrue(_player.Vitals.IsAlive);
            Assert.AreEqual(100f, _player.Vitals.Health, "Respawn refills HP");
            Assert.AreEqual(respawnPoint, _player.Root.position, "at IWorldProgress.TryGetRespawnPoint");

            _ui.RequestRetry();
            death.Coordinator.OnPlayerDied(); // a stray Died while alive is not a death
            Assert.AreEqual(7, _inventory.GetCount("item.wood"));
            Assert.AreEqual(1, saves);

            // The next death applies the penalty once more (7 -> 5), and only once.
            _player.SetVitals(5f, 10f);
            _player.TakeDamage15();
            death.Coordinator.OnPlayerDied();
            Assert.AreEqual(5, _inventory.GetCount("item.wood"));
            Assert.AreEqual(2, saves);
            Assert.AreEqual(UIState.Death, _ui.State);
            _ui.RequestRetry();
            _ui.RequestRetry();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(5, _inventory.GetCount("item.wood"));
        }

        [Test]
        public void Death_screen_text_follows_the_language()
        {
            _ui.ShowState(UIState.Hud);
            _ui.ShowDeathScreen(new[] { new ItemStack("item.stone", 4) });
            var screen = Find("Death").GetComponent<DeathScreen>();
            var title = FindIn("Death", "Title").GetComponent<Text>();
            Assert.AreEqual("You were defeated", title.text);
            _localization.Service.SetLanguage(Languages.Kazakh);
            try
            {
                Assert.AreEqual("Сіз жеңілдіңіз", title.text);
                _ui.RefreshVisible();
                StringAssert.StartsWith("Жоғалған ресурстар:", screen.LossText);
                StringAssert.Contains(": -4", screen.LossText);
            }
            finally
            {
                _localization.Service.SetLanguage(Languages.English);
            }

            _ui.ShowDeathScreen(null);
            Assert.AreEqual("No resources were lost.", screen.LossText);
            _ui.HideDeathScreen();
            Assert.AreEqual(UIState.Hud, _ui.State);
        }

        [Test]
        public void Language_switch_updates_static_and_dynamic_texts()
        {
            _ui.ShowState(UIState.MainMenu);
            var newGame = Find("NewGame").GetComponentInChildren<Text>(true);
            Assert.AreEqual("New Game", newGame.text);

            _localization.Service.SetLanguage(Languages.Kazakh);
            try
            {
                Assert.AreEqual("Жаңа ойын", newGame.text);
                _ui.ShowState(UIState.Hud);
                var level = Find("Level").GetComponent<Text>();
                StringAssert.StartsWith("Деңгей", level.text);
            }
            finally
            {
                _localization.Service.SetLanguage(Languages.English);
            }
        }

        private string BannerText()
        {
            var banner = Find("Banner");
            return banner.activeSelf ? banner.GetComponentInChildren<Text>(true).text : null;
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
}
