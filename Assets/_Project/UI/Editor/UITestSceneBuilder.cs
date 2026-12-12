using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Voxelheim.Audio;
using Voxelheim.Items;
using Voxelheim.Persistence;
using Voxelheim.Services;
using Voxelheim.UI.Testing;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Builds Assets/_Project/UI/Scenes/UITest.unity (real inventory, save coordinator, localization,
    /// settings and audio + stubs of the other systems), the GameUI prefab, and renders screenshots.
    /// Batch: -executeMethod Voxelheim.UI.EditorTools.UITestSceneBuilder.BuildAll
    /// </summary>
    public static class UITestSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";
        public const string PrefabPath = "Assets/_Project/UI/Prefabs/GameUI.prefab";
        public const string MaterialFolder = "Assets/_Project/UI/Scenes/Materials";
        private const string SharedGroundMaterial = "Assets/_Project/Art/Materials/M_TestGround.mat";

        [MenuItem("Voxelheim/UI/Build UI Test Scene + Screenshots")]
        public static void BuildAll()
        {
            BuildScene();
            CaptureScreenshots();
        }

        [MenuItem("Voxelheim/UI/Build UI Test Scene")]
        public static void BuildScene()
        {
            // NewScene unloads unused assets, so create the scene first and the assets after it.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sprites = UIArtGenerator.GenerateAll();
            var catalog = ItemAssetsBuilder.Build(sprites);
            var camera = BuildBackdrop();

            // ---- real UI & Services systems ----
            var systems = new GameObject("UI & Services");
            var inventory = systems.AddComponent<InventoryComponent>();
            UIBuilder.Wire(inventory, so => UIBuilder.Ref(so, "catalog", catalog));
            var localization = systems.AddComponent<LocalizationProvider>();

            var audioRoot = new GameObject("Audio");
            audioRoot.transform.SetParent(systems.transform, false);
            var music = audioRoot.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            var sfx = new GameObject("Sfx").AddComponent<AudioSource>();
            sfx.transform.SetParent(audioRoot.transform, false);
            sfx.playOnAwake = false;
            var audioSettings = audioRoot.AddComponent<AudioSettingsService>();
            UIBuilder.Wire(audioSettings, so =>
            {
                var musicList = UIBuilder.Find(so, "musicSources");
                musicList.arraySize = 1;
                musicList.GetArrayElementAtIndex(0).objectReferenceValue = music;
                var sfxList = UIBuilder.Find(so, "sfxSources");
                sfxList.arraySize = 1;
                sfxList.GetArrayElementAtIndex(0).objectReferenceValue = sfx;
            });

            var settings = systems.AddComponent<GameSettingsService>();
            UIBuilder.Wire(settings, so =>
            {
                UIBuilder.Find(so, "temporaryFile").boolValue = true; // tests and previews never write the player's settings
                UIBuilder.Ref(so, "localization", localization);
                UIBuilder.Ref(so, "audioSettings", audioSettings);
            });

            // ---- stubs of the other owners' systems ----
            var stubs = new GameObject("Stubs (other systems)");
            var player = new GameObject("StubPlayer").AddComponent<StubPlayerCharacter>();
            player.transform.SetParent(stubs.transform, false);
            UIBuilder.Wire(player, so => UIBuilder.Ref(so, "inventory", inventory));
            var progression = new GameObject("StubProgression").AddComponent<StubProgression>();
            progression.transform.SetParent(stubs.transform, false);
            var world = new GameObject("StubWorldProgress").AddComponent<StubWorldProgress>();
            world.transform.SetParent(stubs.transform, false);
            var factionChoice = new GameObject("StubFactionChoice").AddComponent<StubFactionChoice>();
            factionChoice.transform.SetParent(stubs.transform, false);
            UIBuilder.Wire(factionChoice, so => UIBuilder.Ref(so, "world", world));
            var worldMap = new GameObject("StubWorldMap").AddComponent<StubWorldMap>();
            worldMap.transform.SetParent(stubs.transform, false);

            var save = systems.AddComponent<SaveCoordinatorBehaviour>();
            UIBuilder.Wire(save, so =>
            {
                var list = UIBuilder.Find(so, "participants");
                list.arraySize = 2;
                // Deliberately not in phase order: the coordinator sorts them.
                list.GetArrayElementAtIndex(0).FindPropertyRelative("target").objectReferenceValue = inventory;
                list.GetArrayElementAtIndex(1).FindPropertyRelative("target").objectReferenceValue = progression;
            });

            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

            // ---- UI prefab ----
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var kit = UIBuilder.CreateKit(sprites);
            var ui = UIBuilder.Build(kit, catalog);
            // The prefab is saved before any scene reference is assigned (an asset cannot reference scene
            // objects). The scene keeps its own unconnected copy, wired to this scene's systems below.
            if (PrefabUtility.SaveAsPrefabAsset(ui.gameObject, PrefabPath, out var prefabSaved) == null || !prefabSaved)
            {
                throw new InvalidOperationException("Could not save " + PrefabPath);
            }

            var controller = ui;

            UIBuilder.Wire(controller, so =>
            {
                UIBuilder.Ref(so, "inventory", inventory);
                UIBuilder.Ref(so, "player", player);
                UIBuilder.Ref(so, "progression", progression);
                UIBuilder.Ref(so, "world", world);
                UIBuilder.Ref(so, "consumableUser", player);
                UIBuilder.Ref(so, "factionChoice", factionChoice);
                UIBuilder.Ref(so, "worldMap", worldMap);
                UIBuilder.Ref(so, "saveCoordinator", save);
                UIBuilder.Ref(so, "localization", localization);
                UIBuilder.Ref(so, "settings", settings);
                UIBuilder.Find(so, "showVendorButton").boolValue = true;
            });
            EditorUtility.SetDirty(controller);

            // Death flow: the coordinator (next to the controller) and the save coordinator's position rules.
            UIBuilder.Wire(controller.GetComponent<DeathCoordinatorBehaviour>(), so =>
            {
                UIBuilder.Ref(so, "player", player);
                UIBuilder.Ref(so, "inventory", inventory);
                UIBuilder.Ref(so, "world", world);
                UIBuilder.Ref(so, "saveCoordinator", save);
            });
            UIBuilder.Wire(save, so =>
            {
                UIBuilder.Ref(so, "player", player);
                UIBuilder.Ref(so, "world", world);
            });

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save " + ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[UI build] SCENE {ScenePath} roots={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} " +
                      $"prefab={PrefabPath} camera={camera.name}");
        }

        private static Camera BuildBackdrop()
        {
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.1f;
            cameraGo.AddComponent<AudioListener>();
            cameraGo.transform.position = new Vector3(0f, 4.5f, -10f);
            cameraGo.transform.LookAt(new Vector3(0f, 1.2f, 4f));

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(5f, 1f, 5f);
            var groundMaterial = AssetDatabase.LoadAssetAtPath<Material>(SharedGroundMaterial) ?? MaterialFor("grass", "5FB83A");
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;

            // A tiny voxel-like village made of cubes (palette colours only).
            var backdrop = new GameObject("Backdrop");
            Block(backdrop, "HouseWall", new Vector3(-4f, 1.25f, 6f), new Vector3(4f, 2.5f, 3f), MaterialFor("wall_white", "EDE3CF"));
            Block(backdrop, "HouseRoof", new Vector3(-4f, 3f, 6f), new Vector3(4.6f, 1f, 3.6f), MaterialFor("roof_red", "C0432F"));
            Block(backdrop, "HouseDoor", new Vector3(-4f, 0.75f, 4.48f), new Vector3(0.9f, 1.5f, 0.1f), MaterialFor("wood_dark", "6B4224"));
            for (var i = 0; i < 4; i++)
            {
                var x = 2f + i * 2.4f;
                var z = 5f + (i % 2) * 2.5f;
                Block(backdrop, "TreeTrunk" + i, new Vector3(x, 0.75f, z), new Vector3(0.5f, 1.5f, 0.5f), MaterialFor("wood", "9A6332"));
                Block(backdrop, "TreeLeaves" + i, new Vector3(x, 2.1f, z), new Vector3(1.6f, 1.4f, 1.6f), MaterialFor(i % 2 == 0 ? "leaves" : "leaves_dark", i % 2 == 0 ? "4CAF3F" : "2F7D32"));
            }

            Block(backdrop, "Rock", new Vector3(1.2f, 0.3f, 1.5f), new Vector3(0.9f, 0.6f, 0.8f), MaterialFor("stone", "8E8E99"));
            Block(backdrop, "Path", new Vector3(-1f, 0.02f, 1f), new Vector3(1.6f, 0.04f, 10f), MaterialFor("dirt", "8A5A33"));
            return camera;
        }

        private static void Block(GameObject parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent.transform, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = size;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Material MaterialFor(string paletteName, string hex)
        {
            Directory.CreateDirectory(MaterialFolder);
            var path = $"{MaterialFolder}/M_UI_{paletteName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = GraphicsSettings.currentRenderPipeline != null
                    ? GraphicsSettings.currentRenderPipeline.defaultMaterial.shader
                    : Shader.Find("Standard");
                material = new Material(shader) { name = "M_UI_" + paletteName };
                AssetDatabase.CreateAsset(material, path);
            }

            ColorUtility.TryParseHtmlString("#" + hex, out var color);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---- screenshots ------------------------------------------------------------------------

        [MenuItem("Voxelheim/UI/Capture UI Screenshots")]
        public static void CaptureScreenshots()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var controller = FindInScene<GameUIController>();
            var camera = FindInScene<Camera>();
            var inventory = FindInScene<InventoryComponent>();
            var progression = FindInScene<StubProgression>();
            var player = FindInScene<StubPlayerCharacter>();
            var localization = FindInScene<LocalizationProvider>();
            var settings = FindInScene<GameSettingsService>();
            var factionChoice = FindInScene<StubFactionChoice>();
            var canvas = controller.GetComponent<Canvas>();

            var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Screenshots"));
            Directory.CreateDirectory(outDir);

            // Edit-mode preview: Awake/OnEnable do not run, so initialise explicitly. Nothing is saved afterwards.
            PlaceCanvasInFrontOf(canvas, camera);
            _ = settings.Session; // loads the settings file (read only) before we force the preview language
            controller.Initialize();
            var loc = localization.Service;
            loc.SetLanguage(Languages.English);
            var previewNames = PreviewContentNames.AddMissing(loc);

            progression.DebugSet("race.elf", 3, 70);
            player.SetVitals(64f, 22f);
            inventory.ResetForNewGame();
            inventory.TryAdd("item.wood", 24);
            inventory.TryAdd("item.stone", 12);
            inventory.TryAdd("item.iron_ore", 7);
            inventory.TryAdd("item.potion_health", 1);
            inventory.TryAdd("item.potion_mana", 2);
            inventory.TryAdd("item.axe", 1);
            inventory.TryAdd("item.staff", 1);

            var shots = new List<string>();
            controller.ShowState(UIState.MainMenu);
            shots.Add(Shot(camera, canvas, outDir, "ui-main-menu-en"));

            controller.ShowState(UIState.RaceSelect);
            shots.Add(Shot(camera, canvas, outDir, "ui-race-select-en"));

            controller.ShowState(UIState.Hud);
            shots.Add(Shot(camera, canvas, outDir, "ui-hud-en"));

            controller.ShowState(UIState.Inventory);
            controller.PreviewSelectItem("item.potion_health");
            shots.Add(Shot(camera, canvas, outDir, "ui-inventory-en"));

            controller.ShowState(UIState.Vendor);
            controller.PreviewVendorBuy("item.staff"); // 110 gold > 60 gold: "Not enough gold", nothing changes
            shots.Add(Shot(camera, canvas, outDir, "ui-vendor-en"));
            foreach (var banner in controller.GetComponentsInChildren<MessageBanner>(true)) banner.Hide(); // later shots without the trade message

            loc.SetLanguage(Languages.Russian);
            controller.ShowState(UIState.MainMenu);
            controller.OpenSettings();
            shots.Add(Shot(camera, canvas, outDir, "ui-settings-ru"));

            loc.SetLanguage(Languages.Kazakh);
            controller.ShowState(UIState.MainMenu);
            shots.Add(Shot(camera, canvas, outDir, "ui-main-menu-kk"));

            controller.ShowState(UIState.RaceSelect);
            shots.Add(Shot(camera, canvas, outDir, "ui-race-select-kk"));

            controller.ShowState(UIState.Hud);
            controller.ShowState(UIState.Inventory);
            controller.PreviewSelectItem("item.axe");
            shots.Add(Shot(camera, canvas, outDir, "ui-inventory-kk"));

            factionChoice.ResetForTests();
            factionChoice.OfferChoice();
            controller.ShowState(UIState.Hud);
            controller.OpenFactionChoice();
            controller.PreviewSelectFaction("faction.iron_order");
            shots.Add(Shot(camera, canvas, outDir, "ui-faction-choice-kk"));

            loc.SetLanguage(Languages.Russian);
            controller.ShowState(UIState.MainMenu);
            shots.Add(Shot(camera, canvas, outDir, "ui-main-menu-ru"));

            controller.ShowState(UIState.RaceSelect);
            shots.Add(Shot(camera, canvas, outDir, "ui-race-select-ru"));

            controller.ShowState(UIState.Hud);
            controller.OpenFactionChoice();
            controller.PreviewSelectFaction("faction.wildborn");
            shots.Add(Shot(camera, canvas, outDir, "ui-faction-choice-ru"));
            factionChoice.ResetForTests();

            loc.SetLanguage(Languages.English);
            Debug.Log($"[UI build] SCREENSHOTS {shots.Count}: {string.Join(", ", shots)} gold={inventory.Gold} " +
                      $"previewNames={previewNames} canvasSize={((RectTransform)canvas.transform).rect.size}");
        }

        private static T FindInScene<T>() where T : Component
        {
            var found = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include);
            if (found.Length == 0) throw new InvalidOperationException($"No {typeof(T).Name} in the scene.");
            return found[0];
        }

        /// <summary>World-space canvas exactly filling the camera view at 1 m, so camera.Render() draws it.</summary>
        internal static void PlaceCanvasInFrontOf(Canvas canvas, Camera camera)
        {
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = (RectTransform)canvas.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(1920f, 1080f);
            const float distance = 1f;
            var height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            rect.localScale = Vector3.one * (height / 1080f);
            rect.SetPositionAndRotation(camera.transform.position + camera.transform.forward * distance, camera.transform.rotation);
        }

        internal static string Shot(Camera camera, Canvas canvas, string outDir, string name)
        {
            const int width = 1280;
            const int height = 720;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)canvas.transform);
            Canvas.ForceUpdateCanvases();

            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previousTarget = camera.targetTexture;
            camera.targetTexture = target;
            camera.aspect = (float)width / height;
            camera.Render();
            camera.targetTexture = previousTarget;

            var previousActive = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);

            var path = Path.Combine(outDir, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            return path;
        }
    }
}
