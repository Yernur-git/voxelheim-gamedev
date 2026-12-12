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
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Combat;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Testing;
using Voxelheim.Player;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.PlayModeTests
{
    /// <summary>
    /// Art Direction v2: plays the ArtPlayable scene with the EXISTING gameplay (PlayerHero prefab variant,
    /// goblin prefab variant, EncounterManager, NavMesh AI). An autopilot drives the hero through the same
    /// component methods PlayerController calls (PlayerMotor.SetMoveInput / TryDodge, MeleeAttacker.TryAttack,
    /// SpellCaster.TryCastFireball / TryCastHeal): walk the road, fight the goblin camp, heal.
    /// Asserts that movement, animator states, melee, spells, enemy AI, enemy attacks and defeats work.
    /// Simulation runs at a fixed 30 fps (Time.captureFramerate), so the result does not depend on the PC.
    ///
    /// Optional outputs (environment variable VOXELHEIM_ARTDIR_CAPTURE = a folder for video frames):
    /// JPG frames of the game camera (1280x720, for ffmpeg), stills and runtime numbers in Art/Review/ArtDirection_v2.
    /// </summary>
    public class ArtPlayablePlayTests
    {
        private const string ScenePath = "Assets/_Project/ArtDirection/Scenes/ArtPlayable.unity";
        private const string ReviewDir = "Art/Review/ArtDirection_v2";
        private const float MaxGameSeconds = 45f;

        private static Vector3 B2U(float x, float y) => new Vector3(-x, 0f, -y);

        // Road from the spawn to the goblin camp (Blender coordinates of artdir_world2.py ROADS).
        private static readonly Vector3[] Route = { B2U(-2.6f, -17.5f), B2U(2.6f, -10.6f), B2U(7.6f, -11.8f), B2U(10.5f, -12.4f) };

        // After the first wave: back to the junction and up the road to the village (the camp respawns meanwhile).
        private static readonly Vector3[] RouteHome = { B2U(4.0f, -9.0f), B2U(1.6f, -4.5f), B2U(3.6f, 0.4f), B2U(6.4f, 2.0f) };

        [UnityTest]
        public IEnumerator Hero_walks_and_clears_the_goblin_camp_with_the_new_visuals()
        {
            var frameDir = Environment.GetEnvironmentVariable("VOXELHEIM_ARTDIR_CAPTURE");
            var capture = !string.IsNullOrEmpty(frameDir);
            Time.captureFramerate = 30;
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                for (var i = 0; i < 10; i++) yield return null;

                var hero = Object.FindAnyObjectByType<PlayerController>();
                Assert.IsNotNull(hero, "hero in the scene");
                var root = hero.gameObject;
                Assert.IsFalse(root.transform.Find("Model").gameObject.activeSelf, "game model hidden in the AD variant");
                Assert.IsTrue(root.transform.Find("ModelPivot/ModelAD").gameObject.activeSelf, "AD model active");
                var motor = root.GetComponent<PlayerMotor>();
                var melee = root.GetComponent<MeleeAttacker>();
                var caster = root.GetComponent<SpellCaster>();
                var vitals = root.GetComponent<PlayerVitals>();
                var weapons = root.GetComponent<WeaponAttachment>();
                var heroAnimator = root.transform.Find("ModelPivot/ModelAD").GetComponent<Animator>();
                var orbit = Object.FindAnyObjectByType<ThirdPersonCamera>();
                var cam = orbit.GetComponent<Camera>();
                var spawner = Object.FindAnyObjectByType<TestEncounterSpawner>();
                var yawField = typeof(ThirdPersonCamera).GetField("_yaw", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(yawField);

                Assert.IsTrue(motor.IsGrounded, "hero stands on the voxel terrain");
                Assert.AreEqual(CombatIds.Sword, weapons.CurrentItemId);
                var sword = weapons.Socket.Find(CombatIds.Sword);
                Assert.IsNotNull(sword, "sword in the Hand.R socket");
                var swordMesh = sword.GetComponentInChildren<MeshFilter>().sharedMesh.name;
                StringAssert.StartsWith("AD_Sword", swordMesh, "AD weapon library in use");

                hero.enabled = false; // the autopilot below calls the same component methods the controller calls
                var recorder = cam.gameObject.AddComponent<FrameRecorder>();
                recorder.Setup(cam, capture ? frameDir : null);

                int heroHits = 0, heroDamaged = 0, fireballs = 0, heals = 0, dodges = 0;
                vitals.Damaged += (req, res) => { if (res.Applied > 0f) heroDamaged++; };
                var tracked = new HashSet<EnemyController>();
                var seen = new HashSet<string>();
                var goblinStates = new HashSet<string>();
                var stills = new List<(float time, string file)> { (1.0f, "unity2_play_start.png"), (3.2f, "unity2_play_road.png") };
                var route = 0;
                var home = 0;
                var fightStart = -1f;
                var meleeStart = -1f;
                var endAt = float.MaxValue;
                var t0 = Time.time;
                var perfTaken = false;
                string perf = null;

                while (Time.time - t0 < MaxGameSeconds && Time.time < endAt)
                {
                    var t = Time.time - t0;
                    var pos = root.transform.position;
                    var goblins = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                        .Where(e => e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive).ToList();
                    foreach (var g in goblins.Where(g => tracked.Add(g)))
                    {
                        g.Health.Damaged += res => { if (res.Applied > 0f) heroHits++; };
                        g.Health.Died += () => heroHits++; // the killing blow raises Died instead of Damaged
                    }

                    foreach (var g in goblins)
                    {
                        foreach (var s in new[] { "Idle", "Walk", "Attack", "Hit", "Death" })
                        {
                            if (g.Animator.GetCurrentAnimatorStateInfo(0).IsName(s)) goblinStates.Add(s);
                        }
                    }

                    var target = goblins.OrderBy(g => (g.Position - pos).sqrMagnitude).FirstOrDefault();
                    var toTarget = target != null ? Flat(target.Position - pos) : Vector3.zero;
                    var dist = toTarget.magnitude;
                    var desiredYaw = root.transform.eulerAngles.y;
                    Vector3 move = Vector3.zero;

                    if (vitals.IsAlive && vitals.Vitals.Health < vitals.Stats.MaxHealth * 0.55f && caster.TryCastHeal() == CastResult.Success) heals++;

                    var homeward = spawner.DefeatedCount >= 3;
                    if (target != null && dist < 13f && route >= 2 && !homeward)
                    {
                        if (fightStart < 0f)
                        {
                            fightStart = t;
                            stills.Add((t + 0.5f, "unity2_play_contact.png"));
                        }

                        desiredYaw = Quaternion.LookRotation(toTarget).eulerAngles.y;
                        if (dodges == 0 && fireballs >= 1 && dist < 8f && dist > 2.2f && !caster.IsCasting)
                        {
                            // sidestep roll while the goblins close in
                            motor.SetMoveInput(CameraInput(cam, Vector3.Cross(Vector3.up, toTarget.normalized)));
                            if (motor.TryDodge()) dodges++;
                        }
                        else if (dist > 3.2f && dist < 9f && fireballs < 2 && caster.TryCastFireball(toTarget.normalized) == CastResult.Success)
                        {
                            fireballs++;
                            stills.Add((t + 0.25f, $"unity2_play_fireball_{fireballs}.png"));
                        }
                        else if (dist > 1.7f)
                        {
                            move = toTarget.normalized;
                        }
                        else
                        {
                            motor.FaceDirection(toTarget);
                            if (meleeStart < 0f) meleeStart = t;
                            if (heroDamaged == 0 && t < meleeStart + 4f)
                            {
                                // let the first goblin land a swing: proves enemy attacks reach PlayerVitals
                            }
                            else if (melee.TryAttack())
                            {
                                if (!seen.Contains("first_swing")) stills.Add((t + 0.2f, "unity2_play_attack.png"));
                                seen.Add("first_swing");
                            }
                        }
                    }
                    else if (t < 1.2f)
                    {
                        // a moment of Idle before setting off
                    }
                    else if (!homeward && route < Route.Length)
                    {
                        var to = Flat(Route[route] - pos);
                        if (to.magnitude < 1.2f) route++;
                        else move = to.normalized;
                        if (move != Vector3.zero) desiredYaw = Quaternion.LookRotation(move).eulerAngles.y;
                    }
                    else if (homeward)
                    {
                        if (!seen.Contains("homeward")) stills.Add((t + 4f, "unity2_play_homeward.png"));
                        seen.Add("homeward");
                        if (home < RouteHome.Length)
                        {
                            var to = Flat(RouteHome[home] - pos);
                            if (to.magnitude < 1.2f) home++;
                            else move = to.normalized;
                            if (move != Vector3.zero) desiredYaw = Quaternion.LookRotation(move).eulerAngles.y;
                        }
                        else if (endAt == float.MaxValue)
                        {
                            endAt = Time.time + 2.5f;
                            stills.Add((t + 1f, "unity2_play_village.png"));
                        }
                    }

                    if (!motor.IsDodging) motor.SetMoveInput(CameraInput(cam, move));

                    var yaw = (float)yawField.GetValue(orbit);
                    yawField.SetValue(orbit, Mathf.LerpAngle(yaw, desiredYaw, 1f - Mathf.Exp(-2.2f * Time.deltaTime)));

                    if (heroAnimator.GetCurrentAnimatorStateInfo(0).IsTag("Attack")) seen.Add("hero_attack");
                    if (heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion") && heroAnimator.GetFloat("Speed") > 0.5f) seen.Add("hero_run");
                    if (heroAnimator.GetCurrentAnimatorStateInfo(0).IsTag("Cast")) seen.Add("hero_cast");
                    if (heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Dodge")) seen.Add("hero_dodge");

                    foreach (var s in stills.Where(s => s.time <= t && s.time > t - 0.04f)) recorder.Still(Path.Combine(ReviewDir, s.file), capture);
                    if (!perfTaken && t > 2.0f)
                    {
                        perfTaken = true;
                        perf = recorder.Measure("start (village road view)");
                    }

                    if (fightStart > 0f && t > fightStart + 2.0f && !seen.Contains("perf_fight"))
                    {
                        seen.Add("perf_fight");
                        perf += recorder.Measure("fight at the goblin camp");
                    }

                    yield return null;
                }

                var gameSeconds = Time.time - t0;
                var report = $"ARTPLAY gameSeconds={gameSeconds:F1} frames={recorder.Frames} defeated={spawner.DefeatedCount} heroHits={heroHits} " +
                             $"heroDamaged={heroDamaged} fireballs={fireballs} heals={heals} dodges={dodges} heroHP={vitals.Vitals.Health:F0}/{vitals.Stats.MaxHealth:F0} " +
                             $"heroStates={string.Join(",", seen.Where(s => s.StartsWith("hero_")))} goblinStates={string.Join(",", goblinStates)}";
                Debug.Log(report);
                Debug.Log("ARTPLAY PERF\n" + perf);
                if (capture)
                {
                    Directory.CreateDirectory(ReviewDir);
                    File.WriteAllText(Path.Combine(ReviewDir, "perf_v2.txt"), report + "\n\n" + perf);
                }

                Assert.That(seen, Does.Contain("hero_run"), "Run animation while moving");
                Assert.That(seen, Does.Contain("hero_attack"), "Attack animation");
                Assert.That(seen, Does.Contain("hero_cast"), "Cast animation");
                Assert.Greater(fireballs, 0, "fireball cast");
                Assert.GreaterOrEqual(heroHits, 3, "melee and fireball hits landed on goblins");
                Assert.Greater(heroDamaged, 0, "goblins attacked the hero");
                Assert.That(goblinStates, Does.Contain("Attack"), "goblin Attack animation");
                Assert.GreaterOrEqual(spawner.DefeatedCount, 2, "goblins defeated through the encounter system");
                Assert.IsTrue(vitals.IsAlive, "hero survived the fight");
            }
            finally
            {
                Time.captureFramerate = 0;
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>World direction -> stick input relative to the camera yaw (what PlayerMotor expects).</summary>
        private static Vector2 CameraInput(Camera cam, Vector3 world)
        {
            if (world.sqrMagnitude < 1e-4f) return Vector2.zero;
            var local = Quaternion.Inverse(Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f)) * Flat(world).normalized;
            return new Vector2(local.x, local.z);
        }

        /// <summary>Renders the game camera after every LateUpdate (after ThirdPersonCamera), stills, and timing.</summary>
        [DefaultExecutionOrder(32000)]
        internal sealed class FrameRecorder : MonoBehaviour
        {
            private Camera _cam;
            private string _dir;
            private RenderTexture _rt;
            private Texture2D _tex;
            public int Frames { get; private set; }

            public void Setup(Camera cam, string dir)
            {
                _cam = cam;
                _dir = dir;
                if (_dir == null) return;
                Directory.CreateDirectory(_dir);
                _rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 2 };
                _tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            }

            private void LateUpdate()
            {
                if (_dir == null) return;
                RenderInto(_rt, _tex);
                File.WriteAllBytes(Path.Combine(_dir, $"f{Frames:D5}.jpg"), _tex.EncodeToJPG(88));
                Frames++;
            }

            private void RenderInto(RenderTexture rt, Texture2D tex)
            {
                var prevTarget = _cam.targetTexture;
                var prevAspect = _cam.aspect;
                _cam.targetTexture = rt;
                _cam.aspect = rt.width / (float)rt.height;
                _cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                _cam.targetTexture = prevTarget;
                _cam.aspect = prevAspect;
            }

            public void Still(string path, bool write)
            {
                if (!write) return;
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                RenderInto(rt, tex);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                rt.Release();
                Destroy(rt);
                Destroy(tex);
                Debug.Log("ARTPLAY STILL " + path);
            }

            /// <summary>
            /// CPU time of one game-camera render at 1920x1080 (culling, LOD, URP submission), the same with a GPU
            /// sync (1-pixel read-back), editor render statistics and a frustum/LOD triangle estimate.
            /// Editor numbers on this PC: a budget indicator, not a phone measurement.
            /// </summary>
            public string Measure(string label)
            {
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var px = new Texture2D(1, 1, TextureFormat.RGB24, false);
                var prevTarget = _cam.targetTexture;
                var prevAspect = _cam.aspect;
                _cam.targetTexture = rt;
                _cam.aspect = 16f / 9f;
                for (var i = 0; i < 5; i++) _cam.Render();
                var cpu = new List<double>();
                var sync = new List<double>();
                var sw = new Stopwatch();
                for (var i = 0; i < 40; i++)
                {
                    sw.Restart();
                    _cam.Render();
                    cpu.Add(sw.Elapsed.TotalMilliseconds);
                    RenderTexture.active = rt;
                    px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                    px.Apply();
                    RenderTexture.active = null;
                    sync.Add(sw.Elapsed.TotalMilliseconds);
                }

                var names = new[] { "Batches Count", "SetPass Calls Count", "Draw Calls Count", "Triangles Count", "Vertices Count", "Shadow Casters Count" };
                var recorders = names.Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Render, n)).ToArray();
                var before = recorders.Select(r => r.CurrentValue).ToArray();
                _cam.Render();
                var stats = string.Join(" ", names.Select((n, i) => $"{n.Replace(" Count", "").Replace(" ", "")}={recorders[i].CurrentValue - before[i]:N0}(frame {recorders[i].LastValue:N0})"));

                var breakdown = Breakdown(recorders, names);
                _cam.targetTexture = prevTarget;
                _cam.aspect = prevAspect;
                rt.Release();
                Destroy(rt);
                Destroy(px);
                cpu.Sort();
                sync.Sort();
                var s = new StringBuilder();
                s.AppendLine($"[{label}] camera {_cam.transform.position:F1}");
                s.AppendLine($"  render CPU median {cpu[cpu.Count / 2]:F2} ms (p90 {cpu[(int)(cpu.Count * 0.9)]:F2}); with GPU sync median {sync[sync.Count / 2]:F2} ms (p90 {sync[(int)(sync.Count * 0.9)]:F2})");
                s.AppendLine($"  profiler counters, one render (and last full frame): {stats}");
                s.AppendLine($"  {breakdown}");
                foreach (var r in recorders) r.Dispose();
                return s.ToString();
            }

            /// <summary>Triangles of one render with groups switched off: shows where the frame budget goes.</summary>
            private string Breakdown(ProfilerRecorder[] recorders, string[] names)
            {
                var tri = Array.IndexOf(names, "Triangles Count");
                long Render()
                {
                    var before = recorders[tri].CurrentValue;
                    _cam.Render();
                    return recorders[tri].CurrentValue - before;
                }

                var all = Render();
                var data = _cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                var shadows = data != null && data.renderShadows;
                if (data != null) data.renderShadows = false;
                var noShadow = Render();
                var parts = new List<string> { $"all={all:N0}", $"mainPassOnly={noShadow:N0}" };
                foreach (var (label, prefix) in new[] { ("farHills+mountains", new[] { "AD_FarHills", "AD_Mountains" }), ("terrain", new[] { "AD_Terrain" }),
                             ("grass+flowers", new[] { "AD_Detail" }), ("trees", new[] { "AD_Tree" }), ("houses", new[] { "AD_House" }) })
                {
                    var off = FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                        .Where(r => r.enabled && prefix.Any(p => r.name.StartsWith(p, StringComparison.Ordinal))).ToList();
                    foreach (var r in off) r.enabled = false;
                    parts.Add($"{label}={noShadow - Render():N0}");
                    foreach (var r in off) r.enabled = true;
                }

                if (data != null) data.renderShadows = shadows;
                return "triangles of one render: " + string.Join(", ", parts) + " (group values: main pass only)";
            }

            private void OnDestroy()
            {
                if (_rt != null) _rt.Release();
            }
        }
    }
}
#endif
