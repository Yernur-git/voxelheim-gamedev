using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Voxelheim.Dungeons;
using Voxelheim.World.Testing;

namespace Voxelheim.World.EditorTools
{
    /// <summary>
    /// Renders review screenshots (1280x720) of the built scenes into &lt;project&gt;/Logs/Screenshots/world-*.png.
    /// Stub enemies are spawned in memory only for the picture; scenes are not saved afterwards.
    /// Batch: -executeMethod Voxelheim.World.EditorTools.WorldScreenshots.CaptureAll
    /// </summary>
    public static class WorldScreenshots
    {
        private const int Width = 1280;
        private const int Height = 720;

        [MenuItem("Voxelheim/World/Capture Screenshots")]
        public static void CaptureAll()
        {
            var dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "Screenshots");
            Directory.CreateDirectory(dir);
            var sky = new Color(0.55f, 0.76f, 0.95f);

            EditorSceneManager.OpenScene(WorldBuild.OverworldScene, OpenSceneMode.Single);
            var enc = Object.FindAnyObjectByType<StubEnemyEncounters>();
            var zone = Object.FindAnyObjectByType<EnemySpawnZone>();
            if (enc != null && zone != null)
            {
                var n = 0;
                foreach (Transform p in zone.transform)
                {
                    if (n++ < 3) enc.TryActivate(new Core.EncounterRequest(Core.EncounterIds.Create(zone.SpawnId, n), WorldIds.GoblinRaider, p.position, p.rotation));
                }
            }

            RenderSettings.fog = false; // distance fog is tuned for the follow camera, not for far review shots
            Shot(dir, "world-village-overview", new Vector3(4f, 30f, -10f), new Vector3(31f, 2f, 30f), 50f, sky);
            RenderSettings.fog = true;
            Shot(dir, "world-village-closeup", new Vector3(30.5f, 4.6f, 16.5f), new Vector3(32f, 1.9f, 27.5f), 55f, sky);
            Shot(dir, "world-forest-resources", new Vector3(25f, 6.5f, 31f), new Vector3(13f, 2f, 44f), 55f, sky);
            RenderSettings.fog = false;
            Shot(dir, "world-topdown", new Vector3(30f, 90f, 30f), new Vector3(30f, 0f, 30.01f), 0f, sky, 31f);

            EditorSceneManager.OpenScene(WorldBuild.FloorScene, OpenSceneMode.Single);
            var rig = Object.FindAnyObjectByType<StandaloneTestRig>(FindObjectsInactive.Include);
            if (rig != null) rig.transform.GetChild(0).gameObject.SetActive(true); // its light, stub enemies and player
            var floor = Object.FindAnyObjectByType<DungeonFloor>();
            var denc = Object.FindAnyObjectByType<StubEnemyEncounters>();
            if (floor != null && denc != null)
            {
                foreach (var slot in new[] { "guard_1", "guard_2", "guard_3" })
                {
                    var point = floor.transform.Find("Points/Slot_" + slot);
                    if (point != null) denc.TryActivate(new Core.EncounterRequest(floor.EncounterIdFor(slot), WorldIds.SkeletonGuard, point.position, point.rotation));
                }
            }

            var o = WorldBuild.FloorOffset;
            var dark = new Color(0.08f, 0.08f, 0.11f);
            Shot(dir, "dungeon-floor1", o + new Vector3(10f, 13f, 15f), o + new Vector3(0f, 0f, 31f), 55f, dark);
            Shot(dir, "dungeon-floor1-topdown", o + new Vector3(0f, 80f, 24f), o + new Vector3(0f, 0f, 24.01f), 0f, dark, 26f);
            WorldBuild.Report("SCREENSHOTS_DONE dir=" + dir);
        }

        private static void Shot(string dir, string name, Vector3 pos, Vector3 lookAt, float fov, Color background, float orthoSize = 0f)
        {
            var go = new GameObject("ScreenshotCamera");
            var cam = go.AddComponent<Camera>();
            go.transform.position = pos;
            go.transform.LookAt(lookAt);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.farClipPlane = 250f;
            cam.nearClipPlane = 0.1f;
            if (orthoSize > 0f)
            {
                cam.orthographic = true;
                cam.orthographicSize = orthoSize;
            }
            else cam.fieldOfView = fov;

            foreach (var label in Object.FindObjectsByType<WorldLabel>(FindObjectsInactive.Exclude)) label.FaceCamera(cam);

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render(); // warm-up: the first batch-mode render after opening a scene drew every material with one colour
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            var path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());

            var pixels = tex.GetPixels32();
            double sum = 0;
            for (var i = 0; i < pixels.Length; i += 97) sum += (pixels[i].r + pixels[i].g + pixels[i].b) / 3.0;
            WorldBuild.Report($"SCREENSHOT {path} avgBrightness={sum / (pixels.Length / 97.0):F1}");

            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
