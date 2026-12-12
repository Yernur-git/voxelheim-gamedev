using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Builds the whole uGUI hierarchy of the game UI (reference 1920x1080 landscape, scaled by height) from the design
    /// system (UI/DESIGN_SYSTEM.md): generated pixel 9-slice frames, Noto Sans type scale, sprite-swap buttons with press
    /// feedback and UI sounds, short unscaled open animations. Screens are in the partial files
    /// (UIBuilder.Menus / .Hud / .Inventory); this file holds the kit, the root and the primitives.
    /// </summary>
    public static partial class UIBuilder
    {
        public sealed class Kit
        {
            /// <summary>Noto Sans Regular (normal and italic text).</summary>
            public Font Font;

            /// <summary>Noto Sans Bold (titles, buttons, values: every text with a bold style).</summary>
            public Font BoldFont;

            public Sprite Panel, Well, Button, ButtonHover, ButtonPressed, ButtonDisabled, Primary, PrimaryHover, PrimaryPressed, Tab;
            public Sprite Slot, SlotRarity, Frame, BarBack, BarFill, Tooltip, RoundFrame, Circle, Badge, Ornament, Knob, Check;
            public Sprite White, Coin, Logo, Vignette, Glow, Sparkle;

            /// <summary>Minimap marks.</summary>
            public Sprite MapArrow, MapDot, MapQuest, MapDoor, MapSkull, MapTarget;

            public readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>();

            public Font FontFor(FontStyle style) => style == FontStyle.Bold || style == FontStyle.BoldAndItalic ? BoldFont : Font;

            /// <summary>Icon by short name ("heart" → ui_icon_heart), or null.</summary>
            public Sprite Icon(string name) => Icons.TryGetValue("ui_icon_" + name, out var s) ? s : null;
        }

        public const string RegularFontPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Regular.ttf";
        public const string BoldFontPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Bold.ttf";
        public const string LevelTablePath = "Assets/_Project/Progression/Data/LevelTable.asset";

        // ---- type scale (canvas units at the 1080 reference) and spacing ----
        public const int TypeDisplay = 56;
        public const int TypeTitle = 40;
        public const int TypeHeading = 30;
        public const int TypeBody = 24;
        public const int TypeSmall = 20;
        public const int TypeTiny = 16;
        public const float Space1 = 4f, Space2 = 8f, Space3 = 12f, Space4 = 16f, Space5 = 24f, Space6 = 32f, Space7 = 48f;

        /// <summary>Dark text on gold buttons.</summary>
        private static readonly Color InkOnGold = UIPalette.Hex(0x2A1708);

        private static int _uiLayer;

        /// <summary>The shared Noto Sans fonts (covers en/ru/kk on every platform).</summary>
        public static void LoadSharedFonts(out Font regular, out Font bold)
        {
            regular = AssetDatabase.LoadAssetAtPath<Font>(RegularFontPath);
            bold = AssetDatabase.LoadAssetAtPath<Font>(BoldFontPath);
            if (regular == null || bold == null) throw new InvalidOperationException("Noto Sans is missing in Assets/_Project/Shared/Fonts/NotoSans");
        }

        public static Kit CreateKit(IReadOnlyDictionary<string, Sprite> sprites)
        {
            LoadSharedFonts(out var regular, out var bold);
            Sprite S(string n) => sprites.TryGetValue(n, out var s) ? s : throw new InvalidOperationException("Missing UI sprite " + n);
            Sprite O(string n) => sprites.TryGetValue(n, out var s) ? s : null;
            var kit = new Kit
            {
                Font = regular,
                BoldFont = bold,
                Panel = S("ui_panel"),
                Well = S("ui_well"),
                Button = S("ui_button"),
                ButtonHover = S("ui_button_hover"),
                ButtonPressed = S("ui_button_pressed"),
                ButtonDisabled = S("ui_button_disabled"),
                Primary = S("ui_button_primary"),
                PrimaryHover = S("ui_button_primary_hover"),
                PrimaryPressed = S("ui_button_primary_pressed"),
                Tab = S("ui_tab"),
                Slot = S("ui_slot"),
                SlotRarity = S("ui_slot_rarity"),
                Frame = S("ui_frame"),
                BarBack = S("ui_bar_back"),
                BarFill = S("ui_bar_fill"),
                Tooltip = S("ui_tooltip"),
                RoundFrame = S("ui_round_frame"),
                Circle = S("ui_circle"),
                Badge = S("ui_badge"),
                Ornament = S("ui_ornament"),
                Knob = S("ui_knob"),
                Check = S("ui_check"),
                White = S("ui_white"),
                Coin = S("ui_coin"),
                Logo = S("ui_logo"),
                Vignette = S("ui_vignette"),
                Glow = S("ui_glow"),
                Sparkle = S("ui_sparkle"),
                MapArrow = O("ui_map_arrow"),
                MapDot = O("ui_map_dot"),
                MapQuest = O("ui_map_quest"),
                MapDoor = O("ui_map_door"),
                MapSkull = O("ui_map_skull"),
                MapTarget = O("ui_map_target"),
            };
            foreach (var pair in sprites)
                if (pair.Key.StartsWith("ui_icon_")) kit.Icons[pair.Key] = pair.Value;
            return kit;
        }

        public static GameUIController Build(Kit kit, ItemCatalog catalog)
        {
            _uiLayer = LayerMask.NameToLayer("UI");
            if (_uiLayer < 0) _uiLayer = 5;

            var rootRect = Rt("GameUI", null);
            var canvas = rootRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            canvas.pixelPerfect = false;
            var scaler = rootRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            rootRect.gameObject.AddComponent<GraphicRaycaster>();
            var controller = rootRect.gameObject.AddComponent<GameUIController>();

            var safe = Stretch(Rt("SafeArea", rootRect));
            safe.gameObject.AddComponent<SafeAreaFitter>();

            var hud = BuildHud(kit, safe);
            var mainMenu = BuildMainMenu(kit, safe);
            var race = BuildRaceSelect(kit, safe);
            var inventory = BuildInventory(kit, safe);
            var vendor = BuildVendor(kit, safe, catalog);
            var pause = BuildPause(kit, safe);
            var settings = BuildSettings(kit, safe);
            var faction = BuildFactionChoice(kit, safe);
            var death = BuildDeathScreen(kit, safe);
            var dialogue = BuildDialogue(kit, safe);
            var victory = BuildVictory(kit, safe);
            var banner = BuildBanner(kit, safe);
            BuildFadeGhost(safe, mainMenu);

            Wire(controller, so =>
            {
                Ref(so, "itemCatalog", catalog);
                Ref(so, "mainMenu", mainMenu);
                Ref(so, "raceSelect", race);
                Ref(so, "settingsScreen", settings);
                Ref(so, "hud", hud);
                Ref(so, "inventoryScreen", inventory);
                Ref(so, "vendorScreen", vendor);
                Ref(so, "pauseScreen", pause);
                Ref(so, "factionChoiceScreen", faction);
                Ref(so, "deathScreen", death);
                Ref(so, "dialogueScreen", dialogue);
                Ref(so, "victoryScreen", victory);
                Ref(so, "banner", banner);
            });
            AddDeathCoordinator(controller, catalog);

            // Start state: only the main menu is visible.
            foreach (var screen in new UIScreen[] { hud, race, inventory, vendor, pause, settings, faction, death, dialogue, victory })
                screen.gameObject.SetActive(false);
            mainMenu.gameObject.SetActive(true);
            return controller;
        }

        /// <summary>The death coordinator next to the controller; scene systems are wired by the scene.</summary>
        public static DeathCoordinatorBehaviour AddDeathCoordinator(GameUIController controller, ItemCatalog catalog)
        {
            var death = controller.GetComponent<DeathCoordinatorBehaviour>();
            if (death == null) death = controller.gameObject.AddComponent<DeathCoordinatorBehaviour>();
            Wire(death, so =>
            {
                Ref(so, "ui", controller);
                if (catalog != null) Ref(so, "itemCatalog", catalog);
            });
            return death;
        }

        // ---- shared pieces -------------------------------------------------------------------------

        /// <summary>
        /// A window: bevelled wood frame with gold rivets and a dark fill, a gold title with ornaments and a divider under
        /// it. Returns the panel; <paramref name="titleText"/> is the title label.
        /// </summary>
        private static RectTransform Window(Kit kit, RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
            string titleKey, string titleFallback, out Text titleText, int titleSize = TypeTitle)
        {
            var panel = Panel(kit, Place(Rt(name, parent), anchor, anchor, position, size));
            titleText = null;
            if (titleKey == null) return panel;
            titleText = Txt(Place(Rt("Title", panel), Top, Top, new Vector2(0f, -22f), new Vector2(size.x - 200f, titleSize + 18f)), kit, titleFallback,
                titleSize, UIPalette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            Localize(titleText, titleKey, titleFallback);
            Shadowed(titleText);
            Divider(kit, panel, "TitleRule", new Vector2(0f, -22f - titleSize - 26f), size.x - 120f);
            return panel;
        }

        /// <summary>Thin rule with a gold diamond in the middle (top-anchored, centred).</summary>
        private static void Divider(Kit kit, RectTransform parent, string name, Vector2 position, float width)
        {
            var rule = Place(Rt(name, parent), Top, Top, position, new Vector2(width, 12f));
            Img(Place(Rt("Line", rule), Center, Center, Vector2.zero, new Vector2(width, 3f)), kit.White, UIPalette.Frame, Image.Type.Simple, false);
            Img(Place(Rt("Shade", rule), Center, Center, new Vector2(0f, -3f), new Vector2(width, 3f)), kit.White, UIPalette.FrameDark, Image.Type.Simple, false);
            Img(Place(Rt("Gem", rule), Center, Center, Vector2.zero, new Vector2(27f, 27f)), kit.Ornament, Color.white, Image.Type.Simple, false);
        }

        /// <summary>Small caps-like section header (muted gold, bold).</summary>
        private static Text Header(Kit kit, RectTransform parent, string name, string key, string fallback, Vector2 pos, Vector2 size, int fontSize = TypeSmall)
        {
            var t = Txt(Place(Rt(name, parent), TopLeft, TopLeft, pos, size), kit, fallback, fontSize, UIPalette.GoldToken, TextAnchor.MiddleLeft,
                FontStyle.Bold, true);
            if (key != null) Localize(t, key, fallback);
            return t;
        }

        /// <summary>Inset well (dark recessed area for lists, details, maps).</summary>
        private static RectTransform Well(Kit kit, RectTransform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var rt = Place(Rt(name, parent), anchor, pivot, pos, size);
            Img(rt, kit.Well, Color.white, Image.Type.Sliced, false);
            return rt;
        }

        private static void BuildFadeGhost(RectTransform safe, MainMenuScreen menu)
        {
            var ghost = Stretch(Rt("MenuFadeGhost", safe));
            ghost.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            var fade = ghost.gameObject.AddComponent<UIFadeGhost>();
            ghost.SetSiblingIndex(menu.transform.GetSiblingIndex() + 1);
            Wire(menu, so => Ref(so, "fadeGhost", fade));
        }

        /// <summary>Adds the open animation (fade + slight grow of <paramref name="panel"/>) and open / close cues to a screen.</summary>
        private static void Animate(UIScreen screen, RectTransform panel, string openCue = SoundCueIds.UiOpen, string closeCue = SoundCueIds.UiClose)
        {
            var group = screen.GetComponent<CanvasGroup>();
            if (group == null) group = screen.gameObject.AddComponent<CanvasGroup>();
            var transition = screen.gameObject.AddComponent<UIPanelTransition>();
            Wire(transition, so =>
            {
                Ref(so, "group", group);
                Ref(so, "panel", panel);
            });
            Wire(screen, so =>
            {
                Find(so, "openCue").stringValue = openCue ?? string.Empty;
                Find(so, "closeCue").stringValue = closeCue ?? string.Empty;
            });
        }

        // ---- widgets ------------------------------------------------------------------------------

        public enum ButtonStyle
        {
            Normal,
            Primary,
        }

        /// <summary>
        /// Framed button: sprite swap (normal / hover / pressed / disabled), press scale and click / hover sounds
        /// (<see cref="UIButtonFeedback"/>), a bold label and an optional pixel icon on the left.
        /// </summary>
        private static Button Btn(Kit kit, RectTransform parent, string name, string key, string fallback, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, int fontSize, ButtonStyle style = ButtonStyle.Normal, Sprite icon = null)
        {
            var rt = Place(Rt(name, parent), anchor, pivot, position, size);
            var primary = style == ButtonStyle.Primary;
            var image = Img(rt, primary ? kit.Primary : kit.Button, Color.white, Image.Type.Sliced, true);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = primary ? kit.PrimaryHover : kit.ButtonHover,
                pressedSprite = primary ? kit.PrimaryPressed : kit.ButtonPressed,
                selectedSprite = primary ? kit.Primary : kit.Button,
                disabledSprite = kit.ButtonDisabled,
            };
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            rt.gameObject.AddComponent<CanvasGroup>();
            rt.gameObject.AddComponent<UIButtonFeedback>();
            var left = 18f;
            if (icon != null)
            {
                var iconSize = Mathf.Min(size.y - 24f, 48f);
                var iconImage = Img(Place(Rt("Icon", rt), Left, Left, new Vector2(16f, 1f), new Vector2(iconSize, iconSize)), icon, Color.white,
                    Image.Type.Simple, false);
                iconImage.preserveAspect = true;
                left = 16f + iconSize + 8f;
            }

            var label = Txt(Stretch(Rt("Label", rt), left, 6f, 18f, 8f), kit, fallback, fontSize, primary ? InkOnGold : UIPalette.Text,
                icon != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, FontStyle.Bold, true);
            if (primary)
            {
                // Dark text on gold: a light bevel instead of the dark outline.
                var outline = label.GetComponent<Outline>();
                outline.effectColor = new Color(1f, 0.92f, 0.7f, 0.45f);
                outline.effectDistance = new Vector2(0f, -1.5f);
            }

            if (key != null) Localize(label, key, fallback);
            return button;
        }

        /// <summary>Small square button with a pixel icon (pivot top-right, so it scales away from the corner).</summary>
        private static Button IconButton(Kit kit, RectTransform parent, string name, Sprite icon, float size)
        {
            var rt = Place(Rt(name, parent), TopRight, TopRight, Vector2.zero, new Vector2(size, size));
            var image = Img(rt, kit.Button, Color.white, Image.Type.Sliced, true);
            image.pixelsPerUnitMultiplier = 1.5f; // thinner frame on small buttons (1 px = 2 units)
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = kit.ButtonHover, pressedSprite = kit.ButtonPressed, selectedSprite = kit.Button, disabledSprite = kit.ButtonDisabled,
            };
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            rt.gameObject.AddComponent<CanvasGroup>();
            rt.gameObject.AddComponent<UIButtonFeedback>();
            var inset = Mathf.Round(size * 0.2f);
            var iconImage = Img(Stretch(Rt("Icon", rt), inset, inset, inset, inset), icon, Color.white, Image.Type.Simple, false);
            iconImage.preserveAspect = true;
            iconImage.enabled = icon != null;
            return button;
        }

        /// <summary>Tab button: dark tab frame, icon + label, a gold frame and brighter label when selected.</summary>
        private static Button TabButton(Kit kit, RectTransform parent, string name, string key, string fallback, Vector2 anchor, Vector2 pos,
            Vector2 size, Sprite icon, int fontSize, out GameObject selected)
        {
            var rt = Place(Rt(name, parent), anchor, anchor, pos, size);
            var image = Img(rt, kit.Tab, Color.white, Image.Type.Sliced, true);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = kit.ButtonHover, pressedSprite = kit.ButtonPressed, selectedSprite = kit.Tab };
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            rt.gameObject.AddComponent<UIButtonFeedback>();
            var sel = Img(Stretch(Rt("Selected", rt)), kit.Button, Color.white, Image.Type.Sliced, false);
            var selFrame = Img(Stretch(Rt("Gold", sel.rectTransform), -3f, -3f, -3f, -3f), kit.Frame, UIPalette.GoldToken, Image.Type.Sliced, false);
            selFrame.pixelsPerUnitMultiplier = 1.5f;
            var iconSize = Mathf.Min(size.y - 16f, 36f);
            var left = 14f;
            if (icon != null)
            {
                Img(Place(Rt("Icon", rt), Left, Left, new Vector2(12f, 0f), new Vector2(iconSize, iconSize)), icon, Color.white, Image.Type.Simple, false)
                    .preserveAspect = true;
                left = 12f + iconSize + 8f;
            }

            Localize(Txt(Stretch(Rt("Label", rt), left, 4f, 10f, 4f), kit, fallback, fontSize, UIPalette.Text, TextAnchor.MiddleLeft,
                FontStyle.Bold, true), key, fallback);
            selected = sel.gameObject;
            selected.SetActive(false);
            return button;
        }

        /// <summary>
        /// Horizontal bar: pixel-framed dark back, a bevelled fill (tinted), an optional pale "trail" behind it and an
        /// optional value text.
        /// </summary>
        private static UIBar Bar(Kit kit, RectTransform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
            Color fillColor, Color trailColor, int fontSize, float framePixel = 2f)
        {
            var root = Place(Rt(name, parent), anchor, pivot, pos, size);
            var back = Img(root, kit.BarBack, Color.white, Image.Type.Sliced, false);
            back.pixelsPerUnitMultiplier = 3f / framePixel;
            var inset = framePixel * 2f;
            Image trail = null;
            if (trailColor.a > 0f)
            {
                trail = Img(Stretch(Rt("Trail", root), inset, inset, inset, inset), kit.White, trailColor, Image.Type.Filled, false);
                trail.fillMethod = Image.FillMethod.Horizontal;
                trail.fillOrigin = (int)Image.OriginHorizontal.Left;
                trail.fillAmount = 0.75f;
            }

            var fill = Img(Stretch(Rt("Fill", root), inset, inset, inset, inset), kit.BarFill, fillColor, Image.Type.Filled, false);
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0.75f;
            Text value = null;
            if (fontSize > 0)
                value = Txt(Stretch(Rt("Value", root), 6f, 0f, 6f, 1f), kit, "", fontSize, UIPalette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            var bar = root.gameObject.AddComponent<UIBar>();
            Wire(bar, so =>
            {
                Ref(so, "fill", fill);
                Ref(so, "valueText", value);
                Ref(so, "trail", trail);
            });
            return bar;
        }

        /// <summary>Item slot: inset frame, icon, rarity ring, quantity (bottom-right) and a gold selection frame.</summary>
        private static ItemSlotView SlotView(Kit kit, RectTransform parent, string name, Vector2 pos, float size)
        {
            var root = Place(Rt(name, parent), TopLeft, TopLeft, pos, new Vector2(size, size));
            var background = Img(root, kit.Slot, Color.white, Image.Type.Sliced, true);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = HoverTint();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            root.gameObject.AddComponent<UIButtonFeedback>();
            var rarity = Img(Stretch(Rt("Rarity", root)), kit.SlotRarity, UIPalette.RarityCommon, Image.Type.Sliced, false);
            rarity.enabled = false;
            var inset = Mathf.Round(size * 0.16f);
            var icon = Img(Stretch(Rt("Icon", root), inset, inset, inset, inset), null, Color.white, Image.Type.Simple, false);
            icon.preserveAspect = true;
            icon.enabled = false;
            var quantity = Txt(Place(Rt("Quantity", root), BottomRight, BottomRight, new Vector2(-6f, 2f), new Vector2(size - 10f, size * 0.36f)), kit, "",
                Mathf.RoundToInt(Mathf.Clamp(size * 0.24f, 14f, 24f)), UIPalette.Text, TextAnchor.LowerRight, FontStyle.Bold);
            var selection = Img(Stretch(Rt("Selected", root), -3f, -3f, -3f, -3f), kit.Frame, UIPalette.GoldLight, Image.Type.Sliced, false);
            selection.gameObject.SetActive(false);
            var view = root.gameObject.AddComponent<ItemSlotView>();
            Wire(view, so =>
            {
                Ref(so, "button", button);
                Ref(so, "icon", icon);
                Ref(so, "quantityText", quantity);
                Ref(so, "selection", selection.gameObject);
                Ref(so, "rarityFrame", rarity);
            });
            return view;
        }

        /// <summary>Slider: dark well, gold fill, a gold knob.</summary>
        private static Slider MakeSlider(Kit kit, RectTransform parent, string name, Vector2 pos, Vector2 size)
        {
            var root = Place(Rt(name, parent), TopLeft, TopLeft, pos, size);
            var back = Img(Stretch(Rt("Background", root), 0f, 8f, 0f, 8f), kit.BarBack, Color.white, Image.Type.Sliced, true);
            back.pixelsPerUnitMultiplier = 1.5f;
            var fillArea = Stretch(Rt("Fill Area", root), 4f, 12f, 4f, 12f);
            var fill = Img(Rt("Fill", fillArea), kit.BarFill, UIPalette.GoldToken, Image.Type.Simple, false).rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            var handleArea = Stretch(Rt("Handle Slide Area", root), 12f, 0f, 12f, 0f);
            var handle = Img(Rt("Handle", handleArea), kit.Knob, Color.white, Image.Type.Simple, true);
            handle.rectTransform.anchorMin = new Vector2(0f, 0f);
            handle.rectTransform.anchorMax = new Vector2(0f, 1f);
            handle.rectTransform.sizeDelta = new Vector2(24f, 0f);
            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.8f;
            slider.colors = HoverTint();
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            return slider;
        }

        /// <summary>Coin and amount, right-aligned with the coin right before the number.</summary>
        private static Text GoldRow(Kit kit, RectTransform root, int fontSize)
        {
            var row = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleRight;
            row.spacing = 6f;
            row.childControlWidth = true;
            row.childControlHeight = false;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            var coinSize = fontSize + 4f;
            var coin = Img(Place(Rt("Coin", root), Right, Center, Vector2.zero, new Vector2(coinSize, coinSize)), kit.Coin, Color.white, Image.Type.Simple, false);
            coin.preserveAspect = true;
            var le = coin.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = coinSize;
            le.minWidth = coinSize;
            var amount = Txt(Place(Rt("Amount", root), Right, Center, Vector2.zero, new Vector2(60f, root.sizeDelta.y)), kit, "0", fontSize,
                UIPalette.Accent, TextAnchor.MiddleRight, FontStyle.Bold);
            amount.horizontalOverflow = HorizontalWrapMode.Overflow;
            return amount;
        }

        private static void SetArray(SerializedObject so, string name, UnityEngine.Object[] values)
        {
            var array = Find(so, name);
            array.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        private static RectTransform Column(RectTransform rt, float spacing = 6f)
        {
            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rt;
        }

        private static void Preferred(Component c, float height)
        {
            var le = c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }

        // ---- primitives -------------------------------------------------------------------------

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 Top = new Vector2(0.5f, 1f);
        private static readonly Vector2 Bottom = new Vector2(0.5f, 0f);
        private static readonly Vector2 Left = new Vector2(0f, 0.5f);
        private static readonly Vector2 Right = new Vector2(1f, 0.5f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 TopRight = new Vector2(1f, 1f);
        private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        private static readonly Vector2 BottomRight = new Vector2(1f, 0f);

        private static RectTransform Rt(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = _uiLayer };
            if (parent != null) go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        private static RectTransform Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = Center;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Full screen past the safe area (dims and overlays also cover a notch or rounded corners).</summary>
        private static RectTransform Bleed(RectTransform rt) => Stretch(rt, -320f, -320f, -320f, -320f);

        private static Image Img(RectTransform rt, Sprite sprite, Color color, Image.Type type, bool raycast)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = sprite != null ? type : Image.Type.Simple;
            image.raycastTarget = raycast;
            if (type == Image.Type.Filled) image.type = Image.Type.Filled;
            return image;
        }

        private static RectTransform Panel(Kit kit, RectTransform rt)
        {
            Img(rt, kit.Panel, Color.white, Image.Type.Sliced, true);
            return rt;
        }

        private static void Dim(Kit kit, RectTransform parent, float alpha = 0.62f)
        {
            var c = UIPalette.Dim;
            c.a = alpha;
            Img(Bleed(Rt("Dim", parent)), kit.White, c, Image.Type.Simple, true);
        }

        private static Text Txt(RectTransform rt, Kit kit, string text, int size, Color color, TextAnchor anchor,
            FontStyle style = FontStyle.Normal, bool bestFit = false)
        {
            var label = rt.gameObject.AddComponent<Text>();
            label.font = kit.FontFor(style);
            label.text = text;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = anchor;
            label.supportRichText = true;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = bestFit ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            label.lineSpacing = 1f;
            if (bestFit)
            {
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = Mathf.Max(12, size * 3 / 5);
                label.resizeTextMaxSize = size;
            }

            var outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = UIPalette.Outline;
            outline.effectDistance = size <= 20 ? new Vector2(1.5f, -1.5f) : new Vector2(2f, -2f);
            return label;
        }

        /// <summary>Adds a hard drop shadow (titles and big numbers).</summary>
        private static void Shadowed(Text text)
        {
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.05f, 0.035f, 0.02f, 0.85f);
            shadow.effectDistance = new Vector2(0f, -Mathf.Max(3f, text.fontSize / 12f));
        }

        private static void Localize(Text text, string key, string fallback)
        {
            var localized = text.gameObject.AddComponent<LocalizedText>();
            localized.SetKey(key, fallback);
        }

        /// <summary>Colour tint for non-sprite-swap selectables (slots, sliders): a light hover, darker press.</summary>
        private static ColorBlock HoverTint()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.08f, 1f, 1f);
            colors.pressedColor = new Color(0.78f, 0.74f, 0.68f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 1f);
            colors.colorMultiplier = 1.1f;
            colors.fadeDuration = 0.08f;
            return colors;
        }

        // ---- serialized wiring ------------------------------------------------------------------

        public static void Wire(UnityEngine.Object target, Action<SerializedObject> assign)
        {
            var so = new SerializedObject(target);
            assign(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Ref(SerializedObject so, string name, UnityEngine.Object value)
        {
            var property = Find(so, name);
            if (property.propertyType == SerializedPropertyType.Generic)
            {
                // InterfaceRef<T> stores the object in its "target" field.
                property = property.FindPropertyRelative("target") ?? throw new InvalidOperationException($"'{name}' has no target field");
            }

            property.objectReferenceValue = value;
        }

        public static SerializedProperty Find(SerializedObject so, string name)
        {
            return so.FindProperty(name) ?? throw new InvalidOperationException(
                $"Serialized field '{name}' not found on {so.targetObject.GetType().Name}");
        }
    }
}
