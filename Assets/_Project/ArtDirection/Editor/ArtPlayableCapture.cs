using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Voxelheim.Combat;
using Voxelheim.Player;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Art Direction v2: still screenshots of the ArtPlayable scene from the editor (world views and in-engine
    /// character sheets of the AD prefab variants). Temporary cameras and actors are never saved into the scene.
    /// Gameplay frames, the video and runtime numbers come from the PlayMode capture test.
    /// </summary>
    public static class ArtPlayableCapture
    {
        private const int Width = 1920;
        private const int Height = 1080;

        private static Vector3 B2U(float x, float y, float z) => ArtPlayableBuilder.B2U(x, y, z);

        [MenuItem("Voxelheim/Art Direction/Capture ArtPlayable Stills (v2)")]
        public static void CaptureEditorShots()
        {
            EditorSceneManager.OpenScene(ArtPlayableBuilder.ScenePath, OpenSceneMode.Single);
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var temp = new List<GameObject>();
            try
            {
                Object.FindAnyObjectByType<ArtPreviewEnvironment>()?.Apply();
                var gameCam = Camera.main;
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.enabled = false;

                Shot(temp, "unity2_panorama.png", B2U(-27f, -36f, 21f), B2U(3f, 3f, 1f), 40f);
                Shot(temp, "unity2_village.png", B2U(2.6f, -3.4f, 4.4f), B2U(6.5f, 7.5f, 3.6f), 44f);
                Shot(temp, "unity2_camp.png", B2U(5.0f, -21.5f, 6.5f), B2U(14f, -13f, 1.6f), 42f);
                Shot(temp, "unity2_depth.png", B2U(-2f, 18f, 7.5f), B2U(-30f, 60f, 10f), 52f);
                Shot(temp, "unity2_forest.png", B2U(-6f, 6f, 4.2f), B2U(-21f, 19f, 4.5f), 48f);

                // The game camera at its start pose (ThirdPersonCamera: pivot + distance behind, start pitch).
                var hero = GameObject.Find("PlayerHero_AD") ?? Object.FindAnyObjectByType<PlayerMotor>().gameObject;
                var rot = Quaternion.Euler(ArtPlayableBuilder.CameraStartPitch, hero.transform.eulerAngles.y, 0f);
                var pivot = hero.transform.position + Vector3.up * ArtPlayableBuilder.CameraPivotHeight;
                var gpos = pivot - rot * Vector3.forward * ArtPlayableBuilder.CameraDistance;
                Shot(temp, "unity2_game_camera_start.png", gpos, gpos + rot * Vector3.forward, gameCam != null ? gameCam.fieldOfView : 60f);

                // Character sheets: AD prefab variants in the bind pose, AD sword in the hand socket, in the scene light.
                var details = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name.StartsWith("AD_Detail", StringComparison.Ordinal)).ToArray();
                foreach (var r in details) r.enabled = false; // grass tufts would hide the feet on the sheets
                var stage = ArtPlayableBuilder.Ground(B2U(1.8f, -6.8f, 0f));
                var heroActor = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArtPlayableBuilder.HeroVariantPath));
                temp.Add(heroActor);
                heroActor.transform.SetPositionAndRotation(stage, Quaternion.Euler(0f, 160f, 0f));
                var attachment = heroActor.GetComponent<WeaponAttachment>();
                var lib = (WeaponVisualLibrary)new SerializedObject(attachment).FindProperty("library").objectReferenceValue;
                if (lib.TryGet(CombatIds.Sword, out var sword)) WeaponVisualLibrary.Spawn(sword, attachment.Socket);
                var gobStage = stage + heroActor.transform.right * 2.6f;
                var gob = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArtPlayableBuilder.GoblinVariantPath));
                temp.Add(gob);
                gob.transform.SetPositionAndRotation(gobStage, Quaternion.Euler(0f, 160f, 0f));
                foreach (var (label, yaw) in new[] { ("front", 0f), ("threequarter", -35f), ("side", -90f), ("back", 180f) })
                {
                    Orbit(temp, heroActor.transform, yaw, 5.2f, 1.25f, 1.0f, 30f, $"unity2_hero_{label}.png", gob);
                    Orbit(temp, gob.transform, yaw, 4.4f, 1.0f, 0.75f, 30f, $"unity2_goblin_{label}.png", heroActor);
                }

                Orbit(temp, heroActor.transform, 10f, 2.2f, 1.62f, 1.55f, 28f, "unity2_hero_face.png", gob);
                Orbit(temp, gob.transform, -12f, 2.3f, 1.2f, 1.1f, 28f, "unity2_goblin_face.png", heroActor);

                var stats = ArtPlayableBuilder.SceneStats();
                File.WriteAllText(Path.Combine(ArtPlayableBuilder.ReviewDir, "stats_unity_v2.txt"), stats);
                Debug.Log("ARTDIR2 STATS\n" + stats);
            }
            finally
            {
                foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
                ShaderUtil.allowAsyncCompilation = async;
            }

            Debug.Log("ARTDIR2 CAPTURE_DONE");
        }

        private static Camera NewCamera(List<GameObject> temp, Vector3 pos, Vector3 target, float fov)
        {
            var go = new GameObject("TempShot");
            temp.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 1300f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            go.transform.position = pos;
            go.transform.LookAt(target);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            return cam;
        }

        private static void Shot(List<GameObject> temp, string file, Vector3 pos, Vector3 target, float fov)
        {
            Render(NewCamera(temp, pos, target, fov), file);
        }

        private static void Orbit(List<GameObject> temp, Transform target, float yaw, float distance, float height, float lookHeight, float fov, string file, GameObject hide)
        {
            var dir = Quaternion.Euler(0f, yaw, 0f) * target.forward;
            hide.SetActive(false);
            Render(NewCamera(temp, target.position + dir * distance + Vector3.up * height, target.position + Vector3.up * lookHeight, fov), file);
            hide.SetActive(true);
        }

        public static void Render(Camera cam, string file)
        {
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            rt.Create();
            cam.targetTexture = rt;
            cam.aspect = Width / (float)Height;
            cam.Render();
            cam.Render();
            var tex = ReadBack(rt);
            if (Brightness(tex) < 0.02f)
            {
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                {
                    RenderPipeline.SubmitRenderRequest(cam, request);
                    Object.DestroyImmediate(tex);
                    tex = ReadBack(rt);
                }
            }

            Directory.CreateDirectory(ArtPlayableBuilder.ReviewDir);
            var path = Path.Combine(ArtPlayableBuilder.ReviewDir, file);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log($"ARTDIR2 SHOT {path} brightness={Brightness(tex):F3}");
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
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
    }
}
