#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Persistence;
using Voxelheim.Player;
using Voxelheim.UI;
using Voxelheim.World;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Repeatable performance profile of Game.unity for the before/after comparison of the final polish stage.
    /// Runs only when VOXELHEIM_PROFILE is set (its value is the label, e.g. "before"); writes
    /// Logs/profile/&lt;label&gt;.md and .json. EDITOR numbers (batch-mode editor, explicit camera renders into a
    /// 1920×1080 target): useful to compare two versions on the same machine, NOT the performance of an Android phone.
    /// </summary>
    public class PerformanceProfileTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Game.unity";
        private const int Frames = 240;
        private const string Raider = "enemy.goblin_raider";

        private sealed class Scenario
        {
            public string name;
            public double mainMedianMs, mainP95Ms, renderMedianMs, renderP95Ms, gpuSyncMedianMs, gpuSyncP95Ms;
            public double batches, setPass, drawCalls, triangles, shadowCasters;
            public double gcAllocPerFrameBytes;
            public int framesWithGcAlloc;
            public double usedMemoryMb, gcReservedMb;
            public int activeEnemies;
        }

        [UnityTest]
        public IEnumerator Profile_game_scene()
        {
            var label = Environment.GetEnvironmentVariable("VOXELHEIM_PROFILE");
            if (string.IsNullOrEmpty(label)) Assert.Ignore("Set VOXELHEIM_PROFILE=<label> to run the performance profile.");

            var tempDir = Path.Combine(Path.GetTempPath(), "VoxelheimProfile_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var results = new List<Scenario>();
            var notes = new List<string>();
            var asyncCompile = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var quality = UseQualityLevel(notes);
            var wantedLevel = QualitySettings.GetQualityLevel();
            try
            {
                var load = Stopwatch.StartNew();
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                notes.Add($"Game.unity load (editor play mode): {load.Elapsed.TotalMilliseconds:F0} ms");

                var save = Object.FindAnyObjectByType<SaveCoordinatorBehaviour>();
                SetField(save, "saveFileName", Path.Combine(tempDir, "profile_save.json"));
                SetField(save, "_coordinator", null);

                // Since the final polish stage the game applies its own graphics settings when it loads (preset,
                // FPS limit): use the game's settings service so the chosen level stays in effect, without FPS cap.
                var settings = Object.FindAnyObjectByType<Voxelheim.Services.GameSettingsService>();
                if (settings != null)
                {
                    var preset = Array.IndexOf(new[] { "Low", "Medium", "High" }, QualitySettings.names[wantedLevel]);
                    if (preset >= 0) settings.SetGraphicsPreset(preset);
                    settings.SetFpsLimit(SettingsData.FpsUnlimited);
                    yield return null;
                    notes.Add($"game settings: preset {preset}, FPS unlimited -> level {QualitySettings.names[QualitySettings.GetQualityLevel()]}, pipeline {(QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline.name : "default")}, targetFrameRate {Application.targetFrameRate}");
                }

                var ui = Object.FindAnyObjectByType<GameUIController>();
                // Main menu: the 3D camp (MenuCamp.unity, additive) is shown behind the menu since the final polish stage.
                var campDeadline = Time.realtimeSinceStartup + 20f;
                while (Voxelheim.Core.MenuStage.Current == null && Time.realtimeSinceStartup < campDeadline) yield return null;
                if (Voxelheim.Core.MenuStage.Current != null)
                {
                    for (var i = 0; i < 60; i++) yield return null;
                    var menuCam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
                    yield return Measure("main menu camp", menuCam, Object.FindAnyObjectByType<PlayerVitals>(), null, results);
                }
                else notes.Add("main menu camp: no menu stage in this build (before the final polish stage)");

                ui.BeginNewGame();
                yield return null;
                ui.ConfirmRace("race.human");
                yield return WaitFor(() => ui.State == UIState.Hud, 15f);
                for (var i = 0; i < 30; i++) yield return null;

                var player = Object.FindAnyObjectByType<PlayerVitals>();
                var cam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
                var encounters = Object.FindAnyObjectByType<EncounterManager>();
                var travel = Object.FindAnyObjectByType<FloorTravel>();
                Assert.IsNotNull(player);
                Assert.IsNotNull(cam);

                yield return Measure("village (spawn, idle)", cam, player, encounters, results);
                notes.Add("village frame triangles by group (main + shadow pass, one render): " + TriangleBreakdown(cam));

                // Six goblin raiders fighting the hero in the open (the hero is kept alive).
                var origin = player.transform.position;
                for (var i = 0; i < 6; i++)
                {
                    var angle = i * Mathf.PI * 2f / 6f;
                    var pos = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 6f;
                    encounters.TryActivate(new EncounterRequest(EncounterIds.Create("spawn.profile_raider", i + 1), Raider, pos, Quaternion.identity));
                }

                for (var i = 0; i < 60; i++) yield return null;
                yield return Measure("overworld combat (6 goblins)", cam, player, encounters, results);
                for (var i = 0; i < 6; i++) encounters.Deactivate(EncounterIds.Create("spawn.profile_raider", i + 1));
                yield return null;

                foreach (var floor in new[] { "floor.ruins_1", "floor.ruins_2", "floor.ruins_3" })
                {
                    var sw = Stopwatch.StartNew();
                    Assert.IsTrue(travel.EnterFloor(floor), "enter " + floor);
                    yield return WaitFor(() => Object.FindObjectsByType<Dungeons.DungeonFloor>(FindObjectsSortMode.None).Any(f => f.FloorId == floor), 30f);
                    for (var i = 0; i < 10; i++) yield return null;
                    notes.Add($"{floor} enter until loaded: {sw.Elapsed.TotalMilliseconds:F0} ms (editor, additive)");
                    for (var i = 0; i < 90; i++) yield return null;
                    yield return Measure(floor + " (enemies active)", cam, player, encounters, results);
                    travel.ExitFloor(true);
                    for (var i = 0; i < 20; i++) yield return null;
                }

                yield return PoolBenchmark(encounters, notes);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncCompile;
                QualitySettings.SetQualityLevel(quality, true);
            }

            Write(label, results, notes);
            try { Directory.Delete(tempDir, true); } catch (IOException) { }
        }

        /// <summary>
        /// Which profiler samples allocate managed memory every frame (village idle and goblin combat), from the
        /// editor profiler's hierarchy (deepest samples with GC alloc). Writes Logs/profile/&lt;label&gt;-gc.md.
        /// </summary>
        [UnityTest]
        public IEnumerator Find_per_frame_gc_allocations()
        {
            var label = Environment.GetEnvironmentVariable("VOXELHEIM_PROFILE");
            if (string.IsNullOrEmpty(label)) Assert.Ignore("Set VOXELHEIM_PROFILE=<label> to run the performance profile.");
            var tempDir = Path.Combine(Path.GetTempPath(), "VoxelheimProfileGc_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var save = Object.FindAnyObjectByType<SaveCoordinatorBehaviour>();
            SetField(save, "saveFileName", Path.Combine(tempDir, "profile_save.json"));
            SetField(save, "_coordinator", null);
            var ui = Object.FindAnyObjectByType<GameUIController>();
            ui.BeginNewGame();
            yield return null;
            ui.ConfirmRace("race.human");
            yield return WaitFor(() => ui.State == UIState.Hud, 15f);
            for (var i = 0; i < 30; i++) yield return null;
            var player = Object.FindAnyObjectByType<PlayerVitals>();
            var encounters = Object.FindAnyObjectByType<EncounterManager>();
            for (var i = 0; i < 4; i++)
            {
                var pos = player.transform.position + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 5f;
                encounters.TryActivate(new EncounterRequest(EncounterIds.Create("spawn.profile_gc", i + 1), Raider, pos, Quaternion.identity));
            }

            for (var i = 0; i < 30; i++) yield return null;
            var poolCycles = Environment.GetEnvironmentVariable("VOXELHEIM_PROFILE_GC") == "pool";
            ProfilerDriver.ClearAllFrames();
            ProfilerDriver.profileEditor = false;
            ProfilerDriver.enabled = true;
            for (var i = 0; i < 120; i++)
            {
                if (poolCycles)
                {
                    var id = EncounterIds.Create("spawn.profile_gcpool", i % 2 + 1);
                    if (encounters.IsActive(id)) encounters.Deactivate(id);
                    else encounters.TryActivate(new EncounterRequest(id, Raider, player.transform.position + Vector3.right * 8f, Quaternion.identity));
                }

                yield return null;
                if (player.CombatVitals.Health < player.CombatVitals.MaxHealth * 0.6f)
                    player.CombatVitals.Restore(player.CombatVitals.MaxHealth, player.CombatVitals.MaxMana);
            }

            ProfilerDriver.enabled = false;
            var totals = new Dictionary<string, (long bytes, int frames)>();
            var first = ProfilerDriver.firstFrameIndex;
            var last = ProfilerDriver.lastFrameIndex;
            var frameCount = 0;
            for (var f = Math.Max(first, last - 100); f <= last; f++)
            {
                using (var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                           HierarchyFrameDataView.columnGcMemory, false))
                {
                    if (view == null || !view.valid) continue;
                    frameCount++;
                    var seen = new HashSet<string>();
                    Walk(view, view.GetRootItemID(), "", totals, seen);
                }
            }

            var md = new StringBuilder();
            md.AppendLine($"# Per-frame GC allocations: {label}");
            md.AppendLine();
            md.AppendLine($"Editor play mode, village with 4 goblins fighting the hero, {frameCount} profiled frames. Deepest samples that allocate (self GC alloc), sorted by bytes per frame.");
            md.AppendLine();
            md.AppendLine("| Sample path | Bytes per frame | Frames allocating |");
            md.AppendLine("|---|---|---|");
            foreach (var kv in totals.OrderByDescending(k => k.Value.bytes).Take(40))
                md.AppendLine($"| {kv.Key} | {kv.Value.bytes / (double)Math.Max(1, frameCount):F0} | {kv.Value.frames} |");
            var dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "profile");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, label + (poolCycles ? "-gc-pool.md" : "-gc.md")), md.ToString());
            Debug.Log("PROFILE GC written\n" + md);
            for (var i = 0; i < 4; i++) encounters.Deactivate(EncounterIds.Create("spawn.profile_gc", i + 1));
            try { Directory.Delete(tempDir, true); } catch (IOException) { }
        }

        private static void Walk(HierarchyFrameDataView view, int id, string path, Dictionary<string, (long bytes, int frames)> totals, HashSet<string> seen)
        {
            var children = new List<int>();
            view.GetItemChildren(id, children);
            long childGc = 0;
            foreach (var c in children)
            {
                childGc += (long)view.GetItemColumnDataAsSingle(c, HierarchyFrameDataView.columnGcMemory);
                var name = view.GetItemName(c);
                Walk(view, c, path.Length == 0 ? name : path + " > " + name, totals, seen);
            }

            if (id == view.GetRootItemID()) return;
            var own = (long)view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnGcMemory) - childGc;
            if (own <= 0) return;
            var key = ShortPath(path);
            totals.TryGetValue(key, out var t);
            totals[key] = (t.bytes + own, t.frames + (seen.Add(key) ? 1 : 0));
        }

        private static string ShortPath(string path)
        {
            var parts = path.Split(new[] { " > " }, StringSplitOptions.None);
            return string.Join(" > ", parts.Skip(Math.Max(0, parts.Length - 3)));
        }

        private static IEnumerator Measure(string name, Camera cam, PlayerVitals player, EncounterManager encounters, List<Scenario> results)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var px = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            var used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory", 1);
            var reserved = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Reserved Memory", 1);
            var names = new[] { "Batches Count", "SetPass Calls Count", "Draw Calls Count", "Triangles Count", "Shadow Casters Count" };
            var render = names.Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Render, n)).ToArray();
            var mainMs = new List<double>();
            var renderMs = new List<double>();
            var syncMs = new List<double>();
            var counters = new double[names.Length];
            double gcSum = 0;
            var gcFrames = 0;
            var sw = new Stopwatch();
            var prevTarget = cam.targetTexture;
            try
            {
                for (var f = 0; f < Frames + 10; f++)
                {
                    yield return null;
                    if (player != null && player.CombatVitals.Health < player.CombatVitals.MaxHealth * 0.6f)
                        player.CombatVitals.Restore(player.CombatVitals.MaxHealth, player.CombatVitals.MaxMana);
                    cam.targetTexture = rt;
                    var before = render.Select(r => r.CurrentValue).ToArray();
                    sw.Restart();
                    cam.Render();
                    var renderTime = sw.Elapsed.TotalMilliseconds;
                    RenderTexture.active = rt;
                    px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                    px.Apply();
                    RenderTexture.active = null;
                    var syncTime = sw.Elapsed.TotalMilliseconds;
                    cam.targetTexture = prevTarget;
                    if (f < 10) continue; // warm-up
                    mainMs.Add(main.LastValue / 1e6);
                    renderMs.Add(renderTime);
                    syncMs.Add(syncTime);
                    for (var i = 0; i < names.Length; i++) counters[i] += render[i].CurrentValue - before[i];
                    gcSum += gc.LastValue;
                    if (gc.LastValue > 0) gcFrames++;
                }

                results.Add(new Scenario
                {
                    name = name + " [" + QualitySettings.names[QualitySettings.GetQualityLevel()] + (Application.targetFrameRate > 0 ? ", fps cap " + Application.targetFrameRate : "") + "]",
                    mainMedianMs = Pct(mainMs, 0.5), mainP95Ms = Pct(mainMs, 0.95),
                    renderMedianMs = Pct(renderMs, 0.5), renderP95Ms = Pct(renderMs, 0.95),
                    gpuSyncMedianMs = Pct(syncMs, 0.5), gpuSyncP95Ms = Pct(syncMs, 0.95),
                    batches = counters[0] / Frames, setPass = counters[1] / Frames, drawCalls = counters[2] / Frames,
                    triangles = counters[3] / Frames, shadowCasters = counters[4] / Frames,
                    gcAllocPerFrameBytes = gcSum / Frames, framesWithGcAlloc = gcFrames,
                    usedMemoryMb = used.LastValue / 1048576.0, gcReservedMb = reserved.LastValue / 1048576.0,
                    activeEnemies = encounters != null ? encounters.ActiveEncounterIds.Count() : 0,
                });
            }
            finally
            {
                cam.targetTexture = prevTarget;
                main.Dispose();
                gc.Dispose();
                used.Dispose();
                reserved.Dispose();
                foreach (var r in render) r.Dispose();
                rt.Release();
                Object.Destroy(rt);
                Object.Destroy(px);
            }
        }

        /// <summary>
        /// Pooling: 40 spawn/despawn cycles of a goblin raider through the encounter pool versus Instantiate/Destroy
        /// of the same prefab (one cycle per frame), managed allocations and time per cycle.
        /// </summary>
        private static IEnumerator PoolBenchmark(EncounterManager encounters, List<string> notes)
        {
            const int cycles = 40;
            var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            var spawnAt = new Vector3(5f, 0f, 5f);
            try
            {
                // Warm both paths once.
                encounters.TryActivate(new EncounterRequest(EncounterIds.Create("spawn.profile_pool", 999), Raider, spawnAt, Quaternion.identity));
                yield return null;
                encounters.Deactivate(EncounterIds.Create("spawn.profile_pool", 999));
                yield return null;

                double pooledMs = 0, pooledGc = 0;
                var sw = new Stopwatch();
                for (var i = 0; i < cycles; i++)
                {
                    sw.Restart();
                    encounters.TryActivate(new EncounterRequest(EncounterIds.Create("spawn.profile_pool", i + 1), Raider, spawnAt, Quaternion.identity));
                    encounters.Deactivate(EncounterIds.Create("spawn.profile_pool", i + 1));
                    pooledMs += sw.Elapsed.TotalMilliseconds;
                    yield return null;
                    pooledGc += gc.LastValue;
                }

                var prefab = FindRaiderPrefab();
                double rawMs = 0, rawGc = 0;
                if (prefab != null)
                {
                    var warm = Object.Instantiate(prefab, spawnAt, Quaternion.identity);
                    Object.Destroy(warm);
                    yield return null;
                    for (var i = 0; i < cycles; i++)
                    {
                        sw.Restart();
                        var go = Object.Instantiate(prefab, spawnAt, Quaternion.identity);
                        Object.Destroy(go);
                        rawMs += sw.Elapsed.TotalMilliseconds;
                        yield return null;
                        rawGc += gc.LastValue;
                    }
                }

                notes.Add($"pooling, {cycles} spawn+despawn cycles of {Raider}: pool {pooledMs / cycles:F3} ms and {pooledGc / cycles / 1024:F1} KB GC per cycle; " +
                          (prefab != null ? $"Instantiate+Destroy {rawMs / cycles:F3} ms (+ deferred destroy) and {rawGc / cycles / 1024:F1} KB GC per cycle" : "prefab not found"));
            }
            finally
            {
                gc.Dispose();
            }
        }

        /// <summary>Triangles of one render with groups of renderers switched off in turn.</summary>
        private static string TriangleBreakdown(Camera cam)
        {
            var rt = new RenderTexture(1920, 1080, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            long Render()
            {
                var before = tris.CurrentValue;
                cam.Render();
                return tris.CurrentValue - before;
            }

            var parts = new List<string>();
            var all = Render();
            parts.Add($"all={all:N0}");
            var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (data != null)
            {
                var shadows = data.renderShadows;
                data.renderShadows = false;
                parts.Add($"withoutShadowPass={Render():N0}");
                data.renderShadows = shadows;
            }

            foreach (var (name, prefixes) in new[]
                     {
                         ("trees", new[] { "AD_Tree" }), ("houses", new[] { "AD_House" }), ("grass+flowers", new[] { "AD_GDetail", "AD_Detail" }),
                         ("terrain", new[] { "AD_Terrain", "AD_GameTerrain", "AD_Ground" }), ("mountains+hills", new[] { "AD_Mountains", "AD_FarHills" }),
                         ("bushes", new[] { "AD_Bush" }), ("rocks", new[] { "AD_Boulder", "AD_Rock", "AD_Stone" }), ("fences", new[] { "AD_Fence" }),
                     })
            {
                var off = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => r.enabled && prefixes.Any(p => r.name.StartsWith(p, StringComparison.Ordinal))).ToList();
                foreach (var r in off) r.enabled = false;
                parts.Add($"{name}={all - Render():N0} ({off.Count} renderers)");
                foreach (var r in off) r.enabled = true;
            }

            var skinned = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled).ToList();
            foreach (var r in skinned) r.enabled = false;
            parts.Add($"skinned characters={all - Render():N0} ({skinned.Count})");
            foreach (var r in skinned) r.enabled = true;
            cam.targetTexture = prev;
            tris.Dispose();
            rt.Release();
            Object.Destroy(rt);
            return string.Join(", ", parts);
        }

        /// <summary>
        /// Switches to the quality level named by VOXELHEIM_PROFILE_QUALITY (default: the Android default level,
        /// "Medium" since the Low/Medium/High tiers; "Mobile" before); returns the previous level.
        /// </summary>
        private static int UseQualityLevel(List<string> notes)
        {
            var previous = QualitySettings.GetQualityLevel();
            var wanted = Environment.GetEnvironmentVariable("VOXELHEIM_PROFILE_QUALITY");
            if (string.IsNullOrEmpty(wanted)) wanted = "Medium";
            var index = Array.IndexOf(QualitySettings.names, wanted);
            Assert.GreaterOrEqual(index, 0, "quality level " + wanted + " exists: " + string.Join(", ", QualitySettings.names));
            QualitySettings.SetQualityLevel(index, true);
            var rp = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline.name : "default";
            notes.Add($"quality level {wanted} (render pipeline asset {rp}), shadow distance {QualitySettings.shadowDistance}, LOD bias {QualitySettings.lodBias}");
            return previous;
        }

        private static GameObject FindRaiderPrefab()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:EnemyDefinition"))
            {
                var def = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (def != null && def.Id == Raider) return def.Prefab;
            }

            return null;
        }

        private static void Write(string label, List<Scenario> results, List<string> notes)
        {
            var dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "profile");
            Directory.CreateDirectory(dir);
            var md = new StringBuilder();
            md.AppendLine($"# Performance profile: {label}");
            md.AppendLine();
            md.AppendLine($"Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}, {DateTime.Now:yyyy-MM-dd HH:mm}. " +
                          $"Batch-mode EDITOR, explicit camera renders into 1920×1080; {Frames} frames per scenario. Not Android numbers.");
            md.AppendLine();
            md.AppendLine("| Scenario | Main thread ms (median / p95) | Render CPU ms (median / p95) | Render + GPU sync ms (median / p95) | Batches | SetPass | Draw calls | Triangles | Shadow casters | GC alloc / frame | Frames with GC | Used MB | Enemies |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var s in results)
                md.AppendLine($"| {s.name} | {s.mainMedianMs:F2} / {s.mainP95Ms:F2} | {s.renderMedianMs:F2} / {s.renderP95Ms:F2} | {s.gpuSyncMedianMs:F2} / {s.gpuSyncP95Ms:F2} | {s.batches:F0} | {s.setPass:F0} | {s.drawCalls:F0} | {s.triangles:N0} | {s.shadowCasters:F0} | {s.gcAllocPerFrameBytes / 1024:F2} KB | {s.framesWithGcAlloc}/{Frames} | {s.usedMemoryMb:F0} | {s.activeEnemies} |");
            md.AppendLine();
            foreach (var n in notes) md.AppendLine("- " + n);
            File.WriteAllText(Path.Combine(dir, label + ".md"), md.ToString());
            File.WriteAllText(Path.Combine(dir, label + ".json"), JsonUtility.ToJson(new Wrapper { label = label, scenarios = results.ToArray(), notes = notes.ToArray() }, true));
            Debug.Log("PROFILE written: " + Path.Combine(dir, label + ".md") + "\n" + md);
        }

        [Serializable]
        private sealed class Wrapper
        {
            public string label;
            public Scenario[] scenarios;
            public string[] notes;
        }

        private static double Pct(List<double> values, double p)
        {
            if (values.Count == 0) return 0;
            var s = values.OrderBy(v => v).ToList();
            return s[Math.Min(s.Count - 1, (int)(s.Count * p))];
        }

        private static IEnumerator WaitFor(Func<bool> condition, float timeout)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(condition(), "timed out");
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, name);
            f.SetValue(target, value);
        }
    }
}
#endif
