#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.ArtDirection.Polish;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Enemies.AI;
using Voxelheim.Enemies.Testing;
using Voxelheim.Player;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.PlayModeTests
{
    /// <summary>
    /// Final polish checks in ArtPlayable, filmed from the game camera:
    /// 1) the whole goblin camp at once: spacing around the hero with the engagement ring on and off;
    /// 2) the orbit camera in the forest, the village and at the rocks: sweeps around each spot, measuring
    ///    distance jumps and how often the hero is hidden, smoothing + foliage fade on and off.
    /// With VOXELHEIM_AD_FINAL = a folder, writes 60 fps frames of the "on" runs and a metrics file.
    /// </summary>
    public class FinalPolishTests
    {
        private const string ScenePath = "Assets/_Project/ArtDirection/Scenes/ArtPlayable.unity";
        private const int Fps = 60;
        private static readonly int DitherFadeId = Shader.PropertyToID("_DitherFade");

        private static Vector3 B2U(float x, float y) => new Vector3(-x, 0f, -y);
        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static string OutDir(string scenario)
        {
            var dir = Environment.GetEnvironmentVariable("VOXELHEIM_AD_FINAL");
            return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, scenario);
        }

        private static void Metric(string line)
        {
            Debug.Log("FINAL " + line);
            var dir = Environment.GetEnvironmentVariable("VOXELHEIM_AD_FINAL");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "metrics.txt"), line + Environment.NewLine);
        }

        private sealed class World
        {
            public PlayerController Controller;
            public PlayerMotor Motor;
            public MeleeAttacker Melee;
            public SpellCaster Caster;
            public PlayerVitals Vitals;
            public ThirdPersonCamera Orbit;
            public Camera Cam;
            public ArtPlayablePlayTests.FrameRecorder Recorder;
        }

        private static IEnumerator Load(World w, string record, bool enemies)
        {
            Time.captureFramerate = Fps;
            EngagementRing.Shared.Clear();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            for (var i = 0; i < 10; i++) yield return null;
            w.Controller = Object.FindAnyObjectByType<PlayerController>();
            w.Motor = w.Controller.GetComponent<PlayerMotor>();
            w.Melee = w.Controller.GetComponent<MeleeAttacker>();
            w.Caster = w.Controller.GetComponent<SpellCaster>();
            w.Vitals = w.Controller.GetComponent<PlayerVitals>();
            w.Orbit = Object.FindAnyObjectByType<ThirdPersonCamera>();
            w.Cam = w.Orbit.GetComponent<Camera>();
            w.Controller.enabled = false;
            if (!enemies)
            {
                foreach (var e in Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
                Object.FindAnyObjectByType<TestEncounterSpawner>().gameObject.SetActive(false);
            }

            w.Recorder = new GameObject("FinalRecorder").AddComponent<ArtPlayablePlayTests.FrameRecorder>();
            w.Recorder.Setup(w.Cam, record != null ? OutDir(record) : null);
        }

        private static Vector2 Stick(World w, Vector3 world)
        {
            if (world.sqrMagnitude < 1e-4f) return Vector2.zero;
            var local = Quaternion.Inverse(Quaternion.Euler(0f, w.Orbit.Yaw, 0f)) * Flat(world).normalized;
            return new Vector2(local.x, local.z);
        }

        private static readonly FieldInfo YawField = typeof(ThirdPersonCamera).GetField("_yaw", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SmoothField = typeof(ThirdPersonCamera).GetField("smoothObstacles", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SpreadField = typeof(EnemyController).GetField("spreadAroundTarget", BindingFlags.Instance | BindingFlags.NonPublic);

        private static Vector3 Ground(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore) ? hit.point + Vector3.up * 0.05f : p;
        }

        // ------------------------------------------------------------------ 1. a pack of goblins

        [UnityTest]
        public IEnumerator Pack_of_goblins_surrounds_the_hero_without_piling_up()
        {
            var results = new Dictionary<bool, (float minGap, float overlapShare, int sectors, int defeated)>();
            foreach (var spread in new[] { false, true })
            {
                var w = new World();
                yield return Load(w, spread ? "pack" : null, true);
                foreach (var e in Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Include, FindObjectsSortMode.None)) SpreadField.SetValue(e, spread);
                var spawner = Object.FindAnyObjectByType<TestEncounterSpawner>();
                typeof(TestEncounterSpawner).GetField("respawnDelay", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(spawner, 60f);
                var camp = B2U(14f, -13f);
                var start = Ground(camp + (Flat(B2U(-5.6f, -23f)) - camp).normalized * 4.5f);
                w.Motor.Teleport(start, Quaternion.LookRotation(Flat(camp - start)));
                YawField.SetValue(w.Orbit, Quaternion.LookRotation(Flat(camp - start)).eulerAngles.y);

                var gaps = new List<float>();
                var overlapFrames = 0;
                var crowdFrames = 0;
                var bestSectors = 0;
                var t0 = Time.time;
                var killedBefore = spawner.DefeatedCount;
                // phase A (4 s): the hero holds its ground and lets the pack come; phase B: fights back
                while (Time.time - t0 < 24f && spawner.DefeatedCount < killedBefore + 4)
                {
                    var pos = w.Motor.transform.position;
                    var near = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                        .Where(e => e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive && Vector3.Distance(Flat(e.Position), Flat(pos)) < 3.2f)
                        .ToList();
                    if (near.Count >= 2)
                    {
                        crowdFrames++;
                        var min = float.MaxValue;
                        for (var i = 0; i < near.Count; i++)
                        for (var j = i + 1; j < near.Count; j++)
                            min = Mathf.Min(min, Vector3.Distance(Flat(near[i].Position), Flat(near[j].Position)));
                        gaps.Add(min);
                        if (min < 0.6f) overlapFrames++;
                        var sectors = near.Select(e => Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(e.Position.x - pos.x, e.Position.z - pos.z) * Mathf.Rad2Deg + 22.5f, 360f) / 45f)).Distinct().Count();
                        bestSectors = Mathf.Max(bestSectors, sectors);
                    }

                    var input = Vector2.zero;
                    if (Time.time - t0 > 4f)
                    {
                        var target = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                            .Where(e => e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive)
                            .OrderBy(e => (e.Position - pos).sqrMagnitude).FirstOrDefault();
                        if (target != null)
                        {
                            var to = Flat(target.Position - pos);
                            if (to.magnitude > 1.7f) input = Stick(w, to);
                            else
                            {
                                w.Motor.FaceDirection(to);
                                w.Melee.TryAttack();
                            }
                        }
                    }

                    if (w.Vitals.Vitals.Health < w.Vitals.Stats.MaxHealth * 0.4f) w.Caster.TryCastHeal();
                    w.Motor.SetMoveInput(input);
                    yield return null;
                }

                gaps.Sort();
                var median = gaps.Count > 0 ? gaps[gaps.Count / 2] : 0f;
                var share = crowdFrames > 0 ? overlapFrames / (float)crowdFrames : 0f;
                var defeated = spawner.DefeatedCount - killedBefore;
                results[spread] = (median, share, bestSectors, defeated);
                Metric($"pack spread={(spread ? "on " : "off")} frames_with_2+_near={crowdFrames} median_min_gap_m={median:F2} " +
                       $"overlap_frames(<0.6m)={share:P0} max_sectors_of_8={bestSectors} defeated={defeated} heroHP={w.Vitals.Vitals.Health:F0} recorded={w.Recorder.Frames}");
                Time.captureFramerate = 0;
            }

            Assert.Greater(results[true].defeated, 0, "the fight resolves");
            Assert.Less(results[true].overlapShare, 0.1f, "goblins keep apart with the ring");
            Assert.GreaterOrEqual(results[true].sectors, 3, "goblins come from several sides");
            Assert.GreaterOrEqual(results[true].minGap, results[false].minGap - 0.05f, "no worse than the plain chase");
        }

        // ------------------------------------------------------------------ 2. camera in forest, village, rocks

        private static Vector3 ForestSpot()
        {
            var trees = Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Where(g => g.name.StartsWith("AD_Tree", StringComparison.Ordinal))
                .Select(g => g.transform.position).ToList();
            // several spots share the top density and FindObjectsByType has no defined order: break the tie by
            // position so every run (and both camera modes) sweeps the same spot
            return trees.OrderByDescending(p => trees.Count(q => Vector3.Distance(Flat(p), Flat(q)) < 7f))
                .ThenBy(p => p.x).ThenBy(p => p.z).First();
        }

        private static (Vector3 center, float radius) Prop(string prefix, Vector3 near)
        {
            var r = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(m => m.name.StartsWith(prefix, StringComparison.Ordinal) && !m.name.EndsWith("_LOD1", StringComparison.Ordinal))
                .OrderBy(m => (Flat(m.bounds.center) - Flat(near)).sqrMagnitude).First();
            return (r.bounds.center, Mathf.Max(r.bounds.extents.x, r.bounds.extents.z));
        }

        [UnityTest]
        public IEnumerator Camera_keeps_the_hero_visible_in_forest_village_and_rocks()
        {
            var summary = new StringBuilder();
            var onJumps = 0;
            var offHidden = 0f;
            var onHidden = 0f;
            foreach (var smooth in new[] { false, true })
            {
                foreach (var place in new[] { "forest", "village", "rocks" })
                {
                    var w = new World();
                    yield return Load(w, smooth ? "camera_" + place : null, false);
                    SmoothField.SetValue(w.Orbit, smooth);
                    var fader = w.Cam.GetComponent<CameraOcclusionFader>();
                    if (fader != null) fader.enabled = smooth;
                    Vector3 center;
                    float radius;
                    if (place == "forest")
                    {
                        center = ForestSpot();
                        radius = 2.6f;
                    }
                    else
                    {
                        var prop = place == "village" ? Prop("AD_House", B2U(8f, 6.5f)) : Prop("AD_Boulder", B2U(14f, -13f));
                        center = prop.center;
                        radius = prop.radius + 1.6f;
                    }

                    // walk a circle around the spot while the camera yaw sweeps slowly the other way:
                    // trunks, walls and rocks cross the line of sight from every side
                    var angle = 0f;
                    var start = Ground(center + new Vector3(0f, 0f, -radius));
                    w.Motor.Teleport(start, Quaternion.identity);
                    YawField.SetValue(w.Orbit, 0f);
                    for (var i = 0; i < 20; i++) yield return null;
                    var prevDist = w.Orbit.CurrentDistance;
                    var maxStep = 0f;
                    var prevStep = 0f;
                    var jumps = 0;
                    var hidden = 0;
                    var frames = 0;
                    var block = new MaterialPropertyBlock();
                    var trace = new StringBuilder();
                    var trees = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                        .Where(m => m.name.StartsWith("AD_Tree", StringComparison.Ordinal)).ToArray();
                    var t0 = Time.time;
                    while (Time.time - t0 < 8f)
                    {
                        angle += 45f * Time.deltaTime;
                        var pos = w.Motor.transform.position;
                        var goal = center + Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, -radius);
                        w.Motor.SetMoveInput(Stick(w, Flat(goal - pos)) * 0.55f);
                        YawField.SetValue(w.Orbit, (float)YawField.GetValue(w.Orbit) - 30f * Time.deltaTime);
                        yield return null;

                        frames++;
                        var d = w.Orbit.CurrentDistance;
                        var step = Mathf.Abs(d - prevDist);
                        prevDist = d;
                        maxStep = Mathf.Max(maxStep, step);
                        // a snap lands in one frame: a big step followed by (almost) none; an ease decays gradually
                        if (prevStep > 1.0f && step < prevStep * 0.25f) jumps++;
                        prevStep = step;
                        trace.Append(d.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
                            .Append(w.Orbit.LastObstacleProbe.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
                            .Append(w.Orbit.LastObstacleProbe.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
                            .Append(Time.unscaledDeltaTime.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');

                        var cam = w.Cam.transform.position;
                        var chest = w.Motor.transform.position + Vector3.up * 1.1f;
                        var dir = chest - cam;
                        var len = dir.magnitude;
                        var blocked = Physics.Raycast(cam, dir / len, out var hit, len - 0.3f, ~0, QueryTriggerInteraction.Ignore) &&
                                      !hit.collider.transform.IsChildOf(w.Motor.transform);
                        if (!blocked)
                        {
                            foreach (var r in trees)
                            {
                                var b = r.bounds;
                                b.extents *= 0.7f; // canopy core
                                if (!b.IntersectRay(new Ray(cam, dir / len), out var at) || at > len - 0.3f) continue;
                                r.GetPropertyBlock(block);
                                if (block.GetFloat(DitherFadeId) < 0.4f)
                                {
                                    blocked = true;
                                    break;
                                }
                            }
                        }

                        if (blocked) hidden++;
                    }

                    w.Motor.SetMoveInput(Vector2.zero);
                    var traceDir = Environment.GetEnvironmentVariable("VOXELHEIM_AD_FINAL");
                    if (!string.IsNullOrEmpty(traceDir)) File.WriteAllText(Path.Combine(traceDir, $"trace_{place}_{(smooth ? "on" : "off")}.txt"), trace.ToString());
                    var hiddenShare = hidden / (float)Mathf.Max(1, frames);
                    var line = $"camera place={place} smooth={(smooth ? "on " : "off")} frames={frames} max_distance_step_m={maxStep:F2} snaps(>1m_in_one_frame)={jumps} hero_hidden={hiddenShare:P0} " +
                               $"faded_now={(fader != null ? fader.FadedCount : 0)} recorded={w.Recorder.Frames}";
                    Metric(line);
                    summary.AppendLine(line);
                    if (smooth)
                    {
                        onJumps += jumps;
                        onHidden += hiddenShare;
                    }
                    else offHidden += hiddenShare;

                    Time.captureFramerate = 0;
                }
            }

            Metric($"camera jumps_total_smooth_on={onJumps}");
            Debug.Log(summary.ToString());
            Assert.LessOrEqual(onHidden, offHidden + 0.01f, "the hero is hidden no more often than with the plain camera");
            Assert.Less(onHidden / 3f, 0.15f, "the hero stays visible most of the time");
            Assert.AreEqual(0, onJumps, "no single-frame camera snaps with smoothing");
        }
    }
}
#endif
