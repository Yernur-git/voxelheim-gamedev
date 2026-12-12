using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Voxelheim.Items;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Inventory window (3 pages). The equipment strip on the left (weapon slot + the two combat slots) is always
    /// visible so drag and drop works from every page; the pages are Items (filter, grid, details with comparison),
    /// Character (3D hero, stats, traits) and Progression (level, XP, gains, level curve).
    /// </summary>
    public static partial class UIBuilder
    {
        public const int InventoryColumns = 8;
        public const float InventoryCell = 104f;
        private const float InventoryGap = 8f;
        private const float PageX = 236f;
        private const float PageWidth = 936f;
        private const float PageTop = -100f;
        private const float PageHeight = 580f;

        /// <summary>XP needed for each level when the Progression level table is not in the project.</summary>
        private static readonly int[] FallbackLevelCurve = { 100, 150, 200, 250, 300, 350, 400, 450, 500 };

        public static InventoryScreen BuildInventory(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Inventory", parent));
            var screen = root.gameObject.AddComponent<InventoryScreen>();
            // Own canvas above the HUD slot buttons (12) and the on-screen controls (10): the window and its dim cover them.
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            // A light dim: the world stays visible around the compact window.
            Img(Bleed(Rt("Dim", root)), kit.White, new Color(0.03f, 0.02f, 0.01f, 0.45f), Image.Type.Simple, true);
            var panel = Panel(kit, Place(Rt("Panel", root), Center, Center, Vector2.zero, new Vector2(1200f, 700f)));
            var layout = root.gameObject.AddComponent<HudLayout>();
            Wire(layout, so =>
            {
                var array = Find(so, "placements");
                array.arraySize = 1;
                var e = array.GetArrayElementAtIndex(0);
                e.FindPropertyRelative("target").objectReferenceValue = panel;
                e.FindPropertyRelative("pcAnchor").vector2Value = Center;
                e.FindPropertyRelative("pcScale").floatValue = 1f;
                e.FindPropertyRelative("touchAnchor").vector2Value = Center;
                e.FindPropertyRelative("touchScale").floatValue = 1.12f; // bigger cells for fingers
            });

            // ---- header: page tabs, gold, close ----
            var pageDefs = new[]
            {
                ("ui.inventory.page_items", "Items", "bag"), ("ui.inventory.page_character", "Character", "character"),
                ("ui.inventory.page_progress", "Progress", "progress"),
            };
            var pageTabs = new Button[pageDefs.Length];
            var pageSelected = new GameObject[pageDefs.Length];
            for (var i = 0; i < pageDefs.Length; i++)
            {
                pageTabs[i] = TabButton(kit, panel, "PageTab" + i, pageDefs[i].Item1, pageDefs[i].Item2, TopLeft, new Vector2(28f + i * 236f, -24f),
                    new Vector2(226f, 62f), kit.Icon(pageDefs[i].Item3), 24, out pageSelected[i]);
                ((RectTransform)pageTabs[i].transform).pivot = TopLeft;
            }

            var goldRoot = Place(Rt("Gold", panel), TopRight, TopRight, new Vector2(-104f, -36f), new Vector2(200f, 40f));
            var goldText = GoldRow(kit, goldRoot, 26);
            var close = IconButton(kit, panel, "Close", kit.Icon("close"), 56f);
            ((RectTransform)close.transform).anchoredPosition = new Vector2(-24f, -26f);
            Img(Place(Rt("HeaderLine", panel), TopLeft, TopLeft, new Vector2(20f, -90f), new Vector2(1160f, 3f)), kit.White, UIPalette.Frame,
                Image.Type.Simple, false);

            // ---- left: equipment strip (direct children of the panel) ----
            Img(Place(Rt("EquipmentWell", panel), TopLeft, TopLeft, new Vector2(22f, PageTop), new Vector2(196f, PageHeight)), kit.Well, Color.white,
                Image.Type.Sliced, false);
            Localize(Txt(Place(Rt("EquipmentLabel", panel), TopLeft, TopLeft, new Vector2(30f, PageTop - 10f), new Vector2(180f, 26f)), kit, "",
                TypeSmall, UIPalette.GoldToken, TextAnchor.MiddleCenter, FontStyle.Bold, true), "ui.inventory.equipment", "Equipment");
            var weaponSlot = SlotView(kit, panel, "WeaponSlot", new Vector2(120f - 46f, PageTop - 44f), 92f);
            AddDropTarget(weaponSlot.gameObject, InventoryDropTarget.Kind.WeaponSlot, 0);
            AddDragSource(weaponSlot.gameObject, -1);
            var weaponName = Txt(Place(Rt("WeaponName", panel), TopLeft, TopLeft, new Vector2(30f, PageTop - 142f), new Vector2(180f, 48f)), kit, "",
                TypeTiny + 1, UIPalette.Text, TextAnchor.UpperCenter, FontStyle.Bold, true);

            var combatGroup = Place(Rt(InventoryCombatName, panel), TopLeft, TopLeft, new Vector2(30f, PageTop - 200f), new Vector2(180f, 330f));
            Localize(Txt(Place(Rt("SlotsLabel", combatGroup), TopLeft, TopLeft, Vector2.zero, new Vector2(180f, 26f)), kit, "", TypeSmall,
                UIPalette.GoldToken, TextAnchor.MiddleCenter, FontStyle.Bold, true), "ui.inventory.combat_slots", "Combat slots");
            var combat = new ItemSlotView[2];
            for (var i = 0; i < combat.Length; i++)
            {
                combat[i] = SlotView(kit, combatGroup, "CombatSlot" + (i + 1), new Vector2(6f + i * 88f, -34f), 80f);
                Txt(Place(Rt("Key", combat[i].transform), TopLeft, TopLeft, new Vector2(6f, -1f), new Vector2(24f, 22f)), kit, (i + 1).ToString(), 16,
                    UIPalette.GoldLight, TextAnchor.UpperLeft, FontStyle.Bold);
                AddDropTarget(combat[i].gameObject, InventoryDropTarget.Kind.CombatSlot, i);
            }

            var hint = Txt(Place(Rt("AssignHint", combatGroup), TopLeft, TopLeft, new Vector2(0f, -124f), new Vector2(180f, 160f)), kit, "", TypeTiny,
                UIPalette.TextMuted, TextAnchor.UpperCenter, FontStyle.Italic, true);
            var slotsText = Txt(Place(Rt("SlotsCount", panel), TopLeft, TopLeft, new Vector2(30f, PageTop - PageHeight + 40f), new Vector2(180f, 28f)), kit,
                "", TypeTiny, UIPalette.TextMuted, TextAnchor.MiddleCenter);

            // ---- pages ----
            var pages = new GameObject[3];
            for (var i = 0; i < pages.Length; i++)
                pages[i] = Place(Rt("Page" + (InventoryPage)i, panel), TopLeft, TopLeft, new Vector2(PageX, PageTop), new Vector2(PageWidth, PageHeight))
                    .gameObject;

            // Items page.
            var items = (RectTransform)pages[0].transform;
            var tabIcons = new[] { kit.Icon("all"), kit.Icon("sword"), kit.Icon("wood"), kit.Icon("potion_health"), kit.Icon("spellbook") };
            var tabKeys = new[]
            {
                ("ui.inventory.cat_all", "All"), ("ui.inventory.cat_weapons", "Weapons"), ("ui.inventory.cat_resources", "Resources"),
                ("ui.inventory.cat_potions", "Potions"), ("ui.inventory.cat_spells", "Spells"),
            };
            var tabs = new Button[tabKeys.Length];
            var tabSelected = new GameObject[tabKeys.Length];
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i] = TabButton(kit, items, "Tab" + i, tabKeys[i].Item1, tabKeys[i].Item2, TopLeft, new Vector2(i * 187.5f, 0f), new Vector2(181f, 52f),
                    tabIcons[i], TypeSmall, out tabSelected[i]);
                ((RectTransform)tabs[i].transform).pivot = TopLeft;
                tabSelected[i].SetActive(i == 0);
            }

            var slots = new ItemSlotView[InventoryModel.DefaultSlotCount];
            var step = InventoryCell + InventoryGap;
            var gridX = (PageWidth - (InventoryColumns * step - InventoryGap)) / 2f;
            for (var i = 0; i < slots.Length; i++)
            {
                var col = i % InventoryColumns;
                var row = i / InventoryColumns;
                slots[i] = SlotView(kit, items, "Slot" + i, new Vector2(gridX + col * step, -64f - row * step), InventoryCell);
                AddDragSource(slots[i].gameObject, i);
            }

            var empty = Txt(Place(Rt("EmptyCategory", items), TopLeft, TopLeft, new Vector2(0f, -64f), new Vector2(PageWidth, 2f * step - InventoryGap)), kit,
                "", TypeBody, UIPalette.TextMuted, TextAnchor.MiddleCenter, FontStyle.Italic);
            empty.gameObject.SetActive(false);

            var detailsY = -64f - 2f * step - 4f;
            var details = Place(Rt("Details", items), TopLeft, TopLeft, new Vector2(0f, detailsY), new Vector2(PageWidth, PageHeight + detailsY));
            Img(details, kit.Well, Color.white, Image.Type.Sliced, true);
            var detailRarity = Img(Place(Rt("IconFrame", details), TopLeft, TopLeft, new Vector2(16f, -16f), new Vector2(80f, 80f)), kit.SlotRarity,
                UIPalette.RarityCommon, Image.Type.Sliced, false);
            var detailIcon = Img(Place(Rt("Icon", details), TopLeft, TopLeft, new Vector2(26f, -26f), new Vector2(60f, 60f)), null, Color.white,
                Image.Type.Simple, false);
            detailIcon.preserveAspect = true;
            var name = Txt(Place(Rt("Name", details), TopLeft, TopLeft, new Vector2(110f, -14f), new Vector2(420f, 40f)), kit, "", TypeHeading - 2,
                UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            var category = Txt(Place(Rt("Category", details), TopLeft, TopLeft, new Vector2(110f, -54f), new Vector2(420f, 28f)), kit, "", TypeTiny + 1,
                UIPalette.TextMuted, TextAnchor.MiddleLeft, FontStyle.Italic, true);
            var body = Txt(Place(Rt("Body", details), TopLeft, TopLeft, new Vector2(20f, -106f), new Vector2(440f, 150f)), kit, "", TypeTiny + 1,
                UIPalette.Text, TextAnchor.UpperLeft);
            body.verticalOverflow = VerticalWrapMode.Truncate;
            var compare = Txt(Place(Rt("Compare", details), TopLeft, TopLeft, new Vector2(480f, -16f), new Vector2(440f, 120f)), kit, "", TypeTiny,
                UIPalette.Text, TextAnchor.UpperLeft);
            compare.verticalOverflow = VerticalWrapMode.Truncate;

            var buttonSize = new Vector2(220f, 56f);
            var equip = Btn(kit, details, "Equip", "ui.inventory.equip", "Equip", BottomRight, BottomRight, new Vector2(-16f, 16f), buttonSize, 22,
                ButtonStyle.Primary);
            var equipText = equip.GetComponentInChildren<Text>();
            Object.DestroyImmediate(equipText.GetComponent<LocalizedText>()); // text set by the screen (Equip/Equipped)
            var use = Btn(kit, details, "Use", "ui.inventory.use", "Use", BottomRight, BottomRight, new Vector2(-16f, 16f), buttonSize, 22,
                ButtonStyle.Primary);
            var drop = Btn(kit, details, "Drop", null, "Drop", BottomRight, BottomRight, new Vector2(-248f, 16f), new Vector2(190f, 56f), TypeSmall,
                ButtonStyle.Normal, kit.Icon("trash"));
            var dropText = drop.transform.Find("Label").GetComponent<Text>();
            var assign = new Button[2];
            var assignTexts = new Text[2];
            for (var i = 0; i < assign.Length; i++)
            {
                assign[i] = Btn(kit, details, "ToSlot" + (i + 1), null, "To slot " + (i + 1), BottomRight, BottomRight,
                    new Vector2(-16f - (1 - i) * 232f, 84f), new Vector2(220f, 52f), TypeSmall);
                assignTexts[i] = assign[i].GetComponentInChildren<Text>();
                assign[i].gameObject.SetActive(false);
            }

            // Character page.
            var character = (RectTransform)pages[1].transform;
            var previewFrame = Place(Rt("Preview", character), TopLeft, TopLeft, Vector2.zero, new Vector2(330f, PageHeight));
            Img(previewFrame, kit.Well, Color.white, Image.Type.Sliced, false);
            var previewImage = Stretch(Rt("Model", previewFrame), 6f, 6f, 6f, 6f).gameObject.AddComponent<RawImage>();
            previewImage.color = new Color(0.075f, 0.055f, 0.04f, 1f); // CharacterPreview turns it white with the hero texture
            previewImage.raycastTarget = true; // drag to rotate
            var preview = previewImage.gameObject.AddComponent<CharacterPreview>();
            Wire(preview, so =>
            {
                Ref(so, "image", previewImage);
                so.FindProperty("startYaw").floatValue = 320f; // a three-quarter front view
                so.FindProperty("background").colorValue = new Color(0.075f, 0.055f, 0.04f, 1f);
                so.FindProperty("textureSize").vector2IntValue = new Vector2Int(448, 784);
            });
            Localize(Txt(Place(Rt("RotateHint", previewFrame), Bottom, Bottom, new Vector2(0f, 10f), new Vector2(310f, 24f)), kit, "", TypeTiny,
                UIPalette.TextMuted, TextAnchor.MiddleCenter, FontStyle.Italic, true), "ui.inventory.rotate_hint", "Drag to rotate");

            const float cx = 360f;
            var charLevel = Txt(Place(Rt("CharLevel", character), TopLeft, TopLeft, new Vector2(cx, -4f), new Vector2(560f, 48f)), kit, "", TypeTitle,
                UIPalette.GoldLight, TextAnchor.MiddleLeft, FontStyle.Bold);
            Shadowed(charLevel);
            Header(kit, character, "StatsHeader", "ui.inventory.stats", "Stats", new Vector2(cx, -64f), new Vector2(560f, 30f));
            var statIcons = new[] { "heart", "mana", "physical", "magic", "defense", "speed" };
            const float statLine = 36f;
            for (var i = 0; i < statIcons.Length; i++)
                Img(Place(Rt("StatIcon" + i, character), TopLeft, TopLeft, new Vector2(cx, -100f - i * statLine - 2f), new Vector2(30f, 30f)),
                    kit.Icon(statIcons[i]), Color.white, Image.Type.Simple, false).preserveAspect = true;
            var statNames = Txt(Place(Rt("StatNames", character), TopLeft, TopLeft, new Vector2(cx + 42f, -100f), new Vector2(300f, 6f * statLine)), kit,
                "", 23, UIPalette.Text, TextAnchor.UpperLeft);
            statNames.lineSpacing = statLine / (23f * 1.362f);
            var statValues = Txt(Place(Rt("StatValues", character), TopLeft, TopLeft, new Vector2(cx + 340f, -100f), new Vector2(220f, 6f * statLine)),
                kit, "", 23, UIPalette.Accent, TextAnchor.UpperRight, FontStyle.Bold);
            statValues.lineSpacing = statNames.lineSpacing;
            Header(kit, character, "TraitsHeader", "ui.inventory.traits", "Race traits", new Vector2(cx, -334f), new Vector2(560f, 30f));
            var traits = Txt(Place(Rt("Traits", character), TopLeft, TopLeft, new Vector2(cx, -370f), new Vector2(560f, 120f)), kit, "", TypeSmall,
                UIPalette.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);

            // Progression page.
            var progress = (RectTransform)pages[2].transform;
            var progressLevel = Txt(Place(Rt("ProgressLevel", progress), TopLeft, TopLeft, new Vector2(0f, -4f), new Vector2(560f, 48f)), kit, "",
                TypeTitle, UIPalette.GoldLight, TextAnchor.MiddleLeft, FontStyle.Bold);
            Shadowed(progressLevel);
            var progressXp = Bar(kit, progress, "ProgressXp", TopLeft, TopLeft, new Vector2(0f, -62f), new Vector2(PageWidth, 30f), UIPalette.Xp,
                Color.clear, 18);
            var toNext = Txt(Place(Rt("ToNext", progress), TopLeft, TopLeft, new Vector2(0f, -98f), new Vector2(PageWidth, 30f)), kit, "", TypeSmall,
                UIPalette.TextMuted, TextAnchor.MiddleLeft, FontStyle.Italic);
            Header(kit, progress, "BonusesHeader", "ui.progress.race_bonuses", "Race bonuses", new Vector2(0f, -144f), new Vector2(440f, 30f));
            var bonuses = Txt(Place(Rt("Bonuses", progress), TopLeft, TopLeft, new Vector2(0f, -178f), new Vector2(440f, 110f)), kit, "", TypeSmall,
                UIPalette.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);
            Header(kit, progress, "GainsHeader", "ui.progress.gains", "Gained from levels", new Vector2(500f, -144f), new Vector2(436f, 30f));
            var gainNames = Txt(Place(Rt("GainNames", progress), TopLeft, TopLeft, new Vector2(500f, -178f), new Vector2(260f, 150f)), kit, "", TypeSmall,
                UIPalette.Text, TextAnchor.UpperLeft);
            var gainValues = Txt(Place(Rt("GainValues", progress), TopLeft, TopLeft, new Vector2(760f, -178f), new Vector2(176f, 150f)), kit, "", TypeSmall,
                UIPalette.Accent, TextAnchor.UpperRight, FontStyle.Bold);

            Header(kit, progress, "CurveHeader", "ui.progress.curve", "XP needed for each level", new Vector2(0f, -340f), new Vector2(PageWidth, 30f));
            var curveWell = Place(Rt("Curve", progress), TopLeft, TopLeft, new Vector2(0f, -374f), new Vector2(PageWidth, 206f));
            Img(curveWell, kit.Well, Color.white, Image.Type.Sliced, false);
            var curve = LoadLevelCurve();
            const float curveHeight = 130f;
            var bars = new Image[curve.Length];
            var labels = new Text[curve.Length];
            var barStep = (PageWidth - 40f) / Mathf.Max(1, curve.Length);
            for (var i = 0; i < curve.Length; i++)
            {
                var x = 20f + barStep * (i + 0.5f);
                bars[i] = Img(Place(Rt("Bar" + i, curveWell), BottomLeft, Bottom, new Vector2(x, 40f), new Vector2(barStep * 0.6f, curveHeight)),
                    kit.White, UIPalette.Frame, Image.Type.Simple, false);
                var value = Txt(Place(Rt("Xp", bars[i].rectTransform), Top, Bottom, new Vector2(0f, 4f), new Vector2(barStep, 24f)), kit,
                    UINumbers.Get(curve[i]), TypeTiny - 2, UIPalette.TextMuted, TextAnchor.LowerCenter);
                value.horizontalOverflow = HorizontalWrapMode.Overflow;
                labels[i] = Txt(Place(Rt("Label" + i, curveWell), BottomLeft, Bottom, new Vector2(x, 8f), new Vector2(barStep, 28f)), kit,
                    (i + 2).ToString(), TypeTiny + 1, UIPalette.TextMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            }

            pages[1].SetActive(false);
            pages[2].SetActive(false);

            // Drag ghost (PC): follows the pointer above everything in the window.
            var ghost = Img(Place(Rt("DragGhost", root), Center, Center, Vector2.zero, new Vector2(72f, 72f)), null, new Color(1f, 1f, 1f, 0.85f),
                Image.Type.Simple, false);
            ghost.preserveAspect = true;
            ghost.gameObject.SetActive(false);

            Wire(screen, so =>
            {
                SetArray(so, "slots", slots);
                Ref(so, "weaponSlot", weaponSlot);
                Ref(so, "weaponName", weaponName);
                Ref(so, "slotsText", slotsText);
                Ref(so, "goldText", goldText);
                Ref(so, "emptyText", empty);
                Ref(so, "detailIcon", detailIcon);
                Ref(so, "detailName", name);
                Ref(so, "detailCategory", category);
                Ref(so, "detailBody", body);
                Ref(so, "equipButton", equip);
                Ref(so, "equipButtonText", equipText);
                Ref(so, "useButton", use);
                Ref(so, "closeButton", close);
                SetArray(so, "categoryTabs", tabs);
                SetArray(so, "categorySelected", tabSelected);
                Ref(so, "preview", preview);
                Ref(so, "levelText", charLevel);
                Ref(so, "statNames", statNames);
                Ref(so, "statValues", statValues);
                SetArray(so, "combatSlotViews", combat);
                SetArray(so, "assignButtons", assign);
                SetArray(so, "assignButtonTexts", assignTexts);
                Ref(so, "assignHint", hint);
                Ref(so, "dragGhost", ghost);
                SetArray(so, "pageTabs", pageTabs);
                SetArray(so, "pageSelected", pageSelected);
                SetArray(so, "pages", pages);
                Ref(so, "dropButton", drop);
                Ref(so, "dropButtonText", dropText);
                Ref(so, "detailRarity", detailRarity);
                Ref(so, "detailCompare", compare);
                Ref(so, "traitsText", traits);
                Ref(so, "progressLevel", progressLevel);
                Ref(so, "progressXp", progressXp);
                Ref(so, "progressToNext", toNext);
                Ref(so, "progressBonuses", bonuses);
                Ref(so, "progressGainNames", gainNames);
                Ref(so, "progressGainValues", gainValues);
                var curveArray = Find(so, "levelCurve");
                curveArray.arraySize = curve.Length;
                for (var i = 0; i < curve.Length; i++) curveArray.GetArrayElementAtIndex(i).intValue = curve[i];
                SetArray(so, "curveBars", bars);
                SetArray(so, "curveLabels", labels);
                Find(so, "curveHeight").floatValue = curveHeight;
            });
            Animate(screen, panel);
            return screen;
        }

        /// <summary>
        /// XP to the next level for each level, read from Progression's LevelTable asset (UI cannot reference the Progression
        /// assembly, so the numbers are baked into the inventory screen when the UI is built).
        /// </summary>
        public static int[] LoadLevelCurve()
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(LevelTablePath);
            if (asset == null) return (int[])FallbackLevelCurve.Clone();
            var property = new SerializedObject(asset).FindProperty("xpToNextLevel");
            if (property == null || !property.isArray || property.arraySize == 0) return (int[])FallbackLevelCurve.Clone();
            var result = new int[property.arraySize];
            for (var i = 0; i < result.Length; i++) result[i] = property.GetArrayElementAtIndex(i).intValue;
            return result;
        }

        private static void AddDragSource(GameObject go, int cell)
        {
            var source = go.AddComponent<InventoryDragSource>();
            Wire(source, so => so.FindProperty("cell").intValue = cell);
        }

        private static void AddDropTarget(GameObject go, InventoryDropTarget.Kind kind, int slot)
        {
            var target = go.AddComponent<InventoryDropTarget>();
            Wire(target, so =>
            {
                so.FindProperty("kind").enumValueIndex = (int)kind;
                so.FindProperty("slot").intValue = slot;
            });
        }
    }
}
