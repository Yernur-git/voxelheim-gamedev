#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.ArtDirection.Polish;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Testing;
using Voxelheim.Player;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.PlayModeTests
{
    /// <summary>
    /// Final polish of the hero's combat and movement feel, in the ArtPlayable scene (PlayerHero_AD + goblin camp):
    /// sword combo clips, staff bolts landing on the damage frame, enemy hit reactions, damage numbers, movement
    /// sound cues and dust, and zero allocations of the pooled pieces after warm-up.
    /// With VOXELHEIM_POLISH_SHOTS = a folder, <see cref="Capture_final_polish_frames"/> writes the review frames
    /// (attacks per weapon, jump / land, roll, mobile controls at 2400 x 1080 and 1920 x 1080).
    /// </summary>
    public class CombatFeelFinalTests
    {
        private const string ScenePath = "Assets/_Project/ArtDirection/Scenes/ArtPlayable.unity";
        private const string MobilePrefab = "Assets/_Project/Player/Prefabs/MobileControls.prefab";

        private sealed class Rig
        {
            public GameObject Root;
            public PlayerMotor Motor;
            public MeleeAttacker Melee;
            public SpellCaster Caster;
            public PlayerVitals Vitals;
            public Animator Animator;
            public IInventory Inventory;
            public StaffMagicFx Staff;
            public MovementFx Movement;
            public Camera GameCam;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static IEnumerator Load(Rig rig, bool enemies)
        {
            Time.captureFramerate = 60;
            UnityEngine.Random.InitState(4242);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            for (var i = 0; i < 10; i++) yield return null;
            var controller = Object.FindAnyObjectByType<PlayerController>();
            rig.Root = controller.gameObject;
            controller.enabled = false;
            rig.Motor = rig.Root.GetComponent<PlayerMotor>();
            rig.Melee = rig.Root.GetComponent<MeleeAttacker>();
            rig.Caster = rig.Root.GetComponent<SpellCaster>();
            rig.Vitals = rig.Root.GetComponent<PlayerVitals>();
            rig.Animator = rig.Root.transform.Find("ModelPivot/ModelAD").GetComponent<Animator>();
            rig.Inventory = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).OfType<IInventory>().First();
            rig.Staff = rig.Root.GetComponent<StaffMagicFx>();
            rig.Movement = rig.Root.GetComponent<MovementFx>();
            rig.GameCam = Object.FindAnyObjectByType<ThirdPersonCamera>().GetComponent<Camera>();
            Assert.IsNotNull(rig.Staff, "StaffMagicFx on PlayerHero_AD");
            Assert.IsNotNull(rig.Movement, "MovementFx on PlayerHero_AD");
            if (!enemies)
            {
                foreach (var e in Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
                var spawner = Object.FindAnyObjectByType<TestEncounterSpawner>();
                if (spawner != null) spawner.gameObject.SetActive(false);
            }
        }

        [TearDown]
        public void Restore()
        {
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            ControlSettings.ResetToDefaults();
            MobileSafeArea.Simulated = null;
        }

        private static EnemyController NearestGoblin(Vector3 from) =>
            Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                .Where(e => e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive)
                .OrderBy(e => (e.Position - from).sqrMagnitude).FirstOrDefault();

        /// <summary>Captures only: a sturdy goblin (500 HP) so a long capture never runs out of targets.</summary>
        private static void Refill(EnemyController goblin)
        {
            if (goblin == null || goblin.Definition == null) return;
            var formula = typeof(EnemyController).GetField("_formula", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(goblin) as IDamageFormula;
            var st = goblin.Definition.Stats; // same defense, so the numbers shown are the real ones; only more HP
            goblin.Health.ResetHealth(new CharacterStats(500f, st.MaxMana, st.PhysicalPower, st.MagicPower, st.MoveSpeedMultiplier,
                st.Defense, st.PhysicalDamageBonus, st.MagicDamageBonus), formula);
        }

        /// <summary>Captures only: the goblins fight back during long captures; revive the hero before the next shot.</summary>
        private static void KeepHeroUp(Rig rig)
        {
            var vitals = rig.Root.GetComponent<PlayerVitals>();
            if (vitals == null) return;
            var v = vitals.Vitals;
            if (!vitals.IsAlive || v.Health < v.MaxHealth * 0.5f) vitals.Respawn(rig.Root.transform.position, rig.Root.transform.rotation);
        }

        // open ground in front of the goblin camp (the showcase arena)
        private static readonly Vector3 Arena = new Vector3(-9.6f, 0f, 12.6f);
        private static readonly Vector3 ArenaAxis = new Vector3(0.996f, 0f, -0.09f); // away from the camp

        private static Vector3 Ground(Vector3 p)
        {
            return Physics.Raycast(new Vector3(p.x, 40f, p.z), Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point + Vector3.up * 0.05f
                : p;
        }

        /// <summary>
        /// Moves the nearest goblin to the open arena (NavMeshAgent.Warp) and puts the hero `distance` m from it, facing
        /// it, so the strike is seen side-on without props in the way.
        /// </summary>
        private static EnemyController FaceGoblin(Rig rig, float distance)
        {
            var goblin = NearestGoblin(rig.Root.transform.position);
            Assert.IsNotNull(goblin, "a goblin in the camp");
            var spot = Ground(Arena);
            var agent = goblin.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null && agent.enabled) agent.Warp(spot);
            else goblin.transform.position = spot;
            var pos = Ground(spot + ArenaAxis.normalized * distance);
            rig.Motor.Teleport(pos, Quaternion.LookRotation(-ArenaAxis.normalized));
            return goblin;
        }

        // ------------------------------------------------------------------ pure rules

        [Test]
        public void Combo_clips_and_heavy_blows()
        {
            // sword A, B, C then again A; a pause or another weapon restarts the combo
            Assert.AreEqual(1, HeroAnimationPolish.NextComboStep(0, 0, 0.6f, 0));
            Assert.AreEqual(2, HeroAnimationPolish.NextComboStep(0, 1, 0.6f, 0));
            Assert.AreEqual(0, HeroAnimationPolish.NextComboStep(0, 2, 0.6f, 0));
            Assert.AreEqual(0, HeroAnimationPolish.NextComboStep(0, 1, HeroAnimationPolish.ComboWindow + 0.1f, 0));
            Assert.AreEqual(0, HeroAnimationPolish.NextComboStep(0, 1, 0.3f, 1));
            Assert.AreEqual(1, HeroAnimationPolish.NextComboStep(1, 0, 1.1f, 1), "axe A then B");
            Assert.AreEqual(new[] { 0, 1, 2, 3, 4, 5, 6 }, new[]
            {
                HeroAnimationPolish.AttackClipIndex(0, 0), HeroAnimationPolish.AttackClipIndex(0, 1), HeroAnimationPolish.AttackClipIndex(0, 2),
                HeroAnimationPolish.AttackClipIndex(1, 0), HeroAnimationPolish.AttackClipIndex(1, 1),
                HeroAnimationPolish.AttackClipIndex(2, 0), HeroAnimationPolish.AttackClipIndex(2, 1),
            });
            Assert.IsTrue(HeroAnimationPolish.IsHeavy(0, 2), "sword finisher");
            Assert.IsFalse(HeroAnimationPolish.IsHeavy(0, 1));
            Assert.IsTrue(HeroAnimationPolish.IsHeavy(1, 0), "axe");
            Assert.IsFalse(HeroAnimationPolish.IsHeavy(2, 0), "staff (magic, its own colour)");
            Assert.IsTrue(StaffMagicFx.IsStaff(CombatIds.RuneStaff));
            Assert.IsFalse(StaffMagicFx.IsStaff(CombatIds.HunterAxe));
        }

        // ------------------------------------------------------------------ allocations

        [UnityTest]
        public IEnumerator Pooled_spawns_allocate_nothing_after_warm_up()
        {
            var go = new GameObject("Goblin", typeof(EnemyHealth));
            var polish = go.AddComponent<EnemyAnimationPolish>();
            var cam = new GameObject("Cam", typeof(Camera));
            cam.tag = "MainCamera";
            try
            {
                yield return null;
                // EnemyAnimationPolish: enable / disable is what a pooled spawn / despawn does to it
                for (var i = 0; i < 5; i++)
                {
                    polish.enabled = false;
                    polish.enabled = true;
                }

                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 50; i++)
                {
                    polish.enabled = false;
                    polish.enabled = true;
                }

                var polishBytes = GC.GetAllocatedBytesForCurrentThread() - before;

                // damage numbers: pool made up front, then every number reuses an entry
                DamageNumbers.Warm();
                for (var i = 0; i < DamageNumbers.PoolSize + 4; i++) DamageNumbers.Show(Vector3.forward * 5f, 12f + i, (DamageNumberStyle)(i % 4));
                yield return null;
                before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 40; i++) DamageNumbers.Show(Vector3.forward * 5f, 7f + i * 13f, (DamageNumberStyle)(i % 4));
                var numberBytes = GC.GetAllocatedBytesForCurrentThread() - before;

                Debug.Log($"ALLOC enemyPolishEnableDisable={polishBytes}B/50 damageNumbers={numberBytes}B/40");
                Assert.AreEqual(0, polishBytes, "EnemyAnimationPolish enable / disable");
                Assert.AreEqual(0, numberBytes, "damage numbers after warm-up");
            }
            finally
            {
                Object.Destroy(go);
                Object.Destroy(cam);
                if (DamageNumbers.Instance != null) Object.Destroy(DamageNumbers.Instance.gameObject);
            }
        }

        // ------------------------------------------------------------------ combat

        [UnityTest]
        public IEnumerator Staff_bolts_land_on_the_frame_the_damage_is_applied()
        {
            var rig = new Rig();
            yield return Load(rig, true);
            rig.Inventory.TryEquipWeapon(CombatIds.Staff);
            yield return null;
            var shownBefore = DamageNumbers.ShownCount;
            var hitTimes = new List<float>();
            IDamageable victim = null;
            rig.Melee.TargetHit += (t, r) =>
            {
                hitTimes.Add(Time.time);
                victim ??= t;
            };

            var goblin = FaceGoblin(rig, 2.0f); // inside the staff's reach (item.staff Range 2.2 m)
            yield return null;
            Assert.IsTrue(rig.Melee.TryAttack(), "staff swing");
            var arrival = -1f;
            var sawCast = false;
            for (var i = 0; i < 60 && hitTimes.Count == 0; i++)
            {
                yield return null;
                if (rig.Staff.LastArrival > 0f) arrival = rig.Staff.LastArrival;
                sawCast |= rig.Animator.GetCurrentAnimatorStateInfo(0).IsName("Attack_Staff_A") || rig.Animator.GetNextAnimatorStateInfo(0).IsName("Attack_Staff_A");
            }

            Debug.Log($"STAFF_TRY bolts={rig.Staff.BoltsLaunched} dist={Vector3.Distance(goblin.Position, rig.Root.transform.position):F2} " +
                      $"facing={Vector3.Dot(rig.Root.transform.forward, Flat(goblin.Position - rig.Root.transform.position).normalized):F2} alive={goblin.Health.IsAlive}");
            Assert.IsNotEmpty(hitTimes, "the staff hit the goblin");
            Assert.Greater(rig.Staff.BoltsLaunched, 0, "a bolt flew");
            Assert.Greater(arrival, 0f);
            Debug.Log($"STAFF_SYNC bolt_arrival={arrival:F3} damage={hitTimes[0]:F3} diff_ms={(hitTimes[0] - arrival) * 1000f:F1}");
            Assert.LessOrEqual(Mathf.Abs(hitTimes[0] - arrival), 1f / 60f + 1e-3f, "bolt lands on the damage frame");
            Assert.IsTrue(sawCast, "the casting clip plays");
            for (var i = 0; i < 3; i++) yield return null;
            Assert.Greater(DamageNumbers.ShownCount, shownBefore, "damage number shown");
            var enemy = (victim as Component).GetComponentInParent<EnemyController>();
            Assert.IsNotNull(enemy.GetComponent<EnemyHitReaction>(), "hit reaction added to the enemy");
        }

        [UnityTest]
        public IEnumerator Sword_swings_chain_into_a_three_hit_combo()
        {
            var rig = new Rig();
            yield return Load(rig, false);
            rig.Inventory.TryEquipWeapon(CombatIds.Sword);
            yield return null;
            var seen = new List<string>();
            for (var swing = 0; swing < 4; swing++)
            {
                for (var w = 0; w < 120 && !rig.Melee.TryAttack(); w++) yield return null;
                for (var i = 0; i < 8; i++)
                {
                    yield return null;
                    // the state being entered (the target of a cross-fade, else the current one)
                    var state = rig.Animator.IsInTransition(0) ? rig.Animator.GetNextAnimatorStateInfo(0) : rig.Animator.GetCurrentAnimatorStateInfo(0);
                    foreach (var name in new[] { "Attack_Sword_A", "Attack_Sword_B", "Attack_Sword_C" })
                    {
                        if (state.IsName(name) && (seen.Count == 0 || seen[seen.Count - 1] != name)) seen.Add(name);
                    }
                }
            }

            Debug.Log("SWORD_COMBO " + string.Join(" > ", seen));
            CollectionAssert.AreEqual(new[] { "Attack_Sword_A", "Attack_Sword_B", "Attack_Sword_C", "Attack_Sword_A" }, seen,
                "A > B > C, then the fourth swing starts a new combo");
        }

        [UnityTest]
        public IEnumerator Running_jumping_and_rolling_raise_movement_cues()
        {
            var rig = new Rig();
            yield return Load(rig, false);
            var cues = new List<string>();
            void Record(string id, Vector3 p, bool positional) => cues.Add(id);
            SoundCues.Played += Record;
            try
            {
                for (var i = 0; i < 90; i++)
                {
                    rig.Motor.SetMoveInput(new Vector2(0f, 1f));
                    yield return null;
                }

                rig.Motor.RequestJump();
                for (var i = 0; i < 60; i++)
                {
                    rig.Motor.SetMoveInput(new Vector2(0f, 1f));
                    yield return null;
                }

                Assert.IsTrue(rig.Motor.TryDodge(), "roll");
                for (var i = 0; i < 40; i++) yield return null;
                rig.Motor.SetMoveInput(Vector2.zero);
            }
            finally
            {
                SoundCues.Played -= Record;
            }

            var steps = cues.Count(c => c == SoundCueIds.Footstep);
            Debug.Log($"MOVEMENT_CUES steps={steps} jump={cues.Count(c => c == SoundCueIds.Jump)} land={cues.Count(c => c == SoundCueIds.Land)} roll={cues.Count(c => c == SoundCueIds.Roll)} fxSteps={rig.Movement.Steps} landings={rig.Movement.Landings}");
            Assert.GreaterOrEqual(steps, 3, "footsteps while running");
            Assert.Contains(SoundCueIds.Jump, cues);
            Assert.Contains(SoundCueIds.Land, cues);
            Assert.Contains(SoundCueIds.Roll, cues);
            Assert.AreEqual(1, rig.Movement.Landings);
        }

        // ------------------------------------------------------------------ review frames

        private sealed class Shooter
        {
            public Camera Cam;
            private RenderTexture _rt;
            private Texture2D _tex;

            public Shooter(Camera source, int w, int h)
            {
                var go = new GameObject("PolishShotCamera");
                Cam = go.AddComponent<Camera>();
                Cam.CopyFrom(source);
                Cam.enabled = false;
                var data = go.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                Resize(w, h);
            }

            public void Resize(int w, int h)
            {
                if (_rt != null)
                {
                    Cam.targetTexture = null;
                    _rt.Release();
                    Object.Destroy(_rt);
                    Object.Destroy(_tex);
                }

                _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                _tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                Cam.targetTexture = _rt;
                Cam.aspect = w / (float)h;
            }

            public void Save(string path)
            {
                Canvas.ForceUpdateCanvases();
                Cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = _rt;
                _tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
                _tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, path.EndsWith(".png") ? _tex.EncodeToPNG() : _tex.EncodeToJPG(90));
            }

            /// <summary>Side view of the hero (and its target), slightly from the front.</summary>
            public void Frame(Vector3 hero, Vector3 target, float distance = 4.6f)
            {
                var axis = Flat(target - hero);
                axis = axis.sqrMagnitude > 0.01f ? axis.normalized : Vector3.forward;
                var side = Vector3.Cross(Vector3.up, axis);
                var focus = Vector3.Lerp(hero, target, 0.45f) + Vector3.up * 1.0f;
                Cam.transform.position = focus + side * distance - axis * 1.3f + Vector3.up * 0.9f;
                Cam.transform.rotation = Quaternion.LookRotation(focus - Cam.transform.position);
            }
        }

        private static string ShotsDir()
        {
            var dir = Environment.GetEnvironmentVariable("VOXELHEIM_POLISH_SHOTS");
            if (string.IsNullOrEmpty(dir)) return null;
            Directory.CreateDirectory(dir);
            return dir;
        }

        [UnityTest, Timeout(900000)] // several minutes of frames when enabled
        public IEnumerator Capture_final_polish_frames()
        {
            var dir = ShotsDir();
            if (dir == null) Assert.Ignore("set VOXELHEIM_POLISH_SHOTS to a folder to write the review frames");
            var rig = new Rig();
            yield return Load(rig, true);
            var shooter = new Shooter(rig.GameCam, 960, 540);
            shooter.Cam.fieldOfView = 40f;
            DamageNumbers.UseCamera(shooter.Cam);
            var log = new List<string>();
            var spawner = Object.FindAnyObjectByType<TestEncounterSpawner>();
            typeof(TestEncounterSpawner).GetField("respawnDelay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(spawner, 0.5f);

            // -- attacks: frames every 2nd frame (30 fps) from the swing start for 0.6 s, per weapon and combo step
            foreach (var (weapon, swings, distance) in new[] { (CombatIds.Sword, 3, 1.5f), (CombatIds.Axe, 2, 1.6f), (CombatIds.Staff, 2, 2.1f) })
            {
                rig.Inventory.TryEquipWeapon(weapon);
                yield return null;
                var name = weapon.Substring(weapon.IndexOf('.') + 1);
                for (var s = 0; s < swings; s++)
                {
                    EnemyController goblin = null;
                    for (var tries = 0; tries < 900 && goblin == null; tries++)
                    {
                        goblin = NearestGoblin(rig.Root.transform.position);
                        if (goblin == null) yield return null;
                    }

                    if (goblin == null) break;
                    KeepHeroUp(rig);
                    goblin = FaceGoblin(rig, distance);
                    Refill(goblin);
                    for (var i = 0; i < 2; i++) yield return null;
                    var hero = rig.Root.transform.position;
                    var target = goblin.Position;
                    for (var w = 0; w < 120 && !rig.Melee.TryAttack(); w++) yield return null;
                    var hits = 0;
                    void Count(IDamageable t, DamageResult r) => hits++;
                    rig.Melee.TargetHit += Count;
                    for (var f = 0; f <= 36; f++)
                    {
                        shooter.Frame(hero, target);
                        if (f % 2 == 0) shooter.Save(Path.Combine(dir, $"atk_{name}_{s}_f{f:D2}.jpg"));
                        yield return null;
                    }

                    rig.Melee.TargetHit -= Count;
                    log.Add($"{name} swing {s}: hits={hits}");
                }
            }

            // -- every race holds and swings the equipped weapon (shared rig and Hand.R socket): mid-swing + impact
            var appearance = rig.Root.GetComponent<Voxelheim.Player.HeroAppearance>();
            if (appearance != null)
            {
                foreach (var race in new[] { Voxelheim.Player.HeroAppearance.Elf, Voxelheim.Player.HeroAppearance.Orc })
                {
                    appearance.Apply(race);
                    foreach (var (weapon, distance) in new[] { (CombatIds.Sword, 1.5f), (CombatIds.Axe, 1.6f), (CombatIds.Staff, 2.1f) })
                    {
                        rig.Inventory.TryEquipWeapon(weapon);
                        EnemyController goblin = null;
                        for (var tries = 0; tries < 900 && goblin == null; tries++)
                        {
                            goblin = NearestGoblin(rig.Root.transform.position);
                            if (goblin == null) yield return null;
                        }

                        if (goblin == null) break;
                        KeepHeroUp(rig);
                    goblin = FaceGoblin(rig, distance);
                        Refill(goblin);
                    Refill(goblin);
                        for (var i = 0; i < 20; i++) yield return null; // let the previous combo window lapse
                        var hero = rig.Root.transform.position;
                        var target = goblin.Position;
                        for (var w = 0; w < 120 && !rig.Melee.TryAttack(); w++) yield return null;
                        var name = weapon.Substring(weapon.IndexOf('.') + 1);
                        var raceName = race.Substring(race.IndexOf('.') + 1);
                        for (var f = 0; f <= 26; f++)
                        {
                            shooter.Frame(hero, target);
                            if (f == 8 || f == 16 || f == 26) shooter.Save(Path.Combine(dir, $"race_{raceName}_{name}_f{f:D2}.jpg"));
                            yield return null;
                        }
                    }
                }

                appearance.Apply(Voxelheim.Player.HeroAppearance.Human);
                log.Add("races captured");
            }

            // -- jump and landing, then a roll: no enemies near, side camera
            foreach (var e in Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
            spawner.gameObject.SetActive(false);
            var start = rig.Root.transform.position;
            var run = Flat(rig.GameCam.transform.forward).normalized;
            for (var f = 0; f < 110; f++)
            {
                rig.Motor.SetMoveInput(new Vector2(0f, 1f));
                if (f == 20) rig.Motor.RequestJump();
                var p = rig.Root.transform.position;
                shooter.Frame(p, p + run * 2f, 5.2f);
                if (f >= 14 && f % 3 == 0) shooter.Save(Path.Combine(dir, $"jump_f{f:D3}.jpg"));
                yield return null;
            }

            for (var f = 0; f < 50; f++)
            {
                rig.Motor.SetMoveInput(new Vector2(0.7f, 0.7f));
                if (f == 6) rig.Motor.TryDodge();
                var p = rig.Root.transform.position;
                shooter.Frame(p, p + run * 2f, 5.2f);
                if (f >= 4 && f % 3 == 0) shooter.Save(Path.Combine(dir, $"roll_f{f:D3}.jpg"));
                yield return null;
            }

            rig.Motor.SetMoveInput(Vector2.zero);
            DamageNumbers.UseCamera(null);

            // -- mobile controls over the game view: a 20:9 phone with a notch, and 16:9
            var es = new GameObject("EventSystem", typeof(EventSystem));
            var mobile = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MobilePrefab));
            mobile.GetComponent<MobileControlsVisibility>().SetMode(MobileControlsVisibility.Mode.AlwaysShow);
            var canvas = mobile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = shooter.Cam;
            canvas.planeDistance = 0.5f;
            var interact = mobile.GetComponent<InteractButtonVisibility>();
            if (interact != null) interact.enabled = false;
            mobile.GetComponentsInChildren<MobileActionButton>(true).First(b => b.name == "InteractButton").gameObject.SetActive(true);
            shooter.Cam.CopyFrom(rig.GameCam);
            shooter.Cam.enabled = false;
            foreach (var (w, h, safe, scale, file) in new[]
                     {
                         (2400, 1080, Rect.MinMaxRect(0.045f, 0f, 0.97f, 1f), 1f, "mobile_2400x1080.png"),
                         (1920, 1080, new Rect(0f, 0f, 1f, 1f), 1f, "mobile_1920x1080.png"),
                         (1920, 1080, new Rect(0f, 0f, 1f, 1f), ControlSettings.MaxButtonScale, "mobile_1920x1080_scale140.png"),
                     })
            {
                shooter.Resize(w, h);
                canvas.worldCamera = shooter.Cam;
                MobileSafeArea.Simulated = safe;
                ControlSettings.Apply(1f, scale);
                for (var i = 0; i < 3; i++) yield return null;
                shooter.Cam.transform.SetPositionAndRotation(rig.GameCam.transform.position, rig.GameCam.transform.rotation);
                // a thumb on the stick (pushed up-right) and one on attack
                var stick = mobile.GetComponentInChildren<FloatingJoystick>();
                var zone = (RectTransform)stick.transform;
                var px = RectTransformUtility.WorldToScreenPoint(shooter.Cam, zone.TransformPoint(new Vector2(zone.rect.xMin + zone.rect.width * 0.45f, zone.rect.yMin + zone.rect.height * 0.42f)));
                var finger = new PointerEventData(EventSystem.current) { pointerId = 0, position = px };
                ExecuteEvents.Execute(stick.gameObject, finger, ExecuteEvents.pointerDownHandler);
                finger.position = px + new Vector2(60f, 70f) * (h / 1080f);
                ExecuteEvents.Execute(stick.gameObject, finger, ExecuteEvents.dragHandler);
                var attack = mobile.GetComponentsInChildren<MobileActionButton>(true).First(b => b.name == "AttackSlotButton");
                var press = new PointerEventData(EventSystem.current) { pointerId = 1 };
                ExecuteEvents.Execute(attack.gameObject, press, ExecuteEvents.pointerDownHandler);
                for (var i = 0; i < 12; i++) yield return null;
                shooter.Save(Path.Combine(dir, file));
                ExecuteEvents.Execute(attack.gameObject, press, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(stick.gameObject, finger, ExecuteEvents.pointerUpHandler);
                for (var i = 0; i < 20; i++) yield return null;
                log.Add($"mobile {file} stick={stick.Value}");
            }

            File.WriteAllLines(Path.Combine(dir, "capture_log.txt"), log);
            Debug.Log("POLISH_CAPTURE " + string.Join(" | ", log));
            Object.Destroy(mobile);
            Object.Destroy(es);
        }
    }
}
#endif
