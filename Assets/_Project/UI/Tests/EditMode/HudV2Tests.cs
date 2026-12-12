using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;
using Voxelheim.Services;

namespace Voxelheim.UI.Tests
{
    /// <summary>
    /// HUD v2 and the compact inventory in the generated UITest scene: screen coverage (at least 85 % of the screen
    /// stays free on PC and in the landscape touch layout with the on-screen controls), inventory categories, PC drag
    /// and drop, touch layout rules, localization of the new texts.
    /// </summary>
    public class HudV2Tests
    {
        private const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";
        private const string MobilePrefabPath = "Assets/_Project/Player/Prefabs/MobileControls.prefab";
        private const float MaxCoverage = 0.15f;

        private Scene _scene;
        private GameUIController _ui;
        private InventoryComponent _inventory;
        private LocalizationProvider _localization;

        [SetUp]
        public void SetUp()
        {
            UILayoutMode.ForceTouch = false;
            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Assert.IsTrue(_scene.IsValid(), "Build the UI test scene first.");
            foreach (var root in _scene.GetRootGameObjects())
            {
                if (_ui == null) _ui = root.GetComponentInChildren<GameUIController>(true);
                if (_inventory == null) _inventory = root.GetComponentInChildren<InventoryComponent>(true);
                if (_localization == null) _localization = root.GetComponentInChildren<LocalizationProvider>(true);
            }

            Assert.IsNotNull(_ui);
            Assert.IsNotNull(_inventory);
            _ui.Initialize();
            _inventory.ResetForNewGame();
        }

        [TearDown]
        public void TearDown()
        {
            UILayoutMode.ForceTouch = null;
            if (_scene.IsValid()) EditorSceneManager.CloseScene(_scene, true);
        }

        // ---- 85 % free ---------------------------------------------------------------------------

        [Test]
        public void Hud_keeps_at_least_85_percent_of_the_screen_free_on_PC()
        {
            var coverage = HudCoverage(false);
            TestContext.WriteLine($"PC HUD coverage {coverage:P1}");
            Assert.LessOrEqual(coverage, MaxCoverage);
        }

        [Test]
        public void Hud_and_touch_controls_keep_at_least_85_percent_free_on_mobile()
        {
            var coverage = HudCoverage(true);
            TestContext.WriteLine($"Touch HUD + controls coverage {coverage:P1}");
            Assert.LessOrEqual(coverage, MaxCoverage);
        }

        [Test]
        public void Hud_layout_keeps_the_slots_in_the_hotbar_and_display_only_on_touch()
        {
            _ui.ShowState(UIState.Hud);
            var hud = Find("Hud");
            var layout = hud.GetComponent<HudLayout>();
            var slot1 = (RectTransform)hud.transform.Find("CombatSlots/Slot1");
            var view = slot1.GetComponent<CombatSlotView>();
            var hit = slot1.GetComponent<Image>();
            var vitals = (RectTransform)Find("Vitals").transform;

            UILayoutMode.ForceTouch = false;
            layout.Apply(false);
            view.Tick();
            Assert.AreEqual(new Vector2(0.5f, 0f), slot1.anchorMin, "PC: slot 1 bottom-centre");
            Assert.Less(slot1.anchoredPosition.y, vitals.anchoredPosition.y, "PC: slots under the HP / MP bars");
            Assert.AreEqual(1f, slot1.localScale.x, 1e-4f);
            Assert.IsTrue(hit.raycastTarget, "PC: a click uses the slot");

            // The mobile controls own the Attack / Magic buttons in the right thumb cluster: the HUD slots stay in the
            // bottom-centre hotbar and only show the active weapon / spell and its cooldown.
            UILayoutMode.ForceTouch = true;
            layout.Apply(true);
            view.Tick();
            Assert.AreEqual(new Vector2(0.5f, 0f), slot1.anchorMin, "touch: slot 1 stays bottom-centre");
            Assert.AreEqual(1f, slot1.localScale.x, 1e-4f, "touch: no big second set of thumb buttons");
            Assert.IsFalse(hit.raycastTarget, "touch: display only");
            Assert.Greater(((RectTransform)Find("InventoryButton").transform).localScale.x, 1.2f, "touch: bigger menu icons");
        }

        [Test]
        public void Slot_shows_not_enough_mana_only_when_the_press_really_fails()
        {
            var dry = new CombatSlotState { Id = "spell.fireball", Kind = CombatSlotKind.Spell, Owned = true, EnoughMana = false, CooldownDuration = 1.2f };
            Assert.IsTrue(CombatSlotView.ShowsNoManaFeedback(dry), "a ready spell without the mana");

            // Key press read after the player already cast it this frame: mana spent below the cost, cooldown running.
            var justCast = dry;
            justCast.CooldownRemaining = 1.2f;
            Assert.IsFalse(CombatSlotView.ShowsNoManaFeedback(justCast), "a successful cast is not 'not enough mana'");

            var paid = dry;
            paid.EnoughMana = true;
            Assert.IsFalse(CombatSlotView.ShowsNoManaFeedback(paid), "enough mana");
            Assert.IsFalse(CombatSlotView.ShowsNoManaFeedback(new CombatSlotState { Id = "item.sword", Kind = CombatSlotKind.Weapon, Owned = true }), "weapon");
            Assert.IsFalse(CombatSlotView.ShowsNoManaFeedback(default), "empty slot");
        }

        [Test]
        public void Hud_has_compact_parts_in_their_corners()
        {
            _ui.ShowState(UIState.Hud);
            Assert.AreEqual(new Vector2(1f, 1f), ((RectTransform)Find("MinimapSlot").transform).anchorMin, "minimap space top-right");
            Assert.IsNull(Find("MinimapSlot").GetComponent<Graphic>(), "the slot itself has no graphic (the minimap is drawn by its child)");
            Assert.AreEqual(new Vector2(0f, 1f), ((RectTransform)Find("Level").transform).anchorMin, "level top-left");
            Assert.IsNull(Find("Objective").transform.parent.GetComponent<Image>(), "objective text has no background panel");
            Assert.IsNull(Find("Objective").GetComponent<Image>());
            Assert.IsNotNull(Find("TargetFrame").GetComponent<HudTargetFrame>(), "enemy target frame");
            foreach (var name in new[] { "PauseButton", "InventoryButton", "VendorButton" })
            {
                var rt = (RectTransform)Find(name).transform;
                Assert.LessOrEqual(rt.sizeDelta.x, 60f, name + " is a small icon");
                Assert.IsNotNull(rt.Find("Icon").GetComponent<Image>().sprite, name + " has a pixel icon");
            }
        }

        // ---- inventory ---------------------------------------------------------------------------

        [Test]
        public void Inventory_is_a_compact_window_and_the_hud_stays_behind()
        {
            OpenInventory();
            Assert.IsTrue(Find("Hud").activeSelf);
            var panel = (RectTransform)Find("Inventory").transform.Find("Panel");
            var area = panel.rect.width * panel.rect.height / (1920f * 1080f);
            Assert.Less(area, 0.45f, "a compact window, not a full-screen menu");
            Assert.IsNotNull(panel.GetComponentInChildren<CharacterPreview>(true), "3D hero preview");
            Assert.IsNotNull(panel.Find("WeaponSlot"), "the only real equipment slot");
            Assert.AreEqual(2, Field<ItemSlotView[]>(Screen, "combatSlotViews").Length, "two combat slots");
            Assert.AreEqual(5, Field<Button[]>(Screen, "categoryTabs").Length, "All + weapons, resources, potions, spells");
        }

        [Test]
        public void Inventory_categories_filter_the_grid()
        {
            Assert.AreEqual(InventoryResult.Success, _inventory.TryAdd("item.wood", 5));
            Assert.AreEqual(InventoryResult.Success, _inventory.TryAdd("item.axe", 1));
            OpenInventory();
            var screen = Screen;

            screen.ShowCategory(InventoryCategory.All);
            Assert.AreEqual(_inventory.Items.Count, Shown(screen), "All: every bag stack");

            screen.ShowCategory(InventoryCategory.Weapons);
            Assert.AreEqual(1, Shown(screen), "Weapons: the axe (the sword is equipped)");
            Assert.AreEqual(0, screen.CellOf("item.axe"));
            Assert.AreEqual(-1, screen.CellOf("item.wood"));

            screen.ShowCategory(InventoryCategory.Resources);
            Assert.AreEqual(0, screen.CellOf("item.wood"));
            Assert.AreEqual(-1, screen.CellOf("item.potion_health"));

            screen.ShowCategory(InventoryCategory.Potions);
            Assert.AreEqual(0, screen.CellOf("item.potion_health"));
            Assert.AreEqual(1, Shown(screen));

            screen.ShowCategory(InventoryCategory.Spells);
            Assert.AreEqual(0, Shown(screen), "no combat slots in the test scene: no spells");
            Assert.IsTrue(Field<Text>(screen, "emptyText").gameObject.activeSelf, "an empty tab says so");

            screen.ShowCategory(InventoryCategory.Potions);
            Field<ItemSlotView[]>(screen, "slots")[0].Button.onClick.Invoke();
            Assert.AreEqual("item.potion_health", screen.SelectedId, "a cell selects the item of its category");
            StringAssert.Contains("2", Field<Text>(screen, "detailBody").text, "details show the quantity");
            Assert.IsTrue(Field<Button>(screen, "useButton").gameObject.activeSelf, "a potion can be used");
        }

        [Test]
        public void Dragging_a_weapon_onto_the_weapon_slot_equips_it_on_PC()
        {
            Assert.AreEqual(InventoryResult.Success, _inventory.TryAdd("item.axe", 1));
            OpenInventory();
            var screen = Screen;
            screen.ShowCategory(InventoryCategory.Weapons);
            var cell = screen.CellOf("item.axe");
            var pointer = new PointerEventData(null) { position = new Vector2(300f, 300f) };

            Assert.IsTrue(screen.BeginDrag(cell, pointer), "a weapon can be dragged on PC");
            Assert.IsTrue(screen.IsDragging);
            Assert.IsTrue(Field<Image>(screen, "dragGhost").gameObject.activeSelf, "a ghost icon follows the pointer");
            screen.Drop(InventoryDropTarget.Kind.WeaponSlot, 0);
            screen.EndDrag();
            Assert.AreEqual("item.axe", _inventory.EquippedWeaponId, "dropped on the weapon slot: equipped");
            Assert.IsFalse(Field<Image>(screen, "dragGhost").gameObject.activeSelf);

            screen.ShowCategory(InventoryCategory.Resources);
            Assert.AreEqual(InventoryResult.Success, _inventory.TryAdd("item.wood", 1));
            Assert.IsFalse(screen.BeginDrag(screen.CellOf("item.wood"), pointer), "resources cannot be dragged into slots");
        }

        [Test]
        public void Dragging_is_off_on_touch_screens()
        {
            Assert.AreEqual(InventoryResult.Success, _inventory.TryAdd("item.axe", 1));
            OpenInventory();
            var screen = Screen;
            screen.ShowCategory(InventoryCategory.Weapons);
            UILayoutMode.ForceTouch = true;
            screen.Refresh();
            Assert.IsFalse(screen.BeginDrag(screen.CellOf("item.axe"), new PointerEventData(null)), "touch: tap to assign instead");
            StringAssert.Contains("tap", Field<Text>(screen, "assignHint").text.ToLowerInvariant());
        }

        [Test]
        public void New_texts_are_localized()
        {
            OpenInventory();
            var tab = Find("Tab4").GetComponentInChildren<Text>(true);
            var equipment = Find("EquipmentLabel").GetComponent<Text>();
            Assert.AreEqual("Spells", tab.text);
            _localization.Service.SetLanguage(Languages.Russian);
            try
            {
                Assert.AreEqual("Заклинания", tab.text);
                Assert.AreEqual("Экипировка", equipment.text);
                _localization.Service.SetLanguage(Languages.Kazakh);
                Assert.AreEqual("Дуғалар", tab.text);
                Assert.AreEqual("Жабдық", equipment.text);
                Screen.Refresh();
                StringAssert.StartsWith("Денсаулық", Field<Text>(Screen, "statNames").text);
            }
            finally
            {
                _localization.Service.SetLanguage(Languages.English);
            }
        }

        // ---- helpers -----------------------------------------------------------------------------

        private void OpenInventory()
        {
            _ui.ShowState(UIState.Hud);
            _ui.OpenInventory();
            Assert.AreEqual(UIState.Inventory, _ui.State);
        }

        private InventoryScreen Screen => Find("Inventory").GetComponent<InventoryScreen>();

        private static int Shown(InventoryScreen screen) =>
            Field<ItemSlotView[]>(screen, "slots").Count(s => s.transform.Find("Icon").GetComponent<Image>().enabled);

        /// <summary>
        /// Share of a 1920x1080 screen covered by visible HUD graphics (text measured by its preferred size, the reserved
        /// minimap area counted as covered, the enemy frame and a message shown: the worst case). Touch adds the on-screen
        /// controls. Sampled on a 10-unit grid, so overlaps count once.
        /// </summary>
        private float HudCoverage(bool touch)
        {
            UILayoutMode.ForceTouch = touch;
            _ui.ShowState(UIState.Hud);
            var hud = Find("Hud");
            hud.GetComponent<HudLayout>().Apply(touch);

            var frame = Find("TargetFrame").transform.Find("Frame");
            frame.gameObject.SetActive(true);
            frame.Find("Name").GetComponent<Text>().text = "Goblin Raider";
            frame.Find("TargetLevel").GetComponent<Text>().text = "Lv 1";
            ((RectTransform)frame).anchoredPosition = new Vector2(0f, 120f);
            _ui.ShowMessage("Slot 2: Heal", false);

            var canvases = new List<Canvas> { _ui.GetComponent<Canvas>() };
            if (touch)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobilePrefabPath);
                Assert.IsNotNull(prefab, MobilePrefabPath);
                var mobile = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _scene);
                mobile.transform.Find("Controls").gameObject.SetActive(true);
                canvases.Add(mobile.GetComponent<Canvas>());
            }

            var rects = new List<Rect>();
            foreach (var canvas in canvases)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                var rt = (RectTransform)canvas.transform;
                rt.localScale = Vector3.one;
                rt.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                rt.sizeDelta = new Vector2(1920f, 1080f);
                Canvas.ForceUpdateCanvases();
                foreach (var g in canvas.GetComponentsInChildren<Graphic>(false))
                {
                    if (Visible(g, out var r)) rects.Add(r);
                }
            }

            rects.Add(WorldRect((RectTransform)Find("MinimapSlot").transform));

            var covered = 0;
            for (var y = 0; y < 108; y++)
            for (var x = 0; x < 192; x++)
            {
                var p = new Vector2(-960f + (x + 0.5f) * 10f, -540f + (y + 0.5f) * 10f);
                if (rects.Any(r => r.Contains(p))) covered++;
            }

            return covered / (192f * 108f);
        }

        private static bool Visible(Graphic g, out Rect rect)
        {
            rect = default;
            if (!g.enabled || !g.gameObject.activeInHierarchy) return false;
            var alpha = g.color.a;
            foreach (var group in g.GetComponentsInParent<CanvasGroup>()) alpha *= group.alpha;
            if (alpha < 0.02f) return false;
            if (g is Image image && image.type == Image.Type.Filled && image.fillAmount <= 0.001f) return false;
            rect = WorldRect(g.rectTransform);
            if (g is Text text)
            {
                if (string.IsNullOrEmpty(text.text)) return false;
                var local = g.rectTransform.rect;
                var w = Mathf.Min(local.width, text.preferredWidth) / Mathf.Max(1f, local.width) * rect.width;
                var h = Mathf.Min(local.height, text.preferredHeight) / Mathf.Max(1f, local.height) * rect.height;
                var a = text.alignment;
                var x = a == TextAnchor.UpperLeft || a == TextAnchor.MiddleLeft || a == TextAnchor.LowerLeft ? rect.xMin
                    : a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight ? rect.xMax - w
                    : rect.center.x - w / 2f;
                var y = a == TextAnchor.LowerLeft || a == TextAnchor.LowerCenter || a == TextAnchor.LowerRight ? rect.yMin
                    : a == TextAnchor.UpperLeft || a == TextAnchor.UpperCenter || a == TextAnchor.UpperRight ? rect.yMax - h
                    : rect.center.y - h / 2f;
                rect = new Rect(x, y, w, h);
            }

            return rect.width > 0f && rect.height > 0f;
        }

        private static Rect WorldRect(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        private static T Field<T>(object target, string name)
        {
            var field = target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            return (T)field.GetValue(target);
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
