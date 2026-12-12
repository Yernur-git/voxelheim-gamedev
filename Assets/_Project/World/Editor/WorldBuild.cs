using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Voxelheim.Dungeons;
using Voxelheim.Quests;
using Voxelheim.World.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.World.EditorTools
{
    /// <summary>
    /// Reproducible build of World &amp; Quests content:
    /// shared palette materials → FBX import settings + material remap → quest assets → Ruins_Floor1 scene →
    /// Overworld_Village scene (both with baked NavMeshSurface) → screenshots.
    /// Batch: -executeMethod Voxelheim.World.EditorTools.WorldBuild.BuildAll
    /// </summary>
    public static class WorldBuild
    {
        public const string WorldRoot = "Assets/_Project/World";
        public const string DungeonsRoot = "Assets/_Project/Dungeons";
        public const string QuestsRoot = "Assets/_Project/Quests";
        public const string WorldModels = WorldRoot + "/Art/Models";
        public const string DungeonModels = DungeonsRoot + "/Art/Models";
        public const string MaterialsFolder = WorldRoot + "/Art/Materials";
        public const string QuestData = QuestsRoot + "/Data";
        public const string OverworldScene = WorldRoot + "/Scenes/Overworld_Village.unity";
        public const string FloorScene = DungeonsRoot + "/Scenes/Ruins_Floor1.unity";
        public const string Floor2Scene = DungeonsRoot + "/Scenes/Ruins_Floor2.unity";
        public const string Floor3Scene = DungeonsRoot + "/Scenes/Ruins_Floor3.unity";
        public static readonly Vector3 FloorOffset = new Vector3(200f, 0f, 0f);

        private static readonly Dictionary<string, Material> Palette = new Dictionary<string, Material>();

        public static void Report(string message) => Debug.Log("WORLD_REPORT " + message);

        [MenuItem("Voxelheim/World/Build All (materials, models, quests, scenes, screenshots)")]
        public static void BuildAll()
        {
            BuildMaterials();
            ConfigureModels();
            BuildQuests();
            BuildRuinsFloor1();
            BuildRuinsFloor2();
            BuildRuinsFloor3();
            BuildOverworld();
            AssetDatabase.SaveAssets();
            WorldScreenshots.CaptureAll();
            Report("BUILD_ALL_DONE");
        }

        // ------------------------------------------------------------------ materials
        public static void BuildMaterials()
        {
            EnsureFolder(MaterialsFolder);
            var kit = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Tools", "Blender", "voxel_kit.py");
            var text = File.ReadAllText(kit);
            var block = text.Substring(text.IndexOf("PALETTE = {", StringComparison.Ordinal));
            block = block.Substring(0, block.IndexOf('}') + 1);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? throw new Exception("URP Lit shader not found");
            Palette.Clear();
            foreach (Match m in Regex.Matches(block, "\"(\\w+)\":\\s*\"([0-9A-Fa-f]{6})\""))
            {
                var name = m.Groups[1].Value;
                ColorUtility.TryParseHtmlString("#" + m.Groups[2].Value, out var c);
                var path = $"{MaterialsFolder}/VX_{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(shader) { name = "VX_" + name };
                    AssetDatabase.CreateAsset(mat, path);
                }

                mat.shader = shader;
                mat.SetColor("_BaseColor", c);
                mat.SetFloat("_Smoothness", name == "water" ? 0.75f : name.StartsWith("iron") || name == "gold" ? 0.45f : 0.08f);
                mat.SetFloat("_Metallic", name.StartsWith("iron") || name == "gold" ? 0.35f : 0f);
                var emissive = name == "torch_fire" || name.StartsWith("magic_");
                if (emissive)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * (name == "torch_fire" ? 2.5f : 1.2f));
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }

                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                Palette[name] = mat;
            }

            AssetDatabase.SaveAssets();
            Report($"MATERIALS count={Palette.Count} folder={MaterialsFolder} shader={shader.name}");
        }

        private static Material Mat(string paletteName)
        {
            if (Palette.Count == 0) BuildMaterials();
            return Palette[paletteName];
        }

        // ------------------------------------------------------------------ models
        public static void ConfigureModels()
        {
            if (Palette.Count == 0) BuildMaterials();
            var guids = AssetDatabase.FindAssets("t:Model", new[] { WorldModels, DungeonModels });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                WorldModelPostprocessor.Apply(importer, path);
                foreach (var pair in Palette)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "VX_" + pair.Key), pair.Value);
                importer.SaveAndReimport();

                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var filters = root.GetComponentsInChildren<MeshFilter>(true);
                var tris = filters.Sum(f => f.sharedMesh != null ? f.sharedMesh.triangles.Length / 3 : 0);
                var verts = filters.Sum(f => f.sharedMesh != null ? f.sharedMesh.vertexCount : 0);
                var b = LocalBounds(root);
                var mats = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
                var shared = mats.Count(m => AssetDatabase.GetAssetPath(m).StartsWith(MaterialsFolder, StringComparison.Ordinal));
                Report($"MODEL {Path.GetFileName(path)} meshes={filters.Length} verts={verts} tris={tris} size={b.size.ToString("F2")} " +
                       $"center={b.center.ToString("F2")} rootRot={root.transform.localEulerAngles} rootScale={root.transform.localScale} " +
                       $"materials={mats.Count} sharedPalette={shared}");
            }
        }

        // ------------------------------------------------------------------ quests
        public static void BuildQuests()
        {
            EnsureFolder(QuestData);
            const string q = WorldIds.MainQuest;
            var main = LoadOrCreate<QuestDefinition>($"{QuestData}/{q}.asset");
            main.SetContentForTooling(q + ".name", new[]
            {
                new QuestStepDefinition("talk_elder", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Elder, 1, q + ".obj.talk_elder")),
                new QuestStepDefinition("village_threat",
                    new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.Wood, 3, q + ".obj.gather_wood"),
                    new QuestObjectiveDefinition(ObjectiveType.Defeat, WorldIds.GoblinRaider, 3, q + ".obj.defeat_goblins")),
                new QuestStepDefinition("return_elder", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Elder, 1, q + ".obj.return_elder")),
                new QuestStepDefinition("choose_faction", new QuestObjectiveDefinition(ObjectiveType.ChooseFaction, null, 1, q + ".obj.choose_faction")),
            }, 100, 50, null); // WorldState starts the chosen faction's quest next

            Ser.Set(main, ("id", q));

            const string r = WorldIds.RuinsQuest;
            var ruins = LoadOrCreate<QuestDefinition>($"{QuestData}/{r}.asset");
            ruins.SetContentForTooling(r + ".name", new[]
            {
                new QuestStepDefinition("talk_scout", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Scout, 1, r + ".obj.talk_scout")),
                new QuestStepDefinition("clear_ruins_1", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, WorldIds.Floor1, 1, r + ".obj.clear_ruins_1")),
                new QuestStepDefinition("clear_ruins_2", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, WorldIds.Floor2, 1, r + ".obj.clear_ruins_2")),
                new QuestStepDefinition("clear_ruins_3", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, WorldIds.Floor3, 1, r + ".obj.clear_ruins_3")),
            }, 300, 150, null);
            Ser.Set(ruins, ("id", r));

            const string io = WorldIds.IronQuest;
            var iron = LoadOrCreate<QuestDefinition>($"{QuestData}/{io}.asset");
            iron.SetContentForTooling(io + ".name", new[]
            {
                new QuestStepDefinition("talk_captain", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Captain, 1, io + ".obj.talk_captain")),
                new QuestStepDefinition("forge_materials",
                    new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.IronOre, 3, io + ".obj.gather_iron"),
                    new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.Stone, 2, io + ".obj.gather_stone")),
                new QuestStepDefinition("return_captain", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Captain, 1, io + ".obj.return_captain")),
            }, 120, 60, WorldIds.RuinsQuest);
            iron.SetRewardItemsForTooling(new[] { new QuestItemReward(WorldIds.KnightSword, 1) });
            Ser.Set(iron, ("id", io));

            const string wh = WorldIds.WildQuest;
            var wild = LoadOrCreate<QuestDefinition>($"{QuestData}/{wh}.asset");
            wild.SetContentForTooling(wh + ".name", new[]
            {
                new QuestStepDefinition("talk_ranger", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Ranger, 1, wh + ".obj.talk_ranger")),
                new QuestStepDefinition("hunt",
                    new QuestObjectiveDefinition(ObjectiveType.Defeat, WorldIds.GoblinRaider, 3, wh + ".obj.defeat_raiders"),
                    new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.Wood, 2, wh + ".obj.gather_wood")),
                new QuestStepDefinition("return_ranger", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Ranger, 1, wh + ".obj.return_ranger")),
            }, 120, 60, WorldIds.RuinsQuest);
            wild.SetRewardItemsForTooling(new[] { new QuestItemReward(WorldIds.HunterAxe, 1) });
            Ser.Set(wild, ("id", wh));
            EditorUtility.SetDirty(main);
            EditorUtility.SetDirty(ruins);
            EditorUtility.SetDirty(iron);
            EditorUtility.SetDirty(wild);
            AssetDatabase.SaveAssets();
            Report($"QUESTS {main.Id} steps={main.Steps.Count} xp={main.RewardXp} gold={main.RewardGold} next={main.NextQuestId} valid={main.HasValidId}; " +
                   $"{ruins.Id} steps={ruins.Steps.Count} valid={ruins.HasValidId}; {iron.Id} items={iron.RewardItems.Count}; {wild.Id} items={wild.RewardItems.Count}");
        }

        // ------------------------------------------------------------------ dungeon floors
        /// <summary>One dungeon floor: the same plan (entry room, corridor, gated hall, stairs room) with its own enemies, decor and light.</summary>
        private sealed class FloorSpec
        {
            public string FloorId;
            public string NextFloorId;
            public string SceneName;
            public string ScenePath;
            public string DefaultEnemy;
            public string BossSlot;
            public Color Ambient;
            public Color TorchColor;
            public Color Background;
            public (string slot, string enemyType, Vector3 pos)[] Slots;
            public Action<Transform> Decorate;
        }

        private static FloorSpec Floor1Spec() => new FloorSpec
        {
            FloorId = WorldIds.Floor1, NextFloorId = WorldIds.Floor2, SceneName = "Ruins_Floor1", ScenePath = FloorScene,
            DefaultEnemy = WorldIds.SkeletonGuard, Ambient = new Color(0.46f, 0.48f, 0.6f), TorchColor = new Color(1f, 0.62f, 0.28f),
            Background = new Color(0.1f, 0.1f, 0.14f),
            Slots = new[]
            {
                ("raider_1", WorldIds.GoblinRaider, new Vector3(-3f, 0f, 23.5f)),
                ("raider_2", WorldIds.GoblinRaider, new Vector3(3f, 0f, 23.5f)),
                ("guard_1", WorldIds.SkeletonGuard, new Vector3(-3f, 0f, 30f)),
                ("guard_2", WorldIds.SkeletonGuard, new Vector3(3f, 0f, 30f)),
            },
            Decorate = geo =>
            {
                // Flooded halls: shallow water sheets (no collider, walkable) and old bones.
                Water(geo, new Vector3(-3.5f, 0.02f, 8.5f), new Vector2(4f, 5f));
                Water(geo, new Vector3(2.5f, 0.02f, 27f), new Vector2(6f, 7f));
                Water(geo, new Vector3(-3f, 0.02f, 42f), new Vector2(5f, 4f));
                PlaceIfExists(DungeonModels + "/world_dngbones.fbx", geo, new Vector3(4.2f, 0f, 9.5f), 30f);
                PlaceIfExists(DungeonModels + "/world_dngbones.fbx", geo, new Vector3(-4.3f, 0f, 33f), 200f);
            },
        };

        private static FloorSpec Floor2Spec() => new FloorSpec
        {
            FloorId = WorldIds.Floor2, NextFloorId = WorldIds.Floor3, SceneName = "Ruins_Floor2", ScenePath = Floor2Scene,
            DefaultEnemy = WorldIds.SkeletonGuard, BossSlot = "warchief", Ambient = new Color(0.5f, 0.42f, 0.4f),
            TorchColor = new Color(1f, 0.5f, 0.22f), Background = new Color(0.13f, 0.09f, 0.08f),
            Slots = new[]
            {
                // Two groups and the boss by the gate (warchief detect 7 m: he waits until the hero comes to him).
                // Skeletons hold the corridor, shamans cast from the hall behind them.
                ("guard_1", WorldIds.SkeletonGuard, new Vector3(-1f, 0f, 17f)),
                ("guard_2", WorldIds.SkeletonGuard, new Vector3(1f, 0f, 17f)),
                ("shaman_1", WorldIds.GoblinShaman, new Vector3(-4.5f, 0f, 22f)),
                ("shaman_2", WorldIds.GoblinShaman, new Vector3(4.5f, 0f, 22f)),
                ("warchief", WorldIds.GoblinWarchief, new Vector3(0f, 0f, 33f)),
            },
            Decorate = geo =>
            {
                // The warchief's den: loot crates, a camp fire and bones.
                var fire = PlaceIfExists(WorldModels + "/world_campfire.fbx", geo, new Vector3(0f, 0f, 9f), 0f);
                if (fire != null) PointLight(fire.transform, new Vector3(0f, 0.6f, 0f), new Color(1f, 0.55f, 0.25f), 7f, 2.5f);
                PlaceIfExists(WorldModels + "/world_crates.fbx", geo, new Vector3(-4.3f, 0f, 10.2f), 90f);
                PlaceIfExists(WorldModels + "/world_crates.fbx", geo, new Vector3(4.3f, 0f, 44.5f), -90f);
                PlaceIfExists(DungeonModels + "/world_dngbones.fbx", geo, new Vector3(-4.4f, 0f, 26.5f), 120f);
                PlaceIfExists(DungeonModels + "/world_dngbones.fbx", geo, new Vector3(4.4f, 0f, 21.5f), 300f);
            },
        };

        private static FloorSpec Floor3Spec() => new FloorSpec
        {
            FloorId = WorldIds.Floor3, NextFloorId = null, SceneName = "Ruins_Floor3", ScenePath = Floor3Scene,
            DefaultEnemy = WorldIds.SkeletonGuard, BossSlot = "guardian", Ambient = new Color(0.42f, 0.4f, 0.58f),
            TorchColor = new Color(0.72f, 0.55f, 1f), Background = new Color(0.08f, 0.07f, 0.13f),
            Slots = new[]
            {
                ("shaman_1", WorldIds.GoblinShaman, new Vector3(-3.5f, 0f, 22.5f)),
                ("shaman_2", WorldIds.GoblinShaman, new Vector3(3.5f, 0f, 22.5f)),
                ("guardian", WorldIds.RuinsGuardian, new Vector3(0f, 0f, 32.5f)),
            },
            Decorate = geo =>
            {
                // The guardian's vault: arcane braziers and the old throne behind the gate (by the way back up).
                foreach (var x in new[] { -4.6f, 4.6f })
                {
                    var b = PlaceIfExists(DungeonModels + "/world_dngbrazier.fbx", geo, new Vector3(x, 0f, 26f), 0f);
                    if (b != null)
                    {
                        AddBox(b.transform, new Vector3(0f, 0.62f, 0f), new Vector3(0.75f, 1.25f, 0.75f));
                        PointLight(b.transform, new Vector3(0f, 1.6f, 0f), new Color(0.7f, 0.5f, 1f), 8f, 2.2f);
                    }
                }

                var throne = PlaceIfExists(DungeonModels + "/world_dngthrone.fbx", geo, new Vector3(-3.4f, 0f, 44.6f), 90f);
                if (throne != null)
                {
                    AddBox(throne.transform, new Vector3(0f, 0.125f, 0f), new Vector3(2.5f, 0.25f, 2.5f));
                    AddBox(throne.transform, new Vector3(0f, 1.7f, -0.2f), new Vector3(2f, 2.9f, 1.6f));
                }

                PlaceIfExists(DungeonModels + "/world_dngbones.fbx", geo, new Vector3(4.3f, 0f, 40f), 60f);
                PlaceIfExists(DungeonModels + "/world_dngbones.fbx", geo, new Vector3(-4f, 0f, 9f), 160f);
            },
        };

        public static void BuildRuinsFloor1() => BuildRuinsFloor(Floor1Spec());
        public static void BuildRuinsFloor2() => BuildRuinsFloor(Floor2Spec());
        public static void BuildRuinsFloor3() => BuildRuinsFloor(Floor3Spec());

        private static void BuildRuinsFloor(FloorSpec spec)
        {
            EnsureFolder(DungeonsRoot + "/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = spec.Ambient;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;

            var root = new GameObject(spec.SceneName);

            root.transform.position = FloorOffset;
            var floor = root.AddComponent<DungeonFloor>();
            var geo = Child("Geometry", root.transform, Vector3.zero);
            var colliders = Child("FloorColliders", geo, Vector3.zero);

            void Tile(float x, float z) => Place(DungeonModels + "/world_dngfloor.fbx", geo, new Vector3(x, -0.25f, z), 0f);
            foreach (var x in new[] { -4f, 0f, 4f })
            {
                foreach (var z in new[] { 6f, 10f }) Tile(x, z);
                if (x != 0f) Tile(x, 2f);
                foreach (var z in new[] { 22f, 26f, 30f, 34f, 38f, 42f }) Tile(x, z);
                if (x != 0f) Tile(x, 46f);
            }

            Tile(0f, 14f);
            Tile(0f, 18f);
            var exitStairs = Place(DungeonModels + "/world_dngstairs.fbx", geo, new Vector3(0f, -0.25f, 2f), 180f, "ExitStairs");
            var nextStairs = Place(DungeonModels + "/world_dngstairs.fbx", geo, new Vector3(0f, -0.25f, 46f), 0f, "NextFloorStairs");

            AddBox(colliders, new Vector3(0f, -0.25f, 6f), new Vector3(12f, 0.5f, 12f));
            AddBox(colliders, new Vector3(0f, -0.25f, 16f), new Vector3(4f, 0.5f, 8f));
            AddBox(colliders, new Vector3(0f, -0.25f, 28f), new Vector3(12f, 0.5f, 16f));
            AddBox(colliders, new Vector3(0f, -0.25f, 42f), new Vector3(12f, 0.5f, 12f));

            void Wall(float x, float z, float yaw) => BoxFromMesh(Place(DungeonModels + "/world_dngwall.fbx", geo, new Vector3(x, 0f, z), yaw));
            foreach (var x in new[] { -4f, 0f, 4f }) Wall(x, -0.25f, 0f);
            foreach (var z in new[] { 2f, 6f, 10f, 22f, 26f, 30f, 34f, 38f, 42f, 46f })
            {
                Wall(-6.25f, z, 90f);
                Wall(6.25f, z, 90f);
            }

            foreach (var x in new[] { -4f, 4f })
            {
                Wall(x, 12.25f, 0f);
                Wall(x, 19.75f, 0f);
            }

            foreach (var z in new[] { 14f, 18f })
            {
                Wall(-2.25f, z, 90f);
                Wall(2.25f, z, 90f);
            }

            Wall(-4.5f, 36.25f, 0f);
            Wall(4.5f, 36.25f, 0f);
            foreach (var x in new[] { -4f, 0f, 4f }) Wall(x, 48.25f, 0f);

            foreach (var z in new[] { -0.25f, 12.25f, 19.75f, 36.25f, 48.25f })
            {
                BoxFromMesh(Place(DungeonModels + "/world_dngpillar.fbx", geo, new Vector3(-6.25f, 0f, z), 0f));
                BoxFromMesh(Place(DungeonModels + "/world_dngpillar.fbx", geo, new Vector3(6.25f, 0f, z), 0f));
            }

            BoxFromMesh(Place(DungeonModels + "/world_dngpillar.fbx", geo, new Vector3(-3.5f, 0f, 24f), 0f));
            BoxFromMesh(Place(DungeonModels + "/world_dngpillar.fbx", geo, new Vector3(3.5f, 0f, 24f), 0f));

            var frame = Place(DungeonModels + "/world_dnggateframe.fbx", geo, new Vector3(0f, 0f, 36.25f), 0f, "GateFrame");
            AddBox(frame.transform, new Vector3(-2.125f, 2.25f, 0f), new Vector3(0.75f, 4.5f, 0.75f));
            AddBox(frame.transform, new Vector3(2.125f, 2.25f, 0f), new Vector3(0.75f, 4.5f, 0.75f));

            var gate = Place(DungeonModels + "/world_dnggate.fbx", root.transform, new Vector3(0f, 0f, 36.25f), 0f, "Gate");
            var gateBox = gate.AddComponent<BoxCollider>();
            var gb = LocalBounds(gate);
            gateBox.center = gb.center;
            gateBox.size = new Vector3(gb.size.x, gb.size.y, 0.5f);
            var obstacle = gate.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = gateBox.center;
            obstacle.size = gateBox.size;
            obstacle.carving = true;
            gate.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            void Torch(float x, float z, float yaw, bool light)
            {
                var t = Place(DungeonModels + "/world_dngtorch.fbx", geo, new Vector3(x, 1.9f, z), yaw);
                if (!light) return;
                var l = new GameObject("TorchLight").AddComponent<Light>();
                l.transform.SetParent(t.transform, false);
                l.transform.localPosition = new Vector3(0f, 1.2f, 0.8f);
                l.type = LightType.Point;
                l.range = 10f;
                l.intensity = 3f;
                l.color = spec.TorchColor;
                l.shadows = LightShadows.None;
            }

            Torch(-5.95f, 6f, 90f, true);
            Torch(5.95f, 6f, -90f, false);
            Torch(-5.95f, 24f, 90f, true);
            Torch(5.95f, 24f, -90f, false);
            Torch(-5.95f, 32f, 90f, false);
            Torch(5.95f, 32f, -90f, true);
            Torch(-5.95f, 42f, 90f, true);
            Torch(5.95f, 42f, -90f, false);
            spec.Decorate?.Invoke(geo);

            var points = Child("Points", root.transform, Vector3.zero);
            var entry = Child("Entry", points, new Vector3(0f, 0.05f, 6.5f));
            var exit = Child("Exit", points, new Vector3(0f, 0f, 2f));
            var next = Child("NextFloor", points, new Vector3(0f, 0f, 46f));
            var slots = spec.Slots.Select(s => (s.slot, Child("Slot_" + s.slot, points, s.pos, 180f), s.enemyType)).ToList();

            Ser.Set(floor,
                ("floorId", spec.FloorId), ("nextFloorId", spec.NextFloorId ?? string.Empty), ("enemyTypeId", spec.DefaultEnemy),
                ("bossSlot", spec.BossSlot ?? string.Empty),
                ("requiredEnemies", (Action<SerializedProperty>)(p =>
                {
                    p.arraySize = slots.Count;
                    for (var i = 0; i < slots.Count; i++)
                    {
                        var e = p.GetArrayElementAtIndex(i);
                        e.FindPropertyRelative("slot").stringValue = slots[i].Item1;
                        e.FindPropertyRelative("point").objectReferenceValue = slots[i].Item2;
                        e.FindPropertyRelative("enemyTypeId").stringValue = slots[i].Item3;
                    }
                })),
                ("gate", gate.transform), ("gateOpenOffset", new Vector3(0f, -3.55f, 0f)), ("gateObstacle", obstacle),
                ("entryPoint", entry), ("exitPoint", exit), ("nextFloorPoint", next));

            SetStatic(geo.gameObject);
            var surface = root.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            BakeNavMesh(surface, $"{DungeonsRoot}/Scenes/{spec.SceneName}_NavMesh.asset", spec.SceneName,
                new[] { (entry.position, "entry") }.Concat(slots.Select(s => (s.Item2.position, s.Item1))).Append((next.position, "next_floor")).ToArray());

            // Standalone rig: inactive content that only wakes up when this scene is played alone.
            var rigGo = new GameObject("StandaloneTestRig");
            var content = new GameObject("Content");
            content.transform.SetParent(rigGo.transform, false);
            var stubs = new GameObject("StubEnemyEncounters");
            stubs.transform.SetParent(content.transform, false);
            var enc = stubs.AddComponent<StubEnemyEncounters>();
            var player = CreateStubPlayer(content.transform, entry.position, Quaternion.identity);
            var cam = CreateFollowCamera(content.transform, player.transform, 0f, spec.Background);
            Ser.Set(player, ("cameraTransform", cam.transform));
            Ser.Set(enc, ("player.target", player));
            CreateSun(content.transform, 0.9f, new Color(0.8f, 0.85f, 1f));
            var rig = rigGo.AddComponent<StandaloneTestRig>();
            Ser.Set(rig, ("content", content), ("floor", floor), ("encounters.target", enc), ("player.target", player));
            content.SetActive(false);
            WorldIntegrationWiring.WireFloor(scene); // stage 2: label font

            EditorSceneManager.SaveScene(scene, spec.ScenePath);
            Report($"SCENE {spec.ScenePath} roots={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} {SceneStats(scene)} " +
                   $"slots={string.Join(",", slots.Select(s => s.Item1))} offset={FloorOffset}");
        }

        private static GameObject PlaceIfExists(string modelPath, Transform parent, Vector3 localPos, float yaw)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) != null) return Place(modelPath, parent, localPos, yaw);
            Report("MISSING optional model " + modelPath);
            return null;
        }

        /// <summary>A shallow water sheet (palette water, no collider: walkable).</summary>
        private static void Water(Transform parent, Vector3 localPos, Vector2 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Water";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Mat("water");
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void PointLight(Transform parent, Vector3 localPos, Color colour, float range, float intensity)
        {
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.localPosition = localPos;
            l.type = LightType.Point;
            l.range = range;
            l.intensity = intensity;
            l.color = colour;
            l.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------ overworld
        private static readonly Vector2[] PathMain = { new Vector2(30, -1), new Vector2(30, 20), new Vector2(30, 36), new Vector2(29, 44), new Vector2(30, 53) };
        private static readonly Vector2[] PathWest = { new Vector2(30, 30), new Vector2(22, 33), new Vector2(12, 42) };

        public static void BuildOverworld()
        {
            EnsureFolder(WorldRoot + "/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.58f, 0.6f, 0.66f);
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.66f, 0.82f, 0.95f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 150f;
            var sky = new Color(0.55f, 0.76f, 0.95f);

            // ---- systems (stay active while the player is in a dungeon floor)
            var systems = new GameObject("Systems").transform;
            CreateSun(systems, 1.25f, new Color(1f, 0.96f, 0.88f), true);
            var stubRoot = Child("Stubs (replace with real systems)", systems, Vector3.zero);
            var inventory = new GameObject("StubInventory").AddComponent<StubInventory>();
            inventory.transform.SetParent(stubRoot, false);
            var progression = new GameObject("StubProgression").AddComponent<StubProgression>();
            progression.transform.SetParent(stubRoot, false);
            var encounters = new GameObject("StubEnemyEncounters").AddComponent<StubEnemyEncounters>();
            encounters.transform.SetParent(stubRoot, false);

            var worldGo = new GameObject("WorldProgress");
            worldGo.transform.SetParent(systems, false);
            var world = worldGo.AddComponent<WorldProgress>();
            var travel = worldGo.AddComponent<FloorTravel>();

            // ---- environment (disabled while inside a floor)
            var env = new GameObject("Environment").transform;
            var terrainGo = Place(WorldModels + "/world_terrain.fbx", env, Vector3.zero, 0f, "Terrain");
            PrefabUtility.UnpackPrefabInstance(terrainGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var colliderChild = terrainGo.transform.Find("Terrain_Collider");
            var colliderMesh = colliderChild.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(colliderChild.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(colliderChild.GetComponent<MeshFilter>());
            var ground = colliderChild.gameObject.AddComponent<MeshCollider>();
            ground.sharedMesh = colliderMesh;
            Physics.SyncTransforms();

            float Y(float x, float z)
            {
                return ground.Raycast(new Ray(new Vector3(x, 60f, z), Vector3.down), out var hit, 120f) ? hit.point.y : 2f;
            }

            Vector3 G(float x, float z) => new Vector3(x, Y(x, z), z);

            var bounds = Child("Bounds", env, Vector3.zero);
            AddBox(bounds, new Vector3(30f, 5f, -0.5f), new Vector3(62f, 12f, 1f));
            AddBox(bounds, new Vector3(30f, 5f, 60.5f), new Vector3(62f, 12f, 1f));
            AddBox(bounds, new Vector3(-0.5f, 5f, 30f), new Vector3(1f, 12f, 62f));
            AddBox(bounds, new Vector3(60.5f, 5f, 30f), new Vector3(1f, 12f, 62f));

            var village = Child("Village", env, Vector3.zero);
            BoxFromMesh(Place(WorldModels + "/world_house_a.fbx", village, G(23.5f, 13.5f), 90f));
            BoxFromMesh(Place(WorldModels + "/world_house_c.fbx", village, G(22.5f, 23f), 90f));
            BoxFromMesh(Place(WorldModels + "/world_house_b.fbx", village, G(37f, 14f), -90f));
            BoxFromMesh(Place(WorldModels + "/world_well.fbx", village, G(30f, 24f), 0f));
            var stall = Place(WorldModels + "/world_marketstall.fbx", village, G(36.5f, 27f), -90f);
            BoxFromMesh(stall, 0.9f);
            for (var z = 9f; z <= 29f; z += 2f) BoxFromMesh(Place(WorldModels + "/world_fence.fbx", village, G(18.5f, z), 90f));
            for (var z = 9f; z <= 21f; z += 2f) BoxFromMesh(Place(WorldModels + "/world_fence.fbx", village, G(41.5f, z), 90f));
            foreach (var x in new[] { 20f, 22f, 24f, 26f, 34f, 36f, 38f, 40f }) BoxFromMesh(Place(WorldModels + "/world_fence.fbx", village, G(x, 8f), 0f));

            var ruins = Child("Ruins", env, Vector3.zero);
            var arch = Place(WorldModels + "/world_ruinsarch.fbx", ruins, G(30f, 55.5f), 180f);
            AddBox(arch.transform, new Vector3(-2.25f, 2.5f, -0.375f), new Vector3(1.5f, 5f, 1.5f));
            AddBox(arch.transform, new Vector3(2.25f, 2.5f, -0.375f), new Vector3(1.5f, 5f, 1.5f));
            var barricade = Place(WorldModels + "/world_ruinsbarricade.fbx", ruins, arch.transform.position + new Vector3(0f, 0f, -0.9f), 180f);
            AddBox(barricade.transform, new Vector3(0f, 1.9f, 0f), new Vector3(3f, 3.8f, 0.5f));

            // ---- nature (deterministic scatter outside paths, buildings and gameplay spots)
            var nature = Child("Nature", env, Vector3.zero);
            var keepOut = new List<(Vector2 p, float r)>
            {
                (new Vector2(48, 15), 7.5f), (new Vector2(30, 24), 5f), (new Vector2(30, 6), 3f),
                (new Vector2(20f, 38.8f), 2.5f), (new Vector2(14f, 36.2f), 2.5f), (new Vector2(15.5f, 42.9f), 2.5f),
                (new Vector2(44f, 36f), 2.5f), (new Vector2(47.5f, 39f), 2.5f), (new Vector2(50.5f, 43.5f), 2.5f), (new Vector2(45f, 46.5f), 2.5f),
                (new Vector2(8, 46), 2.2f), (new Vector2(11, 50), 2.2f), (new Vector2(6, 52), 2.2f), (new Vector2(12, 45.5f), 2.2f),
                (new Vector2(12.5f, 31f), 5f),                                                            // Wildborn camp
                (new Vector2(55f, 56f), 4.5f),                                                            // east quarry
            };

            bool Free(Vector2 p, float margin)
            {
                if (p.x < 1.5f || p.x > 58.5f || p.y < 1.5f || p.y > 58.5f) return false;
                if (p.x > 17f && p.x < 43f && p.y > 6f && p.y < 37f) return false;   // village
                if (p.x > 21f && p.x < 39f && p.y > 47f) return false;               // ruins plateau
                if (PathDistance(p) < 2.2f + margin) return false;
                foreach (var k in keepOut)
                {
                    if ((k.p - p).magnitude < k.r + margin) return false;
                }

                return true;
            }

            var rng = new System.Random(20261208);
            var placedTrees = new List<Vector2>();

            void Scatter(string model, int count, Rect area, float spacing, bool collider, float trunk)
            {
                var tries = 0;
                var made = 0;
                while (made < count && tries++ < count * 60)
                {
                    var p = new Vector2(area.xMin + (float)rng.NextDouble() * area.width, area.yMin + (float)rng.NextDouble() * area.height);
                    if (!Free(p, 0.3f) || placedTrees.Any(t => (t - p).magnitude < spacing)) continue;
                    var go = Place(model, nature, G(p.x, p.y), (float)rng.NextDouble() * 360f);
                    if (collider)
                    {
                        if (trunk > 0f) AddBox(go.transform, new Vector3(0f, 1f, 0f), new Vector3(trunk, 2f, trunk));
                        else BoxFromMesh(go, 0.85f);
                    }

                    placedTrees.Add(p);
                    made++;
                }
            }

            Scatter(WorldModels + "/world_treeoak.fbx", 9, new Rect(1f, 27f, 15f, 32f), 3.2f, true, 0.5f);
            Scatter(WorldModels + "/world_treepine.fbx", 10, new Rect(1f, 30f, 13f, 29f), 3.0f, true, 0.5f);
            Scatter(WorldModels + "/world_treepine.fbx", 5, new Rect(44f, 44f, 15f, 15f), 3.2f, true, 0.5f);
            Scatter(WorldModels + "/world_treeoak.fbx", 6, new Rect(1f, 1f, 15f, 25f), 3.5f, true, 0.5f);
            Scatter(WorldModels + "/world_treeoak.fbx", 4, new Rect(44f, 22f, 15f, 20f), 3.5f, true, 0.5f);
            Scatter(WorldModels + "/world_bush.fbx", 16, new Rect(1f, 1f, 58f, 58f), 2f, false, 0f);
            Scatter(WorldModels + "/world_rocksmall.fbx", 7, new Rect(1f, 1f, 58f, 58f), 2f, true, 0f);
            Scatter(WorldModels + "/world_rocklarge.fbx", 4, new Rect(1f, 36f, 58f, 23f), 3f, true, 0f);

            // ---- interactables and spawn zones (children of Environment, so they sleep inside floors)
            var interactables = Child("Interactables", env, Vector3.zero);
            var elder = CreateNpc(interactables, "NPC_Elder", WorldModels + "/world_npcelder.fbx", G(27.4f, 27.2f), 140f, WorldIds.Elder, "Elder", true);
            var smith = CreateNpc(interactables, "NPC_Blacksmith", WorldModels + "/world_npcblacksmith.fbx", G(37.1f, 27f), -90f, WorldIds.Blacksmith, "Blacksmith", false);
            var captain = CreateNpc(interactables, "NPC_Captain", WorldModels + "/world_npccaptain.fbx", G(39.6f, 32.2f), -125f, WorldIds.Captain, "Captain Aldric", false);
            var ranger = CreateNpc(interactables, "NPC_Ranger", WorldModels + "/world_npcranger.fbx", G(14.2f, 31.2f), 75f, WorldIds.Ranger, "Sylva", false);
            var scout = CreateNpc(interactables, "NPC_Scout", WorldModels + "/world_npcscout.fbx", G(33.4f, 50.6f), -140f, WorldIds.Scout, "Scout Tamsin", false);

            // Faction camps and the scout's post (decor with simple colliders; static).
            var camps = Child("Camps", env, Vector3.zero);
            void Prop(string model, Vector2 p, float yaw, Vector3 boxCenter, Vector3 boxSize, Color? light = null)
            {
                var go = PlaceIfExists(WorldModels + model, camps, G(p.x, p.y), yaw);
                if (go == null) return;
                if (boxSize != Vector3.zero) AddBox(go.transform, boxCenter, boxSize);
                if (light.HasValue) PointLight(go.transform, new Vector3(0f, 0.6f, 0f), light.Value, 6f, 1.6f);
            }

            var fireLight = new Color(1f, 0.6f, 0.3f);
            Prop("/world_tent.fbx", new Vector2(41.2f, 34.6f), 200f, new Vector3(0f, 0.75f, 0f), new Vector3(3f, 1.5f, 2.6f));
            Prop("/world_banner_iron.fbx", new Vector2(37.6f, 33.6f), 180f, new Vector3(0f, 1.5f, 0f), new Vector3(0.5f, 3f, 0.5f));
            Prop("/world_crates.fbx", new Vector2(40.6f, 30.2f), -90f, new Vector3(0f, 0.62f, 0f), new Vector3(2.1f, 1.25f, 0.75f));
            Prop("/world_tent.fbx", new Vector2(10.4f, 29.4f), 60f, new Vector3(0f, 0.75f, 0f), new Vector3(3f, 1.5f, 2.6f));
            Prop("/world_banner_wild.fbx", new Vector2(15.8f, 28.8f), 90f, new Vector3(0f, 1.5f, 0f), new Vector3(0.5f, 3f, 0.5f));
            Prop("/world_campfire.fbx", new Vector2(12.4f, 33.6f), 0f, Vector3.zero, Vector3.zero, fireLight);
            Prop("/world_campfire.fbx", new Vector2(35.2f, 49.2f), 0f, Vector3.zero, Vector3.zero, fireLight);
            Prop("/world_crates.fbx", new Vector2(25.8f, 50.4f), 90f, new Vector3(0f, 0.62f, 0f), new Vector3(2.1f, 1.25f, 0.75f));

            var nodes = new List<ResourceNode>
            {
                CreateNode(interactables, "Node_Wood_1", G(20f, 38.8f), 30f, WorldIds.Wood, "wood", "/world_reswoodtree.fbx", "/world_reswoodstump.fbx"),
                CreateNode(interactables, "Node_Wood_2", G(14f, 36.2f), 200f, WorldIds.Wood, "wood", "/world_reswoodtree.fbx", "/world_reswoodstump.fbx"),
                CreateNode(interactables, "Node_Wood_3", G(15.5f, 42.9f), 110f, WorldIds.Wood, "wood", "/world_reswoodtree.fbx", "/world_reswoodstump.fbx"),
                CreateNode(interactables, "Node_Stone_1", G(44f, 36f), 20f, WorldIds.Stone, "stone", "/world_resstone.fbx", "/world_resrubble.fbx"),
                CreateNode(interactables, "Node_Stone_2", G(47.5f, 39f), 140f, WorldIds.Stone, "stone", "/world_resstone.fbx", "/world_resrubble.fbx"),
                CreateNode(interactables, "Node_Iron_1", G(50.5f, 43.5f), 70f, WorldIds.IronOre, "iron", "/world_resironore.fbx", "/world_resrubble.fbx"),
                CreateNode(interactables, "Node_Iron_2", G(45f, 46.5f), 250f, WorldIds.IronOre, "iron", "/world_resironore.fbx", "/world_resrubble.fbx"),
            };

            var entranceGo = new GameObject("RuinsEntrance");
            entranceGo.transform.SetParent(interactables, false);
            entranceGo.transform.position = G(30f, 53.6f);
            var entrance = entranceGo.AddComponent<DungeonEntrance>();

            var zones = Child("SpawnZones", env, Vector3.zero);
            var zoneGo = new GameObject("Zone " + WorldIds.SpawnForestEdge);
            zoneGo.transform.SetParent(zones, false);
            zoneGo.transform.position = G(9f, 48f);
            var zonePoints = new[] { new Vector2(8, 46), new Vector2(11, 50), new Vector2(6, 52), new Vector2(12, 45.5f) }
                .Select((p, i) => Child("Point_" + (i + 1), zoneGo.transform, Vector3.zero, 140f + i * 25f, G(p.x, p.y))).ToArray();
            var zone = zoneGo.AddComponent<EnemySpawnZone>();
            Ser.Set(zone, ("spawnId", WorldIds.SpawnForestEdge), ("enemyTypeId", WorldIds.GoblinRaider), ("activeCap", 3),
                ("respawnDelay", 12f), ("points", zonePoints), ("encounters.target", encounters));

            // East quarry: goblin shamans on the hill behind the iron ore (optional fights, XP and loot).
            var quarryGo = new GameObject("Zone " + WorldIds.SpawnEastQuarry);
            quarryGo.transform.SetParent(zones, false);
            quarryGo.transform.position = G(55f, 56f);
            var quarryPoints = new[] { new Vector2(54f, 54.5f), new Vector2(57f, 56f), new Vector2(53.5f, 57.5f) }
                .Select((p, i) => Child("Point_" + (i + 1), quarryGo.transform, Vector3.zero, 200f + i * 20f, G(p.x, p.y))).ToArray();
            var quarry = quarryGo.AddComponent<EnemySpawnZone>();
            Ser.Set(quarry, ("spawnId", WorldIds.SpawnEastQuarry), ("enemyTypeId", WorldIds.GoblinShaman), ("activeCap", 2),
                ("respawnDelay", 20f), ("points", quarryPoints), ("encounters.target", encounters));

            // ---- spawn points (outside Environment: poses stay valid while it is disabled)
            var spawnRoot = Child("SpawnPoints", systems, Vector3.zero);
            var spawns = new List<SpawnPoint>
            {
                CreateSpawn(spawnRoot, WorldIds.SpawnVillageStart, G(30f, 6f), 0f),
                CreateSpawn(spawnRoot, WorldIds.SpawnForestEdge, G(16f, 40f), 300f),
                CreateSpawn(spawnRoot, WorldIds.SpawnRuinsEntrance, G(30f, 51.5f), 180f),
                CreateSpawn(spawnRoot, WorldIds.CheckpointRuinsEntrance, G(30f, 51.5f), 180f),
            };

            // ---- player stub + camera
            var start = spawns[0].transform;
            var player = CreateStubPlayer(systems, start.position + Vector3.up * 0.05f, start.rotation);
            var cam = CreateFollowCamera(systems, player.transform, 0f, sky);
            Ser.Set(player, ("cameraTransform", cam.transform), ("worldProgress.target", world));
            Ser.Set(encounters, ("player.target", player));

            // ---- wiring
            var questAssets = new List<QuestDefinition>
            {
                AssetDatabase.LoadAssetAtPath<QuestDefinition>($"{QuestData}/{WorldIds.MainQuest}.asset"),
                AssetDatabase.LoadAssetAtPath<QuestDefinition>($"{QuestData}/{WorldIds.IronQuest}.asset"),
                AssetDatabase.LoadAssetAtPath<QuestDefinition>($"{QuestData}/{WorldIds.WildQuest}.asset"),
                AssetDatabase.LoadAssetAtPath<QuestDefinition>($"{QuestData}/{WorldIds.RuinsQuest}.asset"),
            };
            Ser.Set(world, ("inventory.target", inventory), ("progression.target", progression), ("encounters.target", encounters),
                ("player.target", player), ("quests", questAssets), ("firstQuestId", WorldIds.MainQuest), ("spawnPoints", spawns),
                ("floorTravel", travel));
            Ser.Set(travel, ("world", world), ("overworldRoots", new List<Object> { env.gameObject }),
                ("floors", (Action<SerializedProperty>)(p =>
                {
                    var floorScenes = new[] { (WorldIds.Floor1, FloorScene), (WorldIds.Floor2, Floor2Scene), (WorldIds.Floor3, Floor3Scene) };
                    p.arraySize = floorScenes.Length;
                    for (var i = 0; i < floorScenes.Length; i++)
                    {
                        var e = p.GetArrayElementAtIndex(i);
                        e.FindPropertyRelative("floorId").stringValue = floorScenes[i].Item1;
                        e.FindPropertyRelative("sceneName").stringValue = Path.GetFileNameWithoutExtension(floorScenes[i].Item2);
                        e.FindPropertyRelative("scenePath").stringValue = floorScenes[i].Item2;
                    }
                })));
            var map = worldGo.AddComponent<WorldMap>();
            Ser.Set(map, ("world", world), ("travel", travel),
                ("huntingGrounds", (Action<SerializedProperty>)(p =>
                {
                    var grounds = new[] { (WorldIds.GoblinRaider, zoneGo.transform), (WorldIds.GoblinShaman, quarryGo.transform) };
                    p.arraySize = grounds.Length;
                    for (var i = 0; i < grounds.Length; i++)
                    {
                        var e = p.GetArrayElementAtIndex(i);
                        e.FindPropertyRelative("enemyTypeId").stringValue = grounds[i].Item1;
                        e.FindPropertyRelative("point").objectReferenceValue = grounds[i].Item2;
                    }
                })));
            foreach (var i in interactables.GetComponentsInChildren<Interactable>(true)) Ser.Set(i, ("world", world), ("player.target", player));
            foreach (var idle in interactables.GetComponentsInChildren<NpcIdle>(true)) Ser.Set(idle, ("player.target", player));
            Ser.Set(entrance, ("travel", travel), ("floorId", WorldIds.Floor1), ("lockedVisual", barricade), ("radius", 3f),
                ("labelOffset", new Vector3(0f, 3f, 0f)));

            // ---- static flags + NavMesh (enemy AI)
            SetStatic(terrainGo);
            SetStatic(village.gameObject);
            SetStatic(arch);
            SetStatic(nature.gameObject);
            SetStatic(camps.gameObject);
            var surface = env.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            var pond = env.gameObject.AddComponent<NavMeshModifierVolume>();
            pond.center = new Vector3(48f, 1.5f, 15f);
            pond.size = new Vector3(10f, 4f, 10f);
            pond.area = 1; // Not Walkable
            BakeNavMesh(surface, WorldRoot + "/Scenes/Overworld_Village_NavMesh.asset", "Overworld_Village",
                (spawns[0].transform.position, "village_start"), (zonePoints[0].position, "forest_edge#point1"),
                (spawns[2].transform.position, "ruins_entrance"), (G(44f, 34f), "near_stone"), (quarryPoints[0].position, "east_quarry#point1"),
                (captain.transform.position + captain.transform.forward * 1.5f, "captain"), (ranger.transform.position + ranger.transform.forward * 1.5f, "ranger"),
                (scout.transform.position + scout.transform.forward * 1.5f, "scout"));
            WorldIntegrationWiring.WireOverworld(scene); // stage 2: focus, vendor stub, encounter sequence, label font
            Ser.Set(map, ("overworldTexture", BakeMinimap(env.gameObject, new Rect(0f, 0f, 60f, 60f))));

            EditorSceneManager.SaveScene(scene, OverworldScene);
            Report($"SCENE {OverworldScene} roots={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} {SceneStats(scene)} " +
                   $"nodes={nodes.Count} npcs={elder.name},{smith.name},{captain.name},{ranger.name},{scout.name} trees={placedTrees.Count} " +
                   $"ground: start={Y(30, 6):F2} plaza={Y(30, 24):F2} forest={Y(9, 48):F2} ruins={Y(30, 55.5f):F2} pond={Y(48, 15):F2} hillNE={Y(53, 49):F2}");
        }

        // ------------------------------------------------------------------ builders
        private static GameObject CreateNpc(Transform parent, string name, string model, Vector3 pos, float yaw, string npcId, string displayName, bool factionGiver)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var body = Place(model, go.transform, Vector3.zero, 0f, "Model");
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.95f, 0f);
            col.height = 1.9f;
            col.radius = 0.4f;
            var npc = go.AddComponent<NpcInteractable>();
            Ser.Set(npc, ("npcId", npcId), ("offersFactionChoice", factionGiver), ("radius", 3f), ("labelOffset", new Vector3(0f, 2.95f, 0f)));
            var idle = go.AddComponent<NpcIdle>();
            Ser.Set(idle, ("body", body.transform));
            WorldLabel.Create(go.transform, new Vector3(0f, 2.45f, 0f), displayName, 34, Color.white).name = "NameLabel";
            return go;
        }

        private static ResourceNode CreateNode(Transform parent, string name, Vector3 pos, float yaw, string itemId, string kind, string model, string depletedModel)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var visual = Place(WorldModels + model, go.transform, Vector3.zero, 0f, "Available");
            var depleted = Place(WorldModels + depletedModel, go.transform, Vector3.zero, 0f, "Depleted");
            depleted.SetActive(false);
            if (kind == "wood") AddBox(go.transform, new Vector3(0f, 1f, 0f), new Vector3(0.45f, 2f, 0.45f));
            else
            {
                var b = LocalBounds(visual);
                AddBox(go.transform, b.center, b.size * 0.85f);
            }

            var node = go.AddComponent<ResourceNode>();
            Ser.Set(node, ("itemId", itemId), ("amountPerGather", 1), ("charges", kind == "wood" ? 2 : 2), ("regrowSeconds", 30f),
                ("promptKey", "ui.world.prompt.gather_" + kind), ("resourceNameKey", kind == "iron" ? "ui.world.res.iron_ore" : "ui.world.res." + kind),
                ("availableVisual", visual), ("depletedVisual", depleted), ("radius", 2.4f),
                ("labelOffset", new Vector3(0f, kind == "wood" ? 3.2f : 2f, 0f)));
            return node;
        }

        private static SpawnPoint CreateSpawn(Transform parent, string id, Vector3 pos, float yaw)
        {
            var go = new GameObject(id);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var sp = go.AddComponent<SpawnPoint>();
            Ser.Set(sp, ("id", id));
            return sp;
        }

        public static StubPlayerCharacter CreateStubPlayer(Transform parent, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("StubPlayer (capsule, not the real hero)");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 50f;
            var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            visual.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            visual.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            visual.GetComponent<MeshRenderer>().sharedMaterial = Mat("cloth_blue");
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Facing";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(go.transform, false);
            nose.transform.localPosition = new Vector3(0f, 1.45f, 0.33f);
            nose.transform.localScale = new Vector3(0.25f, 0.15f, 0.2f);
            nose.GetComponent<MeshRenderer>().sharedMaterial = Mat("gold");
            return go.AddComponent<StubPlayerCharacter>();
        }

        private static Camera CreateFollowCamera(Transform parent, Transform target, float yaw, Color background)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.farClipPlane = 150f;
            cam.fieldOfView = 55f;
            go.AddComponent<AudioListener>();
            go.transform.position = target.position + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 5f, -8f);
            go.transform.LookAt(target.position + Vector3.up * 1.2f);
            var follow = go.AddComponent<StubFollowCamera>();
            Ser.Set(follow, ("target", target), ("yaw", yaw));
            return cam;
        }

        private static Light CreateSun(Transform parent, float intensity, Color colour, bool shadows = false)
        {
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = colour;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            return light;
        }

        private static void BakeNavMesh(NavMeshSurface surface, string assetPath, string label, params (Vector3 pos, string name)[] probes)
        {
            surface.BuildNavMesh();
            if (surface.navMeshData == null) throw new Exception("NavMesh bake failed for " + label);
            if (AssetDatabase.LoadAssetAtPath<Object>(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
            surface.navMeshData.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(surface.navMeshData, assetPath);
            var tri = NavMesh.CalculateTriangulation();
            var samples = probes.Select(p => NavMesh.SamplePosition(p.pos, out var hit, 1.5f, NavMesh.AllAreas) ? $"{p.name}=ok" : $"{p.name}=MISS");
            var path = new NavMeshPath();
            var pathOk = probes.Length > 1 && NavMesh.SamplePosition(probes[0].pos, out var a, 1.5f, NavMesh.AllAreas) &&
                         NavMesh.SamplePosition(probes[1].pos, out var b, 1.5f, NavMesh.AllAreas) &&
                         NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
            Report($"NAVMESH {label} asset={assetPath} verts={tri.vertices.Length} tris={tri.indices.Length / 3} {string.Join(" ", samples)} " +
                   $"path[{probes[0].name}->{(probes.Length > 1 ? probes[1].name : "-")}]={(pathOk ? path.status.ToString() : "none")}");
        }

        // ------------------------------------------------------------------ minimap
        public const string MinimapTexturePath = WorldRoot + "/Art/Minimap/overworld_minimap.png";

        /// <summary>
        /// Renders the area top-down (orthographic, north = +z up, no fog, flat light) into a 512 px PNG for the HUD
        /// minimap and imports it without mipmaps (one 512² texture: ~1 MB uncompressed, fine on Android).
        /// </summary>
        private static Texture2D BakeMinimap(GameObject area, Rect bounds)
        {
            EnsureFolder(WorldRoot + "/Art/Minimap");
            const int size = 512;
            var fog = RenderSettings.fog;
            RenderSettings.fog = false;
            var camGo = new GameObject("MinimapBakeCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = bounds.height * 0.5f;
            cam.aspect = bounds.width / bounds.height;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.25f, 0.42f, 0.24f);
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 200f;
            cam.transform.SetPositionAndRotation(new Vector3(bounds.center.x, 100f, bounds.center.y), Quaternion.Euler(90f, 0f, 0f));
            var rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            foreach (var label in Object.FindObjectsByType<WorldLabel>(FindObjectsInactive.Exclude)) label.gameObject.SetActive(false);
            cam.Render(); // warm-up: the first batch-mode render after building a scene draws every material with one colour
            cam.Render();
            foreach (var label in Object.FindObjectsByType<WorldLabel>(FindObjectsInactive.Include)) label.gameObject.SetActive(true);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(camGo);
            RenderSettings.fog = fog;

            var full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, MinimapTexturePath);
            File.WriteAllBytes(full, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(MinimapTexturePath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(MinimapTexturePath) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = size;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }

            var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(MinimapTexturePath);
            Report($"MINIMAP {MinimapTexturePath} bounds={bounds} ok={asset != null} active={area.activeInHierarchy}");
            return asset;
        }

        // ------------------------------------------------------------------ helpers
        /// <summary>Instantiates a model (prefab link kept) at a position/yaw local to <paramref name="parent"/>.</summary>
        public static GameObject Place(string modelPath, Transform parent, Vector3 localPos, float yaw, string name = null)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) ?? throw new Exception("Model missing: " + modelPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (name != null) go.name = name;
            return go;
        }

        private static Transform Child(string name, Transform parent, Vector3 localPos, float yaw = 0f, Vector3? worldPos = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (worldPos.HasValue) go.transform.position = worldPos.Value;
            return go.transform;
        }

        private static void AddBox(Transform host, Vector3 center, Vector3 size)
        {
            var box = host.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        private static void BoxFromMesh(GameObject go, float shrink = 1f)
        {
            var b = LocalBounds(go);
            var box = go.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = new Vector3(b.size.x * shrink, b.size.y, b.size.z * shrink);
        }

        /// <summary>Bounds of all meshes under <paramref name="go"/>, in its local space.</summary>
        public static Bounds LocalBounds(GameObject go)
        {
            var filters = go.GetComponentsInChildren<MeshFilter>(true);
            var has = false;
            var result = new Bounds();
            foreach (var f in filters)
            {
                if (f.sharedMesh == null) continue;
                var mb = f.sharedMesh.bounds;
                var m = go.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                foreach (var corner in Corners(mb))
                {
                    var p = m.MultiplyPoint3x4(corner);
                    if (!has)
                    {
                        result = new Bounds(p, Vector3.zero);
                        has = true;
                    }
                    else result.Encapsulate(p);
                }
            }

            return result;
        }

        private static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (var i = 0; i < 8; i++)
                yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
        }

        private static void SetStatic(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        private static float PathDistance(Vector2 p)
        {
            var d = float.MaxValue;
            foreach (var line in new[] { PathMain, PathWest })
            {
                for (var i = 0; i < line.Length - 1; i++)
                {
                    var a = line[i];
                    var ab = line[i + 1] - a;
                    var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                    d = Mathf.Min(d, (p - (a + ab * t)).magnitude);
                }
            }

            return d;
        }

        public static string SceneStats(Scene scene)
        {
            var renderers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)).ToList();
            var tris = renderers.Sum(r => r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null ? f.sharedMesh.triangles.Length / 3 : 0);
            var mats = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Count();
            var lights = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)).Count();
            return $"renderers={renderers.Count} tris={tris} materials={mats} lights={lights}";
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            var current = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
