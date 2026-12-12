using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Voxelheim.ArtDirection.Polish;
using Voxelheim.Player;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Moves the approved Art Direction v2 look into Game.unity without changing the map or any gameplay object:
    /// <list type="bullet">
    /// <item>light, trilight ambient (+ the AD shader globals), sky, haze and the v2 post profile;</item>
    /// <item>the game camera with the AD distance/pitch, smooth obstacle handling, URP post, shake and tree fade;</item>
    /// <item>the ground: <c>AD_GameTerrain.fbx</c> (same height columns as the game terrain, v2 style, grass, distant
    /// hills); the game's walk collider stays, its voxel visuals are switched off;</item>
    /// <item>trees, bushes, rocks, houses, well and fences: same places and rotations, AD meshes (LOD0/LOD1) instead of
    /// the old ones, colliders refitted to the new meshes, tree trunks as thin capsules (camera + fader rules);</item>
    /// <item>the NavMesh is baked again for the refitted colliders (own asset next to Game.unity).</item>
    /// </list>
    /// NPCs, resource nodes, the market stall and the ruins keep their models (no AD versions yet).
    /// Called by GameSceneBuilder after wiring; returns report lines.
    /// </summary>
    public static class GameArtPass
    {
        private const string Root = "Assets/_Project/ArtDirection";
        public const string TerrainFbx = Root + "/Models/AD_GameTerrain.fbx";
        public const string GameNavMeshPath = "Assets/_Project/Scenes/Game_NavMesh.asset";
        private const string WorldModels = "Assets/_Project/World/Art/Models/";

        private static readonly Dictionary<string, string[]> Swaps = new Dictionary<string, string[]>
        {
            { "world_treeoak", new[] { "AD_TreeOak_A", "AD_TreeOak_B", "AD_TreeLime_A", "AD_TreeMaple_A", "AD_TreeOak_B", "AD_TreeLime_B", "AD_TreeBirch_A", "AD_TreeMaple_B" } },
            { "world_treepine", new[] { "AD_TreePine_A", "AD_TreePine_B" } },
            { "world_bush", new[] { "AD_Bush", "AD_Bush", "AD_BushBerry" } },
            { "world_rocksmall", new[] { "AD_Rock", "AD_RockB" } },
            { "world_rocklarge", new[] { "AD_Boulder" } },
            { "world_house_a", new[] { "AD_HouseA" } },
            { "world_house_b", new[] { "AD_HouseB" } },
            { "world_house_c", new[] { "AD_HouseB" } },
            { "world_well", new[] { "AD_Well" } },
            { "world_fence", new[] { "AD_Fence" } },
        };

        /// <summary>Models scaled to the old footprint so the village layout, paths and NPC spots stay as they were.</summary>
        private static readonly HashSet<string> FitToFootprint = new HashSet<string>
            { "world_house_a", "world_house_b", "world_house_c", "world_well", "world_rocklarge", "world_rocksmall", "world_fence" };

        public static List<string> Apply(Scene scene, GameObject hero, ThirdPersonCamera orbit)
        {
            var log = new List<string>();
            var voxel = Load<Material>(Root + "/Materials/M_AD_Voxel.mat");
            var water = Load<Material>(Root + "/Materials/M_AD_Water.mat");
            var sky = Load<Material>(Root + "/Materials/M_AD_Sky.mat");
            ArtPlayableBuilder.ConfigureStatic(TerrainFbx, voxel, water);

            var roots = scene.GetRootGameObjects();
            var systems = roots.First(g => g.name == "Systems").transform;
            var environment = roots.First(g => g.name == "Environment").transform;
            Lighting(systems, sky, log);
            Camera(orbit, log);
            Terrain(environment, log);
            Props(environment, log);
            NavMeshBake(environment, log);
            log.Add($"hero visual: {(hero.GetComponentsInChildren<Transform>(true).Any(t => t.name == "ModelAD") ? "AD (ModelAD)" : "OLD")}");
            return log;
        }

        private static T Ensure<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>(); // not ??: a missing component is a "fake null" in the editor
        }

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing " + path);

        // ------------------------------------------------------------------ light, sky, haze, post

        private static void Lighting(Transform systems, Material sky, List<string> log)
        {
            var sun = systems.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.type == LightType.Directional)
                      ?? throw new InvalidOperationException("No directional light under Systems");
            sun.color = new Color(1.0f, 0.94f, 0.84f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.25f;
            sun.transform.rotation = Quaternion.Euler(46f, 118f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.72f, 0.92f) * 0.6f;
            RenderSettings.ambientEquatorColor = new Color(0.80f, 0.78f, 0.72f) * 0.6f;
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.48f, 0.36f) * 0.6f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0042f;
            RenderSettings.fogColor = new Color(0.72f, 0.83f, 0.93f);

            var envGo = new GameObject("ArtDirectionEnvironment");
            envGo.transform.SetParent(systems, false);
            envGo.AddComponent<ArtPreviewEnvironment>().Configure(new Color(0.58f, 0.72f, 0.92f), new Color(0.80f, 0.78f, 0.72f), new Color(0.42f, 0.48f, 0.36f), 0.6f);
            var volume = new GameObject("PostVolume").AddComponent<Volume>();
            volume.transform.SetParent(systems, false);
            volume.isGlobal = true;
            volume.sharedProfile = ArtPlayableBuilder.EnsurePostProfile();
            log.Add($"lighting: sun '{sun.name}' 1.35 (46,118), trilight ambient + AD globals, sky {sky.name}, exp fog 0.0042, post {volume.sharedProfile.name}");
        }

        // ------------------------------------------------------------------ camera

        private static void Camera(ThirdPersonCamera orbit, List<string> log)
        {
            var so = new SerializedObject(orbit);
            so.FindProperty("distance").floatValue = ArtPlayableBuilder.CameraDistance;
            so.FindProperty("pivotOffset").vector3Value = new Vector3(0f, ArtPlayableBuilder.CameraPivotHeight, 0f);
            so.FindProperty("startPitch").floatValue = ArtPlayableBuilder.CameraStartPitch;
            so.FindProperty("smoothObstacles").boolValue = true;
            so.FindProperty("pullInTime").floatValue = 0.1f;
            so.FindProperty("pushOutTime").floatValue = 0.45f;
            so.FindProperty("pushOutDelay").floatValue = 0.6f;
            so.FindProperty("thinObstacleRadius").floatValue = 0.5f;
            so.FindProperty("anticipationRadius").floatValue = 1.3f;
            so.FindProperty("pushOutSpeed").floatValue = 2f;
            so.FindProperty("maxObstacleLag").floatValue = 5f;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(orbit);

            var go = orbit.gameObject;
            var cam = go.GetComponent<UnityEngine.Camera>();
            cam.farClipPlane = 1300f;
            cam.clearFlags = CameraClearFlags.Skybox;
            PrefabUtility.RecordPrefabInstancePropertyModifications(cam);
            var data = Ensure<UniversalAdditionalCameraData>(go);
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            if (go.GetComponent<CameraShake>() == null) go.AddComponent<CameraShake>();
            var fader = Ensure<CameraOcclusionFader>(go);
            fader.Configure(orbit);
            EditorUtility.SetDirty(fader);
            log.Add($"camera: distance {ArtPlayableBuilder.CameraDistance}, pivot {ArtPlayableBuilder.CameraPivotHeight}, pitch {ArtPlayableBuilder.CameraStartPitch}, " +
                    "smooth obstacles, far 1300, URP post + FXAA, CameraShake, CameraOcclusionFader");
        }

        // ------------------------------------------------------------------ ground

        private static void Terrain(Transform environment, List<string> log)
        {
            var terrain = environment.Find("Terrain") ?? throw new InvalidOperationException("Environment/Terrain not found");
            var hidden = 0;
            foreach (var r in terrain.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<MeshCollider>() != null && r.name == "Terrain_Collider") continue;
                r.enabled = false; // the game's voxel ground; the collider child stays the walk/NavMesh surface
                hidden++;
            }

            var ad = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(TerrainFbx));
            ad.name = "AD_GameTerrain";
            ad.transform.SetParent(terrain, false);
            ad.transform.localPosition = Vector3.zero;
            ad.transform.localRotation = Quaternion.identity;
            var tris = 0;
            foreach (var t in ad.GetComponentsInChildren<Transform>(true))
            {
                var r = t.GetComponent<MeshRenderer>();
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.Off; // ground and far hills receive only (biggest shadow cost)
                var mf = t.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && !t.name.StartsWith("AD_FarHills", StringComparison.Ordinal) && !t.name.StartsWith("AD_Mountains", StringComparison.Ordinal))
                    tris += mf.sharedMesh.triangles.Length / 3;
            }

            log.Add($"terrain: hid {hidden} old voxel renderers (collider kept), added AD_GameTerrain ({tris} near tris)");
        }

        // ------------------------------------------------------------------ props

        private static Dictionary<string, List<GameObject>> Templates()
        {
            var world = Load<GameObject>(ArtPlayableBuilder.WorldFbx);
            var result = new Dictionary<string, List<GameObject>>();
            foreach (Transform child in world.transform)
            {
                var n = child.name;
                var cut = n.LastIndexOf('_');
                if (cut <= 0) continue;
                var key = n.Substring(0, cut); // AD_TreeOak_A_012 -> AD_TreeOak_A, AD_Bush_031 -> AD_Bush
                if (!result.TryGetValue(key, out var list)) result[key] = list = new List<GameObject>();
                if (list.Count == 0) list.Add(child.gameObject);
            }

            return result;
        }

        private static void Props(Transform environment, List<string> log)
        {
            var templates = Templates();
            var counts = new Dictionary<string, int>();
            var swapped = 0;
            var candidates = environment.GetComponentsInChildren<Transform>(true)
                .Where(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                .Select(t => (t.gameObject, model: System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject)))))
                .Where(c => Swaps.ContainsKey(c.model))
                .ToList();
            foreach (var (go, model) in candidates)
            {
                var options = Swaps[model];
                var pick = options[Mathf.Abs(Hash(go.transform.position)) % options.Length];
                if (!templates.TryGetValue(pick, out var list)) throw new InvalidOperationException($"No template {pick} in {ArtPlayableBuilder.WorldFbx}");
                Swap(go, model, list[0], FitToFootprint.Contains(model), swapped);
                counts[pick] = counts.TryGetValue(pick, out var c) ? c + 1 : 1;
                swapped++;
            }

            log.Add($"props: swapped {swapped} ({string.Join(", ", counts.OrderBy(k => k.Key).Select(k => k.Key + " x" + k.Value))}); " +
                    "kept old: NPCs, resource nodes, market stall, ruins");
        }

        private static int Hash(Vector3 p) => Mathf.RoundToInt(p.x * 73.1f) * 31 + Mathf.RoundToInt(p.z * 19.7f) * 17;

        private static void Swap(GameObject prop, string model, GameObject template, bool fit, int index)
        {
            var oldBounds = LocalBounds(prop);
            PrefabUtility.UnpackPrefabInstance(prop, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var r in prop.GetComponentsInChildren<Renderer>(true).ToList())
            {
                if (r.gameObject == prop)
                {
                    Object.DestroyImmediate(r.GetComponent<MeshFilter>());
                    Object.DestroyImmediate(r);
                }
                else Object.DestroyImmediate(r.gameObject);
            }

            var visual = Object.Instantiate(template, prop.transform, false);
            visual.name = template.name.Substring(0, template.name.LastIndexOf('_')) + "_" + index.ToString("000");
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            var newBounds = LocalBounds(prop);
            if (fit && newBounds.size.x > 0.01f && newBounds.size.z > 0.01f)
            {
                var s = Mathf.Clamp(Mathf.Min(oldBounds.size.x / newBounds.size.x, oldBounds.size.z / newBounds.size.z), 0.55f, 1.6f);
                visual.transform.localScale = Vector3.one * s;
                newBounds = LocalBounds(prop);
            }

            Lods(visual);
            foreach (var t in visual.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                var r = t.GetComponent<MeshRenderer>();
                if (r != null) r.shadowCastingMode = model == "world_bush" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }

            if (model != "world_bush") ShadowProxy(visual);

            var tree = model.StartsWith("world_tree", StringComparison.Ordinal);
            foreach (var box in prop.GetComponents<BoxCollider>().ToList())
            {
                if (tree)
                {
                    Object.DestroyImmediate(box); // thin trunk capsule instead (camera skips it, the fader dissolves the crown)
                    continue;
                }

                box.center = newBounds.center;
                var shrink = model.StartsWith("world_rock", StringComparison.Ordinal) ? 0.85f : 1f;
                box.size = new Vector3(newBounds.size.x * shrink, newBounds.size.y, newBounds.size.z * shrink);
            }

            if (tree)
            {
                var capsule = prop.AddComponent<CapsuleCollider>();
                capsule.radius = model == "world_treepine" ? 0.3f : 0.38f;
                capsule.height = 3.2f;
                capsule.center = new Vector3(0f, 1.6f, 0f);
            }
        }

        private static void Lods(GameObject visual)
        {
            var lod0 = visual.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name.EndsWith("_LOD0", StringComparison.Ordinal));
            var lod1 = visual.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name.EndsWith("_LOD1", StringComparison.Ordinal));
            if (lod0 == null || lod1 == null) return;
            var group = Ensure<LODGroup>(visual);
            var house = visual.name.StartsWith("AD_House", StringComparison.Ordinal);
            group.SetLODs(new[]
            {
                new LOD(house ? 0.16f : 0.2f, new Renderer[] { lod0 }),
                new LOD(0.006f, new Renderer[] { lod1 }),
            });
            group.fadeMode = LODFadeMode.None;
            group.RecalculateBounds();
        }

        /// <summary>
        /// Optimisation (final polish profile): while LOD0 is shown its shadow comes from the LOD1 mesh (a ShadowsOnly
        /// renderer in the same LOD level), so the shadow pass draws about a quarter of the triangles. The shadow map
        /// texel is larger than one voxel at the shadow distance, so the shadow looks the same.
        /// </summary>
        private static void ShadowProxy(GameObject visual)
        {
            var group = visual.GetComponent<LODGroup>();
            if (group == null) return;
            var lods = group.GetLODs();
            if (lods.Length < 2 || lods[0].renderers.Length != 1 || lods[1].renderers.Length != 1) return;
            var lod0 = lods[0].renderers[0] as MeshRenderer;
            var lod1 = lods[1].renderers[0] as MeshRenderer;
            var lod1Mesh = lod1 != null ? lod1.GetComponent<MeshFilter>()?.sharedMesh : null;
            if (lod0 == null || lod1Mesh == null) return;
            var proxy = new GameObject(lod0.name + "_ShadowProxy");
            proxy.transform.SetParent(lod1.transform.parent, false);
            proxy.transform.localPosition = lod1.transform.localPosition;
            proxy.transform.localRotation = lod1.transform.localRotation;
            proxy.transform.localScale = lod1.transform.localScale;
            GameObjectUtility.SetStaticEditorFlags(proxy, StaticEditorFlags.BatchingStatic);
            proxy.AddComponent<MeshFilter>().sharedMesh = lod1Mesh;
            var renderer = proxy.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = lod1.sharedMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            renderer.receiveShadows = false;
            lod0.shadowCastingMode = ShadowCastingMode.Off;
            lods[0].renderers = new Renderer[] { lod0, renderer };
            group.SetLODs(lods);
            group.RecalculateBounds();
        }

        private static Bounds LocalBounds(GameObject go)
        {
            var has = false;
            var result = new Bounds();
            foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.name.EndsWith("_LOD1", StringComparison.Ordinal)) continue;
                var b = f.sharedMesh.bounds;
                var m = go.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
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

        // ------------------------------------------------------------------ NavMesh

        private static void NavMeshBake(Transform environment, List<string> log)
        {
            var surface = environment.GetComponent<NavMeshSurface>();
            if (surface == null) throw new InvalidOperationException("No NavMeshSurface on Environment");
            Physics.SyncTransforms();
            surface.BuildNavMesh();
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(GameNavMeshPath) != null) AssetDatabase.DeleteAsset(GameNavMeshPath);
            AssetDatabase.CreateAsset(surface.navMeshData, GameNavMeshPath);
            EditorUtility.SetDirty(surface);
            var tri = NavMesh.CalculateTriangulation();
            log.Add($"navmesh: rebaked to {GameNavMeshPath} ({tri.vertices.Length} vertices, {tri.indices.Length / 3} triangles)");
        }
    }
}
