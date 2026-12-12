using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Voxelheim.Core;
using Voxelheim.Items;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>Main menu, race selection, settings, pause, death, victory, faction choice, dialogue, vendor, messages.</summary>
    public static partial class UIBuilder
    {
        public static readonly string[] RaceIds = { "race.human", "race.elf", "race.orc" };

        // ---- main menu ------------------------------------------------------------------------------

        private static MainMenuScreen BuildMainMenu(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("MainMenu", parent));
            var screen = root.gameObject.AddComponent<MainMenuScreen>();
            // No full-screen blocker: the 3D camp behind stays clickable. A soft dark glow behind the column keeps it readable.
            var shade = Img(Place(Rt("Shade", root), Left, Center, new Vector2(330f, 0f), new Vector2(1700f, 1500f)), kit.Glow,
                new Color(0.03f, 0.02f, 0.01f, 0.62f), Image.Type.Simple, false);
            shade.raycastTarget = false;

            var content = Place(Rt("Content", root), Left, Left, new Vector2(110f, 10f), new Vector2(600f, 880f));
            var logo = Img(Place(Rt("Logo", content), Top, Top, new Vector2(0f, -20f), new Vector2(95f * 6f, 31f * 6f)), kit.Logo, Color.white,
                Image.Type.Simple, false);
            logo.preserveAspect = true;
            Localize(Txt(Place(Rt("Subtitle", content), Top, Top, new Vector2(0f, -214f), new Vector2(580f, 40f)), kit, "", TypeSmall,
                UIPalette.TextMuted, TextAnchor.MiddleCenter, FontStyle.Italic, true), "ui.menu.subtitle", "A voxel fantasy adventure");

            var buttons = Place(Rt("Buttons", content), Top, Top, new Vector2(0f, -290f), new Vector2(440f, 480f));
            var column = buttons.gameObject.AddComponent<VerticalLayoutGroup>();
            column.spacing = 14f;
            column.childAlignment = TextAnchor.UpperCenter;
            column.childControlWidth = true;
            column.childControlHeight = false;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            var size = new Vector2(440f, 84f);
            var cont = Btn(kit, buttons, "Continue", "ui.menu.continue", "Continue", Top, Top, Vector2.zero, size, 32, ButtonStyle.Primary,
                kit.Icon("continue"));
            var newGame = Btn(kit, buttons, "NewGame", "ui.menu.new_game", "New Game", Top, Top, Vector2.zero, size, 32, ButtonStyle.Normal,
                kit.Icon("play"));
            var settings = Btn(kit, buttons, "Settings", "ui.menu.settings", "Settings", Top, Top, Vector2.zero, size, 32, ButtonStyle.Normal,
                kit.Icon("gear"));
            var quit = Btn(kit, buttons, "Quit", "ui.menu.quit", "Quit", Top, Top, Vector2.zero, size, 32, ButtonStyle.Normal, kit.Icon("exit"));

            var version = Txt(Place(Rt("Version", root), BottomLeft, BottomLeft, new Vector2(28f, 18f), new Vector2(300f, 28f)), kit, "v0.1", TypeTiny,
                UIPalette.TextMuted, TextAnchor.LowerLeft);

            Wire(screen, so =>
            {
                Ref(so, "newGameButton", newGame);
                Ref(so, "continueButton", cont);
                Ref(so, "settingsButton", settings);
                Ref(so, "quitButton", quit);
                Ref(so, "content", content);
                Ref(so, "versionText", version);
            });
            Animate(screen, content, null, null);
            return screen;
        }

        // ---- race selection -------------------------------------------------------------------------

        private static RaceSelectScreen BuildRaceSelect(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("RaceSelect", parent));
            var screen = root.gameObject.AddComponent<RaceSelectScreen>();

            // Title ribbon (no blocker: the heroes at the fire can be tapped).
            var ribbon = Place(Rt("Ribbon", root), Top, Top, new Vector2(0f, -26f), new Vector2(760f, 96f));
            Img(ribbon, kit.Tooltip, Color.white, Image.Type.Sliced, false);
            var title = Txt(Place(Rt("Title", ribbon), Center, Center, new Vector2(0f, 2f), new Vector2(700f, 70f)), kit, "", 46, UIPalette.Accent,
                TextAnchor.MiddleCenter, FontStyle.Bold, true);
            Localize(title, "ui.race.title2", "Choose your hero");
            Shadowed(title);
            foreach (var x in new[] { -366f, 366f })
                Img(Place(Rt("Gem", ribbon), Center, Center, new Vector2(x, 0f), new Vector2(27f, 27f)), kit.Ornament, Color.white, Image.Type.Simple, false);
            Localize(Txt(Place(Rt("Hint", root), Top, Top, new Vector2(0f, -128f), new Vector2(900f, 34f)), kit, "", TypeSmall, UIPalette.Text,
                TextAnchor.MiddleCenter, FontStyle.Italic, true), "ui.race.pick_hint2", "Pick a card or tap a hero at the fire");

            // Cards along the bottom.
            var container = Place(Rt("Cards", root), Bottom, Bottom, new Vector2(0f, 128f), new Vector2(1060f, 180f));
            var layout = container.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 20f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var card = Place(Rt("RaceCardTemplate", container), Center, Center, Vector2.zero, new Vector2(330f, 172f));
            var cardImage = Img(card, kit.Panel, Color.white, Image.Type.Sliced, true);
            var cardButton = card.gameObject.AddComponent<Button>();
            cardButton.targetGraphic = cardImage;
            cardButton.colors = HoverTint();
            cardButton.navigation = new Navigation { mode = Navigation.Mode.None };
            card.gameObject.AddComponent<UIButtonFeedback>();
            var selection = Img(Stretch(Rt("Selected", card), -5f, -5f, -5f, -5f), kit.Frame, UIPalette.GoldLight, Image.Type.Sliced, false);
            var portraitFrame = Place(Rt("Portrait", card), TopLeft, TopLeft, new Vector2(20f, -20f), new Vector2(84f, 84f));
            Img(portraitFrame, kit.Slot, Color.white, Image.Type.Sliced, false);
            var portrait = Img(Stretch(Rt("Icon", portraitFrame), 10f, 10f, 10f, 10f), null, Color.white, Image.Type.Simple, false);
            portrait.preserveAspect = true;
            var cardName = Txt(Place(Rt("Name", card), TopLeft, TopLeft, new Vector2(118f, -22f), new Vector2(196f, 44f)), kit, "Race", TypeHeading,
                UIPalette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            Shadowed(cardName);
            // "Stats" keeps the race traits (damage bonuses) on the card itself; the numbers are in the stats panel.
            var cardTraits = Txt(Place(Rt("Stats", card), TopLeft, TopLeft, new Vector2(118f, -70f), new Vector2(196f, 86f)), kit, "", TypeTiny,
                UIPalette.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);
            cardTraits.lineSpacing = 1.05f;
            var cardView = card.gameObject.AddComponent<RaceCardView>();
            Wire(cardView, so =>
            {
                Ref(so, "button", cardButton);
                Ref(so, "nameText", cardName);
                Ref(so, "statsText", cardTraits);
                Ref(so, "selection", selection.gameObject);
                Ref(so, "icon", portrait);
            });

            // Stats panel on the right.
            // Right side, above the cards (they start 300 units from the bottom).
            var panel = Panel(kit, Place(Rt("StatsPanel", root), TopRight, TopRight, new Vector2(-40f, -176f), new Vector2(440f, 592f)));
            var pf = Place(Rt("Portrait", panel), TopLeft, TopLeft, new Vector2(28f, -28f), new Vector2(88f, 88f));
            Img(pf, kit.Slot, Color.white, Image.Type.Sliced, false);
            var panelPortrait = Img(Stretch(Rt("Icon", pf), 10f, 10f, 10f, 10f), null, Color.white, Image.Type.Simple, false);
            panelPortrait.preserveAspect = true;
            var panelName = Txt(Place(Rt("RaceName", panel), TopLeft, TopLeft, new Vector2(130f, -30f), new Vector2(282f, 48f)), kit, "", 36,
                UIPalette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            Shadowed(panelName);
            var panelDesc = Txt(Place(Rt("RaceDescription", panel), TopLeft, TopLeft, new Vector2(130f, -76f), new Vector2(282f, 66f)), kit, "",
                TypeTiny, UIPalette.TextMuted, TextAnchor.UpperLeft, FontStyle.Italic, true);
            Divider(kit, panel, "Rule", new Vector2(0f, -150f), 380f);
            Header(kit, panel, "StatsHeader", "ui.race.stats", "Base stats", new Vector2(28f, -162f), new Vector2(380f, 30f));
            var icons = new[] { "heart", "mana", "physical", "magic", "defense", "speed" };
            var keys = new[]
            {
                ("ui.stat.health", "Health"), ("ui.stat.mana", "Mana"), ("ui.stat.physical", "Strength"), ("ui.stat.magic", "Magic"),
                ("ui.stat.defense", "Defense"), ("ui.stat.speed", "Speed"),
            };
            var fillColors = new[] { UIPalette.Health, UIPalette.ManaBar, UIPalette.GoldToken, UIPalette.RarityEpic, UIPalette.FrameLight, UIPalette.Xp };
            var values = new Text[RaceSelectScreen.StatRows];
            var fills = new Image[RaceSelectScreen.StatRows];
            for (var i = 0; i < RaceSelectScreen.StatRows; i++)
            {
                var y = -198f - i * 46f;
                Img(Place(Rt("StatIcon" + i, panel), TopLeft, TopLeft, new Vector2(28f, y - 4f), new Vector2(32f, 32f)), kit.Icon(icons[i]), Color.white,
                    Image.Type.Simple, false).preserveAspect = true;
                Localize(Txt(Place(Rt("StatName" + i, panel), TopLeft, TopLeft, new Vector2(70f, y), new Vector2(150f, 26f)), kit, keys[i].Item2,
                    TypeTiny + 2, UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Normal, true), keys[i].Item1, keys[i].Item2);
                values[i] = Txt(Place(Rt("StatValue" + i, panel), TopLeft, TopLeft, new Vector2(330f, y), new Vector2(82f, 26f)), kit, "", TypeSmall,
                    UIPalette.Accent, TextAnchor.MiddleRight, FontStyle.Bold);
                var bar = Place(Rt("StatBar" + i, panel), TopLeft, TopLeft, new Vector2(70f, y - 28f), new Vector2(342f, 10f));
                Img(bar, kit.BarBack, Color.white, Image.Type.Sliced, false).pixelsPerUnitMultiplier = 3f;
                var fill = Img(Stretch(Rt("Fill", bar), 2f, 2f, 2f, 2f), kit.BarFill, fillColors[i], Image.Type.Filled, false);
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fills[i] = fill;
            }

            Header(kit, panel, "TraitsHeader", "ui.race.traits", "Race traits", new Vector2(28f, -476f), new Vector2(380f, 30f));
            var traits = Txt(Place(Rt("Traits", panel), TopLeft, TopLeft, new Vector2(28f, -510f), new Vector2(384f, 70f)), kit, "", TypeTiny + 2,
                UIPalette.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);

            var back = Btn(kit, root, "Back", "ui.common.back", "Back", BottomLeft, BottomLeft, new Vector2(40f, 36f), new Vector2(260f, 80f), 28,
                ButtonStyle.Normal, kit.Icon("back"));
            var confirm = Btn(kit, root, "Confirm", "ui.race.start", "Start adventure", BottomRight, BottomRight, new Vector2(-40f, 36f),
                new Vector2(420f, 88f), 32, ButtonStyle.Primary, kit.Icon("play"));

            var portraits = new Object[RaceIds.Length];
            for (var i = 0; i < RaceIds.Length; i++) portraits[i] = kit.Icon("race_" + RaceIds[i].Substring(5));
            Wire(screen, so =>
            {
                Ref(so, "cardContainer", container);
                Ref(so, "cardTemplate", cardView);
                Ref(so, "confirmButton", confirm);
                Ref(so, "backButton", back);
                var ids = Find(so, "portraitRaceIds");
                ids.arraySize = RaceIds.Length;
                for (var i = 0; i < RaceIds.Length; i++) ids.GetArrayElementAtIndex(i).stringValue = RaceIds[i];
                SetArray(so, "portraits", portraits);
                Ref(so, "panelName", panelName);
                Ref(so, "panelDescription", panelDesc);
                SetArray(so, "statValues", values);
                SetArray(so, "statFills", fills);
                Ref(so, "traitsText", traits);
                Ref(so, "panelPortrait", panelPortrait);
            });
            Animate(screen, panel, null, null);
            return screen;
        }

        // ---- settings -------------------------------------------------------------------------------

        private const float SettingsPageX = 344f;
        private const float SettingsPageWidth = 860f;

        private static SettingsScreen BuildSettings(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Settings", parent));
            var screen = root.gameObject.AddComponent<SettingsScreen>();
            // Own canvas over the HUD controls when opened from the pause menu.
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Dim(kit, root, 0.65f);
            var panel = Window(kit, root, "Panel", Center, Vector2.zero, new Vector2(1240f, 780f), "ui.settings.title", "Settings", out _);

            // Tabs (left).
            var tabDefs = new[]
            {
                ("TabGraphics", "ui.settings.tab_graphics", "Graphics", "graphics"), ("TabSound", "ui.settings.tab_sound", "Sound", "sound"),
                ("TabControls", "ui.settings.tab_controls", "Controls", "controls"), ("TabLanguage", "ui.settings.tab_language", "Language", "language"),
                ("TabSave", "ui.settings.tab_save", "Save", "save"),
            };
            var tabs = new Button[tabDefs.Length];
            var tabSel = new GameObject[tabDefs.Length];
            var pages = new GameObject[tabDefs.Length];
            Img(Place(Rt("TabsWell", panel), TopLeft, TopLeft, new Vector2(30f, -110f), new Vector2(292f, 560f)), kit.Well, Color.white, Image.Type.Sliced, false);
            for (var i = 0; i < tabDefs.Length; i++)
            {
                tabs[i] = TabButton(kit, panel, tabDefs[i].Item1, tabDefs[i].Item2, tabDefs[i].Item3, TopLeft, new Vector2(42f, -122f - i * 84f),
                    new Vector2(268f, 72f), kit.Icon(tabDefs[i].Item4), 24, out tabSel[i]);
                ((RectTransform)tabs[i].transform).pivot = TopLeft;
                var page = Place(Rt("Page" + tabDefs[i].Item3, panel), TopLeft, TopLeft, new Vector2(SettingsPageX, -110f), new Vector2(SettingsPageWidth, 560f));
                pages[i] = page.gameObject;
            }

            // Graphics.
            var gfx = (RectTransform)pages[0].transform;
            var presetButtons = Choice(kit, gfx, "Quality", "ui.settings.quality", "Quality", 0f,
                new[] { ("ui.settings.low", "Low"), ("ui.settings.medium", "Medium"), ("ui.settings.high", "High") }, out var presetSel);
            var fpsButtons = Choice(kit, gfx, "Fps", "ui.settings.fps", "Frame rate", -96f,
                new[] { (null, "30"), (null, "60"), ("ui.settings.fps_unlimited", "No limit") }, out var fpsSel);
            var shadowButtons = Choice(kit, gfx, "Shadows", "ui.settings.shadows", "Shadows", -192f,
                new[] { ("ui.settings.off", "Off"), ("ui.settings.low", "Low"), ("ui.settings.high", "High") }, out var shadowSel);
            var effectsButtons = Choice(kit, gfx, "Effects", "ui.settings.effects", "Effects", -288f,
                new[] { ("ui.settings.low", "Low"), ("ui.settings.medium", "Medium"), ("ui.settings.high", "High") }, out var effectsSel);
            Hint(kit, gfx, "GraphicsHint", "ui.settings.graphics_hint", "Lower settings save battery and keep the game smooth.", -400f);

            // Sound.
            var snd = (RectTransform)pages[1].transform;
            var master = SliderRow(kit, snd, "Master", "ui.settings.master", "Master volume", 0f, out var masterValue);
            var music = SliderRow(kit, snd, "Music", "ui.settings.music", "Music", -96f, out var musicValue);
            var sfx = SliderRow(kit, snd, "Sfx", "ui.settings.sfx", "Sound effects", -192f, out var sfxValue);

            // Controls.
            var ctl = (RectTransform)pages[2].transform;
            var sensitivity = SliderRow(kit, ctl, "Sensitivity", "ui.settings.sensitivity", "Camera sensitivity", 0f, out var sensitivityValue);
            var buttonScale = SliderRow(kit, ctl, "ButtonSize", "ui.settings.button_size", "On-screen button size", -96f, out var buttonScaleValue);
            Hint(kit, ctl, "ControlsHint", "ui.settings.controls_hint", "The button size changes the touch controls on phones and tablets.", -210f);

            // Language.
            var lang = (RectTransform)pages[3].transform;
            Header(kit, lang, "LanguageLabel", "ui.settings.language", "Language", new Vector2(16f, -14f), new Vector2(600f, 40f), TypeBody);
            var en = LanguageButton(kit, lang, "English", "ui.settings.lang_en", "English", 0, out var enSel);
            var ru = LanguageButton(kit, lang, "Russian", "ui.settings.lang_ru", "Русский", 1, out var ruSel);
            var kk = LanguageButton(kit, lang, "Kazakh", "ui.settings.lang_kk", "Қазақша", 2, out var kkSel);

            // Save.
            var save = (RectTransform)pages[4].transform;
            var info = Txt(Place(Rt("SaveInfo", save), TopLeft, TopLeft, new Vector2(16f, -10f), new Vector2(820f, 72f)), kit, "", TypeSmall,
                UIPalette.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);
            // A column: hidden buttons (Continue without a save) leave no gap.
            var saveButtons = Place(Rt("SaveButtons", save), TopLeft, TopLeft, new Vector2(16f, -100f), new Vector2(420f, 300f));
            var saveColumn = saveButtons.gameObject.AddComponent<VerticalLayoutGroup>();
            saveColumn.spacing = 16f;
            saveColumn.childAlignment = TextAnchor.UpperLeft;
            saveColumn.childControlWidth = true;
            saveColumn.childControlHeight = false;
            saveColumn.childForceExpandWidth = true;
            saveColumn.childForceExpandHeight = false;
            var cont = Btn(kit, saveButtons, "Continue", "ui.settings.continue", "Continue", TopLeft, TopLeft, Vector2.zero, new Vector2(420f, 80f),
                28, ButtonStyle.Primary, kit.Icon("continue"));
            var startOver = Btn(kit, saveButtons, "StartOver", "ui.settings.start_over", "Start over", TopLeft, TopLeft, Vector2.zero,
                new Vector2(420f, 80f), 28, ButtonStyle.Normal, kit.Icon("restart"));
            var delete = Btn(kit, saveButtons, "DeleteSave", "ui.settings.delete_save", "Delete save", TopLeft, TopLeft, Vector2.zero,
                new Vector2(420f, 80f), 28, ButtonStyle.Normal, kit.Icon("trash"));
            delete.GetComponentInChildren<Text>().color = UIPalette.Hex(0xFF9A7A);

            var back = Btn(kit, panel, "Back", "ui.common.back", "Back", BottomRight, BottomRight, new Vector2(-36f, 30f), new Vector2(260f, 76f), 28,
                ButtonStyle.Normal, kit.Icon("back"));

            // Confirmation (inside the window, over everything else in it).
            var confirm = Stretch(Rt("Confirm", panel), 12f, 12f, 12f, 12f);
            Img(confirm, kit.White, new Color(0.03f, 0.02f, 0.01f, 0.78f), Image.Type.Simple, true);
            var box = Window(kit, confirm, "Box", Center, Vector2.zero, new Vector2(700f, 330f), null, null, out _);
            Img(Place(Rt("Icon", box), Top, Top, new Vector2(0f, -30f), new Vector2(48f, 48f)), kit.Icon("warning"), Color.white, Image.Type.Simple, false);
            var confirmText = Txt(Place(Rt("Text", box), Top, Top, new Vector2(0f, -92f), new Vector2(620f, 110f)), kit, "", TypeBody, UIPalette.Text,
                TextAnchor.MiddleCenter, FontStyle.Bold, true);
            var no = Btn(kit, box, "No", "ui.common.cancel", "Cancel", Bottom, Bottom, new Vector2(-150f, 30f), new Vector2(260f, 76f), 28);
            var yes = Btn(kit, box, "Yes", "ui.common.yes", "Yes", Bottom, Bottom, new Vector2(150f, 30f), new Vector2(260f, 76f), 28, ButtonStyle.Primary);
            confirm.gameObject.SetActive(false);

            Wire(screen, so =>
            {
                SetArray(so, "tabButtons", tabs);
                SetArray(so, "tabSelected", tabSel);
                SetArray(so, "pages", pages);
                Ref(so, "englishButton", en);
                Ref(so, "russianButton", ru);
                Ref(so, "kazakhButton", kk);
                Ref(so, "englishSelected", enSel);
                Ref(so, "russianSelected", ruSel);
                Ref(so, "kazakhSelected", kkSel);
                Ref(so, "masterSlider", master);
                Ref(so, "musicSlider", music);
                Ref(so, "sfxSlider", sfx);
                Ref(so, "masterValue", masterValue);
                Ref(so, "musicValue", musicValue);
                Ref(so, "sfxValue", sfxValue);
                SetArray(so, "presetButtons", presetButtons);
                SetArray(so, "presetSelected", presetSel);
                SetArray(so, "fpsButtons", fpsButtons);
                SetArray(so, "fpsSelected", fpsSel);
                SetArray(so, "shadowButtons", shadowButtons);
                SetArray(so, "shadowSelected", shadowSel);
                SetArray(so, "effectsButtons", effectsButtons);
                SetArray(so, "effectsSelected", effectsSel);
                Ref(so, "sensitivitySlider", sensitivity);
                Ref(so, "sensitivityValue", sensitivityValue);
                Ref(so, "buttonScaleSlider", buttonScale);
                Ref(so, "buttonScaleValue", buttonScaleValue);
                Ref(so, "continueButton", cont);
                Ref(so, "startOverButton", startOver);
                Ref(so, "deleteSaveButton", delete);
                Ref(so, "saveInfo", info);
                Ref(so, "confirmRoot", confirm.gameObject);
                Ref(so, "confirmText", confirmText);
                Ref(so, "confirmYes", yes);
                Ref(so, "confirmNo", no);
                Ref(so, "backButton", back);
            });
            Animate(screen, panel);
            return screen;
        }

        /// <summary>A labelled row of three choice buttons, each with a gold "Selected" frame.</summary>
        private static Button[] Choice(Kit kit, RectTransform page, string name, string key, string fallback, float y,
            (string key, string text)[] options, out GameObject[] selected)
        {
            Localize(Txt(Place(Rt(name + "Label", page), TopLeft, TopLeft, new Vector2(16f, y - 10f), new Vector2(250f, 64f)), kit, fallback, TypeBody,
                UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Bold, true), key, fallback);
            var buttons = new Button[options.Length];
            selected = new GameObject[options.Length];
            for (var i = 0; i < options.Length; i++)
            {
                var b = Btn(kit, page, name + i, options[i].key, options[i].text, TopLeft, TopLeft, new Vector2(280f + i * 190f, y - 6f),
                    new Vector2(180f, 72f), 24);
                var frame = Img(Stretch(Rt("Selected", (RectTransform)b.transform), -5f, -5f, -5f, -5f), kit.Frame, UIPalette.GoldLight,
                    Image.Type.Sliced, false);
                frame.pixelsPerUnitMultiplier = 1.5f;
                frame.gameObject.SetActive(false);
                buttons[i] = b;
                selected[i] = frame.gameObject;
            }

            return buttons;
        }

        private static Slider SliderRow(Kit kit, RectTransform page, string name, string key, string fallback, float y, out Text value)
        {
            Localize(Txt(Place(Rt(name + "Label", page), TopLeft, TopLeft, new Vector2(16f, y - 10f), new Vector2(280f, 64f)), kit, fallback, TypeBody,
                UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Bold, true), key, fallback);
            var slider = MakeSlider(kit, page, name + "Slider", new Vector2(300f, y - 18f), new Vector2(420f, 48f));
            value = Txt(Place(Rt(name + "Value", page), TopLeft, TopLeft, new Vector2(730f, y - 10f), new Vector2(110f, 64f)), kit, "80%", TypeBody,
                UIPalette.Accent, TextAnchor.MiddleRight, FontStyle.Bold);
            return slider;
        }

        private static void Hint(Kit kit, RectTransform page, string name, string key, string fallback, float y)
        {
            Localize(Txt(Place(Rt(name, page), TopLeft, TopLeft, new Vector2(16f, y), new Vector2(820f, 70f)), kit, fallback, TypeTiny + 2,
                UIPalette.TextMuted, TextAnchor.UpperLeft, FontStyle.Italic, true), key, fallback);
        }

        private static Button LanguageButton(Kit kit, RectTransform page, string name, string key, string fallback, int index, out GameObject selected)
        {
            var button = Btn(kit, page, name, key, fallback, TopLeft, TopLeft, new Vector2(16f, -72f - index * 100f), new Vector2(420f, 84f), 30,
                ButtonStyle.Normal, kit.Icon("language"));
            var frame = Img(Stretch(Rt("Selected", (RectTransform)button.transform), -5f, -5f, -5f, -5f), kit.Frame, UIPalette.GoldLight, Image.Type.Sliced, false);
            frame.pixelsPerUnitMultiplier = 1.5f;
            var check = Img(Place(Rt("Check", frame.rectTransform), Right, Right, new Vector2(-18f, 0f), new Vector2(36f, 36f)), kit.Check, Color.white,
                Image.Type.Simple, false);
            check.preserveAspect = true;
            selected = frame.gameObject;
            return button;
        }

        // ---- pause / death / victory ---------------------------------------------------------------------

        private static PauseScreen BuildPause(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Pause", parent));
            var screen = root.gameObject.AddComponent<PauseScreen>();
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Dim(kit, root, 0.65f);
            var panel = Window(kit, root, "Panel", Center, Vector2.zero, new Vector2(560f, 540f), "ui.pause.title", "Paused", out _, 44);
            var size = new Vector2(440f, 80f);
            var resume = Btn(kit, panel, "Resume", "ui.pause.resume", "Resume", Top, Top, new Vector2(0f, -132f), size, 30, ButtonStyle.Primary, kit.Icon("play"));
            var save = Btn(kit, panel, "Save", "ui.pause.save", "Save game", Top, Top, new Vector2(0f, -228f), size, 28, ButtonStyle.Normal, kit.Icon("save"));
            var settings = Btn(kit, panel, "Settings", "ui.menu.settings", "Settings", Top, Top, new Vector2(0f, -324f), size, 28, ButtonStyle.Normal,
                kit.Icon("gear"));
            var menu = Btn(kit, panel, "MainMenu", "ui.pause.main_menu", "Save and exit to menu", Top, Top, new Vector2(0f, -420f), size, 26,
                ButtonStyle.Normal, kit.Icon("exit"));
            Wire(screen, so =>
            {
                Ref(so, "resumeButton", resume);
                Ref(so, "saveButton", save);
                Ref(so, "settingsButton", settings);
                Ref(so, "mainMenuButton", menu);
            });
            Animate(screen, panel);
            return screen;
        }

        /// <summary>Death screen: losses in a well, Retry (primary) and the optional rewarded Revive. Own canvas over the controls.</summary>
        public static DeathScreen BuildDeathScreen(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Death", parent));
            var screen = root.gameObject.AddComponent<DeathScreen>();
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Img(Bleed(Rt("Dim", root)), kit.White, new Color(0.1f, 0.02f, 0.01f, 0.62f), Image.Type.Simple, true);
            Img(Bleed(Rt("Edge", root)), kit.Vignette, new Color(0.55f, 0.04f, 0.02f, 0.85f), Image.Type.Simple, false);
            var panel = Window(kit, root, "Panel", Center, Vector2.zero, new Vector2(780f, 640f), "ui.death.title", "You were defeated", out var title, 44);
            title.color = UIPalette.Hex(0xFF7A5C);
            Localize(Txt(Place(Rt("Hint", panel), Top, Top, new Vector2(0f, -120f), new Vector2(700f, 56f)), kit, "", TypeSmall, UIPalette.TextMuted,
                TextAnchor.MiddleCenter, FontStyle.Italic, true), "ui.death.hint", "Your equipment, experience and quest progress are kept.");
            var well = Well(kit, panel, "LossWell", Top, Top, new Vector2(0f, -186f), new Vector2(680f, 170f));
            var losses = Txt(Stretch(Rt("Losses", well), 20f, 12f, 20f, 12f), kit, "", TypeSmall + 2, UIPalette.Text, TextAnchor.MiddleCenter,
                FontStyle.Normal, true);
            var retry = Btn(kit, panel, "Retry", "ui.death.retry", "Retry", Bottom, Bottom, new Vector2(0f, 136f), new Vector2(560f, 84f), 32,
                ButtonStyle.Primary, kit.Icon("restart"));
            var revive = Btn(kit, panel, "Revive", "ui.offer.revive", "Watch an ad: revive here", Bottom, Bottom, new Vector2(0f, 36f),
                new Vector2(560f, 76f), 24, ButtonStyle.Normal, kit.Icon("ad"));
            var reviveLabel = revive.transform.Find("Label").GetComponent<Text>();
            Object.DestroyImmediate(reviveLabel.GetComponent<LocalizedText>()); // the label comes from the offer service
            var offer = OfferButton(revive, reviveLabel, RewardedPlacement.Revive, "ui.offer.revive", "Watch an ad: revive here");
            Wire(screen, so =>
            {
                Ref(so, "lossText", losses);
                Ref(so, "retryButton", retry);
                Ref(so, "reviveOffer", offer);
            });
            Animate(screen, panel, null, null);
            return screen;
        }

        private static RewardedOfferButton OfferButton(Button button, Text label, RewardedPlacement placement, string fallbackKey, string fallbackText)
        {
            var offer = button.gameObject.AddComponent<RewardedOfferButton>();
            Wire(offer, so =>
            {
                Find(so, "placement").enumValueIndex = (int)placement;
                Ref(so, "button", button);
                Ref(so, "label", label);
                Find(so, "fallbackKey").stringValue = fallbackKey;
                Find(so, "fallbackText").stringValue = fallbackText;
            });
            button.gameObject.SetActive(false);
            return offer;
        }

        /// <summary>Victory screen: window, title, epilogue, the hero summary and two buttons. Own canvas (13).</summary>
        public static VictoryScreen BuildVictory(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Victory", parent));
            var screen = root.gameObject.AddComponent<VictoryScreen>();
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Dim(kit, root, 0.6f);
            Img(Place(Rt("Glow", root), Center, Center, new Vector2(0f, 260f), new Vector2(1200f, 700f)), kit.Glow, new Color(1f, 0.82f, 0.4f, 0.35f),
                Image.Type.Simple, false);

            var panel = Window(kit, root, "Panel", Center, Vector2.zero, new Vector2(1100f, 800f), "ui.victory.title", "Victory!", out var title, TypeDisplay);
            title.color = UIPalette.GoldLight;
            Localize(Txt(Place(Rt("Epilogue", panel), Top, Top, new Vector2(0f, -150f), new Vector2(960f, 250f)), kit, "", 28,
                UIPalette.Text, TextAnchor.UpperCenter, FontStyle.Italic, true), "ui.victory.epilogue",
                "The Ruins Guardian has fallen. The Hollow Ruins are quiet again, and Oakhollow is safe. The road is yours.");
            Divider(kit, panel, "Separator", new Vector2(0f, -420f), 900f);
            var summaryWell = Well(kit, panel, "SummaryWell", Top, Top, new Vector2(0f, -448f), new Vector2(900f, 170f));
            var summary = Txt(Stretch(Rt("Summary", summaryWell), 20f, 10f, 20f, 10f), kit, "", 28, UIPalette.Text, TextAnchor.MiddleCenter,
                FontStyle.Normal, true);
            var cont = Btn(kit, panel, "Continue", "ui.victory.continue", "Continue exploring", Bottom, Bottom, new Vector2(-240f, 36f),
                new Vector2(440f, 84f), 28, ButtonStyle.Primary, kit.Icon("play"));
            var menu = Btn(kit, panel, "ExitToMenu", "ui.victory.main_menu", "Main menu", Bottom, Bottom, new Vector2(240f, 36f),
                new Vector2(440f, 84f), 28, ButtonStyle.Normal, kit.Icon("exit"));
            Wire(screen, so =>
            {
                Ref(so, "summaryText", summary);
                Ref(so, "continueButton", cont);
                Ref(so, "mainMenuButton", menu);
            });
            Animate(screen, panel, null, null);
            return screen;
        }

        // ---- faction choice / dialogue -------------------------------------------------------------------

        public static FactionChoiceScreen BuildFactionChoice(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("FactionChoice", parent));
            var screen = root.gameObject.AddComponent<FactionChoiceScreen>();
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Dim(kit, root, 0.6f);
            var panel = Window(kit, root, "Panel", Center, new Vector2(0f, 10f), new Vector2(1360f, 800f), "ui.faction.title", "Choose your faction", out _);
            Localize(Txt(Place(Rt("Hint", panel), Top, Top, new Vector2(0f, -112f), new Vector2(1200f, 40f)), kit, "", TypeSmall, UIPalette.TextMuted,
                TextAnchor.MiddleCenter, FontStyle.Italic, true), "ui.faction.hint", "The choice is final. Tap a faction to select it.");

            var container = Place(Rt("Cards", panel), Top, Top, new Vector2(0f, -170f), new Vector2(1260f, 470f));
            var layout = container.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 36f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var card = Place(Rt("FactionCardTemplate", container), Center, Center, Vector2.zero, new Vector2(610f, 460f));
            var cardImage = Img(card, kit.Well, Color.white, Image.Type.Sliced, true);
            var cardButton = card.gameObject.AddComponent<Button>();
            cardButton.targetGraphic = cardImage;
            cardButton.colors = HoverTint();
            cardButton.navigation = new Navigation { mode = Navigation.Mode.None };
            card.gameObject.AddComponent<UIButtonFeedback>();
            var selection = Img(Stretch(Rt("Selected", card), -5f, -5f, -5f, -5f), kit.Frame, UIPalette.GoldLight, Image.Type.Sliced, false);
            var cardName = Txt(Place(Rt("Name", card), Top, Top, new Vector2(0f, -28f), new Vector2(560f, 60f)), kit, "Faction", TypeTitle,
                UIPalette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            Shadowed(cardName);
            Divider(kit, card, "Rule", new Vector2(0f, -100f), 480f);
            var cardDesc = Txt(Place(Rt("Description", card), Top, Top, new Vector2(0f, -128f), new Vector2(540f, 300f)), kit, "", 26,
                UIPalette.Text, TextAnchor.UpperCenter, FontStyle.Italic, true);
            var cardView = card.gameObject.AddComponent<RaceCardView>();
            Wire(cardView, so =>
            {
                Ref(so, "button", cardButton);
                Ref(so, "nameText", cardName);
                Ref(so, "descriptionText", cardDesc);
                Ref(so, "selection", selection.gameObject);
            });

            var later = Btn(kit, panel, "Later", "ui.faction.later", "Not now", Bottom, Bottom, new Vector2(-260f, 36f), new Vector2(420f, 84f), 28);
            var confirm = Btn(kit, panel, "Confirm", "ui.faction.confirm", "Join", Bottom, Bottom, new Vector2(260f, 36f), new Vector2(420f, 84f), 30,
                ButtonStyle.Primary);
            Wire(screen, so =>
            {
                Ref(so, "cardContainer", container);
                Ref(so, "cardTemplate", cardView);
                Ref(so, "confirmButton", confirm);
                Ref(so, "laterButton", later);
            });
            Animate(screen, panel);
            return screen;
        }

        /// <summary>NPC dialogue: a light dim that advances on a tap and a wide window at the bottom. Own canvas (13).</summary>
        public static DialogueScreen BuildDialogue(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Dialogue", parent));
            var screen = root.gameObject.AddComponent<DialogueScreen>();
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();

            var catcherImage = Img(Bleed(Rt("TapCatcher", root)), kit.White, new Color(0.03f, 0.02f, 0.01f, 0.3f), Image.Type.Simple, true);
            var catcher = catcherImage.gameObject.AddComponent<Button>();
            catcher.targetGraphic = catcherImage;
            catcher.transition = Selectable.Transition.None;
            catcher.navigation = new Navigation { mode = Navigation.Mode.None };

            var panel = Panel(kit, Place(Rt("Panel", root), Bottom, Bottom, new Vector2(0f, 36f), new Vector2(1400f, 300f)));
            var plate = Place(Rt("SpeakerPlate", panel), TopLeft, TopLeft, new Vector2(36f, 30f), new Vector2(420f, 62f));
            Img(plate, kit.Tooltip, Color.white, Image.Type.Sliced, false);
            var speaker = Txt(Stretch(Rt("Speaker", plate), 20f, 4f, 20f, 4f), kit, "", TypeHeading, UIPalette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            var progress = Txt(Place(Rt("Progress", panel), TopRight, TopRight, new Vector2(-40f, -22f), new Vector2(200f, 40f)), kit, "", TypeSmall,
                UIPalette.TextMuted, TextAnchor.MiddleRight, FontStyle.Bold);
            var line = Txt(Place(Rt("Line", panel), TopLeft, TopLeft, new Vector2(44f, -52f), new Vector2(1000f, 220f)), kit, "", 30,
                UIPalette.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);
            line.lineSpacing = 1.08f;
            var next = Btn(kit, panel, "Next", null, "Next", BottomRight, BottomRight, new Vector2(-32f, 28f), new Vector2(280f, 84f), 30, ButtonStyle.Primary);
            var nextText = next.GetComponentInChildren<Text>();

            Wire(screen, so =>
            {
                Ref(so, "speakerText", speaker);
                Ref(so, "lineText", line);
                Ref(so, "progressText", progress);
                Ref(so, "nextButton", next);
                Ref(so, "nextButtonText", nextText);
                Ref(so, "tapCatcher", catcher);
            });
            Animate(screen, panel, null, null);
            return screen;
        }

        // ---- vendor ------------------------------------------------------------------------------------

        private static VendorScreen BuildVendor(Kit kit, RectTransform parent, ItemCatalog catalog)
        {
            var root = Stretch(Rt("Vendor", parent));
            var screen = root.gameObject.AddComponent<VendorScreen>();
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 13;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Dim(kit, root, 0.55f);
            var panel = Window(kit, root, "Panel", Center, Vector2.zero, new Vector2(1400f, 900f), "ui.vendor.title", "Blacksmith", out _);
            var goldRoot = Place(Rt("Gold", panel), TopLeft, TopLeft, new Vector2(40f, -34f), new Vector2(220f, 44f));
            Img(goldRoot, kit.Well, Color.white, Image.Type.Sliced, false);
            Img(Place(Rt("Coin", goldRoot), Left, Left, new Vector2(12f, 0f), new Vector2(30f, 30f)), kit.Coin, Color.white, Image.Type.Simple, false)
                .preserveAspect = true;
            var goldText = Txt(Place(Rt("Amount", goldRoot), Right, Right, new Vector2(-14f, 0f), new Vector2(160f, 40f)), kit, "0", TypeBody,
                UIPalette.Accent, TextAnchor.MiddleRight, FontStyle.Bold);
            var close = IconButton(kit, panel, "Close", kit.Icon("close"), 60f);
            ((RectTransform)close.transform).anchoredPosition = new Vector2(-28f, -28f);

            Header(kit, panel, "BuyHeader", "ui.vendor.for_sale", "For sale", new Vector2(50f, -116f), new Vector2(620f, 40f), TypeBody);
            Header(kit, panel, "SellHeader", "ui.vendor.your_items", "Your items", new Vector2(730f, -116f), new Vector2(620f, 40f), TypeBody);
            var buyWell = Well(kit, panel, "BuyWell", TopLeft, TopLeft, new Vector2(40f, -160f), new Vector2(640f, 590f));
            var sellWell = Well(kit, panel, "SellWell", TopLeft, TopLeft, new Vector2(720f, -160f), new Vector2(640f, 590f));
            // 8 rows (every sellable item type) fit: 8 x 66 + 7 x 6 = 570.
            var buy = Column(Stretch(Rt("BuyList", buyWell), 10f, 10f, 10f, 10f));
            var sell = Column(Stretch(Rt("SellList", sellWell), 10f, 10f, 10f, 10f));
            var empty = Txt(Place(Rt("NothingToSell", sellWell), Top, Top, new Vector2(0f, -30f), new Vector2(600f, 60f)), kit, "", TypeBody,
                UIPalette.TextMuted, TextAnchor.MiddleCenter, FontStyle.Italic);

            // Row template (inactive, cloned into the lists).
            var row = Place(Rt("RowTemplate", panel), TopLeft, TopLeft, Vector2.zero, new Vector2(620f, 66f));
            Img(row, kit.Slot, Color.white, Image.Type.Sliced, true);
            Preferred(row, 66f);
            var iconBox = Place(Rt("IconBox", row), Left, Left, new Vector2(8f, 0f), new Vector2(54f, 54f));
            var rarity = Img(Stretch(Rt("Rarity", iconBox)), kit.SlotRarity, UIPalette.RarityCommon, Image.Type.Sliced, false);
            rarity.pixelsPerUnitMultiplier = 1.5f;
            var rowIcon = Img(Stretch(Rt("Icon", iconBox), 6f, 6f, 6f, 6f), null, Color.white, Image.Type.Simple, false);
            rowIcon.preserveAspect = true;
            var rowName = Txt(Place(Rt("Name", row), Left, Left, new Vector2(76f, 0f), new Vector2(300f, 60f)), kit, "", TypeSmall + 2,
                UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Normal, true);
            Img(Place(Rt("Coin", row), Left, Left, new Vector2(384f, 0f), new Vector2(26f, 26f)), kit.Coin, Color.white, Image.Type.Simple, false)
                .preserveAspect = true;
            var rowPrice = Txt(Place(Rt("Price", row), Left, Left, new Vector2(414f, 0f), new Vector2(64f, 50f)), kit, "0", TypeSmall + 2,
                UIPalette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            var rowButton = Btn(kit, row, "Action", null, "Buy", Right, Right, new Vector2(-8f, 0f), new Vector2(128f, 54f), TypeSmall);
            var rowButtonText = rowButton.GetComponentInChildren<Text>();
            var rowView = row.gameObject.AddComponent<VendorRowView>();
            Wire(rowView, so =>
            {
                Ref(so, "icon", rowIcon);
                Ref(so, "nameText", rowName);
                Ref(so, "priceText", rowPrice);
                Ref(so, "button", rowButton);
                Ref(so, "buttonText", rowButtonText);
                Ref(so, "rarityFrame", rarity);
            });
            row.gameObject.SetActive(false);

            // Voluntary rewarded offers (hidden without a ready ad).
            var offerRow = Place(Rt("Offers", panel), Bottom, Bottom, new Vector2(0f, 34f), new Vector2(1320f, 76f));
            var gold = Btn(kit, offerRow, "OfferGold", null, "Watch an ad: +50 gold", Center, Center, new Vector2(-272f, 0f), new Vector2(520f, 70f),
                TypeSmall, ButtonStyle.Normal, kit.Icon("ad"));
            var potion = Btn(kit, offerRow, "OfferPotion", null, "Watch an ad: health potion", Center, Center, new Vector2(272f, 0f),
                new Vector2(520f, 70f), TypeSmall, ButtonStyle.Normal, kit.Icon("ad"));
            var offers = new Object[]
            {
                OfferButton(gold, gold.transform.Find("Label").GetComponent<Text>(), RewardedPlacement.BonusGold, "ui.offer.bonus_gold", "Watch an ad: +50 gold"),
                OfferButton(potion, potion.transform.Find("Label").GetComponent<Text>(), RewardedPlacement.HealthPotion, "ui.offer.health_potion",
                    "Watch an ad: health potion"),
            };

            Wire(screen, so =>
            {
                var stock = Find(so, "stock");
                var items = new List<ItemDefinition>();
                foreach (var item in catalog.Items)
                {
                    if (item != null && item.BuyPrice > 0) items.Add(item);
                }

                stock.arraySize = items.Count;
                for (var i = 0; i < items.Count; i++) stock.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
                Ref(so, "buyContainer", buy);
                Ref(so, "sellContainer", sell);
                Ref(so, "rowTemplate", rowView);
                Ref(so, "goldText", goldText);
                Ref(so, "emptySellText", empty);
                Ref(so, "closeButton", close);
                SetArray(so, "offers", offers);
            });
            Animate(screen, panel);
            return screen;
        }

        // ---- messages ------------------------------------------------------------------------------------

        public static MessageBanner BuildBanner(Kit kit, RectTransform parent)
        {
            var host = Stretch(Rt("Messages", parent));
            var banner = host.gameObject.AddComponent<MessageBanner>();
            var canvas = host.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 14; // messages stay readable over the inventory window
            // Bottom-centre, above the hotbar: short, one line.
            var panel = Img(Place(Rt("Banner", host), Bottom, Bottom, new Vector2(0f, 196f), new Vector2(760f, 50f)), kit.Tooltip, Color.white,
                Image.Type.Sliced, false).rectTransform;
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var icon = Img(Place(Rt("Icon", panel), Left, Left, new Vector2(14f, 0f), new Vector2(28f, 28f)), kit.Icon("warning"), Color.white,
                Image.Type.Simple, false);
            icon.preserveAspect = true;
            var text = Txt(Stretch(Rt("Text", panel), 52f, 2f, 18f, 2f), kit, "", TypeSmall, UIPalette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            Wire(banner, so =>
            {
                Ref(so, "root", panel.gameObject);
                Ref(so, "text", text);
                Ref(so, "group", group);
                Ref(so, "icon", icon);
                Ref(so, "errorIcon", kit.Icon("warning"));
                Ref(so, "infoIcon", kit.Icon("xp"));
            });
            panel.gameObject.SetActive(false);
            return banner;
        }
    }
}
