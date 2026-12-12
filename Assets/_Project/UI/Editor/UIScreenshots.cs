using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;
using Voxelheim.Services;
using Voxelheim.UI.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Review screenshots of the polished UI in UITest.unity (edit mode, nothing is saved) at three sizes:
    /// 1920x1080 (PC), 2400x1080 (phone: touch layout, a simulated camera cut-out and safe area on the left) and
    /// 1280x720. Main menu, race selection, HUD (village and boss fight), level up, inventory (3 pages), settings,
    /// pause, death with the rewarded revive and the vendor, plus a few ru / kk spot checks. Written to Logs/polish.
    /// Batch: -executeMethod Voxelheim.UI.EditorTools.UIPolishBuild.CaptureBatch
    /// </summary>
    public static class UIScreenshots
    {
        private const float PhoneSafeInset = 96f;

        private struct Size
        {
            public string Name;
            public int Width, Height;
            public bool Touch;
        }

        private static readonly Size[] Sizes =
        {
            new Size { Name = "1920x1080", Width = 1920, Height = 1080 },
            new Size { Name = "2400x1080-phone", Width = 2400, Height = 1080, Touch = true },
            new Size { Name = "1280x720", Width = 1280, Height = 720 },
        };

        /// <summary>Only these shot prefixes (e.g. "01,06"); empty = all. Set by -uiShots on the command line.</summary>
        private static HashSet<string> _only;

        [MenuItem("Voxelheim/UI/Polish/Capture review screenshots (Logs/polish)")]
        public static void CaptureAll()
        {
            _only = null;
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
                if (args[i] == "-uiShots") _only = new HashSet<string>(args[i + 1].Split(','));

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != UITestSceneBuilder.ScenePath) EditorSceneManager.OpenScene(UITestSceneBuilder.ScenePath, OpenSceneMode.Single);

            var controller = FindInScene<GameUIController>();
            var camera = FindInScene<Camera>();
            var inventory = FindInScene<InventoryComponent>();
            var progression = FindInScene<StubProgression>();
            var player = FindInScene<StubPlayerCharacter>();
            var localization = FindInScene<LocalizationProvider>();
            var settings = FindInScene<GameSettingsService>();
            var canvas = controller.GetComponent<Canvas>();
            var safe = (RectTransform)controller.transform.Find("SafeArea");
            var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "polish"));
            Directory.CreateDirectory(outDir);

            // Preview systems the test scene does not have: combat slots with a spell, rewarded offers.
            var slots = controller.gameObject.AddComponent<StubCombatSlots>();
            slots.SpellIcon = AssetDatabase.LoadAssetAtPath<Sprite>(UIArtGenerator.SpriteFolder + "/ui_icon_magic.png");
            UIBuilder.Wire(controller, so => UIBuilder.Ref(so, "combatSlots", slots));

            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            var fitter = safe.GetComponent<SafeAreaFitter>();
            if (fitter != null) fitter.enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;

            // The settings file may hold another language (or the system one); the preview sets it in memory only.
            var session = settings.Session;
            var loc = localization.Service;
            void Language(string language)
            {
                session.Current.language = language;
                loc.SetLanguage(language);
            }

            Language(Languages.English);
            controller.Initialize();
            controller.SetRewardedOffers(new PreviewOffers());
            Language(Languages.English);
            PreviewContentNames.AddMissing(loc);

            progression.DebugSet("race.elf", 3, 70);
            player.SetVitals(64f, 22f);
            inventory.ResetForNewGame();
            inventory.TryAdd("item.wood", 24);
            inventory.TryAdd("item.stone", 12);
            inventory.TryAdd("item.iron_ore", 7);
            inventory.TryAdd("item.potion_health", 2);
            inventory.TryAdd("item.potion_mana", 1);
            inventory.TryAdd("item.axe", 1);
            inventory.TryAdd("item.staff", 1);
            inventory.TryAdd("item.knight_sword", 1);

            var hud = controller.GetComponentInChildren<HudScreen>(true);
            var notifications = hud.Notifications;
            var shots = new List<string>();
            var boss = new StubBossTarget { LabelPosition = new Vector3(0f, 4f, 8f), Phase = 2, Health = 1240f };
            try
            {
                foreach (var size in Sizes)
                {
                    UILayoutMode.ForceTouch = size.Touch;
                    Frame(canvas, camera, safe, size);
                    foreach (var layout in controller.GetComponentsInChildren<HudLayout>(true)) layout.Apply(size.Touch);
                    var tag = "-" + size.Name;
                    Warm(camera, size);

                    // Main menu and race selection.
                    controller.ShowState(UIState.MainMenu);
                    Shot(shots, camera, canvas, outDir, "01-main-menu" + tag, size);
                    controller.ShowState(UIState.RaceSelect);
                    controller.GetComponentInChildren<RaceSelectScreen>(true).Select("race.orc");
                    Shot(shots, camera, canvas, outDir, "02-race-select" + tag, size);

                    // HUD in the village: pickup toasts, an enemy nameplate, the objective.
                    controller.ShowState(UIState.Hud);
                    slots.Cooldown = 0f;
                    TickSlots(hud);
                    notifications.ShowPickup("item.wood", 3);
                    notifications.ShowPickup("item.iron_ore", 1);
                    notifications.Tick(0.4f);
                    hud.Minimap.Refresh();
                    hud.Minimap.Tick(0f);
                    ShowNameplate(hud, "Forest Wolf", 2, 0.6f);
                    Shot(shots, camera, canvas, outDir, "03-hud-village" + tag, size);
                    notifications.HideAll();
                    HideNameplate(hud);

                    // Boss fight: boss bar, the spell on cooldown, low HP / MP, the hit edge.
                    CombatTargets.Register(boss);
                    slots.Cooldown = 2.4f;
                    player.SetVitals(38f, 6f);
                    hud.Refresh();
                    hud.BossBar.Tick(0f);
                    TickSlots(hud);
                    notifications.ShowDamage(0.3f);
                    notifications.Tick(0.08f);
                    Shot(shots, camera, canvas, outDir, "04-hud-boss" + tag, size);
                    CombatTargets.Unregister(boss);
                    hud.BossBar.Tick(0f);
                    notifications.HideAll();
                    slots.Cooldown = 0f;
                    player.SetVitals(64f, 22f);
                    hud.Refresh();
                    TickSlots(hud);

                    // Level up.
                    controller.ShowState(UIState.Hud);
                    progression.DebugSet("race.elf", 4, 10);
                    hud.Refresh();
                    notifications.ShowXp(35);
                    notifications.ShowLevelUp(4);
                    notifications.Tick(0.4f);
                    Shot(shots, camera, canvas, outDir, "05-level-up" + tag, size);
                    notifications.HideAll();
                    progression.DebugSet("race.elf", 3, 70);
                    hud.Refresh();

                    // Inventory: 3 pages.
                    controller.ShowState(UIState.Hud);
                    controller.OpenInventory();
                    var inventoryScreen = controller.GetComponentInChildren<InventoryScreen>(true);
                    inventoryScreen.ShowPage(InventoryPage.Items);
                    controller.PreviewSelectItem("item.knight_sword");
                    Shot(shots, camera, canvas, outDir, "06-inventory-items" + tag, size);
                    inventoryScreen.ShowPage(InventoryPage.Character);
                    Shot(shots, camera, canvas, outDir, "07-inventory-character" + tag, size);
                    inventoryScreen.ShowPage(InventoryPage.Progression);
                    Shot(shots, camera, canvas, outDir, "08-inventory-progression" + tag, size);
                    inventoryScreen.ShowPage(InventoryPage.Items);
                    HideMessages(controller);

                    // Settings (graphics) and the save tab with the delete confirmation.
                    controller.ShowState(UIState.MainMenu);
                    controller.OpenSettings();
                    var settingsScreen = controller.GetComponentInChildren<SettingsScreen>(true);
                    settingsScreen.ShowTab(SettingsScreen.Tab.Graphics);
                    Shot(shots, camera, canvas, outDir, "09-settings-graphics" + tag, size);
                    settingsScreen.ShowTab(SettingsScreen.Tab.Save);
                    settingsScreen.RequestStartOver(); // "Delete save" needs a save file; the preview writes none
                    Shot(shots, camera, canvas, outDir, "10-settings-save-confirm" + tag, size);
                    settingsScreen.Cancel();
                    settingsScreen.ShowTab(SettingsScreen.Tab.Graphics);
                    controller.CloseSettings();

                    // Pause.
                    controller.ShowState(UIState.Hud);
                    controller.OpenPause();
                    Shot(shots, camera, canvas, outDir, "11-pause" + tag, size);

                    // Death with the rewarded revive.
                    controller.ShowState(UIState.Hud);
                    controller.ShowDeathScreen(new[] { new ItemStack("item.wood", 6), new ItemStack("item.stone", 3) });
                    Shot(shots, camera, canvas, outDir, "12-death-revive" + tag, size);
                    controller.HideDeathScreen();

                    // Vendor with the rewarded offers.
                    controller.ShowState(UIState.Hud);
                    controller.OpenVendor();
                    Shot(shots, camera, canvas, outDir, "13-vendor" + tag, size);
                    controller.ShowState(UIState.Hud);
                }

                // Localised spot checks (PC size).
                UILayoutMode.ForceTouch = false;
                Frame(canvas, camera, safe, Sizes[0]);
                foreach (var layout in controller.GetComponentsInChildren<HudLayout>(true)) layout.Apply(false);
                Language(Languages.Russian);
                controller.ShowState(UIState.RaceSelect);
                Shot(shots, camera, canvas, outDir, "20-race-select-ru", Sizes[0]);
                controller.ShowState(UIState.Hud);
                controller.OpenInventory();
                controller.PreviewSelectItem("item.axe");
                Shot(shots, camera, canvas, outDir, "21-inventory-ru", Sizes[0]);
                HideMessages(controller);
                Language(Languages.Kazakh);
                controller.ShowState(UIState.MainMenu);
                controller.OpenSettings();
                controller.GetComponentInChildren<SettingsScreen>(true).ShowTab(SettingsScreen.Tab.Controls);
                Shot(shots, camera, canvas, outDir, "22-settings-controls-kk", Sizes[0]);
                controller.CloseSettings();
                controller.ShowState(UIState.Hud);
                Shot(shots, camera, canvas, outDir, "23-hud-kk", Sizes[0]);
                controller.ShowState(UIState.MainMenu);
                Shot(shots, camera, canvas, outDir, "24-main-menu-kk", Sizes[0]);
                Language(Languages.English);
            }
            finally
            {
                UILayoutMode.ForceTouch = null;
                Object.DestroyImmediate(slots);
            }

            Debug.Log($"[UI polish] SCREENSHOTS {shots.Count}: {string.Join(", ", shots)}");
        }

        private static void TickSlots(HudScreen hud)
        {
            foreach (var view in hud.GetComponentsInChildren<CombatSlotView>(true))
            {
                view.Tick();
                view.ResetFeedback();
                view.Tick();
            }
        }

        /// <summary>One throw-away render: the first render after loading can miss materials and shaders.</summary>
        private static void Warm(Camera camera, Size size)
        {
            var target = RenderTexture.GetTemporary(size.Width, size.Height, 24);
            var previous = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.Render();
            camera.targetTexture = previous;
            RenderTexture.ReleaseTemporary(target);
        }

        private static void ShowNameplate(HudScreen hud, string name, int level, float health)
        {
            var frame = hud.TargetFrame.transform.Find("Frame");
            frame.gameObject.SetActive(true);
            ((RectTransform)frame).anchoredPosition = new Vector2(260f, 150f);
            frame.Find("Name").GetComponent<Text>().text = name;
            frame.Find("TargetLevel").GetComponent<Text>().text = "Lv " + level;
            frame.Find("Health/Fill").GetComponent<Image>().fillAmount = health;
        }

        private static void HideNameplate(HudScreen hud) => hud.TargetFrame.transform.Find("Frame").gameObject.SetActive(false);

        private static void HideMessages(GameUIController controller)
        {
            foreach (var banner in controller.GetComponentsInChildren<MessageBanner>(true)) banner.Hide();
        }

        /// <summary>World-space canvas filling the camera view at 1 m for the given screen size (1080 units high).</summary>
        private static void Frame(Canvas canvas, Camera camera, RectTransform safe, Size size)
        {
            var aspect = (float)size.Width / size.Height;
            camera.aspect = aspect;
            var rect = (RectTransform)canvas.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(1080f * aspect, 1080f);
            const float distance = 1f;
            var height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            rect.localScale = Vector3.one * (height / 1080f);
            rect.SetPositionAndRotation(camera.transform.position + camera.transform.forward * distance, camera.transform.rotation);
            // Phone: a camera cut-out on the left edge; the safe area starts after it.
            safe.anchorMin = Vector2.zero;
            safe.anchorMax = Vector2.one;
            safe.offsetMin = new Vector2(size.Touch ? PhoneSafeInset : 0f, 0f);
            safe.offsetMax = Vector2.zero;
        }

        private static void Shot(List<string> shots, Camera camera, Canvas canvas, string outDir, string name, Size size)
        {
            if (_only != null && !_only.Contains(name.Substring(0, 2))) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)canvas.transform);
            Canvas.ForceUpdateCanvases();

            var target = RenderTexture.GetTemporary(size.Width, size.Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previousTarget = camera.targetTexture;
            camera.targetTexture = target;
            camera.aspect = (float)size.Width / size.Height;
            camera.Render();
            camera.targetTexture = previousTarget;

            var previousActive = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(size.Width, size.Height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, size.Width, size.Height), 0, 0);
            if (size.Touch) DrawCutout(texture);
            texture.Apply();
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);

            var path = Path.Combine(outDir, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            shots.Add(path);
        }

        /// <summary>Black camera cut-out (a pill) on the left edge, like a landscape phone.</summary>
        private static void DrawCutout(Texture2D texture)
        {
            var h = texture.height;
            var r = Mathf.RoundToInt(PhoneSafeInset * h / 1080f * 0.8f);
            var top = h / 2 + 130;
            var bottom = h / 2 - 130;
            for (var y = bottom; y < top; y++)
            for (var x = 0; x < r; x++)
            {
                var dy = y < bottom + r ? bottom + r - y : y > top - r ? y - (top - r) : 0;
                if (dy > 0 && x * x + dy * dy > r * r) continue;
                texture.SetPixel(x, y, Color.black);
            }
        }

        private static T FindInScene<T>() where T : Component
        {
            var found = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
            if (found.Length == 0) throw new InvalidOperationException($"No {typeof(T).Name} in the scene.");
            return found[0];
        }

        /// <summary>Rewarded offers that are always ready (preview only).</summary>
        private sealed class PreviewOffers : IRewardedOffers
        {
            public bool CanOffer(RewardedPlacement placement) => true;

            public string RewardTextKey(RewardedPlacement placement) => placement switch
            {
                RewardedPlacement.Revive => "ui.ads.revive",
                RewardedPlacement.BonusGold => "ui.ads.bonus_gold",
                _ => "ui.ads.health_potion",
            };

            public event Action Changed
            {
                add { }
                remove { }
            }

            public void Claim(RewardedPlacement placement, Action<bool> onDone) => onDone?.Invoke(false);
        }
    }
}
