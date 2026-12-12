using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Voxelheim.Core;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Enemies.Testing;
using Voxelheim.Progression;
using Voxelheim.Progression.EditorTools;
using Voxelheim.Progression.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.Enemies.EditorTools
{
    /// <summary>
    /// Reproducible stage-1 build of the Enemies &amp; Progression area (batch:
    /// <c>-executeMethod Voxelheim.Enemies.EditorTools.EnemiesStageBuilder.BuildAll</c>):
    /// progression data → enemy model import check → Animator controllers → enemy definitions and prefabs →
    /// EnemiesTest scene with a baked NavMesh → screenshots in &lt;worktree&gt;/Logs/Screenshots.
    /// Re-running keeps asset GUIDs. Throws on failure (batch exit code ≠ 0).
    /// </summary>
    public static class EnemiesStageBuilder
    {
        private const string Root = "Assets/_Project/Enemies";
        private const string ModelsFolder = Root + "/Art/Models";
        private const string AnimatorsFolder = Root + "/Art/Animators";
        private const string MaterialsFolder = Root + "/Art/Materials";
        private const string DataFolder = Root + "/Data";
        private const string PrefabsFolder = Root + "/Prefabs";
        private const string ScenePath = Root + "/Scenes/EnemiesTest.unity";
        private const string NavMeshFolder = Root + "/Scenes/EnemiesTest";

        private sealed class EnemySpec
        {
            public string Id;
            public string File;
            public string DefaultName;
            public CharacterStats Stats;
            public int Xp;
            public float Patrol, Chase, Radius, Wait, Detect, Lose, Leash, Range, BaseDamage, Cooldown, HitDelay, Despawn;
            public float AgentRadius, AgentHeight;
            public string WeaponPart;
        }

        private static readonly EnemySpec[] Specs =
        {
            new EnemySpec
            {
                Id = "enemy.goblin_raider", File = "enemy_goblin_raider", DefaultName = "Goblin Raider",
                // Fast, weak melee (overworld/forest).
                Stats = new CharacterStats(40f, 0f, 6f, 0f, 1f, 3f), Xp = 25,
                Patrol = 1.6f, Chase = 4.2f, Radius = 5f, Wait = 2f, Detect = 9f, Lose = 14f, Leash = 22f,
                Range = 1.3f, BaseDamage = 4f, Cooldown = 1.0f, HitDelay = 0.38f, Despawn = 2.5f,
                AgentRadius = 0.4f, AgentHeight = 1.25f, WeaponPart = "cleaver",
            },
            new EnemySpec
            {
                Id = "enemy.skeleton_guard", File = "enemy_skeleton_guard", DefaultName = "Skeleton Guard",
                // Slow, armoured melee (ruins/dungeon).
                Stats = new CharacterStats(90f, 0f, 10f, 0f, 1f, 20f), Xp = 45,
                Patrol = 1.1f, Chase = 2.4f, Radius = 4f, Wait = 3f, Detect = 8f, Lose = 12f, Leash = 16f,
                Range = 1.8f, BaseDamage = 8f, Cooldown = 1.8f, HitDelay = 0.54f, Despawn = 3f,
                AgentRadius = 0.5f, AgentHeight = 1.9f, WeaponPart = "sword",
            },
        };

        private static readonly StringBuilder Log = new StringBuilder();
        private static readonly Color SkyColor = new Color(0.55f, 0.72f, 0.9f);

        private static void Report(string line)
        {
            Debug.Log("ENEMY_REPORT " + line);
            Log.AppendLine(line);
        }

        [MenuItem("Voxelheim/Enemies & Progression/Build All (data, prefabs, scene, screenshots)")]
        public static void BuildAll()
        {
            Log.Clear();
            ProgressionDataBuilder.BuildAll();
            BuildEnemyAssets();
            BuildTestScene();
            CaptureScreenshots();
            File.WriteAllText(Path.Combine(ScreenshotFolder, "enemies-build-report.txt"), Log.ToString());
            Report("BUILD_ALL_DONE");
        }

        public static void BuildEnemyAssets()
        {
            ProgressionDataBuilder.EnsureFolder(AnimatorsFolder);
            ProgressionDataBuilder.EnsureFolder(DataFolder);
            ProgressionDataBuilder.EnsureFolder(PrefabsFolder);
            foreach (var spec in Specs)
            {
                var modelPath = $"{ModelsFolder}/{spec.File}.fbx";
                AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (model == null) throw new InvalidOperationException("Enemy model missing: " + modelPath);
                var clips = LoadClips(modelPath);
                foreach (var name in EnemyAnimator.ClipNames)
                {
                    if (!clips.ContainsKey(name)) throw new InvalidOperationException($"{modelPath}: clip '{name}' missing (found {string.Join(",", clips.Keys)})");
                }

                ReportModel(spec, modelPath, model, clips);
                var controller = BuildAnimatorController(spec, clips);
                var definition = ProgressionDataBuilder.LoadOrCreate<EnemyDefinition>($"{DataFolder}/{spec.File}.asset");
                ProgressionDataBuilder.SetDefinitionId(definition, spec.Id);
                var prefab = BuildPrefab(spec, model, controller, definition);
                definition.EditorSetup(spec.Id + ".name", spec.Id + ".desc", spec.DefaultName, spec.Stats, spec.Xp,
                    spec.Patrol, spec.Chase, spec.Radius, spec.Wait, spec.Detect, spec.Lose, spec.Leash,
                    spec.Range, spec.BaseDamage, DamageType.Physical, spec.Cooldown, spec.HitDelay, prefab, spec.Despawn);
                EditorUtility.SetDirty(definition);
                Report($"DEFINITION {spec.Id} stats=[{definition.Stats}] xp={definition.XpReward} patrol={definition.PatrolSpeed} " +
                       $"chase={definition.ChaseSpeed} detect={definition.DetectRange} attackRange={definition.AttackRange} " +
                       $"cooldown={definition.AttackCooldown} prefab={AssetDatabase.GetAssetPath(prefab)}");
            }

            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ models

        private static Dictionary<string, AnimationClip> LoadClips(string modelPath)
        {
            return AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                .GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
        }

        private static void ReportModel(EnemySpec spec, string modelPath, GameObject model, Dictionary<string, AnimationClip> clips)
        {
            var meshes = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Mesh>().ToArray();
            var verts = meshes.Sum(m => m.vertexCount);
            var tris = meshes.Sum(m => m.triangles.Length / 3);
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            var materials = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().ToArray();
            var pink = materials.Count(m => m.shader == null || m.shader.name.Contains("Error"));

            var go = (GameObject)Object.Instantiate(model);
            try
            {
                var restBounds = WorldBounds(go);
                var weapon = go.GetComponentsInChildren<Renderer>().First(r => r.name.EndsWith(spec.WeaponPart, StringComparison.Ordinal));
                var weaponRest = weapon.bounds.center;
                Report($"MODEL {modelPath} animationType={importer.animationType} meshes={meshes.Length} verts={verts} tris={tris} " +
                       $"materials={materials.Length} pinkMaterials={pink} shader={(materials.Length > 0 ? materials[0].shader.name : "-")} " +
                       $"size={restBounds.size:F3} min={restBounds.min:F3} rootRot={go.transform.localEulerAngles:F1} rootScale={go.transform.localScale:F2} " +
                       $"weaponCenter={weaponRest:F3} facesPlusZ={weaponRest.z > 0.2f}");

                foreach (var name in EnemyAnimator.ClipNames)
                {
                    var clip = clips[name];
                    var probe = name == "Attack" ? spec.HitDelay : clip.length * 0.5f;
                    clip.SampleAnimation(go, 0f);
                    var w0 = weapon.bounds.center;
                    clip.SampleAnimation(go, probe);
                    var w1 = weapon.bounds.center;
                    clip.SampleAnimation(go, clip.length);
                    var endBounds = WorldBounds(go);
                    Report($"CLIP {spec.File}/{name} length={clip.length:F3}s frameRate={clip.frameRate} loop={clip.isLooping} " +
                           $"curves={AnimationUtility.GetCurveBindings(clip).Length} weaponMove@{probe:F2}s={(w1 - w0).magnitude:F3}m " +
                           $"heightAtEnd={endBounds.size.y:F3}");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static Bounds WorldBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds;
        }

        // ------------------------------------------------------------------ animator

        private static AnimatorController BuildAnimatorController(EnemySpec spec, Dictionary<string, AnimationClip> clips)
        {
            var path = $"{AnimatorsFolder}/AC_{spec.File}.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path) ?? AnimatorController.CreateAnimatorControllerAtPath(path);

            // Clear (keeps the asset GUID).
            foreach (var p in controller.parameters.ToArray()) controller.RemoveParameter(p);
            var sm = controller.layers[0].stateMachine;
            foreach (var t in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(t);
            foreach (var s in sm.states.ToArray()) sm.RemoveState(s.state);

            controller.AddParameter(EnemyAnimator.SpeedParam, AnimatorControllerParameterType.Float);
            controller.AddParameter(EnemyAnimator.AttackTrigger, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(EnemyAnimator.HitTrigger, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(EnemyAnimator.DeathTrigger, AnimatorControllerParameterType.Trigger);

            var idle = sm.AddState("Idle", new Vector3(300, 0));
            var walk = sm.AddState("Walk", new Vector3(300, 120));
            var attack = sm.AddState("Attack", new Vector3(600, -80));
            var hit = sm.AddState("Hit", new Vector3(600, 40));
            var death = sm.AddState("Death", new Vector3(600, 160));
            idle.motion = clips["Idle"];
            walk.motion = clips["Walk"];
            attack.motion = clips["Attack"];
            hit.motion = clips["Hit"];
            death.motion = clips["Death"];
            sm.defaultState = idle;

            var toWalk = idle.AddTransition(walk);
            toWalk.hasExitTime = false;
            toWalk.duration = 0.12f;
            toWalk.AddCondition(AnimatorConditionMode.Greater, 0.2f, EnemyAnimator.SpeedParam);
            var toIdle = walk.AddTransition(idle);
            toIdle.hasExitTime = false;
            toIdle.duration = 0.15f;
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, EnemyAnimator.SpeedParam);

            var anyAttack = sm.AddAnyStateTransition(attack);
            anyAttack.hasExitTime = false;
            anyAttack.duration = 0.05f;
            anyAttack.canTransitionToSelf = true;
            anyAttack.AddCondition(AnimatorConditionMode.If, 0f, EnemyAnimator.AttackTrigger);
            AddExit(attack, idle);

            var anyHit = sm.AddAnyStateTransition(hit);
            anyHit.hasExitTime = false;
            anyHit.duration = 0.05f;
            anyHit.canTransitionToSelf = true;
            anyHit.AddCondition(AnimatorConditionMode.If, 0f, EnemyAnimator.HitTrigger);
            AddExit(hit, idle);

            var anyDeath = sm.AddAnyStateTransition(death);
            anyDeath.hasExitTime = false;
            anyDeath.duration = 0.05f;
            anyDeath.canTransitionToSelf = false;
            anyDeath.AddCondition(AnimatorConditionMode.If, 0f, EnemyAnimator.DeathTrigger);

            // Death has priority over everything: keep it the first any-state transition.
            var any = sm.anyStateTransitions.ToList();
            any.Remove(anyDeath);
            any.Insert(0, anyDeath);
            sm.anyStateTransitions = any.ToArray();

            EditorUtility.SetDirty(controller);
            Report($"ANIMATOR {path} states={string.Join(",", sm.states.Select(s => s.state.name))} " +
                   $"params={string.Join(",", controller.parameters.Select(p => p.name))}");
            return controller;
        }

        private static void AddExit(AnimatorState from, AnimatorState to)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = 0.92f;
            t.duration = 0.1f;
        }

        // ------------------------------------------------------------------ prefabs

        private static GameObject BuildPrefab(EnemySpec spec, GameObject model, AnimatorController controller, EnemyDefinition definition)
        {
            var path = $"{PrefabsFolder}/{spec.File}.prefab";
            var root = new GameObject(spec.File);
            try
            {
                var agent = root.AddComponent<NavMeshAgent>();
                agent.radius = spec.AgentRadius;
                agent.height = spec.AgentHeight;
                agent.baseOffset = 0f;
                agent.speed = spec.Patrol;
                agent.angularSpeed = 540f;
                agent.acceleration = 14f;
                agent.stoppingDistance = 0.3f;
                agent.autoBraking = true;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;

                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = spec.AgentRadius;
                capsule.height = spec.AgentHeight;
                capsule.center = new Vector3(0f, spec.AgentHeight * 0.5f, 0f);

                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;

                root.AddComponent<EnemyHealth>();
                var enemy = root.AddComponent<EnemyController>();

                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.name = "Model";
                visual.transform.SetParent(root.transform, false);
                var animator = visual.GetComponent<Animator>();
                if (animator == null) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                foreach (var r in visual.GetComponentsInChildren<Renderer>())
                {
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.receiveShadows = true;
                }

                var so = new SerializedObject(enemy);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("animator").objectReferenceValue = animator;
                so.ApplyModifiedPropertiesWithoutUndo();

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out var ok);
                if (!ok || prefab == null) throw new InvalidOperationException("Could not save prefab " + path);
                Report($"PREFAB {path} components={string.Join(",", prefab.GetComponents<Component>().Select(c => c.GetType().Name))} " +
                       $"animator={(prefab.GetComponentInChildren<Animator>().runtimeAnimatorController != null)} agentRadius={spec.AgentRadius} agentHeight={spec.AgentHeight}");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ test scene

        public static void BuildTestScene()
        {
            ProgressionDataBuilder.EnsureFolder(MaterialsFolder);
            ProgressionDataBuilder.EnsureFolder(NavMeshFolder);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupLighting();

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.farClipPlane = 200f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = SkyColor;
            cameraGo.AddComponent<AudioListener>();
            cameraGo.transform.position = new Vector3(0f, 13f, -13f);
            cameraGo.transform.LookAt(new Vector3(0f, 0f, 2.5f));

            // Environment (NavMesh source): ground and obstacles, simple box colliders.
            var environment = new GameObject("Environment");
            var grass = MakeMaterial("M_Enemies_Grass", "5FB83A");
            var stone = MakeMaterial("M_Enemies_Stone", "8E8E99");
            var wood = MakeMaterial("M_Enemies_Wood", "9A6332");
            var dungeon = MakeMaterial("M_Enemies_DungeonStone", "4B4F5C");
            Box("Ground", environment.transform, new Vector3(0f, -0.5f, 0f), new Vector3(30f, 1f, 26f), grass);
            // Stage 4 yard north of the log: the goblin shaman and the two bosses (warchief, ruins guardian).
            Box("Ground_BossYard", environment.transform, new Vector3(0f, -0.5f, 21f), new Vector3(30f, 1f, 16f), dungeon);
            Box("BossYard_Pillar_W", environment.transform, new Vector3(-11f, 1.5f, 17f), new Vector3(1f, 3f, 1f), dungeon);
            Box("BossYard_Pillar_E", environment.transform, new Vector3(11f, 1.5f, 17f), new Vector3(1f, 3f, 1f), dungeon);
            Box("Rock_A", environment.transform, new Vector3(-1.5f, 0.6f, 1.5f), new Vector3(2.2f, 1.2f, 1.6f), stone, 20f);
            Box("Rock_B", environment.transform, new Vector3(3f, 0.8f, -2.5f), new Vector3(1.6f, 1.6f, 1.6f), stone, -15f);
            Box("Crate_A", environment.transform, new Vector3(-8f, 0.5f, 1f), new Vector3(1f, 1f, 1f), wood, 10f);
            Box("Crate_B", environment.transform, new Vector3(-7f, 0.5f, 0.2f), new Vector3(1f, 1f, 1f), wood, -25f);
            Box("RuinWall_A", environment.transform, new Vector3(8.5f, 1.25f, 5f), new Vector3(0.8f, 2.5f, 5f), dungeon);
            Box("RuinWall_B", environment.transform, new Vector3(6f, 1.25f, 8f), new Vector3(5f, 2.5f, 0.8f), dungeon);
            Box("RuinPillar", environment.transform, new Vector3(9.5f, 1.5f, 1f), new Vector3(1f, 3f, 1f), dungeon);
            Box("Log", environment.transform, new Vector3(-1f, 0.3f, 9f), new Vector3(4f, 0.6f, 0.7f), wood, 5f);

            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            var navPath = $"{NavMeshFolder}/NavMesh-Environment.asset";
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(navPath) != null) AssetDatabase.DeleteAsset(navPath);
            AssetDatabase.CreateAsset(surface.navMeshData, navPath);
            var triangulation = NavMesh.CalculateTriangulation();
            Report($"NAVMESH {navPath} vertices={triangulation.vertices.Length} triangles={triangulation.indices.Length / 3}");

            // Systems.
            var systems = new GameObject("Systems");
            var faction = new GameObject("StubFactionState").AddComponent<StubFactionState>();
            faction.transform.SetParent(systems.transform, false);
            SetString(faction, "factionId", FactionModifiers.Wildborn);

            var progression = new GameObject("ProgressionService").AddComponent<ProgressionService>();
            progression.transform.SetParent(systems.transform, false);
            var pso = new SerializedObject(progression);
            var racesProp = pso.FindProperty("races");
            var races = ProgressionDataBuilder.LoadRaces();
            racesProp.arraySize = races.Length;
            for (var i = 0; i < races.Length; i++) racesProp.GetArrayElementAtIndex(i).objectReferenceValue = races[i];
            pso.FindProperty("levelTable").objectReferenceValue = AssetDatabase.LoadAssetAtPath<LevelTable>(ProgressionDataBuilder.LevelTablePath);
            pso.FindProperty("factionModifiers").objectReferenceValue = AssetDatabase.LoadAssetAtPath<FactionModifierTable>(ProgressionDataBuilder.FactionModifiersPath);
            pso.FindProperty("factionState.target").objectReferenceValue = faction;
            pso.ApplyModifiedPropertiesWithoutUndo();

            var formula = AssetDatabase.LoadAssetAtPath<DamageFormulaAsset>(ProgressionDataBuilder.DamageFormulaPath);

            // Stub player on a loop path through both camps.
            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "StubPlayer (capsule)";
            player.transform.position = new Vector3(0f, 1f, -6f);
            player.GetComponent<Renderer>().sharedMaterial = MakeMaterial("M_Enemies_StubPlayer", "2F6FC0");
            var stub = player.AddComponent<StubPlayerCharacter>();
            var path = new GameObject("StubPlayerPath").transform;
            var points = new[] { new Vector3(0f, 0f, -6f), new Vector3(-5f, 0f, -3f), new Vector3(-5f, 0f, 6f), new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 2f), new Vector3(5f, 0f, -5f) };
            var waypoints = new Transform[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                waypoints[i] = new GameObject($"Waypoint_{i}").transform;
                waypoints[i].SetParent(path, false);
                waypoints[i].position = points[i];
            }

            var sso = new SerializedObject(stub);
            var wp = sso.FindProperty("waypoints");
            wp.arraySize = waypoints.Length;
            for (var i = 0; i < waypoints.Length; i++) wp.GetArrayElementAtIndex(i).objectReferenceValue = waypoints[i];
            sso.FindProperty("statsProvider.target").objectReferenceValue = progression;
            sso.FindProperty("damageFormula.target").objectReferenceValue = formula;
            sso.ApplyModifiedPropertiesWithoutUndo();

            // Encounters.
            var manager = new GameObject("EncounterManager").AddComponent<EncounterManager>();
            manager.transform.SetParent(systems.transform, false);
            var mso = new SerializedObject(manager);
            var types = mso.FindProperty("enemyTypes");
            var definitions = Specs.Select(s => $"{DataFolder}/{s.File}.asset")
                .Concat(new[] { EnemyContentBuilder.ShamanDefinitionPath, EnemyContentBuilder.WarchiefDefinitionPath, EnemyContentBuilder.GuardianDefinitionPath })
                .Select(p => AssetDatabase.LoadAssetAtPath<EnemyDefinition>(p) ?? throw new InvalidOperationException("Missing " + p + ": run EnemyContentBuilder.BuildAll first"))
                .ToArray();
            types.arraySize = definitions.Length;
            for (var i = 0; i < definitions.Length; i++) types.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];

            mso.FindProperty("maxActiveEnemies").intValue = 9; // 6 spawns + the guardian's adds
            mso.FindProperty("progression.target").objectReferenceValue = progression;
            mso.FindProperty("damageFormula.target").objectReferenceValue = formula;
            mso.FindProperty("player.target").objectReferenceValue = stub;
            mso.ApplyModifiedPropertiesWithoutUndo();

            var spawner = new GameObject("TestEncounterSpawner").AddComponent<TestEncounterSpawner>();
            spawner.transform.SetParent(systems.transform, false);
            var spawns = new[]
            {
                ("spawn.forest_edge", "enemy.goblin_raider", new Vector3(-6f, 0f, 4f), 150f),
                ("spawn.forest_edge", "enemy.goblin_raider", new Vector3(-3.5f, 0f, 7f), 170f),
                ("spawn.ruins_entrance", "enemy.skeleton_guard", new Vector3(5.5f, 0f, 5f), 205f),
                ("spawn.ruins_floor2", "enemy.goblin_shaman", new Vector3(0f, 0f, 16f), 180f),
                ("spawn.ruins_floor2", "enemy.goblin_warchief", new Vector3(-7f, 0f, 22f), 160f),
                ("spawn.ruins_floor3", "enemy.ruins_guardian", new Vector3(7f, 0f, 23f), 200f),
            };
            var spawnRoot = new GameObject("SpawnPoints").transform;
            var spso = new SerializedObject(spawner);
            spso.FindProperty("encounters.target").objectReferenceValue = manager;
            var sp = spso.FindProperty("spawnPoints");
            sp.arraySize = spawns.Length;
            for (var i = 0; i < spawns.Length; i++)
            {
                var (spawnId, typeId, position, yaw) = spawns[i];
                var point = new GameObject($"{spawnId}_{i}").transform;
                point.SetParent(spawnRoot, false);
                point.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                var element = sp.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("spawnId").stringValue = spawnId;
                element.FindPropertyRelative("enemyTypeId").stringValue = typeId;
                element.FindPropertyRelative("point").objectReferenceValue = point;
            }

            spso.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save " + ScenePath);
            AssetDatabase.SaveAssets();
            Report($"SCENE {ScenePath} roots={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} spawns={spawns.Length}");
        }

        private static void SetupLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.78f, 0.84f, 0.95f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.66f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.32f, 0.28f);
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.3f;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
        }

        private static void SetString(Object target, string property, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(property).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material, float yaw = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        private static Material MakeMaterial(string name, string hex)
        {
            var path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial.shader : Shader.Find("Standard");
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }

            ColorUtility.TryParseHtmlString("#" + hex, out var color);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // ------------------------------------------------------------------ screenshots

        private static string ScreenshotFolder
        {
            get
            {
                var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Logs", "Screenshots");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void CaptureScreenshots()
        {
            // Async compilation would draw not-yet-compiled shaders with the grey/cyan placeholder.
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                CaptureSceneWithEnemies();
                CapturePoses();
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        /// <summary>EnemiesTest with both enemy types activated through IEnemyEncounters.TryActivate (not saved).</summary>
        private static void CaptureSceneWithEnemies()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var manager = roots.SelectMany(r => r.GetComponentsInChildren<EncounterManager>(true)).First();
            IEnemyEncounters encounters = manager;
            var spawner = roots.SelectMany(r => r.GetComponentsInChildren<TestEncounterSpawner>(true)).First();
            var spawnSo = new SerializedObject(spawner).FindProperty("spawnPoints");
            var activated = 0;
            for (var i = 0; i < spawnSo.arraySize; i++)
            {
                var element = spawnSo.GetArrayElementAtIndex(i);
                var point = (Transform)element.FindPropertyRelative("point").objectReferenceValue;
                var request = new EncounterRequest(EncounterIds.Create(element.FindPropertyRelative("spawnId").stringValue, i + 1),
                    element.FindPropertyRelative("enemyTypeId").stringValue, point.position, point.rotation);
                if (encounters.TryActivate(request)) activated++;
            }

            // Pose them so the picture shows the clips (edit mode does not tick Animators).
            var controllers = manager.GetComponentsInChildren<EnemyController>(false);
            for (var i = 0; i < controllers.Length; i++)
            {
                var c = controllers[i];
                var spec = Specs.First(s => s.Id == c.Definition.Id);
                var clips = LoadClips($"{ModelsFolder}/{spec.File}.fbx");
                var (clip, time) = (i % 3) switch { 0 => ("Walk", 0.2f), 1 => ("Attack", spec.HitDelay), _ => ("Idle", 0.5f) };
                clips[clip].SampleAnimation(c.Animator.gameObject, time);
            }

            var onNavMesh = controllers.Count(c => NavMesh.SamplePosition(c.transform.position, out var hit, 0.3f, NavMesh.AllAreas));
            Report($"SCENE_SHOT activated={activated} active={manager.ActiveCount} controllers={controllers.Length} onNavMesh={onNavMesh}");

            var overlay = NavMeshOverlay();
            var camera = Camera.main;
            Save(Render(camera), "enemies-scene-navmesh.png");
            Object.DestroyImmediate(overlay);

            // Close-up of the camps from a lower angle.
            var temp = new GameObject("ShotCamera").AddComponent<Camera>();
            temp.fieldOfView = 55f;
            temp.clearFlags = CameraClearFlags.SolidColor;
            temp.backgroundColor = SkyColor;
            temp.transform.position = new Vector3(-0.5f, 3f, -3.6f);
            temp.transform.LookAt(new Vector3(-0.5f, 0.9f, 5.5f));
            Save(Render(temp), "enemies-scene-closeup.png");
            Object.DestroyImmediate(temp.gameObject);
        }

        private static GameObject NavMeshOverlay()
        {
            var tri = NavMesh.CalculateTriangulation();
            var mesh = new Mesh { name = "NavMeshOverlay", indexFormat = IndexFormat.UInt32 };
            var vertices = tri.vertices.Select(v => v + Vector3.up * 0.04f).ToArray();
            mesh.vertices = vertices;
            mesh.triangles = tri.indices;
            mesh.RecalculateNormals();
            var go = new GameObject("NavMeshOverlay (screenshot only)");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            // Opaque, unlit, double-sided blue: blue = walkable NavMesh, green gaps = carved around obstacles.
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", new Color(0.3f, 0.55f, 1f, 1f));
            material.SetFloat("_Cull", 0f);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Both enemies side by side: Idle and Attack (strike) poses, plus a sheet of all clips.</summary>
        private static void CapturePoses()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupLighting();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_Enemies_Grass.mat");

            var camera = new GameObject("PoseCamera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = SkyColor;
            camera.fieldOfView = 30f;

            // 1) Idle + Attack side by side.
            var placed = new List<GameObject>();
            var x = -2.7f;
            foreach (var spec in Specs)
            {
                var modelPath = $"{ModelsFolder}/{spec.File}.fbx";
                var clips = LoadClips(modelPath);
                foreach (var (clip, time) in new[] { ("Idle", 0.5f), ("Attack", spec.HitDelay) })
                {
                    var go = PlaceModel(modelPath, new Vector3(x, 0f, 0f), 200f);
                    clips[clip].SampleAnimation(go.transform.GetChild(0).gameObject, time);
                    placed.Add(go);
                    x += 1.8f;
                }
            }

            camera.transform.position = new Vector3(0f, 2.6f, -8.5f);
            camera.transform.LookAt(new Vector3(0f, 0.9f, 0f));
            Save(Render(camera), "enemies-poses-idle-attack.png");
            foreach (var go in placed) Object.DestroyImmediate(go);
            placed.Clear();

            // 2) Every clip of both enemies (rows: goblin, skeleton; columns: clips).
            var columns = new[] { ("Idle", 0.5f), ("Walk", 0.25f), ("Attack", 0.2f), ("Attack", -1f), ("Hit", 0.12f), ("Death", 99f) };
            var z = -1.4f; // goblins in front, skeletons behind
            foreach (var spec in Specs)
            {
                var modelPath = $"{ModelsFolder}/{spec.File}.fbx";
                var clips = LoadClips(modelPath);
                x = -5f;
                foreach (var (clipName, t) in columns)
                {
                    var clip = clips[clipName];
                    var time = t < 0f ? spec.HitDelay : Mathf.Min(t, clip.length);
                    var go = PlaceModel(modelPath, new Vector3(x, 0f, z), 215f);
                    clip.SampleAnimation(go.transform.GetChild(0).gameObject, time);
                    placed.Add(go);
                    x += 2f;
                }

                z += 3.2f;
            }

            camera.fieldOfView = 34f;
            camera.transform.position = new Vector3(0f, 8.5f, -12f);
            camera.transform.LookAt(new Vector3(0f, 0.3f, 0.4f));
            Save(Render(camera), "enemies-all-clips.png");
            foreach (var go in placed) Object.DestroyImmediate(go);
        }

        /// <summary>Model instance under a positioned parent (clips may write the model root's local pose).</summary>
        private static GameObject PlaceModel(string modelPath, Vector3 position, float yaw)
        {
            var holder = new GameObject(Path.GetFileNameWithoutExtension(modelPath) + "_pose");
            holder.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath), holder.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            return holder;
        }

        private static Texture2D Render(Camera camera)
        {
            const int width = 1280, height = 720;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            try
            {
                camera.aspect = (float)width / height;
                RenderOnce(camera, rt); // warm-up: compiles variants and fills shadow/light state
                RenderOnce(camera, rt);
                RenderTexture.active = rt;
                var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                return texture;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                Object.DestroyImmediate(rt);
            }
        }

        private static void RenderOnce(Camera camera, RenderTexture rt)
        {
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
            }
            else
            {
                camera.targetTexture = rt;
                camera.Render();
            }
        }

        private static void Save(Texture2D texture, string file)
        {
            var path = Path.Combine(ScreenshotFolder, file);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            var pixels = texture.GetPixels32();
            var mean = pixels.Aggregate(0L, (sum, p) => sum + p.r + p.g + p.b) / (pixels.Length * 3.0);
            Object.DestroyImmediate(texture);
            Report($"SCREENSHOT {path} meanBrightness={mean:F1}");
        }
    }
}
