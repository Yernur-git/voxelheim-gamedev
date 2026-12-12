using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Items;
using Voxelheim.UI.Testing;

namespace Voxelheim.UI.PlayModeTests
{
    /// <summary>Loads UITest.unity in play mode: real Awake/OnEnable/Start, input fallback and time scale.</summary>
    public class UISceneSmokeTests
    {
        private const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";

        [UnityTest]
        public IEnumerator Scene_starts_on_main_menu_and_menus_pause_time()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            yield return null;
            yield return null;

            var ui = Object.FindAnyObjectByType<GameUIController>();
            Assert.IsNotNull(ui);
            Assert.AreEqual(UIState.MainMenu, ui.State);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsNotNull(ui.Localization);
            Assert.Greater(ui.Localization.Count, 50);

            var inventory = Object.FindAnyObjectByType<InventoryComponent>();
            Assert.AreEqual("item.sword", inventory.EquippedWeaponId, "starting kit applied in Awake");

            ui.ShowState(UIState.Hud);
            ui.OpenInventory();
            Assert.AreEqual(UIState.Inventory, ui.State);
            Assert.AreEqual(0f, Time.timeScale, "game time stops while the inventory is open");
            yield return null;

            ui.CloseOverlay();
            Assert.AreEqual(1f, Time.timeScale);

            inventory.TryAdd("item.wood", 5);
            yield return null;
            var closed = new System.Collections.Generic.List<string>();
            ui.VendorClosed += closed.Add;
            Assert.IsTrue(ui.TryOpenVendor("npc.blacksmith"));
            Assert.AreEqual(0f, Time.timeScale);
            inventory.TrySell("item.wood", 5); // the open vendor screen refreshes from InventoryChanged
            Assert.AreEqual(70, inventory.Gold);
            ui.CloseOverlay();
            CollectionAssert.AreEqual(new[] { "npc.blacksmith" }, closed);
            yield return null;

            // Faction choice requested while the pause menu is open: shown when the player is back on the HUD.
            var faction = Object.FindAnyObjectByType<StubFactionChoice>();
            Assert.IsNotNull(faction);
            ui.OpenPause();
            faction.OfferChoice();
            Assert.AreEqual(UIState.Pause, ui.State);
            ui.Resume();
            Assert.AreEqual(UIState.FactionChoice, ui.State, "opened from FactionChoiceRequested");
            Assert.AreEqual(0f, Time.timeScale);
            yield return null;
            ui.PreviewSelectFaction("faction.iron_order");
            ui.ChooseFaction("faction.iron_order");
            Assert.AreEqual(1, faction.ChooseCalls);
            Assert.AreEqual("faction.iron_order", faction.FactionId);
            Assert.AreEqual(UIState.Hud, ui.State);
            Assert.AreEqual(1f, Time.timeScale);

            faction.RaiseRequestOnly(); // nothing pending any more: the dialogue stays closed
            Assert.AreEqual(UIState.Hud, ui.State);
            yield return null;
        }
    }
}
