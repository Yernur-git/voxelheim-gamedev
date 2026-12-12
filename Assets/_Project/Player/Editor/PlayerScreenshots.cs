using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Voxelheim.Combat;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Renders review screenshots (1280x720) to Logs/Screenshots/player-*.png. Scenes used here are not saved.
    /// Batch: -executeMethod Voxelheim.Player.EditorTools.PlayerScreenshots.CaptureAll
    /// </summary>
    public static class PlayerScreenshots
    {
        private const int Width = 1280;
        private const int Height = 720;

        [MenuItem("Voxelheim/Player/Capture Screenshots")]
        public static void CaptureAll()
        {
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                CaptureRaces();
                CapturePoses();
                CaptureTestScene();
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        private static string OutPath(string file)
        {
            var dir = Path.Combine(PlayerContentBuilder.ProjectRoot, "Logs", "Screenshots");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, file);
        }

        private static void NewPreviewScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PlayerContentBuilder.SetupLighting();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            ground.GetComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>(PlayerContentBuilder.PlayerMaterials + "/M_PlayerGround.mat");
        }

        private static Camera NewCamera(Vector3 position, Vector3 lookAt, float fov)
        {
            var go = new GameObject("ShotCamera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.Skybox;
            go.transform.position = position;
            go.transform.LookAt(lookAt);
            return cam;
        }

        /// <summary>Spawns the hero prefab with a race look, a weapon and a sampled pose.</summary>
        private static GameObject SpawnHero(Vector3 position, float yaw, string race, string weaponId, string clipName, float time)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerContentBuilder.HeroPrefabPath);
            var hero = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            hero.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var model = hero.transform.Find("Model");
            HeroAppearance.ApplyTo(model, race);

            var library = AssetDatabase.LoadAssetAtPath<WeaponVisualLibrary>(PlayerContentBuilder.WeaponLibraryPath);
            var socket = PlayerContentBuilder.FindDeep(model, "WeaponSocket");
            if (weaponId != null && library != null && socket != null && library.TryGet(weaponId, out var entry))
            {
                WeaponVisualLibrary.Spawn(entry, socket);
            }

            if (clipName != null)
            {
                var clip = PlayerContentBuilder.LoadClips()[clipName];
                clip.SampleAnimation(model.gameObject, Mathf.Min(time, clip.length));
            }

            return hero;
        }

        private static void CaptureRaces()
        {
            NewPreviewScene();
            SpawnHero(new Vector3(-1.7f, 0f, 0f), 0f, HeroAppearance.Human, CombatIds.Sword, "Idle", 0.4f);
            SpawnHero(new Vector3(0f, 0f, 0f), 0f, HeroAppearance.Elf, CombatIds.Staff, "Idle", 0.4f);
            SpawnHero(new Vector3(1.7f, 0f, 0f), 0f, HeroAppearance.Orc, CombatIds.Axe, "Idle", 0.4f);
            var cam = NewCamera(new Vector3(0.9f, 1.55f, 5.2f), new Vector3(0f, 0.95f, 0f), 38f);
            Render(cam, "player-races.png");
        }

        private static void CapturePoses()
        {
            NewPreviewScene();
            // Facing +X (yaw 105), camera at -Z: it sees the right (weapon) side. Left to right on screen:
            // attack wind-up, attack strike, cast, dodge dash, death.
            SpawnHero(new Vector3(-3.4f, 0f, 0f), 105f, HeroAppearance.Human, CombatIds.Sword, "Attack", 5f / 30f);
            SpawnHero(new Vector3(-1.7f, 0f, 0f), 105f, HeroAppearance.Human, CombatIds.Sword, "Attack", 9f / 30f);
            SpawnHero(new Vector3(0f, 0f, 0f), 105f, HeroAppearance.Elf, CombatIds.Staff, "Cast", 9f / 30f);
            SpawnHero(new Vector3(1.7f, 0f, 0f), 105f, HeroAppearance.Orc, CombatIds.Axe, "Dodge", 5f / 30f);
            SpawnHero(new Vector3(3.2f, 0f, 0.4f), 105f, HeroAppearance.Human, CombatIds.Sword, "Death", 1f);
            var cam = NewCamera(new Vector3(0f, 1.9f, -7.4f), new Vector3(0f, 0.8f, 0f), 44f);
            Render(cam, "player-poses.png");
        }

        /// <summary>
        /// The PlayerTest shot with the mobile control labels in <paramref name="language"/> (en/ru/kk).
        /// Same camera and scene as <see cref="CaptureTestScene"/>; the scene is not saved.
        /// Batch: -executeMethod Voxelheim.Player.EditorTools.PlayerScreenshots.CaptureTestSceneKazakh
        /// </summary>
        public static void CaptureTestSceneLocalized(string language, string file)
        {
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                CaptureTestScene(language, file);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        public static void CaptureTestSceneKazakh() => CaptureTestSceneLocalized(PlayerLocalizationTable.Kazakh, "player-testscene-kk.png");

        private static void CaptureTestScene(string language = null, string file = "player-testscene.png")
        {
            var scene = EditorSceneManager.OpenScene(PlayerContentBuilder.ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            if (language != null)
            {
                foreach (var labels in roots.SelectMany(g => g.GetComponentsInChildren<MobileControlLabels>(true)))
                {
                    labels.SetLanguage(language);
                    foreach (var l in labels.Labels)
                    {
                        if (l.text != null) Debug.Log($"PLAYER_REPORT LABEL {language} {l.key} = {l.text.text} font={(l.text.font != null ? l.text.font.name : "none")}");
                    }
                }
            }

            var orbit = roots.Select(g => g.GetComponentInChildren<ThirdPersonCamera>(true)).First(c => c != null);
            var heroVitals = roots.Select(g => g.GetComponentInChildren<PlayerVitals>(true)).First(c => c != null);
            var model = heroVitals.transform.Find("Model");

            var library = AssetDatabase.LoadAssetAtPath<WeaponVisualLibrary>(PlayerContentBuilder.WeaponLibraryPath);
            var socket = PlayerContentBuilder.FindDeep(model, "WeaponSocket");
            if (library.TryGet(CombatIds.Sword, out var entry)) WeaponVisualLibrary.Spawn(entry, socket);
            PlayerContentBuilder.LoadClips()["Idle"].SampleAnimation(model.gameObject, 0.4f);

            Physics.SyncTransforms();
            orbit.SnapBehindTarget();
            var cam = orbit.GetComponent<Camera>();

            foreach (var canvas in roots.SelectMany(g => g.GetComponentsInChildren<Canvas>(true)))
            {
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; // overlay canvases are not drawn by Camera.Render
                canvas.worldCamera = cam;
                canvas.planeDistance = 0.3f;
            }

            Render(cam, file);
        }

        private static void Render(Camera cam, string file)
        {
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();
            cam.targetTexture = rt;
            cam.aspect = Width / (float)Height;
            Canvas.ForceUpdateCanvases();
            cam.Render(); // warm-up: the first frame after loading materials can use stale per-material data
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

            var path = OutPath(file);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log($"PLAYER_REPORT SCREENSHOT {path} avgBrightness={brightness:F3}");
        }

        private static Texture2D ReadBack(RenderTexture rt)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            return tex;
        }

        private static float Brightness(Texture2D tex)
        {
            var pixels = tex.GetPixels32();
            long sum = 0;
            for (var i = 0; i < pixels.Length; i += 97) sum += pixels[i].r + pixels[i].g + pixels[i].b;
            var samples = (pixels.Length + 96) / 97;
            return sum / (samples * 3f * 255f);
        }
    }
}
