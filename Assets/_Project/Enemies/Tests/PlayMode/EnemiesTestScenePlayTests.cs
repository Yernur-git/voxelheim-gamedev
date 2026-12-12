using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;
using Voxelheim.Enemies.AI;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Enemies.Testing;
using Voxelheim.Progression;

namespace Voxelheim.Enemies.PlayModeTests
{
    /// <summary>
    /// Runs the real EnemiesTest scene: NavMesh agents patrol/chase/attack the stub player, the stub kills
    /// them, XP is granted once per encounter and the pool reuses bodies. Saves one runtime screenshot.
    /// </summary>
    public class EnemiesTestScenePlayTests
    {
        private const string ScenePath = "Assets/_Project/Enemies/Scenes/EnemiesTest.unity";

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator Enemies_chase_attack_die_grant_xp_once_and_are_pooled()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only");
#endif
            yield return null;
            yield return null;

            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var manager = roots.SelectMany(r => r.GetComponentsInChildren<EncounterManager>(true)).Single();
            var progression = roots.SelectMany(r => r.GetComponentsInChildren<ProgressionService>(true)).Single();
            var spawner = roots.SelectMany(r => r.GetComponentsInChildren<TestEncounterSpawner>(true)).Single();
            var player = roots.SelectMany(r => r.GetComponentsInChildren<StubPlayerCharacter>(true)).Single();

            var defeated = new List<EnemyDefeatedInfo>();
            ((IEnemyEncounters)manager).EnemyDefeated += defeated.Add;
            var startTotalXp = TotalXp(progression);
            Assert.AreEqual(6, manager.ActiveCount, "six encounters activated through TryActivate (stage 4 adds shaman, warchief, guardian)");
            Assert.AreEqual("faction.wildborn", progression.State.FactionId, "stub faction wired through InterfaceRef");

            Time.timeScale = 2f;
            var seen = new HashSet<EnemyState>();
            var screenshotTaken = false;
            var allOnNavMesh = true;
            var elapsed = 0f;
            // Wait for a registered hit, not just the Attack state: the stub can kill an attacker during its
            // wind-up, so "Attack seen" alone does not mean damage has landed yet (flaky before stage 3).
            while (elapsed < 60f && (defeated.Count < 2 || !seen.Contains(EnemyState.Attack) || player.TotalDamageTaken <= 0f))
            {
                foreach (var enemy in manager.GetComponentsInChildren<EnemyController>(false))
                {
                    seen.Add(enemy.State);
                    var agent = enemy.GetComponent<NavMeshAgent>();
                    if (enemy.State != EnemyState.Dead && !agent.isOnNavMesh) allOnNavMesh = false;
                    if (!screenshotTaken && enemy.State == EnemyState.Attack)
                    {
                        screenshotTaken = true;
                        Capture(player.transform.position, "enemies-playmode-attack.png");
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.IsTrue(allOnNavMesh, "every living enemy stays on the NavMesh");
            Assert.IsTrue(seen.Contains(EnemyState.Patrol), "patrol seen");
            Assert.IsTrue(seen.Contains(EnemyState.Chase), "chase seen");
            Assert.IsTrue(seen.Contains(EnemyState.Attack), "attack seen");
            Assert.Greater(player.TotalDamageTaken, 0f, "enemy attacks hit the player's IDamageable");
            Assert.GreaterOrEqual(defeated.Count, 2, $"kills after {elapsed:F1}s of game time");

            // XP exactly once per encounter, equal to the sum reported by EnemyDefeated.
            Assert.AreEqual(defeated.Count, defeated.Select(d => d.EncounterId).Distinct().Count());
            var xpFromEvents = defeated.Sum(d => d.XpGranted);
            Assert.Greater(xpFromEvents, 0);
            Assert.AreEqual(xpFromEvents, TotalXp(progression) - startTotalXp);
            Assert.AreEqual(spawner.DefeatedCount, defeated.Count);

            // Respawn after the death animation reuses pooled bodies (2 prewarmed per type).
            var waited = 0f;
            while (waited < 10f)
            {
                waited += Time.deltaTime;
                yield return null;
            }

            var goblins = manager.Core.GetPoolStats("enemy.goblin_raider");
            var skeletons = manager.Core.GetPoolStats("enemy.skeleton_guard");
            Debug.Log($"ENEMY_PLAYTEST elapsed={elapsed:F1}s defeated={defeated.Count} xp={xpFromEvents} level={progression.Snapshot.Level} " +
                      $"playerDamage={player.TotalDamageTaken:F1} playerDeaths={player.DeathCount} goblinPool={goblins} skeletonPool={skeletons} " +
                      $"active={manager.ActiveCount} states={string.Join(",", seen)}");
            Assert.AreEqual(2, goblins.created, "goblins are reused from the pool, never re-instantiated");
            // Skeletons: 2 prewarmed per type plus the ruins guardian's adds (prewarmed so a phase change does not Instantiate).
            var guardian = manager.GetComponentsInChildren<EnemyAbility>(true).First(a => a.SummonTypeId == "enemy.skeleton_guard");
            Assert.LessOrEqual(skeletons.created, 2 + guardian.MaxSummonsAlive, "skeleton bodies come from the prewarmed pool");
        }

        [UnityTest]
        public IEnumerator The_shaman_and_both_bosses_spawn_on_the_NavMesh_and_attack_the_player()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only");
#endif
            yield return null;
            yield return null;

            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var manager = roots.SelectMany(r => r.GetComponentsInChildren<EncounterManager>(true)).Single();
            var player = roots.SelectMany(r => r.GetComponentsInChildren<StubPlayerCharacter>(true)).Single();
            player.HoldPosition = true; // stays where the test puts it

            foreach (var typeId in new[] { "enemy.goblin_shaman", "enemy.goblin_warchief", "enemy.ruins_guardian" })
            {
                var enemy = manager.GetComponentsInChildren<EnemyController>(false).SingleOrDefault(e => e.Definition.Id == typeId);
                Assert.IsNotNull(enemy, typeId + " spawned in EnemiesTest");
                Assert.IsTrue(enemy.GetComponent<NavMeshAgent>().isOnNavMesh, typeId + " on the NavMesh");

                // Stand in front of the enemy (a caster attacks from range, so 5 m is enough for all three).
                if (!player.IsAlive) yield return new WaitUntil(() => player.IsAlive);
                var spot = enemy.transform.position + enemy.transform.forward * 5f;
                player.Teleport(new Vector3(spot.x, player.transform.position.y, spot.z), Quaternion.LookRotation(-enemy.transform.forward));
                var damageBefore = player.TotalDamageTaken;
                var attacked = false;
                var elapsed = 0f;
                while (elapsed < 25f && !(attacked && player.TotalDamageTaken > damageBefore))
                {
                    attacked |= enemy.State == EnemyState.Attack;
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                Debug.Log($"ENEMY_TESTSCENE {typeId} attacked={attacked} damage={player.TotalDamageTaken - damageBefore:F1} after {elapsed:F1}s state={enemy.State}");
                Assert.IsTrue(attacked, typeId + " attacks the player");
                Assert.Greater(player.TotalDamageTaken, damageBefore, typeId + " damages the player");
                if (typeId == "enemy.ruins_guardian") Capture(enemy.transform.position, "enemies-testscene-guardian.png");
                player.Teleport(new Vector3(0f, player.transform.position.y, -10f), Quaternion.identity); // out of reach before the next one
                yield return null;
            }
        }

        private static int TotalXp(ProgressionService progression)
        {
            var s = progression.Snapshot;
            var curve = progression.State.Curve;
            return curve.TotalXpForLevel(s.Level) + s.Xp;
        }

        private static void Capture(Vector3 focus, string file)
        {
            var go = new GameObject("PlayModeShotCamera");
            var camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.72f, 0.9f);
            camera.fieldOfView = 50f;
            go.transform.position = focus + new Vector3(3.5f, 3.8f, -5.5f);
            go.transform.LookAt(focus + Vector3.up * 0.5f);
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
            camera.targetTexture = rt;
#if UNITY_EDITOR
            var async = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            camera.Render(); // warm-up (shader variants)
            camera.Render();
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = async;
#endif
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            camera.targetTexture = null;
            var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Logs", "Screenshots");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, file), texture.EncodeToPNG());
            Object.Destroy(texture);
            Object.Destroy(rt);
            Object.Destroy(go);
            Debug.Log("ENEMY_PLAYTEST screenshot " + Path.Combine(dir, file));
        }
    }
}
