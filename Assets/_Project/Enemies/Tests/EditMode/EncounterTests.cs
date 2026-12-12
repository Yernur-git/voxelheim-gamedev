using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Voxelheim.Core;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Enemies.Testing;
using Voxelheim.Progression;

namespace Voxelheim.Enemies.Tests
{
    /// <summary>Plain C# stand-in for EnemyController: real health rules, no scene.</summary>
    internal sealed class FakeActor : IEncounterActor
    {
        public static int Created;
        public readonly int Serial;
        public readonly EnemyHealthModel Health = new EnemyHealthModel(new CharacterStats(30f, 0f, 0f, 0f, 1f, 0f));
        public string EncounterId;
        public bool Visible;
        public int Spawns;
        public int Despawns;

        public FakeActor()
        {
            Serial = ++Created;
            Health.Died += () => Killed?.Invoke(this);
        }

        public Vector3 Position { get; private set; }
        public event Action<IEncounterActor> Killed;
        public event Action<IEncounterActor> DeathSequenceFinished;

        public void Spawn(in EncounterRequest request)
        {
            EncounterId = request.EncounterId;
            Position = request.Position;
            Health.Reset(new CharacterStats(30f, 0f, 0f, 0f, 1f, 0f));
            Visible = true;
            Spawns++;
        }

        public void Despawn()
        {
            Visible = false;
            Despawns++;
        }

        public DamageResult Hit(float amount) => Health.Apply(new DamageRequest(amount, DamageType.Physical, CombatTeam.Player, null), new DamageFormula());

        /// <summary>A buggy actor could report death twice; the core must still reward once.</summary>
        public void RaiseKilledAgain() => Killed?.Invoke(this);

        public void FinishDeath() => DeathSequenceFinished?.Invoke(this);
    }

    public class EncounterCoreTests
    {
        private const string Goblin = "enemy.goblin_raider";
        private const string Skeleton = "enemy.skeleton_guard";

        private List<FakeActor> _actors;
        private ProgressionState _progression;

        private EncounterCore NewCore(int cap = 3)
        {
            FakeActor.Created = 0;
            _actors = new List<FakeActor>();
            _progression = new ProgressionState(
                new List<RaceInfo> { new RaceInfo("race.human", "race.human.name", new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f)) },
                new LevelCurve(new[] { 100, 150, 200 }, new StatBlock(10f, 5f, 1f, 1f, 0f, 1f)),
                FactionModifiers.CreateDefault());
            var core = new EncounterCore(cap) { Progression = _progression };
            core.RegisterType(Goblin, 25, () =>
            {
                var a = new FakeActor();
                _actors.Add(a);
                return a;
            });
            core.RegisterType(Skeleton, 45, () =>
            {
                var a = new FakeActor();
                _actors.Add(a);
                return a;
            });
            return core;
        }

        private static EncounterRequest Request(string id, string type = Goblin) => new EncounterRequest(id, type, new Vector3(1f, 0f, 2f), Quaternion.identity);

        private FakeActor ActorOf(string encounterId) => _actors.Find(a => a.Visible && a.EncounterId == encounterId);

        [Test]
        public void Activate_spawns_and_tracks_the_encounter()
        {
            var core = NewCore();
            Assert.IsTrue(core.TryActivate(Request("spawn.forest_edge#1")));
            Assert.IsTrue(core.IsActive("spawn.forest_edge#1"));
            Assert.AreEqual(1, core.ActiveCount);
            var actor = ActorOf("spawn.forest_edge#1");
            Assert.IsNotNull(actor);
            Assert.AreEqual(new Vector3(1f, 0f, 2f), actor.Position);
        }

        [Test]
        public void Rejects_unknown_type_duplicate_id_and_empty_id()
        {
            var core = NewCore();
            var reasons = new List<string>();
            core.Rejected += reasons.Add;
            Assert.IsFalse(core.TryActivate(Request("a", "enemy.dragon")));
            Assert.IsTrue(core.TryActivate(Request("a")));
            Assert.IsFalse(core.TryActivate(Request("a")));
            Assert.IsFalse(core.TryActivate(Request("")));
            Assert.IsFalse(core.TryActivate(Request(null)));
            Assert.AreEqual(1, core.ActiveCount);
            Assert.AreEqual(4, reasons.Count);
        }

        [Test]
        public void Active_cap_is_global_across_types_and_freed_by_deactivate()
        {
            var core = NewCore(cap: 3);
            Assert.IsTrue(core.TryActivate(Request("g1")));
            Assert.IsTrue(core.TryActivate(Request("s1", Skeleton)));
            Assert.IsTrue(core.TryActivate(Request("g2")));
            Assert.IsFalse(core.TryActivate(Request("g3")), "cap reached");
            Assert.IsFalse(core.TryActivate(Request("s2", Skeleton)), "cap is global");

            core.Deactivate("g1");
            Assert.IsFalse(core.IsActive("g1"));
            Assert.AreEqual(2, core.ActiveCount);
            Assert.IsTrue(core.TryActivate(Request("g3")));
            Assert.AreEqual(0, _progression.Snapshot.Xp, "deactivation gives no reward");
        }

        [Test]
        public void Pool_reuses_instances_per_type()
        {
            var core = NewCore();
            for (var i = 0; i < 5; i++)
            {
                Assert.IsTrue(core.TryActivate(Request($"g{i}")));
                core.Deactivate($"g{i}");
            }

            var (created, inactive) = core.GetPoolStats(Goblin);
            Assert.AreEqual(1, created, "one goblin instance reused five times");
            Assert.AreEqual(1, inactive);
            Assert.AreEqual(5, _actors[0].Spawns);
            Assert.AreEqual(5, _actors[0].Despawns);
            Assert.IsFalse(_actors[0].Visible);

            Assert.IsTrue(core.TryActivate(Request("s0", Skeleton)));
            Assert.AreEqual(1, core.GetPoolStats(Skeleton).created);
            Assert.AreEqual(2, FakeActor.Created, "types never share instances");
        }

        [Test]
        public void Killed_enemy_is_reused_only_after_its_death_sequence()
        {
            var core = NewCore();
            core.TryActivate(Request("g1"));
            var first = ActorOf("g1");
            first.Hit(1000f);
            Assert.IsFalse(core.IsActive("g1"));
            Assert.AreEqual(1, core.ActiveCount, "the body still counts toward the cap while dying");

            core.TryActivate(Request("g2"));
            Assert.AreNotSame(first, ActorOf("g2"), "the dying body is not handed out");

            first.FinishDeath();
            Assert.AreEqual(1, core.ActiveCount);
            Assert.IsFalse(first.Visible);
            core.TryActivate(Request("g3"));
            Assert.AreSame(first, ActorOf("g3"), "returned to the pool and reused");
        }

        [Test]
        public void Defeat_grants_xp_then_raises_EnemyDefeated_exactly_once()
        {
            var core = NewCore();
            var events = new List<EnemyDefeatedInfo>();
            var xpWhenRaised = -1;
            core.EnemyDefeated += info =>
            {
                events.Add(info);
                xpWhenRaised = _progression.Snapshot.Xp;
            };

            core.TryActivate(Request("spawn.forest_edge#7"));
            var actor = ActorOf("spawn.forest_edge#7");
            Assert.IsFalse(actor.Hit(10f).Killed);
            Assert.IsTrue(actor.Hit(1000f).Killed);
            // Repeated damage on the dead body and a duplicate death report.
            for (var i = 0; i < 5; i++) Assert.IsFalse(actor.Hit(50f).Killed);
            actor.RaiseKilledAgain();
            actor.RaiseKilledAgain();

            Assert.AreEqual(1, events.Count);
            Assert.AreEqual("spawn.forest_edge#7", events[0].EncounterId);
            Assert.AreEqual(Goblin, events[0].EnemyTypeId);
            Assert.AreEqual(25, events[0].XpGranted);
            Assert.AreEqual(25, xpWhenRaised, "XP is granted before the event");
            Assert.AreEqual(25, _progression.Snapshot.Xp);
            Assert.IsTrue(_progression.HasGranted("spawn.forest_edge#7"));

            actor.FinishDeath();
            actor.FinishDeath();
            Assert.AreEqual(0, core.ActiveCount);
            Assert.AreEqual(1, events.Count);
        }

        [Test]
        public void Defeated_encounter_id_cannot_be_reactivated()
        {
            var core = NewCore();
            var events = 0;
            core.EnemyDefeated += _ => events++;
            var id = EncounterIds.ForFloorSlot("floor.ruins_1", "guard_1", 1);
            Assert.AreEqual("floor.ruins_1.guard_1#1", id);
            core.TryActivate(Request(id));
            ActorOf(id).Hit(1000f);
            _actors[0].FinishDeath();
            Assert.IsTrue(core.WasDefeated(id));
            Assert.IsFalse(core.TryActivate(Request(id)), "defeated ID refused in the same session");
            Assert.AreEqual(1, events);
            Assert.AreEqual(25, _progression.Snapshot.Xp);
        }

        [Test]
        public void New_floor_run_ids_are_accepted_while_the_old_run_stays_refused()
        {
            var core = NewCore(cap: 6);
            var rewarded = new List<string>();
            core.EnemyDefeated += info => rewarded.Add(info.EncounterId);

            for (var run = 1; run <= 3; run++)
            {
                for (var slot = 1; slot <= 2; slot++)
                {
                    var id = EncounterIds.ForFloorSlot("floor.ruins_1", "guard_" + slot, run);
                    Assert.AreEqual($"floor.ruins_1.guard_{slot}#{run}", id);
                    Assert.IsTrue(core.TryActivate(Request(id)), id);
                    ActorOf(id).Hit(1000f);
                    ActorOf(id).FinishDeath();
                }

                Assert.IsFalse(core.TryActivate(Request(EncounterIds.ForFloorSlot("floor.ruins_1", "guard_1", run))), "same run again");
            }

            Assert.AreEqual(6, rewarded.Count);
            Assert.AreEqual(6 * 25, _progression.Curve.TotalXpForLevel(_progression.Snapshot.Level) + _progression.Snapshot.Xp);
        }

        [Test]
        public void Encounter_ids_are_parsed_by_the_shared_format()
        {
            Assert.IsTrue(EncounterIds.IsEncounterId("floor.ruins_1.guard_1#4"));
            Assert.IsTrue(EncounterIds.IsEncounterId(EncounterIds.Create("spawn.enemies_test", 2)));
            Assert.IsFalse(EncounterIds.IsEncounterId("floor.ruins_1.a"));
        }

        [Test]
        public void Non_standard_id_is_reported_but_still_accepted()
        {
            var core = NewCore();
            var reported = new List<string>();
            var rejected = new List<string>();
            core.NonStandardId += reported.Add;
            core.Rejected += rejected.Add;

            Assert.IsTrue(core.TryActivate(Request("g1")), "not rejected, only reported");
            Assert.IsTrue(core.TryActivate(Request("spawn.forest_edge#1")));
            Assert.IsTrue(core.TryActivate(Request("floor.ruins_1.guard_2#5")));
            Assert.IsFalse(core.TryActivate(Request("")));

            CollectionAssert.AreEqual(new[] { "g1" }, reported);
            Assert.AreEqual(1, rejected.Count, "only the empty ID is rejected");
        }

        [Test]
        public void Reset_for_new_game_pools_everything_without_reward_and_forgets_defeated_ids()
        {
            var core = NewCore(cap: 5);
            var events = new List<EnemyDefeatedInfo>();
            core.EnemyDefeated += events.Add;

            core.TryActivate(Request("spawn.forest_edge#1"));
            core.TryActivate(Request("spawn.ruins_entrance#2", Skeleton));
            core.TryActivate(Request("floor.ruins_1.guard_1#3"));
            var dying = ActorOf("floor.ruins_1.guard_1#3");
            dying.Hit(1000f); // defeated, body still playing its death
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(25, _progression.Snapshot.Xp);
            Assert.AreEqual(3, core.ActiveCount);
            Assert.AreEqual(1, core.DefeatedCount);

            ((ISaveParticipant)core).ResetForNewGame();

            Assert.AreEqual(0, core.ActiveCount, "every enemy is back in the pool");
            Assert.IsFalse(core.IsActive("spawn.forest_edge#1"));
            Assert.IsFalse(core.IsActive("spawn.ruins_entrance#2"));
            Assert.AreEqual(0, core.DefeatedCount);
            Assert.IsFalse(core.WasDefeated("floor.ruins_1.guard_1#3"));
            Assert.IsTrue(_actors.TrueForAll(a => !a.Visible), "all actors despawned");
            Assert.AreEqual(1, events.Count, "no reward for deactivated enemies");
            Assert.AreEqual(25, _progression.Snapshot.Xp);

            // The dying body finishing its animation after the reset changes nothing.
            dying.FinishDeath();
            Assert.AreEqual(0, core.ActiveCount);

            // IDs can be activated again (World re-spawns from its loaded state).
            Assert.IsTrue(core.TryActivate(Request("floor.ruins_1.guard_1#3")));
            Assert.IsTrue(core.TryActivate(Request("spawn.forest_edge#1")));
            Assert.AreEqual(2, core.ActiveCount);
            Assert.AreEqual(2, core.GetPoolStats(Goblin).created, "pooled bodies are reused after the reset");
        }

        [Test]
        public void Read_from_pools_everything_and_accepts_defeated_ids_again()
        {
            var core = NewCore();
            var id = "spawn.forest_edge#4";
            core.TryActivate(Request(id));
            ActorOf(id).Hit(1000f);
            ActorOf(id).FinishDeath();
            core.TryActivate(Request("spawn.forest_edge#5"));
            Assert.IsFalse(core.TryActivate(Request(id)), "refused in this session");

            var data = new SaveData();
            ((ISaveParticipant)core).ReadFrom(data);

            Assert.AreEqual(0, core.ActiveCount);
            Assert.IsFalse(core.WasDefeated(id));
            Assert.IsTrue(core.TryActivate(Request(id)), "accepted again after load");
        }

        [Test]
        public void Encounter_save_participant_writes_nothing_and_runs_with_progression()
        {
            var core = NewCore();
            ISaveParticipant participant = core;
            Assert.AreEqual(SaveLoadPhase.CharacterAndProgression, participant.Phase);
            core.TryActivate(Request("spawn.forest_edge#1"));
            ActorOf("spawn.forest_edge#1").Hit(1000f);

            var data = new SaveData { savedAtUtc = "2026-12-08T00:00:00Z" };
            var before = JsonUtility.ToJson(data);
            participant.WriteTo(data);
            Assert.AreEqual(before, JsonUtility.ToJson(data), "no section is touched");

            Assert.IsTrue(typeof(ISaveParticipant).IsAssignableFrom(typeof(EncounterManager)), "the scene manager registers with the save coordinator");
        }

        [Test]
        public void Kill_xp_is_not_written_to_the_save_but_quest_xp_is()
        {
            var core = NewCore();
            core.TryActivate(Request("spawn.forest_edge#9"));
            ActorOf("spawn.forest_edge#9").Hit(1000f);
            Assert.IsTrue(_progression.TryGrantXp(10, "quest.clear_ruins"));

            var data = new SaveData();
            _progression.WriteTo(data);
            CollectionAssert.AreEqual(new[] { "quest.clear_ruins" }, data.character.grantedXpIds);
            Assert.AreEqual(35, data.character.xp);
        }

        [Test]
        public void Xp_from_several_kills_levels_up_the_player()
        {
            var core = NewCore(cap: 10);
            for (var i = 1; i <= 4; i++)
            {
                core.TryActivate(Request($"spawn.forest_edge#{i}"));
                ActorOf($"spawn.forest_edge#{i}").Hit(1000f);
            }

            Assert.AreEqual(2, _progression.Snapshot.Level); // 4 × 25 = 100
            Assert.AreEqual(0, _progression.Snapshot.Xp);
        }

        [Test]
        public void Without_progression_the_event_still_fires_with_zero_xp()
        {
            var core = NewCore();
            core.Progression = null;
            var events = new List<EnemyDefeatedInfo>();
            core.EnemyDefeated += events.Add;
            core.TryActivate(Request("g1"));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("no IProgression"));
            ActorOf("g1").Hit(1000f);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(0, events[0].XpGranted);
        }

        [Test]
        public void Same_team_and_dead_hits_are_ignored_by_enemy_health()
        {
            var health = new EnemyHealthModel(new CharacterStats(20f, 0f, 0f, 0f, 1f, 0f));
            var deaths = 0;
            health.Died += () => deaths++;
            Assert.AreEqual(0f, health.Apply(new DamageRequest(50f, DamageType.Physical, CombatTeam.Enemy, null), null).Applied);
            Assert.AreEqual(20f, health.Health);
            var kill = health.Apply(new DamageRequest(50f, DamageType.Physical, CombatTeam.Player, null), null);
            Assert.IsTrue(kill.Killed);
            Assert.AreEqual(20f, kill.Applied, "never removes more than the remaining health");
            Assert.AreEqual(0f, health.Health);
            Assert.IsFalse(health.Apply(new DamageRequest(50f, DamageType.Physical, CombatTeam.Player, null), null).Killed);
            Assert.AreEqual(1, deaths);
        }

        [Test]
        public void Enemy_health_uses_the_damage_formula_mitigation()
        {
            var health = new EnemyHealthModel(new CharacterStats(100f, 0f, 0f, 0f, 1f, 50f));
            var result = health.Apply(new DamageRequest(40f, DamageType.Physical, CombatTeam.Player, null), new DamageFormula());
            Assert.AreEqual(20f, result.Applied, 1e-4f); // defense 50 vs K 50 blocks half
            Assert.AreEqual(80f, health.Health, 1e-4f);
        }
    }

    public class EnemyAssetTests
    {
        [TestCase("enemy_goblin_raider", "enemy.goblin_raider")]
        [TestCase("enemy_skeleton_guard", "enemy.skeleton_guard")]
        public void Definition_and_prefab_are_wired(string file, string id)
        {
            var definition = AssetDatabase.LoadAssetAtPath<EnemyDefinition>($"Assets/_Project/Enemies/Data/{file}.asset");
            Assert.IsNotNull(definition, file);
            Assert.AreEqual(id, definition.Id);
            Assert.IsTrue(definition.HasValidId);
            Assert.AreEqual(id + ".name", definition.NameKey);
            Assert.Greater(definition.XpReward, 0);
            Assert.Greater(definition.Stats.MaxHealth, 0f);
            Assert.GreaterOrEqual(definition.LoseRange, definition.DetectRange);
            Assert.Greater(definition.DetectRange, definition.AttackRange);

            var prefab = definition.Prefab;
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(prefab.GetComponent<NavMeshAgent>());
            Assert.IsNotNull(prefab.GetComponent<EnemyHealth>());
            var controller = prefab.GetComponent<EnemyController>();
            Assert.IsNotNull(controller);
            Assert.AreSame(definition, controller.Definition);
            var animator = prefab.GetComponentInChildren<Animator>();
            Assert.IsNotNull(animator);
            Assert.IsNotNull(animator.runtimeAnimatorController);
            Assert.IsFalse(animator.applyRootMotion);
            var clipNames = new HashSet<string>();
            foreach (var clip in animator.runtimeAnimatorController.animationClips) clipNames.Add(clip.name);
            foreach (var name in EnemyAnimator.ClipNames) Assert.IsTrue(clipNames.Contains(name), $"{file} clip {name}");
        }

        [Test]
        public void Goblin_is_fast_and_weak_skeleton_is_slow_and_armoured()
        {
            var goblin = AssetDatabase.LoadAssetAtPath<EnemyDefinition>("Assets/_Project/Enemies/Data/enemy_goblin_raider.asset");
            var skeleton = AssetDatabase.LoadAssetAtPath<EnemyDefinition>("Assets/_Project/Enemies/Data/enemy_skeleton_guard.asset");
            Assert.Greater(goblin.ChaseSpeed, skeleton.ChaseSpeed);
            Assert.Less(goblin.Stats.MaxHealth, skeleton.Stats.MaxHealth);
            Assert.Less(goblin.Stats.Defense, skeleton.Stats.Defense);
            Assert.Less(goblin.XpReward, skeleton.XpReward);
        }

        [TestCase("Assets/_Project/Enemies/Prefabs/enemy_goblin_raider.prefab")]
        [TestCase("Assets/_Project/Enemies/Prefabs/enemy_skeleton_guard.prefab")]
        public void Enemy_health_is_on_the_prefab_root_and_found_from_every_collider(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Assert.IsNotNull(prefab.GetComponent<EnemyHealth>(), "EnemyHealth sits on the prefab root");
            Assert.AreEqual(1, prefab.GetComponentsInChildren<IDamageable>(true).Length, "exactly one damageable per enemy");

            // Prefab assets are not active in a hierarchy (GetComponentInParent skips them): check a scene instance.
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var health = instance.GetComponent<EnemyHealth>();
                var colliders = instance.GetComponentsInChildren<Collider>(true);
                Assert.Greater(colliders.Length, 0, "the enemy can be hit");
                foreach (var collider in colliders)
                {
                    Assert.AreSame(health, Damageables.Find(collider), collider.name);
                    Assert.IsNull(Damageables.FindHostile(collider, CombatTeam.Enemy), "enemies ignore their own team");
                }

                Assert.AreSame(health, Damageables.Find(instance.GetComponent<EnemyController>()), "lookup from the controller");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void Progression_table_has_only_race_keys_and_no_faction_keys()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Progression/Resources/Localization/progression.json");
            var table = JsonUtility.FromJson<LocTable>(text.text);
            var keys = new List<string>();
            foreach (var e in table.entries) keys.Add(e.key);
            CollectionAssert.AreEquivalent(new[]
            {
                "race.human.name", "race.human.desc", "race.elf.name", "race.elf.desc", "race.orc.name", "race.orc.desc",
            }, keys);
            Assert.IsFalse(keys.Exists(k => k.StartsWith("faction.", StringComparison.Ordinal)), "faction.* belongs to World");
        }

        [TestCase("Assets/_Project/Progression/Resources/Localization/progression.json", "race.human.name", "race.orc.desc")]
        [TestCase("Assets/_Project/Enemies/Resources/Localization/enemies.json", "enemy.goblin_raider.name", "enemy.skeleton_guard.desc")]
        public void Localization_files_have_en_ru_kk(string path, string firstKey, string lastKey)
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            Assert.IsNotNull(text, path);
            var table = JsonUtility.FromJson<LocTable>(text.text);
            Assert.IsNotNull(table?.entries);
            var keys = new HashSet<string>();
            foreach (var e in table.entries)
            {
                Assert.IsTrue(keys.Add(e.key), "duplicate key " + e.key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.en), e.key + " en");
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.ru), e.key + " ru");
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.kk), e.key + " kk");
            }

            Assert.IsTrue(keys.Contains(firstKey));
            Assert.IsTrue(keys.Contains(lastKey));
        }

        [Serializable]
        private sealed class LocTable
        {
            public LocEntry[] entries;
        }

        [Serializable]
        private sealed class LocEntry
        {
            public string key;
            public string en;
            public string ru;
            public string kk;
        }
    }

    /// <summary>The test-scene player stand-in follows the new IPlayerCharacter / IDamageable rules.</summary>
    public class StubPlayerCharacterTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        }

        private StubPlayerCharacter NewLivingStub()
        {
            _go = new GameObject("StubPlayer");
            var stub = _go.AddComponent<StubPlayerCharacter>();
            stub.Respawn(Vector3.zero, Quaternion.identity); // Awake does not run in edit mode: start a life explicitly
            Assert.IsTrue(stub.IsAlive);
            return stub;
        }

        [Test]
        public void Teleport_moves_the_living_player_and_keeps_hp_without_vitals_event()
        {
            var stub = NewLivingStub();
            stub.ApplyDamage(new DamageRequest(30f, DamageType.Physical, CombatTeam.Enemy, null));
            var hp = stub.Vitals.Health;
            Assert.Less(hp, stub.Vitals.MaxHealth);
            var vitalsEvents = 0;
            stub.VitalsChanged += _ => vitalsEvents++;

            IPlayerCharacter player = stub;
            var rotation = Quaternion.Euler(0f, 90f, 0f);
            player.Teleport(new Vector3(10f, 2f, -4f), rotation);

            Assert.AreEqual(new Vector3(10f, 2f, -4f), player.Root.position);
            Assert.AreEqual(0f, Quaternion.Angle(rotation, player.Root.rotation), 1e-3f);
            Assert.AreEqual(hp, stub.Vitals.Health, "HP unchanged");
            Assert.AreEqual(0, vitalsEvents, "no VitalsChanged");
            Assert.AreEqual(1, stub.TeleportCount);
        }

        [Test]
        public void Teleport_is_ignored_while_dead()
        {
            var stub = NewLivingStub();
            Assert.IsTrue(stub.ApplyDamage(new DamageRequest(10000f, DamageType.Physical, CombatTeam.Enemy, null)).Killed);
            Assert.IsFalse(stub.IsAlive);

            stub.Teleport(new Vector3(5f, 0f, 5f), Quaternion.identity);

            Assert.AreEqual(Vector3.zero, stub.transform.position);
            Assert.AreEqual(0f, stub.Vitals.Health);
            Assert.AreEqual(0, stub.TeleportCount);
        }

        [Test]
        public void Stub_player_is_found_from_a_child_collider_and_ignores_its_own_team()
        {
            var stub = NewLivingStub();
            var child = new GameObject("Hitbox");
            child.transform.SetParent(_go.transform, false);
            var collider = child.AddComponent<BoxCollider>();

            Assert.AreSame(stub, Damageables.Find(collider));
            Assert.AreSame(stub, Damageables.FindHostile(collider, CombatTeam.Enemy));
            Assert.IsNull(Damageables.FindHostile(collider, CombatTeam.Player), "same team");
            Assert.AreEqual(0f, stub.ApplyDamage(new DamageRequest(10f, DamageType.Physical, CombatTeam.Player, null)).Applied);
        }
    }
}
