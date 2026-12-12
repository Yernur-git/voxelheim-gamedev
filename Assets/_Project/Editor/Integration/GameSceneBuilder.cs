using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using Voxelheim.Audio;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Items;
using Voxelheim.Persistence;
using Voxelheim.Player;
using Voxelheim.Progression;
using Voxelheim.Services;
using Voxelheim.Services.Ads;
using Voxelheim.UI;
using Voxelheim.World;
using Object = UnityEngine.Object;

namespace Voxelheim.Integration.EditorTools
{
    /// <summary>
    /// Lead tool (stage 3, phase B): builds the release scene <c>Assets/_Project/Scenes/Game.unity</c>.
    /// <list type="number">
    /// <item>Copies World's <c>Overworld_Village.unity</c> file as it is (map, props, lighting, NavMesh, spawn points keep
    /// their content; the source scene is never opened for writing).</item>
    /// <item>Removes the "Stubs (replace with real systems)" group and every other test/debug component (stub player,
    /// stub follow camera) together with its GameObject.</item>
    /// <item>Adds the real systems: UI &amp; Services (inventory, localization, settings, audio settings, save coordinator),
    /// ProgressionService, EncounterManager, an EventSystem and the prefab instances PlayerHero (at spawn.village_start),
    /// PlayerCamera (rig wired exactly like PlayerTest.unity), MobileControls and GameUI. Prefabs stay connected.</item>
    /// <item>Wires every InterfaceRef/field of PHASE_A_HANDOFF.md, verifies the wiring (logs every field, fails on a
    /// missing/wrong reference, a dangling reference, a missing script, a stub/debug component, or a second instance
    /// of something that must be single), saves, re-opens and verifies again.</item>
    /// <item>Build Settings: Game.unity (index 0), Ruins_Floor1..3.unity, then the previous entries.</item>
    /// </list>
    /// Menu: Voxelheim/Integration/Build Game Scene. Batch:
    /// <c>-executeMethod Voxelheim.Integration.EditorTools.GameSceneBuilder.BuildBatch</c> (exit code 1 on failure).
    /// Idempotent: every run starts again from a fresh copy of the World scene (Game.unity keeps its GUID).
    /// </summary>
    public static class GameSceneBuilder
    {
        public const string SourceScenePath = "Assets/_Project/World/Scenes/Overworld_Village.unity";
        public const string GameScenePath = "Assets/_Project/Scenes/Game.unity";
        public const string FloorScenePath = "Assets/_Project/Dungeons/Scenes/Ruins_Floor1.unity";
        public const string Floor2ScenePath = "Assets/_Project/Dungeons/Scenes/Ruins_Floor2.unity";
        public const string Floor3ScenePath = "Assets/_Project/Dungeons/Scenes/Ruins_Floor3.unity";

        /// <summary>Every dungeon floor scene, in order (all are in Build Settings after Game.unity).</summary>
        public static readonly string[] FloorScenePaths = { FloorScenePath, Floor2ScenePath, Floor3ScenePath };

        /// <summary>Art Direction v2 hero: a variant of Player/Prefabs/PlayerHero.prefab (same components, AD model + animations).</summary>
        public const string HeroPrefabPath = "Assets/_Project/ArtDirection/Prefabs/PlayerHero_AD.prefab";
        public const string CameraPrefabPath = "Assets/_Project/Player/Prefabs/PlayerCamera.prefab";
        public const string MobilePrefabPath = "Assets/_Project/Player/Prefabs/MobileControls.prefab";
        public const string GameUIPrefabPath = "Assets/_Project/UI/Prefabs/GameUI.prefab";

        public const string ItemCatalogPath = "Assets/_Project/Items/Data/ItemCatalog.asset";
        public const string DamageFormulaPath = "Assets/_Project/Progression/Data/DamageFormula.asset";
        public const string LevelTablePath = "Assets/_Project/Progression/Data/LevelTable.asset";
        public const string FactionModifiersPath = "Assets/_Project/Progression/Data/FactionModifiers.asset";

        /// <summary>Same order as ProgressionDataBuilder.GddRaces (human, elf, orc).</summary>
        public static readonly string[] RacePaths =
        {
            "Assets/_Project/Progression/Data/Races/race_human.asset",
            "Assets/_Project/Progression/Data/Races/race_elf.asset",
            "Assets/_Project/Progression/Data/Races/race_orc.asset",
        };

        public static readonly string[] EnemyDefinitionPaths =
        {
            "Assets/_Project/ArtDirection/Data/enemy_goblin_raider_AD.asset", // same id and stats, AD model and animations
            "Assets/_Project/Enemies/Data/enemy_skeleton_guard.asset",
            "Assets/_Project/Enemies/Data/enemy_goblin_shaman.asset",
            "Assets/_Project/Enemies/Data/enemy_goblin_warchief.asset",
            "Assets/_Project/Enemies/Data/enemy_ruins_guardian.asset",
        };

        public const string SystemsRootName = "Systems";
        public const string StubGroupName = "Stubs (replace with real systems)";
        public const string ServicesName = "UI & Services";
        public const string AudioName = "Audio";
        public const string AdsName = "Ads";
        public const string MusicLibraryPath = "Assets/_Project/Audio/Data/MusicLibrary.asset";
        public const string SoundCueLibraryPath = "Assets/_Project/Audio/Data/SoundCueLibrary.asset";
        public const string ProgressionName = "ProgressionService";
        public const string EncountersName = "EncounterManager";
        public const string EventSystemName = "EventSystem";

        private static readonly List<string> Log = new List<string>();

        /// <summary>Serialized references (outside the removed objects) that pointed at a removed stub; each must be re-wired.</summary>
        private static readonly List<(Object Owner, string Property, string Was)> RemovedRefs = new List<(Object, string, string)>();

        /// <summary>Type names that must never be in the release scene (besides every *.Testing namespace and Stub* class).</summary>
        public static readonly string[] ForbiddenTypeNames =
            { "PlayerTestDebugKeys", "StandaloneTestRig", "TrainingDummy", "TestEncounterSpawner" };

        /// <summary>True for test stubs and debug helpers (namespace *.Testing, class Stub*, or a listed debug type).</summary>
        public static bool IsTestOrDebugType(Type type)
        {
            if (type == null) return false;
            var ns = type.Namespace ?? string.Empty;
            return ns.EndsWith(".Testing", StringComparison.Ordinal) || ns.Contains(".Testing.") ||
                   type.Name.StartsWith("Stub", StringComparison.Ordinal) || ForbiddenTypeNames.Contains(type.Name);
        }

        // ------------------------------------------------------------------ entry points

        [MenuItem("Voxelheim/Integration/Build Game Scene (Game.unity)")]
        public static void BuildMenu() => Build();

        /// <summary>Batch entry: exits with code 1 when the scene cannot be built or does not pass its wiring check.</summary>
        public static void BuildBatch()
        {
            try
            {
                Build();
            }
            catch (Exception e)
            {
                Debug.LogError("GAME_SCENE BUILD_FAILED: " + e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            Log.Clear();
            RemovedRefs.Clear();
            try
            {
                var sourceHashBefore = Sha1(SourceScenePath);
                CopySourceScene();

                var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
                var systems = scene.GetRootGameObjects().FirstOrDefault(g => g.name == SystemsRootName)
                              ?? throw new InvalidOperationException($"'{SystemsRootName}' root not found in the copied scene.");

                RemoveTestContent(scene, systems);
                AddRealSystems(scene, systems.transform);
                var parts = Parts.Find(scene);
                Wire(parts);
                WireMenuCamp(parts, systems.transform); // Menu: the 3D camp behind the main menu (World/MenuCamp, MenuCamp.unity)
                foreach (var line in Voxelheim.ArtDirection.EditorTools.GameArtPass.Apply(scene, parts.Vitals.gameObject, parts.Orbit)) Add("ART " + line);
                WireDetailDensity(scene); // Low graphics tier hides the grass / flower detail chunks (GraphicsQuality.DetailDensity)

                // Camera rig exactly like PlayerContentBuilder.BuildScene (PlayerTest.unity): snap behind the hero.
                Physics.SyncTransforms();
                parts.Orbit.SnapBehindTarget();
                Add($"camera rig: PlayerCamera snapped behind the hero at {parts.Orbit.transform.position:F2}");

                var problems = Verify(scene, true);
                if (problems.Count > 0) throw new InvalidOperationException(Fail("before saving", problems));

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + GameScenePath);
                Add("saved " + GameScenePath);

                UpdateBuildSettings();
                AssetDatabase.SaveAssets();

                // What is on disk is what ships: re-open and check everything again, plus Build Settings.
                scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
                problems = Verify(scene, false);
                problems.AddRange(VerifyBuildSettings(scene));
                if (problems.Count > 0) throw new InvalidOperationException(Fail("after re-opening", problems));

                var sourceHashAfter = Sha1(SourceScenePath);
                if (sourceHashAfter != sourceHashBefore) throw new InvalidOperationException(SourceScenePath + " changed during the build.");
                Add($"source scene untouched (sha1 {sourceHashAfter})");
                Add("BUILD_OK " + GameScenePath);
            }
            finally
            {
                Debug.Log("GAME_SCENE report (" + Log.Count + " lines)\n" + string.Join("\n", Log.Select(l => "GAME_SCENE " + l)));
            }
        }

        private static string Fail(string when, List<string> problems)
        {
            foreach (var p in problems) Add("PROBLEM " + p);
            return $"Game.unity wiring check failed {when} ({problems.Count} problems):\n  " + string.Join("\n  ", problems);
        }

        private static void Add(string line) => Log.Add(line);

        // ------------------------------------------------------------------ 1. copy

        private static void CopySourceScene()
        {
            if (!File.Exists(SourceScenePath)) throw new FileNotFoundException(SourceScenePath);
            if (File.Exists(GameScenePath))
            {
                // Keep the GUID of Game.unity (Build Settings, references): overwrite the file, keep its .meta.
                File.Copy(SourceScenePath, GameScenePath, true);
                AssetDatabase.ImportAsset(GameScenePath, ImportAssetOptions.ForceUpdate);
                Add($"copied {SourceScenePath} over the existing {GameScenePath} (GUID kept)");
            }
            else
            {
                if (!AssetDatabase.CopyAsset(SourceScenePath, GameScenePath)) throw new InvalidOperationException("CopyAsset failed");
                Add($"copied {SourceScenePath} -> {GameScenePath}");
            }
        }

        // ------------------------------------------------------------------ 2. remove stubs and debug helpers

        private static void RemoveTestContent(Scene scene, GameObject systems)
        {
            var group = systems.transform.Find(StubGroupName);
            if (group == null) throw new InvalidOperationException($"'{SystemsRootName}/{StubGroupName}' not found.");
            var doomed = new List<GameObject> { group.gameObject };
            doomed.AddRange(All<MonoBehaviour>(scene).Where(b => b != null && IsTestOrDebugType(b.GetType())).Select(b => b.gameObject));
            RecordReferencesTo(scene, doomed);
            Add($"removed '{PathOf(group)}' with: {Describe(group.gameObject, true)}");
            Object.DestroyImmediate(group.gameObject);

            var leftovers = All<MonoBehaviour>(scene).Where(b => b != null && IsTestOrDebugType(b.GetType())).ToList();
            foreach (var behaviour in leftovers)
            {
                if (behaviour == null) continue; // destroyed together with an earlier one
                var go = behaviour.gameObject;
                var camera = go.GetComponent<Camera>();
                if (camera != null)
                {
                    Add($"replaced camera '{PathOf(go.transform)}' (fov {camera.fieldOfView}, near {camera.nearClipPlane}, far {camera.farClipPlane}, " +
                        $"clear {camera.clearFlags}, pos {go.transform.position:F2}) by the PlayerCamera rig of PlayerTest.unity");
                }

                Add($"removed '{PathOf(go.transform)}' ({behaviour.GetType().FullName}) with: {Describe(go, true)}");
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>Remembers every serialized reference from the rest of the scene into the objects about to be removed.</summary>
        private static void RecordReferencesTo(Scene scene, List<GameObject> doomed)
        {
            var removed = new HashSet<Object>();
            foreach (var go in doomed)
            {
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    removed.Add(t.gameObject);
                    foreach (var c in t.GetComponents<Component>()) if (c != null) removed.Add(c);
                }
            }

            foreach (var behaviour in All<MonoBehaviour>(scene))
            {
                if (behaviour == null || removed.Contains(behaviour)) continue;
                var it = new SerializedObject(behaviour).GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                    if (!removed.Contains(it.objectReferenceValue)) continue;
                    RemovedRefs.Add((behaviour, it.propertyPath, Name(it.objectReferenceValue)));
                    Add($"reference to removed stub: {Owner(behaviour)}.{it.propertyPath} = {Name(it.objectReferenceValue)} (must be re-wired)");
                }
            }
        }

        // ------------------------------------------------------------------ 3. real systems

        private static void AddRealSystems(Scene scene, Transform systems)
        {
            var catalog = Load<ItemCatalog>(ItemCatalogPath);

            // UI & Services, set up like UITestSceneBuilder (UI owner's canonical wiring), without its stubs.
            var services = NewChild(systems, ServicesName);
            var inventory = services.AddComponent<InventoryComponent>();
            Set(inventory, "catalog", catalog);
            services.AddComponent<LocalizationProvider>();
            var audioRoot = NewChild(services.transform, AudioName);
            var music = audioRoot.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            var sfxGo = NewChild(audioRoot.transform, "Sfx");
            var sfx = sfxGo.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            var audio = audioRoot.AddComponent<AudioSettingsService>();
            SetList(audio, "musicSources", music);
            SetList(audio, "sfxSources", sfx);
            services.AddComponent<GameSettingsService>();
            services.AddComponent<SaveCoordinatorBehaviour>();
            // Services (audio + rewarded ads): mood music/ambience, the sound cue player, the ad provider and its offers.
            var director = audioRoot.AddComponent<MusicDirector>();
            Set(director, "library", Load<MusicLibrary>(MusicLibraryPath));
            var cuePlayer = audioRoot.AddComponent<SoundCuePlayer>();
            Set(cuePlayer, "library", Load<SoundCueLibrary>(SoundCueLibraryPath));
            var ads = NewChild(services.transform, AdsName);
            ads.AddComponent<RewardedAdsBehaviour>();
            ads.AddComponent<RewardedOffersService>();
            Add($"added '{PathOf(audioRoot.transform)}': MusicDirector, SoundCuePlayer; '{PathOf(ads.transform)}': RewardedAdsBehaviour, RewardedOffersService");
            Add($"added '{PathOf(services.transform)}': InventoryComponent, LocalizationProvider, GameSettingsService, SaveCoordinatorBehaviour; " +
                $"'{PathOf(audioRoot.transform)}': AudioSettingsService + music/sfx AudioSources");

            var progression = NewChild(systems, ProgressionName).AddComponent<ProgressionService>();
            SetList(progression, "races", RacePaths.Select(Load<RaceDefinition>).Cast<Object>().ToArray());
            Set(progression, "levelTable", Load<LevelTable>(LevelTablePath));
            Set(progression, "factionModifiers", Load<FactionModifierTable>(FactionModifiersPath));
            Add($"added '{PathOf(progression.transform)}' (ProgressionService)");

            var encounters = NewChild(systems, EncountersName).AddComponent<EncounterManager>();
            SetList(encounters, "enemyTypes", EnemyDefinitionPaths.Select(Load<EnemyDefinition>).Cast<Object>().ToArray());
            Add($"added '{PathOf(encounters.transform)}' (EncounterManager, enemy types: {string.Join(", ", EnemyDefinitionPaths.Select(Path.GetFileNameWithoutExtension))})");

            // EventSystem like PlayerTest.unity (the module's Reset assigns the package's default UI actions asset).
            var events = new GameObject(EventSystemName);
            SceneManager.MoveGameObjectToScene(events, scene);
            events.AddComponent<EventSystem>();
            var module = events.AddComponent<InputSystemUIInputModule>();
            Add($"added '{EventSystemName}' (EventSystem + InputSystemUIInputModule, actions: {(module.actionsAsset != null ? module.actionsAsset.name : "none")})");

            var start = All<SpawnPoint>(scene).FirstOrDefault(s => s.Id == WorldIds.SpawnVillageStart)
                        ?? throw new InvalidOperationException(WorldIds.SpawnVillageStart + " not found");
            var hero = Instantiate(scene, HeroPrefabPath, "PlayerHero");
            hero.transform.SetPositionAndRotation(start.transform.position, start.transform.rotation);
            Add($"added prefab instance PlayerHero at {WorldIds.SpawnVillageStart} {start.transform.position:F2} yaw {start.transform.eulerAngles.y:F1}");
            Instantiate(scene, CameraPrefabPath, "PlayerCamera");
            Instantiate(scene, MobilePrefabPath, "MobileControls");
            Instantiate(scene, GameUIPrefabPath, "GameUI");
            Add("added prefab instances PlayerCamera, MobileControls, GameUI (connected, not unpacked)");
        }

        private static GameObject Instantiate(Scene scene, string path, string name)
        {
            var prefab = Load<GameObject>(path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            if (go == null) throw new InvalidOperationException("Could not instantiate " + path);
            go.name = name;
            return go;
        }

        private static GameObject NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        // ------------------------------------------------------------------ 4. wiring

        /// <summary>Every scene object the wiring needs, found by type (each must exist exactly once).</summary>
        public sealed class Parts
        {
            public readonly List<string> Problems = new List<string>();
            public Object Catalog, Formula;
            public InventoryComponent Inventory;
            public LocalizationProvider Localization;
            public GameSettingsService Settings;
            public AudioSettingsService Audio;
            public SaveCoordinatorBehaviour Save;
            public ProgressionService Progression;
            public EncounterManager Encounters;
            public WorldProgress World;
            public InteractionFocus Focus;
            public FloorTravel Travel;
            public PlayerVitals Vitals;
            public PotionUser Potions;
            public CombatSlots Slots;
            public ThirdPersonCamera Orbit;
            public TouchLookArea LookArea;
            public MobileControlLabels Labels;
            public InteractButtonVisibility InteractButton;
            public GameUIController Ui;
            public DeathCoordinatorBehaviour Death;
            public NpcInteractable Blacksmith, Elder;
            public List<NpcInteractable> Npcs = new List<NpcInteractable>();
            public WorldMap Map;
            public MusicDirector Music;
            public SoundCuePlayer Cues;
            public RewardedAdsBehaviour Ads;
            public RewardedOffersService Offers;

            public static Parts Find(Scene scene)
            {
                var p = new Parts
                {
                    Catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath),
                    Formula = AssetDatabase.LoadAssetAtPath<DamageFormulaAsset>(DamageFormulaPath),
                };
                p.Inventory = p.One<InventoryComponent>(scene);
                p.Localization = p.One<LocalizationProvider>(scene);
                p.Settings = p.One<GameSettingsService>(scene);
                p.Audio = p.One<AudioSettingsService>(scene);
                p.Save = p.One<SaveCoordinatorBehaviour>(scene);
                p.Progression = p.One<ProgressionService>(scene);
                p.Encounters = p.One<EncounterManager>(scene);
                p.World = p.One<WorldProgress>(scene);
                p.Focus = p.One<InteractionFocus>(scene);
                p.Travel = p.One<FloorTravel>(scene);
                p.Vitals = p.One<PlayerVitals>(scene);
                p.Potions = p.One<PotionUser>(scene);
                p.Slots = p.One<CombatSlots>(scene);
                p.Orbit = p.One<ThirdPersonCamera>(scene);
                p.LookArea = p.One<TouchLookArea>(scene);
                p.Labels = p.One<MobileControlLabels>(scene);
                p.InteractButton = p.One<InteractButtonVisibility>(scene);
                p.Ui = p.One<GameUIController>(scene);
                p.Death = p.One<DeathCoordinatorBehaviour>(scene);
                p.Map = p.One<WorldMap>(scene);
                p.Music = p.One<MusicDirector>(scene);
                p.Cues = p.One<SoundCuePlayer>(scene);
                p.Ads = p.One<RewardedAdsBehaviour>(scene);
                p.Offers = p.One<RewardedOffersService>(scene);
                var npcs = All<NpcInteractable>(scene).ToList();
                p.Npcs = npcs;
                foreach (var id in new[] { WorldIds.Captain, WorldIds.Ranger, WorldIds.Scout })
                {
                    if (npcs.Count(n => n.NpcId == id) != 1) p.Problems.Add($"exactly one {id} NpcInteractable expected");
                }

                p.Blacksmith = npcs.SingleOrDefault(n => n.NpcId == WorldIds.Blacksmith);
                p.Elder = npcs.SingleOrDefault(n => n.NpcId == WorldIds.Elder);
                if (p.Blacksmith == null) p.Problems.Add("exactly one blacksmith NpcInteractable expected");
                if (p.Elder == null) p.Problems.Add("exactly one elder NpcInteractable expected");
                if (p.Catalog == null) p.Problems.Add("missing " + ItemCatalogPath);
                if (p.Formula == null) p.Problems.Add("missing " + DamageFormulaPath);
                if (p.Problems.Count > 0) throw new InvalidOperationException(string.Join("; ", p.Problems));
                return p;
            }

            private T One<T>(Scene scene) where T : Component
            {
                var found = All<T>(scene).ToList();
                if (found.Count == 1) return found[0];
                Problems.Add($"{typeof(T).Name}: expected exactly 1, found {found.Count}");
                return found.FirstOrDefault();
            }

        }

        /// <summary>One expected serialized reference: component.propertyPath must be <see cref="Expected"/>.</summary>
        public readonly struct Expectation
        {
            public readonly Object Owner;
            public readonly string Property;
            public readonly Object Expected;

            public Expectation(Object owner, string property, Object expected)
            {
                Owner = owner;
                Property = property;
                Expected = expected;
            }
        }

        /// <summary>The wiring table of PHASE_A_HANDOFF.md section 1 (plus the camera rig of PlayerTest.unity).</summary>
        public static List<Expectation> Expectations(Parts p, Scene scene)
        {
            var hero = p.Vitals.gameObject;
            var list = new List<Expectation>
            {
                // Player & Combat (PlayerHero)
                new Expectation(p.Vitals, "statsProvider.target", p.Progression),
                new Expectation(p.Vitals, "damageFormula.target", p.Formula),
                new Expectation(hero.GetComponent<MeleeAttacker>(), "inventory.target", p.Inventory),
                new Expectation(hero.GetComponent<MeleeAttacker>(), "damageFormula.target", p.Formula),
                new Expectation(hero.GetComponent<SpellCaster>(), "damageFormula.target", p.Formula),
                new Expectation(p.Potions, "inventory.target", p.Inventory),
                new Expectation(p.Slots, "inventory.target", p.Inventory),
                new Expectation(p.Slots, "melee", hero.GetComponent<MeleeAttacker>()),
                new Expectation(p.Slots, "caster", hero.GetComponent<SpellCaster>()),
                new Expectation(hero.GetComponent<HeroAppearance>(), "statsProvider.target", p.Progression),
                new Expectation(hero.GetComponent<WeaponAttachment>(), "inventory.target", p.Inventory),
                new Expectation(hero.GetComponent<PlayerMotor>(), "cameraTransform", p.Orbit.transform),
                new Expectation(hero.GetComponent<PlayerController>(), "cameraRig", p.Orbit),
                // camera rig (as PlayerTest.unity)
                new Expectation(p.Orbit, "target", hero.transform),
                new Expectation(p.Orbit, "touchLookArea", p.LookArea),
                // mobile controls
                new Expectation(p.Labels, "languageSource.target", p.Localization),
                new Expectation(p.InteractButton, "focus.target", p.Focus),
                // UI & Services
                new Expectation(p.Ui, "inventory.target", p.Inventory),
                new Expectation(p.Ui, "player.target", p.Vitals),
                new Expectation(p.Ui, "progression.target", p.Progression),
                new Expectation(p.Ui, "world.target", p.World),
                new Expectation(p.Ui, "consumableUser.target", p.Potions),
                new Expectation(p.Ui, "combatSlots.target", p.Slots),
                new Expectation(p.Ui, "factionChoice.target", p.World),
                new Expectation(p.Ui, "saveCoordinator", p.Save),
                new Expectation(p.Ui, "localization", p.Localization),
                new Expectation(p.Ui, "settings", p.Settings),
                new Expectation(p.Ui, "itemCatalog", p.Catalog),
                new Expectation(p.Death, "player.target", p.Vitals),
                new Expectation(p.Death, "inventory.target", p.Inventory),
                new Expectation(p.Death, "world.target", p.World),
                new Expectation(p.Death, "saveCoordinator", p.Save),
                new Expectation(p.Death, "itemCatalog", p.Catalog),
                new Expectation(p.Death, "ui", p.Ui),
                new Expectation(p.Save, "player.target", p.Vitals),
                new Expectation(p.Save, "world.target", p.World),
                new Expectation(p.Settings, "localization", p.Localization),
                new Expectation(p.Settings, "audioSettings", p.Audio),
                new Expectation(p.Inventory, "catalog", p.Catalog),
                // Services: audio and rewarded ads
                new Expectation(p.Music, "library", AssetDatabase.LoadAssetAtPath<Object>(MusicLibraryPath)),
                new Expectation(p.Music, "audioSettings", p.Audio),
                new Expectation(p.Music, "player.target", p.Vitals),
                new Expectation(p.Music, "world.target", p.World),
                new Expectation(p.Cues, "library", AssetDatabase.LoadAssetAtPath<Object>(SoundCueLibraryPath)),
                new Expectation(p.Cues, "audioSettings", p.Audio),
                new Expectation(p.Cues, "director", p.Music),
                new Expectation(p.Offers, "ads.target", p.Ads),
                new Expectation(p.Offers, "player.target", p.Vitals),
                new Expectation(p.Offers, "inventory.target", p.Inventory),
                new Expectation(p.Offers, "saveCoordinator", p.Save),
                // World & Quests
                new Expectation(p.World, "inventory.target", p.Inventory),
                new Expectation(p.World, "progression.target", p.Progression),
                new Expectation(p.World, "encounters.target", p.Encounters),
                new Expectation(p.World, "player.target", p.Vitals),
                new Expectation(p.World, "languageSource.target", p.Localization),
                new Expectation(p.World, "floorTravel", p.Travel),
                new Expectation(p.Focus, "world", p.World),
                new Expectation(p.Travel, "world", p.World),
                new Expectation(p.Blacksmith, "vendorScreen.target", p.Ui),
                new Expectation(p.Elder, "vendorScreen.target", null),
                new Expectation(p.Ui, "worldMap.target", p.Map),
                new Expectation(p.Map, "world", p.World),
                new Expectation(p.Map, "travel", p.Travel),
                // Enemy & Progression
                new Expectation(p.Progression, "factionState.target", p.World),
                new Expectation(p.Progression, "levelTable", AssetDatabase.LoadAssetAtPath<Object>(LevelTablePath)),
                new Expectation(p.Progression, "factionModifiers", AssetDatabase.LoadAssetAtPath<Object>(FactionModifiersPath)),
                new Expectation(p.Encounters, "progression.target", p.Progression),
                new Expectation(p.Encounters, "player.target", p.Vitals),
                new Expectation(p.Encounters, "damageFormula.target", p.Formula),
            };

            foreach (var zone in All<EnemySpawnZone>(scene))
            {
                list.Add(new Expectation(zone, "encounters.target", p.Encounters));
                list.Add(new Expectation(zone, "world", p.World));
            }

            foreach (var interactable in All<Interactable>(scene)) list.Add(new Expectation(interactable, "world", p.World));
            foreach (var npc in p.Npcs) list.Add(new Expectation(npc, "dialogueScreen.target", p.Ui));
            return list;
        }

        private static void Wire(Parts p)
        {
            var hero = p.Vitals.gameObject;
            Set(p.Vitals, "statsProvider.target", p.Progression);
            Set(p.Vitals, "damageFormula.target", p.Formula);
            Set(hero.GetComponent<MeleeAttacker>(), "inventory.target", p.Inventory);
            Set(hero.GetComponent<MeleeAttacker>(), "damageFormula.target", p.Formula);
            Set(hero.GetComponent<SpellCaster>(), "damageFormula.target", p.Formula);
            Set(p.Potions, "inventory.target", p.Inventory);
            Set(p.Slots, "inventory.target", p.Inventory);
            Set(hero.GetComponent<HeroAppearance>(), "statsProvider.target", p.Progression);
            Set(hero.GetComponent<WeaponAttachment>(), "inventory.target", p.Inventory);
            Set(hero.GetComponent<PlayerMotor>(), "cameraTransform", p.Orbit.transform);
            Set(hero.GetComponent<PlayerController>(), "cameraRig", p.Orbit);

            Set(p.Orbit, "target", hero.transform);
            Set(p.Orbit, "touchLookArea", p.LookArea);

            Set(p.Labels, "languageSource.target", p.Localization);
            Set(p.InteractButton, "focus.target", p.Focus);

            Set(p.Ui, "inventory.target", p.Inventory);
            Set(p.Ui, "player.target", p.Vitals);
            Set(p.Ui, "progression.target", p.Progression);
            Set(p.Ui, "world.target", p.World);
            Set(p.Ui, "consumableUser.target", p.Potions);
            Set(p.Ui, "combatSlots.target", p.Slots);
            Set(p.Ui, "factionChoice.target", p.World);
            Set(p.Ui, "saveCoordinator", p.Save);
            Set(p.Ui, "localization", p.Localization);
            Set(p.Ui, "settings", p.Settings);
            Set(p.Death, "player.target", p.Vitals);
            Set(p.Death, "inventory.target", p.Inventory);
            Set(p.Death, "world.target", p.World);
            Set(p.Death, "saveCoordinator", p.Save);
            Set(p.Death, "itemCatalog", p.Catalog);
            Set(p.Death, "ui", p.Ui);
            Set(p.Ui, "itemCatalog", p.Catalog);

            Set(p.Save, "player.target", p.Vitals);
            Set(p.Save, "world.target", p.World);
            // Each participant exactly once; the coordinator sorts them by SaveLoadPhase.
            SetInterfaceList(p.Save, "participants", p.Progression, p.Encounters, p.Inventory, p.World, p.Vitals, p.Slots);
            Set(p.Settings, "localization", p.Localization);
            Set(p.Settings, "audioSettings", p.Audio);
            Set(p.Music, "audioSettings", p.Audio);
            Set(p.Music, "player.target", p.Vitals);
            Set(p.Music, "world.target", p.World);
            Set(p.Cues, "audioSettings", p.Audio);
            Set(p.Cues, "director", p.Music);
            Set(p.Offers, "ads.target", p.Ads);
            Set(p.Offers, "player.target", p.Vitals);
            Set(p.Offers, "inventory.target", p.Inventory);
            Set(p.Offers, "saveCoordinator", p.Save);

            Set(p.World, "inventory.target", p.Inventory);
            Set(p.World, "progression.target", p.Progression);
            Set(p.World, "encounters.target", p.Encounters);
            Set(p.World, "player.target", p.Vitals);
            Set(p.World, "languageSource.target", p.Localization);
            Set(p.Blacksmith, "vendorScreen.target", p.Ui);
            foreach (var npc in p.Npcs) Set(npc, "dialogueScreen.target", p.Ui);
            Set(p.Ui, "worldMap.target", p.Map);
            foreach (var zone in All<EnemySpawnZone>(p.World.gameObject.scene)) Set(zone, "encounters.target", p.Encounters);
            // World's interactables, NPC idles and the focus read the player too (they pointed at the stub capsule).
            foreach (var b in All<MonoBehaviour>(p.World.gameObject.scene).Where(b => b is Interactable || b is NpcIdle || b is InteractionFocus))
                Set(b, "player.target", p.Vitals);

            Set(p.Progression, "factionState.target", p.World);
            Set(p.Encounters, "progression.target", p.Progression);
            Set(p.Encounters, "player.target", p.Vitals);
            Set(p.Encounters, "damageFormula.target", p.Formula);
        }

        /// <summary>
        /// Menu (World/MenuCamp): MenuCampLoader loads MenuCamp.unity additively while the main menu / race select is shown
        /// and lends it the game camera (the camera rig and player input are off meanwhile). Built by MenuCampBuilder.
        /// </summary>
        private static void WireMenuCamp(Parts p, Transform systems)
        {
            var loader = new GameObject("MenuCampLoader").AddComponent<Voxelheim.World.MenuCamp.MenuCampLoader>();
            loader.transform.SetParent(systems, false);
            var ui = new SerializedObject(p.Ui);
            GameObject Screen(string field) => (ui.FindProperty(field)?.objectReferenceValue as Component)?.gameObject
                                               ?? throw new InvalidOperationException("GameUIController." + field + " not wired");
            var camera = All<Camera>(systems.gameObject.scene).Single();
            loader.Configure(Screen("mainMenu"), Screen("raceSelect"), Screen("settingsScreen"), Screen("hud"), camera,
                new Behaviour[] { p.Vitals.GetComponent<PlayerController>(), p.Orbit });
            EditorUtility.SetDirty(loader);
            Add($"MENU camp loader: camera {Name(camera)}, screens mainMenu/raceSelect/settingsScreen/hud, off while shown: PlayerController, {Name(p.Orbit)}");
        }

        private static void Set(Object target, string property, Object value)
        {
            if (target == null) throw new ArgumentNullException(nameof(target), "wiring target for " + property);
            var so = new SerializedObject(target);
            var p = so.FindProperty(property) ?? throw new InvalidOperationException($"{target.GetType().Name}.{property} not found");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            Add($"SET {Owner(target)}.{property} = {Name(value)}");
        }

        private static void SetList(Object target, string property, params Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property) ?? throw new InvalidOperationException($"{target.GetType().Name}.{property} not found");
            p.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++)
            {
                if (values[i] == null) throw new InvalidOperationException($"{target.GetType().Name}.{property}[{i}] is null");
                p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            Add($"SET {Owner(target)}.{property} = [{string.Join(", ", values.Select(Name))}]");
        }

        private static void SetInterfaceList(Object target, string property, params Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property) ?? throw new InvalidOperationException($"{target.GetType().Name}.{property} not found");
            p.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).FindPropertyRelative("target").objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            Add($"SET {Owner(target)}.{property} = [{string.Join(", ", values.Select(v => v.GetType().Name))}]");
        }

        // ------------------------------------------------------------------ 5. verification

        /// <summary>
        /// Checks the scene: every expected reference, each save participant once, single instances, no stub/debug type,
        /// no missing script, no dangling reference, hero at spawn.village_start. Returns the problems (empty = OK).
        /// </summary>
        public static List<string> Verify(Scene scene, bool logChecks)
        {
            var problems = new List<string>();
            Parts parts;
            try
            {
                parts = Parts.Find(scene);
            }
            catch (Exception e)
            {
                problems.Add(e.Message);
                return problems;
            }

            foreach (var e in Expectations(parts, scene))
            {
                if (e.Owner == null)
                {
                    problems.Add($"owner of '{e.Property}' is missing");
                    continue;
                }

                var p = new SerializedObject(e.Owner).FindProperty(e.Property);
                if (p == null)
                {
                    problems.Add($"{Owner(e.Owner)}.{e.Property}: property not found");
                    continue;
                }

                var actual = p.objectReferenceValue;
                var ok = actual == e.Expected;
                if (logChecks) Add($"CHECK {(ok ? "ok  " : "FAIL")} {Owner(e.Owner)}.{e.Property} = {Name(actual)}");
                if (!ok) problems.Add($"{Owner(e.Owner)}.{e.Property} is {Name(actual)}, expected {Name(e.Expected)}");
            }

            // InterfaceRef fields that may stay empty (fallback to WorldProgress.player) must not point anywhere else.
            foreach (var behaviour in All<MonoBehaviour>(scene).Where(b => b is Interactable || b is InteractionFocus || b is NpcIdle))
            {
                var target = new SerializedObject(behaviour).FindProperty("player.target")?.objectReferenceValue;
                if (target != null && target != parts.Vitals) problems.Add($"{Owner(behaviour)}.player.target is {Name(target)}");
            }

            CheckParticipants(scene, parts, problems, logChecks);
            CheckSingles(scene, problems, logChecks);
            CheckNoTestContent(scene, problems);
            foreach (var (owner, property, was) in RemovedRefs)
            {
                if (owner == null) continue;
                var value = new SerializedObject(owner).FindProperty(property)?.objectReferenceValue;
                if (value == null) problems.Add($"{Owner(owner)}.{property} pointed at removed {was} and was not re-wired");
                else if (logChecks) Add($"CHECK ok   re-wired {Owner(owner)}.{property} (was {was}) = {Name(value)}");
            }

            var start = All<SpawnPoint>(scene).FirstOrDefault(s => s.Id == WorldIds.SpawnVillageStart);
            if (start == null || Vector3.Distance(start.transform.position, parts.Vitals.transform.position) > 0.01f)
                problems.Add("PlayerHero is not at " + WorldIds.SpawnVillageStart);
            if (logChecks) Add($"CHECK done: {problems.Count} problems");
            return problems;
        }

        private static void CheckParticipants(Scene scene, Parts parts, List<string> problems, bool logChecks)
        {
            var list = new SerializedObject(parts.Save).FindProperty("participants");
            var listed = new List<Object>();
            for (var i = 0; i < list.arraySize; i++) listed.Add(list.GetArrayElementAtIndex(i).FindPropertyRelative("target").objectReferenceValue);

            var expected = new Object[] { parts.Progression, parts.Encounters, parts.Inventory, parts.World, parts.Vitals, parts.Slots };
            foreach (var e in expected)
            {
                var count = listed.Count(o => o == e);
                if (count != 1) problems.Add($"save participant {Name(e)} listed {count} times (expected exactly once)");
            }

            if (listed.Count != expected.Length) problems.Add($"save participants: {listed.Count} entries, expected {expected.Length}");
            foreach (var participant in All<MonoBehaviour>(scene).Where(b => b is ISaveParticipant))
            {
                if (!listed.Contains(participant)) problems.Add($"ISaveParticipant {Owner(participant)} is not registered with the save coordinator");
            }

            if (logChecks)
            {
                Add("CHECK save participants: " + string.Join(", ", listed.Select(o => o is ISaveParticipant sp ? $"{o.GetType().Name}({sp.Phase})" : Name(o))));
            }
        }

        /// <summary>Things that must exist exactly once in the release scene.</summary>
        public static readonly (string Name, Func<Component, bool> Match)[] Singles =
        {
            ("ILanguageSource", c => c is ILanguageSource),
            ("IPlayerCharacter", c => c is IPlayerCharacter),
            ("DeathCoordinatorBehaviour", c => c is DeathCoordinatorBehaviour),
            ("SaveCoordinatorBehaviour", c => c is SaveCoordinatorBehaviour),
            ("Camera", c => c is Camera),
            ("AudioListener", c => c is AudioListener),
            ("EventSystem", c => c is EventSystem),
            ("IInteractionFocus", c => c is IInteractionFocus),
            ("IInventory", c => c is IInventory),
            ("IProgression", c => c is IProgression),
            ("IEnemyEncounters", c => c is IEnemyEncounters),
            ("IWorldProgress", c => c is IWorldProgress),
            ("IFactionChoice", c => c is IFactionChoice),
            ("IVendorScreen", c => c is IVendorScreen),
            ("IConsumableUser", c => c is IConsumableUser),
            ("GameUIController", c => c is GameUIController),
            ("MusicDirector", c => c is MusicDirector),
            ("SoundCuePlayer", c => c is SoundCuePlayer),
            ("IRewardedAds", c => c is IRewardedAds),
            ("IRewardedOffers", c => c is IRewardedOffers),
        };

        private static void CheckSingles(Scene scene, List<string> problems, bool logChecks)
        {
            var all = All<Component>(scene).Where(c => c != null).ToList();
            foreach (var (name, match) in Singles)
            {
                var found = all.Where(match).ToList();
                if (logChecks) Add($"CHECK single {name}: {found.Count} ({string.Join(", ", found.Select(Owner))})");
                if (found.Count != 1) problems.Add($"{name}: {found.Count} in the scene, expected exactly 1 ({string.Join(", ", found.Select(Owner))})");
            }
        }

        private static void CheckNoTestContent(Scene scene, List<string> problems)
        {
            foreach (var go in AllGameObjects(scene))
            {
                var missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                if (missing > 0) problems.Add($"{PathOf(go.transform)} has {missing} missing script(s)");
                foreach (var b in go.GetComponents<MonoBehaviour>())
                {
                    if (b != null && IsTestOrDebugType(b.GetType())) problems.Add($"test/debug component {b.GetType().FullName} on {PathOf(go.transform)}");
                }
            }
        }

        // ------------------------------------------------------------------ 6. build settings

        private static void UpdateBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(GameScenePath, true) };
            scenes.AddRange(FloorScenePaths.Select(f => new EditorBuildSettingsScene(f, true)));
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (s.path != GameScenePath && !FloorScenePaths.Contains(s.path)) scenes.Add(s);
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            Add("Build Settings: " + string.Join(", ", scenes.Select((s, i) => $"[{i}] {s.path}{(s.enabled ? "" : " (disabled)")}")));
        }

        /// <summary>Game.unity first; every floor of FloorTravel in the list (enabled) under the name FloorTravel loads in a player.</summary>
        public static List<string> VerifyBuildSettings(Scene scene)
        {
            var problems = new List<string>();
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || scenes[0].path != GameScenePath || !scenes[0].enabled)
                problems.Add("Build Settings: Game.unity must be the enabled scene at index 0");

            foreach (var travel in All<FloorTravel>(scene))
            {
                var floors = new SerializedObject(travel).FindProperty("floors");
                for (var i = 0; i < floors.arraySize; i++)
                {
                    var f = floors.GetArrayElementAtIndex(i);
                    var path = f.FindPropertyRelative("scenePath").stringValue;
                    var sceneName = f.FindPropertyRelative("sceneName").stringValue;
                    if (!scenes.Any(s => s.enabled && s.path == path)) problems.Add($"Build Settings: floor scene {path} missing or disabled");
                    if (Path.GetFileNameWithoutExtension(path) != sceneName)
                        problems.Add($"FloorTravel: sceneName '{sceneName}' does not match {path} (players load floors by name)");
                    Add($"CHECK floor {f.FindPropertyRelative("floorId").stringValue}: name '{sceneName}', path {path}, in Build Settings");
                }
            }

            return problems;
        }

        // ------------------------------------------------------------------ helpers

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new InvalidOperationException($"Missing asset {path} ({typeof(T).Name})");
            return asset;
        }

        public static IEnumerable<GameObject> AllGameObjects(Scene scene) =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject);

        public static IEnumerable<T> All<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));

        private static string Describe(GameObject go, bool deep)
        {
            var parts = new List<string>();
            foreach (var t in deep ? go.GetComponentsInChildren<Transform>(true) : new[] { go.transform })
            {
                var types = t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name);
                parts.Add($"{t.name}[{string.Join(",", types)}]");
            }

            return string.Join(" ", parts);
        }

        public static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

        private static string Owner(Object o) => o is Component c && c != null ? $"{PathOf(c.transform)}:{c.GetType().Name}" : Name(o);

        private static string Name(Object o)
        {
            if (o == null) return "null";
            if (o is Component c) return $"{PathOf(c.transform)} ({c.GetType().Name})";
            return $"{o.name} ({o.GetType().Name})";
        }

        private static string Sha1(string path)
        {
            using (var sha = SHA1.Create())
            {
                var hash = sha.ComputeHash(File.ReadAllBytes(path));
                var sb = new StringBuilder();
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static void WireDetailDensity(UnityEngine.SceneManagement.Scene scene)
        {
            var environment = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Environment");
            if (environment == null) throw new System.InvalidOperationException("GameSceneBuilder: no Environment root for DetailDensityFollower.");
            var follower = environment.GetComponent<Voxelheim.World.DetailDensityFollower>();
            if (follower == null) follower = environment.AddComponent<Voxelheim.World.DetailDensityFollower>();
            var count = follower.Collect(scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)));
            if (count == 0) throw new System.InvalidOperationException("GameSceneBuilder: no grass / flower detail renderers found under Environment.");
            EditorUtility.SetDirty(follower);
            Add("detail density follower: " + count + " grass / flower renderers");
        }
    }
}
