using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Art Direction v1: builds the stand-alone ArtPreview scene from the Blender samples
    /// (Tools/Blender/artdir_*.py) and captures review screenshots. It touches only
    /// Assets/_Project/ArtDirection and never replaces game assets or scenes.
    /// Batch: -executeMethod Voxelheim.ArtDirection.EditorTools.ArtPreviewBuilder.BuildAndCapture
    /// </summary>
    public static class ArtPreviewBuilder
    {
        private const string Root = "Assets/_Project/ArtDirection";
        private const string Models = Root + "/Models";
        private const string MaterialsDir = Root + "/Materials";
        private const string SettingsDir = Root + "/Settings";
        private const string ScenePath = Root + "/Scenes/ArtPreview.unity";
        private const string ReviewDir = "Art/Review/ArtDirection_v1";
        private const int ShotWidth = 1920;
        private const int ShotHeight = 1080;

        private const string StagesRoot = "ReviewStages";
        private static readonly Vector3 HeroStage = new Vector3(60f, 0f, 0f);
        private static readonly Vector3 GoblinStage = new Vector3(90f, 0f, 0f);

        // Blender (x, y, z), Z up, front -Y  ->  Unity (-x, z, -y), Y up, front +Z.
        private static Vector3 B2U(float x, float y, float z) => new Vector3(-x, z, -y);

        [MenuItem("Voxelheim/Art Direction/Build ArtPreview Scene")]
        public static void BuildScene()
        {
            Directory.CreateDirectory(MaterialsDir);
            Directory.CreateDirectory(SettingsDir);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath) ?? Root);
            AssetDatabase.Refresh();

            var voxel = EnsureMaterial("M_AD_Voxel", "Voxelheim/ArtDirection/VoxelLit", m =>
            {
                m.SetColor("_Tint", Color.white);
                m.SetFloat("_SunWrap", 0.08f);
            });
            var water = EnsureMaterial("M_AD_Water", "Voxelheim/ArtDirection/VoxelWater", m =>
            {
                m.SetFloat("_Alpha", 0.8f);
                m.SetColor("_SkyColor", new Color(0.74f, 0.87f, 0.97f));
            });
            var sky = EnsureMaterial("M_AD_Sky", "Voxelheim/ArtDirection/SkyGradient", m =>
            {
                m.SetColor("_Top", new Color(0.22f, 0.50f, 0.88f));
                m.SetColor("_Horizon", new Color(0.74f, 0.86f, 0.96f));
                m.SetColor("_Bottom", new Color(0.62f, 0.75f, 0.84f));
            });
            water.renderQueue = (int)RenderQueue.Transparent;

            foreach (var model in new[] { "AD_World", "AD_Hero", "AD_Goblin", "AD_Stage" })
            {
                ConfigureModel($"{Models}/{model}.fbx", voxel, water);
            }

            var profile = EnsurePostProfile();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- environment: light, sky, ambient, fog, post --------------------------------------
            var env = new GameObject("ArtPreviewEnvironment").AddComponent<ArtPreviewEnvironment>();
            env.Configure(new Color(0.58f, 0.72f, 0.92f), new Color(0.80f, 0.78f, 0.72f), new Color(0.48f, 0.52f, 0.34f), 0.62f);

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.94f, 0.83f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.78f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.25f;
            sunGo.transform.rotation = Quaternion.Euler(47f, 144f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.72f, 0.92f) * 0.62f;
            RenderSettings.ambientEquatorColor = new Color(0.80f, 0.78f, 0.72f) * 0.62f;
            RenderSettings.ambientGroundColor = new Color(0.48f, 0.52f, 0.34f) * 0.62f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.69f, 0.82f, 0.96f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 220f;

            var volumeGo = new GameObject("PostVolume");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            // --- world diorama -------------------------------------------------------------------
            var world = Spawn($"{Models}/AD_World.fbx", "AD_World");
            foreach (var t in world.GetComponentsInChildren<Transform>(true))
            {
                if (t == world.transform) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (t.name.StartsWith("AD_Terrain", StringComparison.Ordinal) && t.GetComponent<MeshFilter>() != null)
                {
                    t.gameObject.AddComponent<MeshCollider>();
                }
            }

            var house = world.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("AD_House", StringComparison.Ordinal));
            Debug.Log($"ARTDIR house at {(house != null ? house.position.ToString("F2") : "missing")} (expected {B2U(5f, 7.6f, 2.5f):F2})");
            Physics.SyncTransforms();

            // --- characters on the road ----------------------------------------------------------
            var heroPos = Ground(B2U(-4.6f, -12.2f, 0f));
            var gobPos = Ground(B2U(-5.6f, -7.4f, 0f));
            var hero = Spawn($"{Models}/AD_Hero.fbx", "AD_Hero");
            var gob = Spawn($"{Models}/AD_Goblin.fbx", "AD_Goblin");
            hero.transform.SetPositionAndRotation(heroPos, Quaternion.LookRotation(Flat(gobPos - heroPos) + new Vector3(0.25f, 0, 0)));
            gob.transform.SetPositionAndRotation(gobPos, Quaternion.LookRotation(Flat(heroPos - gobPos) + new Vector3(-0.3f, 0, 0)));

            // --- cameras ------------------------------------------------------------------------
            var fwd = Flat(gobPos - heroPos).normalized;
            var right = Vector3.Cross(Vector3.up, fwd);
            var game = NewCamera("Cam_Game", heroPos - fwd * 4.4f + right * 1.7f + Vector3.up * 3.3f, heroPos + fwd * 6f - right * 0.6f + Vector3.up * 0.6f, 52f);
            game.tag = "MainCamera";
            NewCamera("Cam_Panorama", B2U(-31f, -38f, 24f), B2U(1.5f, 1.5f, 1.5f), 34f).enabled = false;
            NewCamera("Cam_Village", B2U(1.2f, -4.8f, 3.9f), B2U(5f, 7.6f, 3.9f), 42f).enabled = false;
            NewCamera("Cam_Pond", B2U(-1.5f, -17.5f, 3.2f), B2U(-9f, -6f, 1f), 40f).enabled = false;
            var mid = (heroPos + gobPos) * 0.5f;
            NewCamera("Cam_Encounter", mid + right * 5.2f + Vector3.up * 1.6f - fwd * 0.8f, mid + Vector3.up * 1.0f, 38f).enabled = false;

            // --- review stages: hero and goblin turnarounds under the same light, outside the diorama
            var stages = new GameObject(StagesRoot).transform;
            foreach (var (model, pos) in new[] { ("AD_Hero", HeroStage), ("AD_Goblin", GoblinStage) })
            {
                var plinth = Spawn($"{Models}/AD_Stage.fbx", "Stage_" + model);
                plinth.transform.SetParent(stages, false);
                plinth.transform.position = pos;
                var actor = Spawn($"{Models}/{model}.fbx", "Stage" + model.Substring(3));
                actor.transform.SetParent(stages, false);
                actor.transform.SetPositionAndRotation(pos, Quaternion.identity);
            }

            EditorSceneManager.SaveScene(SceneManager_GetActive(), ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"ARTDIR scene saved: {ScenePath}");
        }

        [MenuItem("Voxelheim/Art Direction/Capture ArtPreview Shots")]
        public static void CaptureShots()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var previousQuality = QualitySettings.GetQualityLevel();
            var pcIndex = Array.IndexOf(QualitySettings.names, "High"); // the PC look (was "PC" before the Low/Medium/High tiers)
            if (pcIndex >= 0) QualitySettings.SetQualityLevel(pcIndex, true);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var previousShadow = urp != null ? urp.shadowDistance : 0f;
            var temp = new List<GameObject>();
            try
            {
                Object.FindAnyObjectByType<ArtPreviewEnvironment>()?.Apply();
                Shot("Cam_Game", "unity_game_camera.png", urp, 60f);
                Shot("Cam_Panorama", "unity_world_panorama.png", urp, 110f);
                Shot("Cam_Village", "unity_world_village.png", urp, 60f);
                Shot("Cam_Pond", "unity_world_pond.png", urp, 60f);
                Shot("Cam_Encounter", "unity_encounter.png", urp, 40f);

                // in-engine character sheets on the review stages
                var hero = GameObject.Find("StageHero").transform;
                var gob = GameObject.Find("StageGoblin").transform;
                foreach (var (label, yaw) in new[] { ("front", 0f), ("side", -90f), ("back", 180f), ("threequarter", -35f) })
                {
                    temp.Add(Orbit(hero, yaw, 6.4f, 1.3f, 1.1f, 28f, out var cam));
                    Render(cam, $"unity_hero_{label}.png", urp, 30f);
                    temp.Add(Orbit(gob, yaw, 5.4f, 1.1f, 0.9f, 28f, out var gcam));
                    Render(gcam, $"unity_goblin_{label}.png", urp, 30f);
                }
                temp.Add(Orbit(hero, 12f, 2.5f, 1.62f, 1.52f, 26f, out var face));
                Render(face, "unity_hero_face.png", urp, 30f);
                temp.Add(Orbit(gob, -15f, 2.6f, 1.3f, 1.25f, 26f, out var gface));
                Render(gface, "unity_goblin_face.png", urp, 30f);

                WriteStats();
            }
            finally
            {
                foreach (var go in temp) Object.DestroyImmediate(go);
                if (urp != null) urp.shadowDistance = previousShadow;
                QualitySettings.SetQualityLevel(previousQuality, true);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        public static void BuildAndCapture()
        {
            BuildScene();
            CaptureShots();
        }

        // ------------------------------------------------------------------------- helpers

        private static UnityEngine.SceneManagement.Scene SceneManager_GetActive() =>
            UnityEngine.SceneManagement.SceneManager.GetActiveScene();

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static Vector3 Ground(Vector3 p)
        {
            return Physics.Raycast(new Vector3(p.x, 60f, p.z), Vector3.down, out var hit, 120f) ? hit.point : new Vector3(p.x, 0f, p.z);
        }

        private static GameObject Spawn(string path, string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) throw new InvalidOperationException($"Missing model {path}");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = name;
            return go;
        }

        private static Material EnsureMaterial(string name, string shaderName, Action<Material> setup)
        {
            var path = $"{MaterialsDir}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader not found: {shaderName}");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.shader = shader;
            mat.enableInstancing = true;
            setup(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureModel(string path, Material voxel, Material water)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
            {
                throw new InvalidOperationException($"Missing model importer for {path}");
            }

            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "AD_Voxel"), voxel);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "AD_Water"), water);
            importer.SaveAndReimport();
        }

        private static VolumeProfile EnsurePostProfile()
        {
            var path = $"{SettingsDir}/AD_PostProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null)
            {
                foreach (var c in profile.components.ToArray()) Object.DestroyImmediate(c, true);
                profile.components.Clear();
            }
            else
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            var tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);
            var bloom = Add<Bloom>(profile);
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);
            var colour = Add<ColorAdjustments>(profile);
            colour.postExposure.Override(0.18f);
            colour.contrast.Override(12f);
            colour.saturation.Override(18f);
            var smh = Add<ShadowsMidtonesHighlights>(profile);
            smh.shadows.Override(new Vector4(0.94f, 0.97f, 1.08f, 0f));
            smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.95f, 0f));
            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        private static Camera NewCamera(string name, Vector3 position, Vector3 lookAt, float fov)
        {
            var go = new GameObject(name);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            go.transform.position = position;
            go.transform.LookAt(lookAt);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            return cam;
        }

        private static GameObject Orbit(Transform target, float yaw, float distance, float height, float lookHeight, float fov, out Camera cam)
        {
            var dir = Quaternion.Euler(0f, yaw, 0f) * target.forward;
            cam = NewCamera("TempShot", target.position + dir * distance + Vector3.up * height, target.position + Vector3.up * lookHeight, fov);
            return cam.gameObject;
        }

        private static void Shot(string cameraName, string file, UniversalRenderPipelineAsset urp, float shadowDistance)
        {
            var go = GameObject.Find(cameraName);
            if (go == null)
            {
                Debug.LogError($"ARTDIR missing camera {cameraName}");
                return;
            }

            var cam = go.GetComponent<Camera>();
            var wasEnabled = cam.enabled;
            cam.enabled = true;
            Render(cam, file, urp, shadowDistance);
            cam.enabled = wasEnabled;
        }

        private static void Render(Camera cam, string file, UniversalRenderPipelineAsset urp, float shadowDistance)
        {
            if (urp != null) urp.shadowDistance = shadowDistance;
            var rt = new RenderTexture(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            rt.Create();
            cam.targetTexture = rt;
            cam.aspect = ShotWidth / (float)ShotHeight;
            cam.Render();
            cam.Render();
            var tex = ReadBack(rt);
            var brightness = Brightness(tex);
            if (brightness < 0.02f)
            {
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                {
                    RenderPipeline.SubmitRenderRequest(cam, request);
                    Object.DestroyImmediate(tex);
                    tex = ReadBack(rt);
                    brightness = Brightness(tex);
                }
            }

            Directory.CreateDirectory(ReviewDir);
            var path = Path.Combine(ReviewDir, file);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log($"ARTDIR SHOT {path} brightness={brightness:F3}");
        }

        private static Texture2D ReadBack(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        private static float Brightness(Texture2D tex)
        {
            var px = tex.GetPixels32();
            double sum = 0;
            for (var i = 0; i < px.Length; i += 97) sum += (px[i].r + px[i].g + px[i].b) / (3.0 * 255.0);
            return (float)(sum / Math.Max(1, px.Length / 97));
        }

        /// <summary>Triangle and material counts of what the ArtPreview scene actually renders.</summary>
        private static void WriteStats()
        {
            var sb = new StringBuilder();
            var perMesh = new Dictionary<string, (long tris, int instances)>();
            var materials = new HashSet<Material>();
            long total = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
            {
                if (mf.transform.root.name == StagesRoot) continue; // review stages are not part of the scene budget
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                long tris = 0;
                for (var s = 0; s < mesh.subMeshCount; s++) tris += mesh.GetIndexCount(s) / 3;
                total += tris;
                var key = mesh.name.StartsWith("AD_Terrain", StringComparison.Ordinal) ? "AD_Terrain (chunks)" : mesh.name;
                perMesh.TryGetValue(key, out var e);
                perMesh[key] = (key == "AD_Terrain (chunks)" ? e.tris + tris : tris, e.instances + 1);
                var r = mf.GetComponent<Renderer>();
                if (r != null) materials.UnionWith(r.sharedMaterials.Where(m => m != null));
            }

            sb.AppendLine($"ArtPreview scene: {total:N0} triangles rendered, {materials.Count} materials ({string.Join(", ", materials.Select(m => m.name).OrderBy(n => n))})");
            sb.AppendLine("mesh | triangles per mesh | instances");
            foreach (var kv in perMesh.OrderByDescending(k => k.Value.tris * (k.Key.StartsWith("AD_Terrain") ? 1 : k.Value.instances)))
            {
                sb.AppendLine($"{kv.Key} | {kv.Value.tris:N0} | {kv.Value.instances}");
            }

            Directory.CreateDirectory(ReviewDir);
            File.WriteAllText(Path.Combine(ReviewDir, "stats_unity.txt"), sb.ToString());
            Debug.Log("ARTDIR STATS\n" + sb);
        }
    }
}
