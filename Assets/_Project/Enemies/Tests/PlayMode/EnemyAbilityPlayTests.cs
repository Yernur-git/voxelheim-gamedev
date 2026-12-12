using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;
using Voxelheim.Enemies.AI;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Enemies.Testing;

namespace Voxelheim.Enemies.PlayModeTests
{
    /// <summary>
    /// Boss and caster behaviour on runtime-built objects (no scene assets, no NavMesh: the agents stay disabled, so
    /// the enemies stand still and only the ability logic runs): magic bolt hits, slam telegraph and area damage,
    /// summons by phase and dismissal on death.
    /// </summary>
    public class EnemyAbilityPlayTests
    {
        private readonly List<Object> _created = new List<Object>();

        /// <summary>Records summons instead of spawning real adds.</summary>
        private sealed class RecordingSummoner : IEnemySummoner
        {
            public readonly List<EncounterRequest> Requests = new List<EncounterRequest>();
            public readonly HashSet<string> Active = new HashSet<string>();
            public readonly List<string> Dismissed = new List<string>();

            public bool TrySummon(in EncounterRequest request, out IEncounterActor actor)
            {
                Requests.Add(request);
                Active.Add(request.EncounterId);
                actor = null;
                return true;
            }

            public bool IsActive(string encounterId) => Active.Contains(encounterId);

            public void Dismiss(string encounterId)
            {
                if (Active.Remove(encounterId)) Dismissed.Add(encounterId);
            }
        }

        /// <summary>
        /// Every test starts in an empty scene: an earlier test (EnemiesTestScenePlayTests) leaves EnemiesTest.unity loaded,
        /// and its ground, walls and enemies would stop or attract the bolts.
        /// </summary>
        [UnitySetUp]
        public IEnumerator EmptyScene()
        {
            var empty = SceneManager.CreateScene("EnemyAbilityTest" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene != empty && scene.isLoaded && !scene.name.StartsWith("InitTestScene", System.StringComparison.Ordinal)) yield return SceneManager.UnloadSceneAsync(scene);
            }

            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created)
            {
                if (o != null) Object.Destroy(o);
            }

            _created.Clear();
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        private StubPlayerCharacter NewPlayer(Vector3 position)
        {
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            go.name = "StubPlayer";
            go.transform.position = position;
            go.SetActive(false);
            var stub = go.AddComponent<StubPlayerCharacter>();
#if UNITY_EDITOR
            var so = new UnityEditor.SerializedObject(stub);
            so.FindProperty("autoAttack").boolValue = false;
            so.FindProperty("autoRespawnSeconds").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            go.SetActive(true);
            return stub;
        }

        private EnemyDefinition NewDefinition(float maxHealth, float attackRange, DamageType type)
        {
            var definition = Track(ScriptableObject.CreateInstance<EnemyDefinition>());
#if UNITY_EDITOR
            definition.EditorSetup("enemy.test.name", "enemy.test.desc", "Test", new CharacterStats(maxHealth, 0f, 5f, 5f, 1f, 0f), 10,
                1f, 2f, 0f, 1f, 12f, 16f, 40f, attackRange, 4f, type, 1.5f, 0.2f, null, 1f);
#endif
            return definition;
        }

        /// <summary>An enemy root like the prefabs (agent disabled: no NavMesh in this test).</summary>
        private GameObject NewEnemyRoot(string name, Vector3 position)
        {
            var go = Track(new GameObject(name));
            go.SetActive(false);
            go.transform.position = position;
            go.AddComponent<NavMeshAgent>().enabled = false;
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.radius = 0.4f;
            capsule.height = 1.8f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            go.AddComponent<EnemyHealth>();
            go.AddComponent<EnemyController>();
            return go;
        }

        private static void Spawn(EnemyController controller, string encounterId, Vector3 position, Vector3 facing)
        {
            controller.gameObject.SetActive(true);
            controller.Spawn(new EncounterRequest(encounterId, "enemy.test", position, Quaternion.LookRotation(facing)));
        }

        private static void Hit(EnemyController enemy, float amount)
        {
            enemy.Health.ApplyDamage(new DamageRequest(amount, DamageType.Physical, CombatTeam.Player, null));
        }

        [UnityTest]
        public IEnumerator Magic_bolt_passes_allies_hits_the_player_and_stops_at_walls()
        {
            var player = NewPlayer(new Vector3(0f, 1f, 6f));
            var ally = NewEnemyRoot("Ally", new Vector3(0f, 0f, 3f));
            ally.SetActive(true);
            var allyHealth = ally.GetComponent<EnemyHealth>().Health;
            var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.transform.position = new Vector3(10f, 1f, 3f);
            wall.transform.localScale = new Vector3(1f, 3f, 1f);
            Physics.SyncTransforms();

            var bolt = Track(new GameObject("Bolt")).AddComponent<MagicBolt>();
            var finished = 0;
            bolt.Launch(new Vector3(0f, 1f, 0f), Vector3.forward, 7f, 3f, 12f, DamageType.Magic, null, null, _ => finished++);
            var t = 0f;
            while (bolt.IsFlying && t < 3f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(1, finished);
            Assert.AreSame(player, bolt.LastHit, "the ally (team Enemy) was passed, the player hit");
            Assert.AreEqual(12f, player.TotalDamageTaken, 0.01f);
            Assert.AreEqual(allyHealth, ally.GetComponent<EnemyHealth>().Health, "allies are not hurt");

            bolt.Launch(new Vector3(7f, 1f, 3f), Vector3.right, 7f, 3f, 12f, DamageType.Magic, null, null, _ => finished++);
            t = 0f;
            while (bolt.IsFlying && t < 3f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(2, finished);
            Assert.IsTrue(bolt.LastStoppedByWorld);
            Assert.Less(bolt.transform.position.x, 10f, "stopped at the wall");
            Assert.AreEqual(12f, player.TotalDamageTaken, 0.01f);
        }

        [UnityTest]
        public IEnumerator Cornered_shaman_casts_a_bolt_that_hits_the_player()
        {
            var player = NewPlayer(new Vector3(0f, 0f, 4f));
            var template = Track(new GameObject("BoltTemplate"));
            template.SetActive(false);
            var boltTemplate = template.AddComponent<MagicBolt>();

            var root = NewEnemyRoot("Shaman", Vector3.zero);
            var caster = root.AddComponent<RangedCasterAbility>();
            caster.Configure(boltTemplate, null);
            var controller = root.GetComponent<EnemyController>();
            controller.Bind(NewDefinition(35f, 8f, DamageType.Magic), null, player, null, null);
            Spawn(controller, "spawn.east_quarry#1", Vector3.zero, Vector3.forward);

            var t = 0f;
            while (player.TotalDamageTaken <= 0f && t < 4f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(EnemyState.Attack, controller.State, "the player is inside the cast range");
            Assert.Greater(player.TotalDamageTaken, 0f, "the bolt reached the player");
            Assert.IsFalse(caster.IsRetreating, "no NavMesh behind: cornered, stands and casts");
            Assert.IsNull(root.GetComponent<IBossTarget>());
            CollectionAssert.Contains((ICollection)CombatTargets.Active, controller);
        }

        [UnityTest]
        public IEnumerator Boss_summons_once_per_phase_and_dismisses_adds_without_reward_on_death()
        {
            var player = NewPlayer(new Vector3(0f, 0f, 2.5f));
            var root = NewEnemyRoot("Guardian", Vector3.zero);
            var ring = new GameObject("SlamTelegraph");
            ring.transform.SetParent(root.transform, false);
            var telegraph = ring.AddComponent<GroundTelegraph>();
            var boss = root.AddComponent<BossAbility>();
            boss.Configure(true, new[]
            {
                new BossPhase(0.66f, summonCount: 2),
                new BossPhase(0.33f, summonCount: 2, enraged: true, attackSpeedMultiplier: 1.4f),
            }, telegraph, false, "enemy.skeleton_guard");
            var phases = new List<int>();
            boss.PhaseChanged += phases.Add;

            var summoner = new RecordingSummoner();
            var controller = root.GetComponent<EnemyController>();
            controller.Bind(NewDefinition(100f, 1f, DamageType.Physical), null, player, null, null, summoner);
            var bossId = EncounterIds.Create("floor.ruins_3.guardian", 12);
            Spawn(controller, bossId, Vector3.zero, Vector3.forward);
            yield return null;

            CollectionAssert.Contains((ICollection)CombatTargets.Active, boss, "registered as IBossTarget");
            CollectionAssert.DoesNotContain((ICollection)CombatTargets.Active, controller);
            Assert.AreEqual(1, boss.Phase);

            Hit(controller, 20f);
            yield return null;
            Assert.AreEqual(0, summoner.Requests.Count, "80 %: still phase 1");

            Hit(controller, 20f); // 60 %
            yield return null;
            yield return null;
            Assert.AreEqual(2, boss.Phase);
            Assert.AreEqual(2, summoner.Requests.Count);
            Assert.AreEqual("floor.ruins_3.guardian_add_1#12", summoner.Requests[0].EncounterId);
            Assert.AreEqual("floor.ruins_3.guardian_add_2#12", summoner.Requests[1].EncounterId);
            Assert.AreEqual("enemy.skeleton_guard", summoner.Requests[0].EnemyTypeId);
            Assert.AreSame(boss, BossTargets.Find(player.transform.position, Time.time));

            Hit(controller, 5f);
            yield return null;
            Assert.AreEqual(2, summoner.Requests.Count, "phase 2 summons once");

            Hit(controller, 30f); // 25 %
            yield return null;
            yield return null;
            Assert.AreEqual(3, boss.Phase);
            Assert.AreEqual(4, summoner.Requests.Count);
            Assert.AreEqual("floor.ruins_3.guardian_add_4#12", summoner.Requests[3].EncounterId);
            Assert.AreEqual(1.4f, controller.AttackSpeedMultiplier, 1e-4f);

            summoner.Active.Remove("floor.ruins_3.guardian_add_1#12"); // killed by the player meanwhile
            Hit(controller, 1000f);
            yield return null;
            yield return null;
            Assert.AreEqual(EnemyState.Dead, controller.State);
            CollectionAssert.AreEquivalent(new[]
            {
                "floor.ruins_3.guardian_add_2#12", "floor.ruins_3.guardian_add_3#12", "floor.ruins_3.guardian_add_4#12",
            }, summoner.Dismissed);
            Assert.AreEqual(4, summoner.Requests.Count, "no summons after death");
            Assert.AreEqual(3, boss.Phase, "phase never goes back");
            CollectionAssert.AreEqual(new[] { 2, 3 }, phases);
        }

        [UnityTest]
        public IEnumerator Boss_slam_is_telegraphed_then_damages_the_player_inside_the_ring()
        {
            var player = NewPlayer(new Vector3(0f, 0f, 2.5f));
            var root = NewEnemyRoot("Warchief", Vector3.zero);
            var ring = new GameObject("SlamTelegraph");
            ring.transform.SetParent(root.transform, false);
            var telegraph = ring.AddComponent<GroundTelegraph>();
            var boss = root.AddComponent<BossAbility>();
            boss.Configure(false, new[] { new BossPhase(0.5f, slamEnabled: true, enraged: true, damageMultiplier: 1.3f) }, telegraph, false, null);
            var landed = new List<int>();
            boss.SlamLanded += landed.Add;
            var enraged = 0;
            boss.BossEnraged += () => enraged++;

            var controller = root.GetComponent<EnemyController>();
            controller.Bind(NewDefinition(200f, 1f, DamageType.Physical), null, player, null, null);
            Spawn(controller, EncounterIds.Create("floor.ruins_2.warchief", 5), Vector3.zero, Vector3.forward);
            yield return null;

            Hit(controller, 110f); // 45 %: enrage, slam ready
            var t = 0f;
            while (!boss.IsBusy && t < 1f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(1, enraged);
            Assert.IsTrue(boss.IsBusy, "slam started");
            Assert.IsTrue(telegraph.IsShown, "ring on the ground before the impact");
            Assert.IsTrue(telegraph.Contains(player.transform.position));
            Assert.AreEqual(0f, player.TotalDamageTaken, "no damage during the telegraph");
            Assert.AreEqual(2, telegraph.GetComponentsInChildren<MeshRenderer>(true).Length, "ring + fill, no light");
            Assert.IsEmpty(root.GetComponentsInChildren<Light>(true));

            t = 0f;
            while (landed.Count == 0 && t < 2f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(1, landed.Count);
            Assert.AreEqual(1, landed[0], "the player inside the radius was hit once");
            Assert.Greater(player.TotalDamageTaken, 0f);
            Assert.IsFalse(telegraph.IsShown);
            Assert.AreSame(root.transform, telegraph.transform.parent, "decal back under its owner");

            t = 0f;
            while (boss.IsBusy && t < 2f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(boss.IsBusy, "AI resumed after the recovery");
        }
    }
}
