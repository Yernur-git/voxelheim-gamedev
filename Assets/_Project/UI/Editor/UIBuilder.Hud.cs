using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// HUD: level badge + objective (top-left), round minimap with the small menu buttons and gold (top-right), boss bar
    /// (top centre), a Minecraft-like hotbar (bottom centre: HP left / MP right, XP under them, health potion, the two
    /// combat slots, mana potion), the enemy nameplate and the notification layer (+XP, level up, pickups, quest banners,
    /// damage edge). The hotbar is the same on PC and touch: on touch the combat slots only display the active weapon /
    /// spell and its cooldown (the on-screen controls own the Attack / Magic buttons in the right thumb cluster), and
    /// <see cref="HudLayout"/> only enlarges the small menu buttons. The bottom corners (joystick, action buttons) stay free.
    /// </summary>
    public static partial class UIBuilder
    {
        public const string CombatSlotsName = "CombatSlots";
        public const string InventoryCombatName = "CombatSlotsPanel";

        /// <summary>Round minimap diameter at the 1080 reference.</summary>
        public const float MinimapSize = 208f;

        public static readonly Vector2 MinimapPosition = new Vector2(-24f, -16f);

        private const float SlotWidgetSize = 76f;
        private const float PotionSize = 62f;
        private const float HotbarWidth = 480f;

        private struct Placement
        {
            public RectTransform Target;
            public Vector2 PcAnchor, PcPosition, TouchAnchor, TouchPosition;
            public float PcScale, TouchScale;
        }

        private static Placement Pl(RectTransform target, Vector2 pcAnchor, Vector2 pcPosition, float pcScale, Vector2 touchAnchor,
            Vector2 touchPosition, float touchScale) => new Placement
        {
            Target = target, PcAnchor = pcAnchor, PcPosition = pcPosition, PcScale = pcScale, TouchAnchor = touchAnchor,
            TouchPosition = touchPosition, TouchScale = touchScale,
        };

        public static HudScreen BuildHud(Kit kit, RectTransform parent)
        {
            var root = Stretch(Rt("Hud", parent));
            var screen = root.gameObject.AddComponent<HudScreen>();
            var layout = root.gameObject.AddComponent<HudLayout>();
            var placements = new List<Placement>();

            // ---- top-left: level badge, "Level N", objective (plain outlined text, no panel) ----
            var badge = Place(Rt("LevelBadge", root), TopLeft, Center, new Vector2(24f + 38f, -20f - 38f), new Vector2(76f, 76f));
            var badgeGlow = Img(Place(Rt("Glow", badge), Center, Center, Vector2.zero, new Vector2(150f, 150f)), kit.Glow,
                new Color(1f, 0.85f, 0.45f, 0f), Image.Type.Simple, false);
            badgeGlow.enabled = false;
            Img(Stretch(Rt("Plate", badge)), kit.Badge, Color.white, Image.Type.Simple, false).preserveAspect = true;
            var badgeNumber = Txt(Stretch(Rt("Number", badge), 4f, 6f, 4f, 4f), kit, "1", 30, UIPalette.GoldLight, TextAnchor.MiddleCenter,
                FontStyle.Bold);
            var sparkles = new RectTransform[8];
            for (var i = 0; i < sparkles.Length; i++)
            {
                var s = Img(Place(Rt("Sparkle" + i, badge), Center, Center, Vector2.zero, new Vector2(18f, 18f)), kit.Sparkle, Color.white,
                    Image.Type.Simple, false).rectTransform;
                s.gameObject.SetActive(false);
                sparkles[i] = s;
            }

            var level = Txt(Place(Rt("Level", root), TopLeft, TopLeft, new Vector2(112f, -18f), new Vector2(420f, 36f)), kit, "Level 1", 26,
                UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            var objectiveHeader = Txt(Place(Rt("ObjectiveHeader", root), TopLeft, TopLeft, new Vector2(112f, -54f), new Vector2(420f, 24f)), kit, "",
                TypeTiny + 1, UIPalette.GoldToken, TextAnchor.MiddleLeft, FontStyle.Bold);
            Localize(objectiveHeader, "ui.hud.objective", "Objective");
            var objective = Txt(Place(Rt("Objective", root), TopLeft, TopLeft, new Vector2(112f, -78f), new Vector2(460f, 60f)), kit, "", 22,
                UIPalette.Accent, TextAnchor.UpperLeft);
            objective.verticalOverflow = VerticalWrapMode.Truncate;

            // ---- top-right: round minimap, small buttons, gold ----
            var minimapSlot = Place(Rt("MinimapSlot", root), TopRight, TopRight, MinimapPosition, new Vector2(MinimapSize, MinimapSize));
            var minimapView = BuildMinimap(kit, minimapSlot);
            var pause = IconButton(kit, root, "PauseButton", kit.Icon("menu"), 52f);
            var bag = IconButton(kit, root, "InventoryButton", kit.Icon("bag"), 52f);
            var shop = IconButton(kit, root, "VendorButton", kit.Icon("shop"), 52f);
            const float buttonsY = -246f;
            placements.Add(Pl((RectTransform)pause.transform, TopRight, new Vector2(-24f, buttonsY), 1f, TopRight, new Vector2(-24f, buttonsY), 1.5f));
            placements.Add(Pl((RectTransform)bag.transform, TopRight, new Vector2(-84f, buttonsY), 1f, TopRight, new Vector2(-114f, buttonsY), 1.5f));
            placements.Add(Pl((RectTransform)shop.transform, TopRight, new Vector2(-144f, buttonsY), 1f, TopRight, new Vector2(-204f, buttonsY), 1.5f));
            var goldRoot = Place(Rt("Gold", root), TopRight, TopRight, new Vector2(-26f, -306f), new Vector2(180f, 30f));
            var gold = GoldRow(kit, goldRoot, 22);
            placements.Add(Pl(goldRoot, TopRight, new Vector2(-26f, -306f), 1f, TopRight, new Vector2(-26f, -340f), 1.2f));

            // ---- bottom centre: the hotbar ----
            var vitals = Place(Rt("Vitals", root), Bottom, Bottom, new Vector2(0f, 112f), new Vector2(HotbarWidth, 26f));
            const float half = HotbarWidth / 2f - 4f;
            var hp = Bar(kit, vitals, "HealthBar", Left, Left, Vector2.zero, new Vector2(half, 26f), UIPalette.Health,
                new Color(1f, 0.85f, 0.75f, 0.75f), 16);
            var mp = Bar(kit, vitals, "ManaBar", Right, Right, Vector2.zero, new Vector2(half, 26f), UIPalette.ManaBar,
                new Color(0.78f, 0.88f, 1f, 0.6f), 16);
            Img(Place(Rt("HeartIcon", (RectTransform)hp.transform), Left, Center, new Vector2(2f, 1f), new Vector2(32f, 32f)), kit.Icon("heart"),
                Color.white, Image.Type.Simple, false).preserveAspect = true;
            Img(Place(Rt("ManaIcon", (RectTransform)mp.transform), Right, Center, new Vector2(-2f, 1f), new Vector2(32f, 32f)), kit.Icon("mana"),
                Color.white, Image.Type.Simple, false).preserveAspect = true;
            placements.Add(Pl(vitals, Bottom, new Vector2(0f, 112f), 1f, Bottom, new Vector2(0f, 112f), 1f));

            var xp = Bar(kit, root, "XpBar", Bottom, Bottom, new Vector2(0f, 98f), new Vector2(HotbarWidth, 10f), UIPalette.Xp, Color.clear, 0, 1.5f);
            placements.Add(Pl((RectTransform)xp.transform, Bottom, new Vector2(0f, 98f), 1f, Bottom, new Vector2(0f, 98f), 1f));

            var potions = new[]
            {
                PotionWidget(kit, root, "HealthPotion", "item.potion_health", kit.Icon("potion_health"), "3"),
                PotionWidget(kit, root, "ManaPotion", "item.potion_mana", kit.Icon("potion_mana"), "4"),
            };
            // Small quick slots on both PC (keys 3 / 4) and touch (tap), never in the right thumb cluster.
            placements.Add(Pl((RectTransform)potions[0].transform, Bottom, new Vector2(-126f, 50f), 1f, Bottom, new Vector2(-126f, 50f), 1f));
            placements.Add(Pl((RectTransform)potions[1].transform, Bottom, new Vector2(126f, 50f), 1f, Bottom, new Vector2(126f, 50f), 1f));

            // ---- enemy nameplate (moved above its head every frame) ----
            var targets = Stretch(Rt("TargetFrame", root));
            var frame = Place(Rt("Frame", targets), Center, Bottom, Vector2.zero, new Vector2(260f, 50f));
            var targetLevel = Txt(Place(Rt("Level", frame), Top, Top, Vector2.zero, new Vector2(260f, 18f)), kit, "", 15, UIPalette.TextMuted,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            targetLevel.name = "TargetLevel"; // "Level" is the HUD level text
            var targetName = Txt(Place(Rt("Name", frame), Top, Top, new Vector2(0f, -16f), new Vector2(260f, 22f)), kit, "", 19, UIPalette.Text,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            var targetBar = Place(Rt("Health", frame), Bottom, Bottom, Vector2.zero, new Vector2(140f, 10f));
            Img(targetBar, kit.BarBack, Color.white, Image.Type.Sliced, false).pixelsPerUnitMultiplier = 3f;
            var targetFill = Img(Stretch(Rt("Fill", targetBar), 2f, 2f, 2f, 2f), kit.BarFill, UIPalette.Health, Image.Type.Filled, false);
            targetFill.fillMethod = Image.FillMethod.Horizontal;
            targetFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            var targetFrame = targets.gameObject.AddComponent<HudTargetFrame>();
            Wire(targetFrame, so =>
            {
                Ref(so, "frame", frame);
                Ref(so, "nameText", targetName);
                Ref(so, "levelText", targetLevel);
                Ref(so, "healthFill", targetFill);
            });
            frame.gameObject.SetActive(false);

            var bossBar = BuildBossBar(kit, root);

            BuildCombatSlotsHud(kit, screen);
            var slotsGroup = root.Find(CombatSlotsName);
            var slot1 = (RectTransform)slotsGroup.Find("Slot1");
            var slot2 = (RectTransform)slotsGroup.Find("Slot2");
            // In the hotbar under the bars on PC and touch alike. On touch they are display-only (CombatSlotView turns its
            // raycast off): the mobile controls' Attack / Magic buttons in the right thumb cluster use the slots there.
            placements.Add(Pl(slot1, Bottom, new Vector2(-42f, 52f), 1f, Bottom, new Vector2(-42f, 52f), 1f));
            placements.Add(Pl(slot2, Bottom, new Vector2(42f, 52f), 1f, Bottom, new Vector2(42f, 52f), 1f));

            var notifications = BuildNotifications(kit, root, badge, badgeGlow, sparkles, hp);

            Wire(layout, so =>
            {
                var array = Find(so, "placements");
                array.arraySize = placements.Count;
                for (var i = 0; i < placements.Count; i++)
                {
                    var p = placements[i];
                    var e = array.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("target").objectReferenceValue = p.Target;
                    e.FindPropertyRelative("pcAnchor").vector2Value = p.PcAnchor;
                    e.FindPropertyRelative("pcPosition").vector2Value = p.PcPosition;
                    e.FindPropertyRelative("pcScale").floatValue = p.PcScale;
                    e.FindPropertyRelative("touchAnchor").vector2Value = p.TouchAnchor;
                    e.FindPropertyRelative("touchPosition").vector2Value = p.TouchPosition;
                    e.FindPropertyRelative("touchScale").floatValue = p.TouchScale;
                }
            });

            Wire(screen, so =>
            {
                Ref(so, "healthBar", hp);
                Ref(so, "manaBar", mp);
                Ref(so, "xpBar", xp);
                Ref(so, "levelText", level);
                Ref(so, "objectiveText", objective);
                Ref(so, "goldText", gold);
                Ref(so, "inventoryButton", bag);
                Ref(so, "pauseButton", pause);
                Ref(so, "vendorButton", shop);
                Ref(so, "targetFrame", targetFrame);
                Ref(so, "minimapSlot", minimapSlot);
                Ref(so, "minimap", minimapView);
                Ref(so, "bossBar", bossBar);
                SetArray(so, "potionSlots", potions);
                Ref(so, "notifications", notifications);
                Ref(so, "levelBadgeText", badgeNumber);
            });
            return screen;
        }

        private static PotionQuickSlot PotionWidget(Kit kit, RectTransform parent, string name, string itemId, Sprite icon, string key)
        {
            var root = Place(Rt(name, parent), Bottom, Center, Vector2.zero, new Vector2(PotionSize, PotionSize));
            var group = root.gameObject.AddComponent<CanvasGroup>();
            var back = Img(root, kit.Slot, Color.white, Image.Type.Sliced, true);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = back;
            button.colors = HoverTint();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            root.gameObject.AddComponent<UIButtonFeedback>();
            var image = Img(Stretch(Rt("Icon", root), 11f, 11f, 11f, 11f), icon, Color.white, Image.Type.Simple, false);
            image.preserveAspect = true;
            var flash = Img(Stretch(Rt("Press", root), 3f, 3f, 3f, 3f), kit.White, new Color(1f, 1f, 1f, 0f), Image.Type.Simple, false);
            flash.enabled = false;
            var count = Txt(Place(Rt("Count", root), BottomRight, BottomRight, new Vector2(-5f, 1f), new Vector2(PotionSize - 8f, 24f)), kit, "0", 18,
                UIPalette.Text, TextAnchor.LowerRight, FontStyle.Bold);
            var keyText = Txt(Place(Rt("Key", root), TopLeft, TopLeft, new Vector2(6f, -2f), new Vector2(24f, 20f)), kit, key, 15, UIPalette.GoldLight,
                TextAnchor.UpperLeft, FontStyle.Bold);
            var slot = root.gameObject.AddComponent<PotionQuickSlot>();
            Wire(slot, so =>
            {
                Find(so, "itemId").stringValue = itemId;
                Ref(so, "button", button);
                Ref(so, "icon", image);
                Ref(so, "countText", count);
                Ref(so, "keyText", keyText);
                Ref(so, "group", group);
                Ref(so, "pressFlash", flash);
            });
            return slot;
        }

        /// <summary>
        /// The notification layer: damage edge, +XP floats, level-up banner, pickup toasts and the quest banner. Everything
        /// is hidden while idle (no draw cost, nothing over the 85 % free screen).
        /// </summary>
        private static HudNotifications BuildNotifications(Kit kit, RectTransform hudRoot, RectTransform badge, Image badgeGlow,
            RectTransform[] sparkles, UIBar healthBar)
        {
            var layer = Stretch(Rt("Notifications", hudRoot));
            var notifications = layer.gameObject.AddComponent<HudNotifications>();

            // The hit edge sits behind every HUD widget (first child of the HUD), over the whole screen.
            var edge = Img(Bleed(Rt("DamageEdge", hudRoot)), kit.Vignette, new Color(0.85f, 0.08f, 0.04f, 0f), Image.Type.Simple, false);
            edge.rectTransform.SetAsFirstSibling();
            edge.enabled = false;

            // +XP floats over the hotbar.
            var xpOrigin = new Vector2(0f, 168f);
            var xpTexts = new Text[4];
            for (var i = 0; i < xpTexts.Length; i++)
            {
                var t = Txt(Place(Rt("XpFloat" + i, layer), Bottom, Center, xpOrigin, new Vector2(300f, 36f)), kit, "", 26, UIPalette.Xp,
                    TextAnchor.MiddleCenter, FontStyle.Bold);
                t.gameObject.SetActive(false);
                xpTexts[i] = t;
            }

            // Level up: glow, "Level up!" and "You reached level N" (top centre, under the boss bar).
            var levelBanner = Place(Rt("LevelBanner", layer), Top, Center, new Vector2(0f, -250f), new Vector2(760f, 160f));
            var levelGroup = levelBanner.gameObject.AddComponent<CanvasGroup>();
            levelGroup.blocksRaycasts = false;
            levelGroup.interactable = false;
            Img(Place(Rt("Shade", levelBanner), Center, Center, Vector2.zero, new Vector2(1100f, 300f)), kit.Glow, new Color(0.05f, 0.03f, 0.01f, 0.7f),
                Image.Type.Simple, false);
            Img(Place(Rt("Glow", levelBanner), Center, Center, new Vector2(0f, 20f), new Vector2(700f, 200f)), kit.Glow, new Color(1f, 0.78f, 0.3f, 0.45f),
                Image.Type.Simple, false);
            var levelTitle = Txt(Place(Rt("Title", levelBanner), Center, Center, new Vector2(0f, 22f), new Vector2(740f, 80f)), kit, "", TypeDisplay + 8,
                UIPalette.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            Shadowed(levelTitle);
            var levelSubtitle = Txt(Place(Rt("Subtitle", levelBanner), Center, Center, new Vector2(0f, -38f), new Vector2(740f, 40f)), kit, "",
                TypeBody + 2, UIPalette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            foreach (var x in new[] { -300f, 300f })
                Img(Place(Rt("Gem", levelBanner), Center, Center, new Vector2(x, 22f), new Vector2(30f, 30f)), kit.Ornament, Color.white,
                    Image.Type.Simple, false);
            levelBanner.gameObject.SetActive(false);

            // Pickup toasts: left side, under the objective; newest at the bottom.
            var toastsRoot = Place(Rt("Toasts", layer), TopLeft, TopLeft, new Vector2(24f, -380f), new Vector2(360f, 200f));
            var toasts = new CanvasGroup[4];
            var toastIcons = new Image[toasts.Length];
            var toastTexts = new Text[toasts.Length];
            for (var i = 0; i < toasts.Length; i++)
            {
                var toast = Place(Rt("Toast" + i, toastsRoot), BottomLeft, BottomLeft, Vector2.zero, new Vector2(320f, 42f));
                Img(toast, kit.Tooltip, Color.white, Image.Type.Sliced, false);
                toasts[i] = toast.gameObject.AddComponent<CanvasGroup>();
                toasts[i].blocksRaycasts = false;
                toastIcons[i] = Img(Place(Rt("Icon", toast), Left, Left, new Vector2(8f, 0f), new Vector2(30f, 30f)), null, Color.white,
                    Image.Type.Simple, false);
                toastIcons[i].preserveAspect = true;
                toastTexts[i] = Txt(Stretch(Rt("Text", toast), 46f, 2f, 10f, 2f), kit, "", TypeSmall, UIPalette.Text, TextAnchor.MiddleLeft,
                    FontStyle.Bold, true);
                toast.gameObject.SetActive(false);
            }

            // Quest banner: top centre.
            const float questY = -150f;
            var quest = Place(Rt("QuestBanner", layer), Top, Top, new Vector2(0f, questY), new Vector2(680f, 100f));
            Img(quest, kit.Tooltip, Color.white, Image.Type.Sliced, false);
            var questGroup = quest.gameObject.AddComponent<CanvasGroup>();
            questGroup.blocksRaycasts = false;
            Img(Place(Rt("Icon", quest), Left, Left, new Vector2(20f, 0f), new Vector2(52f, 52f)), kit.Icon("quest"), Color.white, Image.Type.Simple, false)
                .preserveAspect = true;
            var questTitle = Txt(Place(Rt("Title", quest), TopLeft, TopLeft, new Vector2(88f, -10f), new Vector2(570f, 40f)), kit, "", TypeHeading,
                UIPalette.GoldLight, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            var questBody = Txt(Place(Rt("Body", quest), TopLeft, TopLeft, new Vector2(88f, -50f), new Vector2(570f, 40f)), kit, "", TypeSmall,
                UIPalette.Text, TextAnchor.MiddleLeft, FontStyle.Normal, true);
            quest.gameObject.SetActive(false);

            Wire(notifications, so =>
            {
                SetArray(so, "xpTexts", xpTexts);
                Find(so, "xpOrigin").vector2Value = xpOrigin;
                Ref(so, "levelBanner", levelGroup);
                Ref(so, "levelTitle", levelTitle);
                Ref(so, "levelSubtitle", levelSubtitle);
                Ref(so, "levelBadge", badge);
                Ref(so, "badgeGlow", badgeGlow);
                SetArray(so, "sparkles", sparkles);
                SetArray(so, "toasts", toasts);
                SetArray(so, "toastIcons", toastIcons);
                SetArray(so, "toastTexts", toastTexts);
                Find(so, "toastSpacing").floatValue = 48f;
                Ref(so, "damageEdge", edge);
                Ref(so, "healthBar", healthBar);
                Ref(so, "questBanner", questGroup);
                Ref(so, "questTitle", questTitle);
                Ref(so, "questBody", questBody);
                Find(so, "questBannerY").floatValue = questY;
            });
            return notifications;
        }

        // ---- minimap / boss bar ----------------------------------------------------------------------

        /// <summary>
        /// Round minimap inside the HUD's minimap slot: dark disc, the area picture (RawImage) masked to a circle, pooled
        /// marker icons, the objective mark, the player arrow, a gold ring on top and the area name on a plaque under it.
        /// Own nested canvas (no sorting override): the arrow moves every frame without re-batching the rest of the HUD.
        /// </summary>
        public static HudMinimap BuildMinimap(Kit kit, RectTransform slot)
        {
            var host = Stretch(Rt("Minimap", slot));
            host.gameObject.AddComponent<Canvas>();
            var minimap = host.gameObject.AddComponent<HudMinimap>();
            var view = Stretch(Rt("View", host));
            Img(Stretch(Rt("Disc", view), 4f, 4f, 4f, 4f), kit.Circle, UIPalette.FrameDark, Image.Type.Simple, false);
            var area = Stretch(Rt("MapArea", view), 10f, 10f, 10f, 10f);
            var maskImage = Img(area, kit.Circle, Color.white, Image.Type.Simple, false);
            area.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            maskImage.raycastTarget = false;
            var mapSize = MinimapSize - 20f;
            var map = Place(Rt("Map", area), Center, Center, Vector2.zero, new Vector2(mapSize, mapSize));
            var mapImage = map.gameObject.AddComponent<RawImage>();
            mapImage.color = new Color(0.12f, 0.14f, 0.12f, 1f);
            mapImage.raycastTarget = false;
            var markers = Stretch(Rt("Markers", map));
            var template = Img(Place(Rt("MarkerTemplate", markers), Center, Center, Vector2.zero, new Vector2(20f, 20f)), kit.MapDot, Color.white,
                Image.Type.Simple, false);
            template.preserveAspect = true;
            template.gameObject.SetActive(false);
            var objective = Img(Place(Rt("ObjectiveMark", map), Center, Center, Vector2.zero, new Vector2(26f, 26f)), kit.MapTarget, UIPalette.GoldLight,
                Image.Type.Simple, false);
            objective.preserveAspect = true;
            objective.gameObject.SetActive(false);
            var arrow = Img(Place(Rt("PlayerArrow", map), Center, Center, Vector2.zero, new Vector2(24f, 24f)), kit.MapArrow, Color.white,
                Image.Type.Simple, false);
            arrow.preserveAspect = true;
            Img(Stretch(Rt("Ring", view)), kit.RoundFrame, Color.white, Image.Type.Simple, false);
            Img(Place(Rt("North", view), Top, Center, new Vector2(0f, -4f), new Vector2(22f, 22f)), kit.Ornament, Color.white, Image.Type.Simple, false);

            var plate = Img(Place(Rt("AreaNameBack", view), Bottom, Center, new Vector2(0f, 2f), new Vector2(MinimapSize - 30f, 30f)), kit.Tooltip,
                Color.white, Image.Type.Sliced, false).rectTransform;
            var areaName = Txt(Stretch(Rt("AreaName", plate), 8f, 0f, 8f, 0f), kit, "", 16, UIPalette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            plate.gameObject.SetActive(false);

            // Icon and colour per MapMarkerKind (Npc, Vendor, QuestGiver, Dungeon, Resource, Stairs, Boss).
            var icons = new Object[] { kit.MapDot, kit.Icon("shop"), kit.MapQuest, kit.MapDoor, kit.MapDot, kit.MapDoor, kit.MapSkull };
            var colours = new[]
            {
                UIPalette.Text, Color.white, UIPalette.GoldLight, UIPalette.RarityEpic, UIPalette.Xp, UIPalette.Accent, UIPalette.Danger,
            };
            Wire(minimap, so =>
            {
                Ref(so, "view", view.gameObject);
                Ref(so, "frameArea", area);
                Ref(so, "mapImage", mapImage);
                Ref(so, "markerLayer", markers);
                Ref(so, "markerTemplate", template);
                Ref(so, "objectiveMarker", objective);
                Ref(so, "playerArrow", arrow.rectTransform);
                Ref(so, "areaNameText", areaName);
                SetArray(so, "kindIcons", icons);
                var colourArray = Find(so, "kindColors");
                colourArray.arraySize = colours.Length;
                for (var i = 0; i < colours.Length; i++) colourArray.GetArrayElementAtIndex(i).colorValue = colours[i];
                Find(so, "round").boolValue = true;
                Ref(so, "areaNamePlate", plate.gameObject);
                Find(so, "emptyMapColor").colorValue = new Color(0.16f, 0.2f, 0.13f, 1f);
            });
            return minimap;
        }

        /// <summary>
        /// Wide boss bar at the top centre: skull, name, "Phase N", a thick framed health bar with the value. Hidden until a
        /// boss is engaged. Own nested canvas (the fill changes while fighting).
        /// </summary>
        public static HudBossBar BuildBossBar(Kit kit, RectTransform hudRoot)
        {
            var host = Place(Rt("BossBar", hudRoot), Top, Top, new Vector2(0f, -18f), new Vector2(680f, 84f));
            host.gameObject.AddComponent<Canvas>();
            var bossBar = host.gameObject.AddComponent<HudBossBar>();
            var bar = Stretch(Rt("Bar", host));
            Img(Place(Rt("Skull", bar), TopLeft, TopLeft, new Vector2(0f, 0f), new Vector2(36f, 36f)), kit.MapSkull, UIPalette.Danger, Image.Type.Simple,
                false).preserveAspect = true;
            var name = Txt(Place(Rt("BossName", bar), TopLeft, TopLeft, new Vector2(44f, 0f), new Vector2(440f, 38f)), kit, "", 28,
                UIPalette.GoldLight, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            Shadowed(name);
            var phase = Txt(Place(Rt("BossPhase", bar), TopRight, TopRight, new Vector2(-4f, -4f), new Vector2(200f, 30f)), kit, "", 19,
                UIPalette.TextMuted, TextAnchor.MiddleRight, FontStyle.Bold, true);
            var back = Place(Rt("BossHealth", bar), Bottom, Bottom, new Vector2(0f, 2f), new Vector2(680f, 36f));
            Img(back, kit.BarBack, Color.white, Image.Type.Sliced, false).pixelsPerUnitMultiplier = 1f;
            var fill = Img(Stretch(Rt("Fill", back), 6f, 6f, 6f, 6f), kit.BarFill, UIPalette.Health, Image.Type.Filled, false);
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 1f;
            var value = Txt(Stretch(Rt("BossValue", back), 6f, 0f, 6f, 1f), kit, "", 18, UIPalette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Wire(bossBar, so =>
            {
                Ref(so, "bar", bar.gameObject);
                Ref(so, "nameText", name);
                Ref(so, "phaseText", phase);
                Ref(so, "valueText", value);
                Ref(so, "healthFill", fill);
            });
            bar.gameObject.SetActive(false);
            return bossBar;
        }

        // ---- combat slots ----------------------------------------------------------------------------

        /// <summary>
        /// The two active combat slots of the HUD, in the hotbar under the HP / MP bars. Clickable on PC; display-only on
        /// touch screens (the on-screen controls have the Attack / Magic buttons). Own canvas (sorting 12) above the hotbar
        /// art. Returns false if they already exist.
        /// </summary>
        public static bool BuildCombatSlotsHud(Kit kit, HudScreen hud)
        {
            var root = (RectTransform)hud.transform;
            if (root.Find(CombatSlotsName) != null) return false;
            var group = Stretch(Rt(CombatSlotsName, root));
            var canvas = group.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 12;
            group.gameObject.AddComponent<GraphicRaycaster>();

            var views = new[]
            {
                CombatSlotWidget(kit, group, 0, new Vector2(-42f, 52f)),
                CombatSlotWidget(kit, group, 1, new Vector2(42f, 52f)),
            };
            Wire(hud, so => SetArray(so, "combatSlots", views));
            return true;
        }

        private static CombatSlotView CombatSlotWidget(Kit kit, RectTransform parent, int slot, Vector2 pos)
        {
            const float size = SlotWidgetSize;
            var root = Place(Rt("Slot" + (slot + 1), parent), Bottom, Center, pos, new Vector2(size, size));
            var group = root.gameObject.AddComponent<CanvasGroup>();
            // Invisible raycast target on the root (the visible parts shake on an error).
            Img(root, kit.White, new Color(1f, 1f, 1f, 0f), Image.Type.Simple, true);
            var content = Stretch(Rt("Content", root));
            Img(Stretch(Rt("Back", content)), kit.Slot, Color.white, Image.Type.Sliced, false);
            var icon = Img(Stretch(Rt("Icon", content), 13f, 13f, 13f, 13f), null, Color.white, Image.Type.Simple, false);
            icon.preserveAspect = true;
            icon.enabled = false;
            var noMana = Img(Stretch(Rt("NoMana", content), 3f, 3f, 3f, 3f), kit.White, new Color(0.15f, 0.25f, 0.7f, 0.42f), Image.Type.Simple, false);
            noMana.enabled = false;
            var cooldown = Img(Stretch(Rt("Cooldown", content), 3f, 3f, 3f, 3f), kit.White, new Color(0.03f, 0.02f, 0.01f, 0.66f), Image.Type.Filled,
                false);
            cooldown.type = Image.Type.Filled;
            cooldown.fillMethod = Image.FillMethod.Radial360;
            cooldown.fillOrigin = (int)Image.Origin360.Top;
            cooldown.fillClockwise = false;
            cooldown.fillAmount = 0f;
            var flash = Img(Stretch(Rt("Press", content), 3f, 3f, 3f, 3f), kit.White, new Color(1f, 1f, 1f, 0f), Image.Type.Simple, false);
            flash.enabled = false;
            var error = Img(Stretch(Rt("Error", content), 3f, 3f, 3f, 3f), kit.White, new Color(0.9f, 0.15f, 0.08f, 0f), Image.Type.Simple, false);
            error.enabled = false;
            var frame = Img(Stretch(Rt("Frame", content), -2f, -2f, -2f, -2f), kit.Frame, UIPalette.FrameLight, Image.Type.Sliced, false);
            var seconds = Txt(Stretch(Rt("Seconds", content)), kit, "", 28, UIPalette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            var key = Txt(Place(Rt("Key", content), TopLeft, TopLeft, new Vector2(6f, -2f), new Vector2(26f, 22f)), kit, (slot + 1).ToString(), 16,
                UIPalette.GoldLight, TextAnchor.UpperLeft, FontStyle.Bold);
            var cost = Txt(Place(Rt("Cost", content), BottomRight, BottomRight, new Vector2(-6f, 1f), new Vector2(size - 10f, 22f)), kit, "", 15,
                new Color(0.62f, 0.8f, 1f), TextAnchor.LowerRight, FontStyle.Bold);
            var view = root.gameObject.AddComponent<CombatSlotView>();
            Wire(view, so =>
            {
                so.FindProperty("slot").intValue = slot;
                Ref(so, "icon", icon);
                Ref(so, "cooldownFill", cooldown);
                Ref(so, "cooldownText", seconds);
                Ref(so, "costText", cost);
                Ref(so, "keyText", key);
                Ref(so, "noManaTint", noMana);
                Ref(so, "frame", frame);
                Ref(so, "pressFlash", flash);
                Ref(so, "group", group);
                Ref(so, "errorFlash", error);
                Ref(so, "shakeTarget", content);
                so.FindProperty("readyFrame").colorValue = UIPalette.GoldLight;
                so.FindProperty("idleFrame").colorValue = UIPalette.FrameLight;
            });
            return view;
        }
    }
}
