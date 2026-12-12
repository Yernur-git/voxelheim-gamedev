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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Testing;
using Voxelheim.Player;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.PlayModeTests
{
    /// <summary>
    /// Animation &amp; Combat Polish: scripted showcase runs in ArtPlayable, filmed by a side camera.
    /// 1) locomotion: idle, slow walk, run, 90 and 180 degree turns, stops, sprint, jumps, dodges;
    /// 2) melee: one goblin wave per weapon (sword, axe, staff);
    /// 3) magic: fireballs at approaching goblins, then a heal.
    /// The hero is driven through the same component calls as PlayerController (PlayerMotor input, TryDodge,
    /// RequestJump, MeleeAttacker.TryAttack, SpellCaster casts, IInventory.TryEquipWeapon).
    /// Measures how close the weapon is to the target when a melee hit is applied (damage/visual sync).
    /// With VOXELHEIM_AD_SHOWCASE = a folder, writes 60 fps JPG frames per scenario plus markers for ffmpeg.
    /// </summary>
    public class AnimationShowcaseTests
    {
        private const string ScenePath = "Assets/_Project/ArtDirection/Scenes/ArtPlayable.unity";
        private const int Fps = 60;

        private static Vector3 B2U(float x, float y) => new Vector3(-x, 0f, -y);
        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private sealed class Rig
        {
            public GameObject Root;
            public PlayerController Controller;
            public PlayerMotor Motor;
            public MeleeAttacker Melee;
            public SpellCaster Caster;
            public PlayerVitals Vitals;
            public WeaponAttachment Weapons;
            public Animator Animator;
            public Camera GameCam;
            public Camera ShowCam;
            public ArtPlayablePlayTests.FrameRecorder Recorder;
            public IInventory Inventory;
            public readonly StringBuilder Log = new StringBuilder();
            public readonly HashSet<string> States = new HashSet<string>();
        }

        private static string OutDir(string scenario)
        {
            var dir = Environment.GetEnvironmentVariable("VOXELHEIM_AD_SHOWCASE");
            return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, scenario);
        }

        // Goblin patrols pick random waits and points: a fixed seed makes every run play out the same fight
        private const int RandomSeed = 12345;

        private static IEnumerator Load(Rig rig, string scenario, bool enemies)
        {
            Time.captureFramerate = Fps;
            UnityEngine.Random.InitState(RandomSeed);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            for (var i = 0; i < 10; i++) yield return null;
            rig.Controller = Object.FindAnyObjectByType<PlayerController>();
            rig.Root = rig.Controller.gameObject;
            rig.Motor = rig.Root.GetComponent<PlayerMotor>();
            rig.Melee = rig.Root.GetComponent<MeleeAttacker>();
            rig.Caster = rig.Root.GetComponent<SpellCaster>();
            rig.Vitals = rig.Root.GetComponent<PlayerVitals>();
            rig.Weapons = rig.Root.GetComponent<WeaponAttachment>();
            rig.Animator = rig.Root.transform.Find("ModelPivot/ModelAD").GetComponent<Animator>();
            rig.GameCam = Object.FindAnyObjectByType<ThirdPersonCamera>().GetComponent<Camera>();
            rig.Inventory = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).OfType<IInventory>().First();
            rig.Controller.enabled = false;

            if (!enemies)
            {
                foreach (var e in Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
                Object.FindAnyObjectByType<TestEncounterSpawner>().gameObject.SetActive(false);
            }

            var go = new GameObject("ShowcaseCamera");
            rig.ShowCam = go.AddComponent<Camera>();
            rig.ShowCam.CopyFrom(rig.GameCam);
            rig.ShowCam.fieldOfView = 42f;
            rig.ShowCam.enabled = false;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            rig.Recorder = go.AddComponent<ArtPlayablePlayTests.FrameRecorder>();
            rig.Recorder.Setup(rig.ShowCam, OutDir(scenario));
        }

        private static void Track(Rig rig)
        {
            var info = rig.Animator.GetCurrentAnimatorStateInfo(0);
            foreach (var s in new[] { "Locomotion", "Airborne", "Attack", "Cast", "Dodge", "Hit", "Land" })
            {
                if (info.IsName(s) || info.IsTag(s)) rig.States.Add(s);
            }
        }

        /// <summary>Smooth follow camera: looks at `focus` from `offset` (world), exponential lag.</summary>
        private static void Film(Rig rig, Vector3 focus, Vector3 offset, float lag = 6f)
        {
            var cam = rig.ShowCam.transform;
            var want = focus + offset;
            var k = 1f - Mathf.Exp(-lag * Time.deltaTime);
            cam.position = Vector3.Distance(cam.position, want) > 12f ? want : Vector3.Lerp(cam.position, want, k);
            var look = Quaternion.LookRotation(focus - cam.position);
            cam.rotation = Quaternion.Slerp(cam.rotation, look, Mathf.Max(k, 0.25f));
        }

        private static Vector2 Stick(Rig rig, Vector3 world, float amount = 1f)
        {
            if (world.sqrMagnitude < 1e-4f) return Vector2.zero;
            var local = Quaternion.Inverse(Quaternion.Euler(0f, rig.GameCam.transform.eulerAngles.y, 0f)) * Flat(world).normalized;
            return new Vector2(local.x, local.z) * amount;
        }

        private static void Finish(Rig rig, string scenario)
        {
            Time.captureFramerate = 0;
            var text = $"SHOWCASE {scenario} frames={rig.Recorder.Frames} states={string.Join(",", rig.States)}\n{rig.Log}";
            Debug.Log(text);
            var dir = OutDir(scenario);
            if (dir != null) File.WriteAllText(Path.Combine(dir, "log.txt"), text);
        }

        // ------------------------------------------------------------------ 1. locomotion

        [UnityTest]
        public IEnumerator Showcase_locomotion_turns_jumps_and_dodges()
        {
            var rig = new Rig();
            try
            {
                yield return Load(rig, "locomotion", false);
                var start = rig.Root.transform.position;
                var f = Flat(B2U(-2.6f, -17.5f) - Flat(start)).normalized; // down the road
                var r = Vector3.Cross(Vector3.up, f);
                // (duration, direction, stick amount, sprint, action)
                var plan = new List<(float d, Vector3 dir, float amount, bool sprint, string action)>
                {
                    (2.5f, Vector3.zero, 0f, false, null),
                    (2.2f, f, 0.35f, false, null),          // slow walk
                    (1.6f, f, 1f, false, null),             // run
                    (1.2f, r, 1f, false, null),             // 90 degree turn
                    (1.5f, -r, 1f, false, null),            // 180 degree reversal
                    (1.4f, Vector3.zero, 0f, false, null),  // stop
                    (1.5f, -f, 1f, true, null),             // sprint back
                    (1.4f, Vector3.zero, 0f, false, null),
                    (1.3f, Vector3.zero, 0f, false, "jump"),
                    (1.4f, f, 1f, false, "jump"),           // running jump
                    (1.0f, Vector3.zero, 0f, false, null),
                    (1.1f, r, 1f, false, "dodge"),
                    (1.1f, -r, 1f, false, "dodge"),
                    (1.1f, f, 1f, false, "dodge"),
                    (2.0f, Vector3.zero, 0f, false, null),
                };
                var camOffset = (r * 0.85f + f * 0.5f).normalized * 6f + Vector3.up * 1.6f;
                rig.ShowCam.transform.position = start + camOffset;
                var t0 = Time.time;
                var step = 0;
                var stepStart = t0;
                var acted = false;
                var dodges = 0;
                var jumps = 0;
                var maxSpeed = 0f;
                rig.Motor.Jumped += () => jumps++;
                while (step < plan.Count)
                {
                    var p = plan[step];
                    var ts = Time.time - stepStart;
                    if (!acted && p.action != null && ts > (p.dir == Vector3.zero ? 0.2f : 0.45f))
                    {
                        acted = true;
                        if (p.action == "jump") rig.Motor.RequestJump();
                        if (p.action == "dodge")
                        {
                            rig.Motor.SetMoveInput(Stick(rig, p.dir));
                            if (rig.Motor.TryDodge()) dodges++;
                        }
                    }

                    rig.Motor.SetMoveInput(Stick(rig, p.dir, p.amount));
                    rig.Motor.SetSprint(p.sprint);
                    maxSpeed = Mathf.Max(maxSpeed, rig.Motor.PlanarVelocity.magnitude);
                    Track(rig);
                    Film(rig, rig.Root.transform.position + Vector3.up * 0.95f, camOffset, 4f);
                    yield return null;
                    if (Time.time - stepStart >= p.d)
                    {
                        step++;
                        stepStart = Time.time;
                        acted = false;
                    }
                }

                rig.Log.AppendLine($"seconds={Time.time - t0:F1} jumps={jumps} dodges={dodges} maxSpeed={maxSpeed:F2}");
                Finish(rig, "locomotion");
                Assert.GreaterOrEqual(jumps, 2, "jumps");
                Assert.GreaterOrEqual(dodges, 3, "dodges");
                Assert.That(rig.States, Does.Contain("Locomotion").And.Contain("Dodge").And.Contain("Airborne"));
                Assert.Greater(maxSpeed, 6f, "sprint");
            }
            finally
            {
                Time.captureFramerate = 0;
            }
        }

        // ------------------------------------------------------------------ 2. melee per weapon, 3. magic

        [UnityTest]
        public IEnumerator Showcase_melee_with_each_weapon_and_magic()
        {
            var rig = new Rig();
            try
            {
                yield return Load(rig, "combat", true);
                var spawner = Object.FindAnyObjectByType<TestEncounterSpawner>();
                typeof(TestEncounterSpawner).GetField("respawnDelay", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(spawner, 1.0f);
                var arena = B2U(9.6f, -12.6f);
                var startPos = arena + (Flat(B2U(14f, -13f)) - arena).normalized * -3.5f;
                startPos.y = rig.Root.transform.position.y + 2f;
                if (Physics.Raycast(startPos + Vector3.up * 5f, Vector3.down, out var hit, 30f)) startPos = hit.point + Vector3.up * 0.05f;
                rig.Motor.Teleport(startPos, Quaternion.LookRotation(Flat(B2U(14f, -13f)) - Flat(startPos)));

                var markers = new StringBuilder();
                var swingAt = -1f;
                var swings = new Dictionary<string, int>();
                var hits = new Dictionary<string, int>();
                var weapon = CombatIds.Sword;
                var sync = new List<string>();
                rig.Melee.SwingStarted += w => { swingAt = Time.time; swings[weapon] = swings.TryGetValue(weapon, out var n) ? n + 1 : 1; };
                rig.Melee.TargetHit += (target, result) =>
                {
                    hits[weapon] = hits.TryGetValue(weapon, out var n) ? n + 1 : 1;
                    var col = (target as Component)?.GetComponentInChildren<Collider>(true);
                    var tip = WeaponTip(rig);
                    var gap = col != null ? Vector3.Distance(col.ClosestPoint(tip), tip) : -1f;
                    sync.Add($"{weapon}: hit {Time.time - swingAt:F3}s after swing start, weapon tip {gap:F2} m from the target");
                };
                var fireballs = 0;
                var heals = 0;
                var killedBefore = 0;

                foreach (var phase in new[] { CombatIds.Sword, CombatIds.Axe, CombatIds.Staff, "magic" })
                {
                    weapon = phase;
                    if (phase != "magic") rig.Inventory.TryEquipWeapon(phase);
                    else rig.Inventory.TryEquipWeapon(CombatIds.Sword);
                    var startFrame = rig.Recorder.Frames;
                    var t0 = Time.time;
                    killedBefore = spawner.DefeatedCount;
                    var healed = false;
                    var magicShots = 0;
                    while (Time.time - t0 < 22f && spawner.DefeatedCount < killedBefore + 3)
                    {
                        var pos = rig.Root.transform.position;
                        var goblins = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                            .Where(e => e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive).ToList();
                        var target = goblins.OrderBy(g => (g.Position - pos).sqrMagnitude).FirstOrDefault();
                        var to = target != null ? Flat(target.Position - pos) : Vector3.zero;
                        var dist = to.magnitude;
                        var move = Vector3.zero;
                        if (rig.Vitals.Vitals.Health < rig.Vitals.Stats.MaxHealth * 0.45f && rig.Caster.TryCastHeal() == CastResult.Success) heals++;

                        if (target != null)
                        {
                            if (phase == "magic")
                            {
                                if (!healed && magicShots >= 2 && rig.Caster.TryCastHeal() == CastResult.Success)
                                {
                                    healed = true;
                                    heals++;
                                }
                                else if (dist > 2.5f && rig.Caster.TryCastFireball(to.normalized) == CastResult.Success)
                                {
                                    rig.Motor.FaceDirection(to);
                                    fireballs++;
                                    magicShots++;
                                }
                                else if (dist < 4f && !rig.Caster.IsCasting) move = -to.normalized; // keep the distance
                                else if (dist > 9f) move = to.normalized;
                            }
                            else if (dist > 1.6f) move = to.normalized;
                            else
                            {
                                rig.Motor.FaceDirection(to);
                                rig.Melee.TryAttack();
                            }
                        }
                        else move = Vector3.zero;

                        rig.Motor.SetMoveInput(Stick(rig, move));
                        Track(rig);
                        var focus = target != null && dist < 10f ? Vector3.Lerp(pos, target.Position, 0.4f) : pos;
                        var axis = target != null && dist > 0.3f ? to.normalized : rig.Root.transform.forward;
                        var side = Vector3.Cross(Vector3.up, axis);
                        Film(rig, focus + Vector3.up * 0.9f, side * 5.2f - axis * 2.2f + Vector3.up * 1.7f, 3f);
                        yield return null;
                    }

                    // a short breather: the next wave respawns
                    for (var i = 0; i < Fps * 1.2f; i++)
                    {
                        rig.Motor.SetMoveInput(Vector2.zero);
                        Film(rig, rig.Root.transform.position + Vector3.up * 0.9f, rig.ShowCam.transform.position - rig.Root.transform.position - Vector3.up * 0.9f, 3f);
                        yield return null;
                    }

                    markers.AppendLine($"{phase} {startFrame} {rig.Recorder.Frames} defeated={spawner.DefeatedCount - killedBefore}");
                    rig.Log.AppendLine($"{phase}: seconds={Time.time - t0:F1} defeated={spawner.DefeatedCount - killedBefore} " +
                                       $"swings={(swings.TryGetValue(phase, out var s) ? s : 0)} hits={(hits.TryGetValue(phase, out var h) ? h : 0)}");
                }

                rig.Log.AppendLine($"fireballs={fireballs} heals={heals} heroHP={rig.Vitals.Vitals.Health:F0}");
                rig.Log.AppendLine("HITSYNC\n" + string.Join("\n", sync));
                var dir = OutDir("combat");
                if (dir != null) File.WriteAllText(Path.Combine(dir, "markers.txt"), markers.ToString());
                Finish(rig, "combat");

                foreach (var w in new[] { CombatIds.Sword, CombatIds.Axe, CombatIds.Staff })
                {
                    Assert.Greater(hits.TryGetValue(w, out var n) ? n : 0, 0, $"{w} hits");
                }

                Assert.Greater(fireballs, 0, "fireballs");
                Assert.Greater(heals, 0, "heal");
                Assert.That(rig.States, Does.Contain("Attack").And.Contain("Cast"));
                Assert.IsTrue(rig.Vitals.IsAlive, "hero alive");
            }
            finally
            {
                Time.captureFramerate = 0;
            }
        }

        /// <summary>Far end of the equipped weapon mesh (the part that should touch the target).</summary>
        // ------------------------------------------------------------------ 4. performance

        /// <summary>
        /// Frame cost of the polished combat: the hero fights the goblin camp for two equal segments, first
        /// with the polish components on (procedural lean, cape, trail, particles, hitstop, shake, goblin
        /// recoil), then with them switched off (same clips and controllers). Real time, no frame capture.
        /// </summary>
        [UnityTest]
        public IEnumerator Perf_combat_with_and_without_polish_components()
        {
            var rig = new Rig();
            try
            {
                yield return Load(rig, "perf", true);
                Time.captureFramerate = 0;
                var arena = B2U(9.6f, -12.6f);
                var startPos = arena + (Flat(B2U(14f, -13f)) - arena).normalized * -3.5f;
                if (Physics.Raycast(startPos + Vector3.up * 30f, Vector3.down, out var hit, 60f)) startPos = hit.point + Vector3.up * 0.05f;
                rig.Motor.Teleport(startPos, Quaternion.LookRotation(Flat(B2U(14f, -13f)) - Flat(startPos)));
                rig.Inventory.TryEquipWeapon(CombatIds.Sword);
                var results = new List<string>();
                foreach (var polished in new[] { true, false })
                {
                    SetPolish(polished);
                    for (var i = 0; i < 30; i++) yield return null;
                    var main = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, "Main Thread", 1200);
                    var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1200);
                    var batches = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count", 1200);
                    var frames = new List<double>();
                    long alloc = 0;
                    long maxBatches = 0;
                    var t0 = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - t0 < 10f)
                    {
                        var pos = rig.Root.transform.position;
                        var target = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                            .Where(e => e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive)
                            .OrderBy(g => (g.Position - pos).sqrMagnitude).FirstOrDefault();
                        var input = Vector2.zero;
                        if (target != null)
                        {
                            var to = Flat(target.Position - pos);
                            if (to.magnitude > 1.6f) input = Stick(rig, to);
                            else
                            {
                                rig.Motor.FaceDirection(to);
                                rig.Melee.TryAttack();
                            }
                        }

                        if (rig.Vitals.Vitals.Health < rig.Vitals.Stats.MaxHealth * 0.45f) rig.Caster.TryCastHeal();
                        rig.Motor.SetMoveInput(input);
                        yield return null;
                        if (main.Valid && main.LastValue > 0) frames.Add(main.LastValue / 1e6);
                        if (gc.Valid) alloc += gc.LastValue;
                        if (batches.Valid) maxBatches = Math.Max(maxBatches, batches.LastValue);
                    }

                    main.Dispose();
                    gc.Dispose();
                    batches.Dispose();
                    frames.Sort();
                    var avg = frames.Count > 0 ? frames.Average() : 0;
                    var p95 = frames.Count > 0 ? frames[(int)(frames.Count * 0.95)] : 0;
                    var line = $"PERF polish={(polished ? "on " : "off")} frames={frames.Count} mainThread_avg_ms={avg:F2} p95_ms={p95:F2} " +
                               $"gc_bytes_per_frame={(frames.Count > 0 ? alloc / frames.Count : 0)} max_batches={maxBatches} impacts={Object.FindAnyObjectByType<Voxelheim.ArtDirection.Polish.CombatFeel>()?.ImpactCount}";
                    results.Add(line);
                    Debug.Log(line);
                    Assert.Greater(frames.Count, 30, "frames measured");
                }

                var dir = OutDir("perf");
                if (dir != null) File.WriteAllText(Path.Combine(dir, "perf.txt"), string.Join(Environment.NewLine, results));
            }
            finally
            {
                Time.captureFramerate = 0;
            }
        }

        private static void SetPolish(bool on)
        {
            foreach (var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (b is Voxelheim.ArtDirection.Polish.HeroAnimationPolish || b is Voxelheim.ArtDirection.Polish.CombatFeel ||
                    b is Voxelheim.ArtDirection.Polish.WeaponTrail || b is Voxelheim.ArtDirection.Polish.EnemyAnimationPolish ||
                    b is Voxelheim.ArtDirection.Polish.CameraShake ||
                    // final polish: staff bolts, movement dust / cues, enemy flash + flinch, damage numbers
                    b is Voxelheim.ArtDirection.Polish.StaffMagicFx || b is Voxelheim.ArtDirection.Polish.MovementFx ||
                    b is Voxelheim.ArtDirection.Polish.EnemyHitReaction || b is Voxelheim.ArtDirection.Polish.DamageNumbers)
                    b.enabled = on;
            }
        }

        private static Vector3 WeaponTip(Rig rig)
        {
            var socket = rig.Weapons.Socket;
            var r = socket.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(m => m.enabled && m.gameObject.activeInHierarchy);
            if (r == null) return socket.position;
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var best = socket.position;
            var bestD = -1f;
            var b = mesh.bounds;
            for (var i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var w = r.transform.TransformPoint(c);
                var d = (w - socket.position).sqrMagnitude;
                if (d > bestD)
                {
                    bestD = d;
                    best = w;
                }
            }

            return best;
        }
    }
}
#endif
