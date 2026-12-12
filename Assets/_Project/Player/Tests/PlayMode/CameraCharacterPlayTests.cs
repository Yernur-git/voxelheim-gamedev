using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Voxelheim.Player.PlayModeTests
{
    /// <summary>
    /// Orbit camera next to large characters: a boss (a collider on a kinematic Rigidbody, like every enemy prefab) behind
    /// the hero must not press the camera into the hero's head; the camera keeps its distance and rises over the boss.
    /// Static level geometry still pulls the camera in front of it.
    /// </summary>
    public class CameraCharacterPlayTests
    {
        private readonly List<Object> _spawned = new List<Object>();

        [UnitySetUp]
        public IEnumerator EmptyScene()
        {
            var scene = SceneManager.CreateScene("CameraCharacterTest_" + Time.frameCount);
            SceneManager.SetActiveScene(scene);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene", System.StringComparison.Ordinal)) yield return SceneManager.UnloadSceneAsync(other);
            }
        }

        [TearDown]
        public void Clean()
        {
            foreach (var o in _spawned)
                if (o != null) Object.Destroy(o);
            _spawned.Clear();
        }

        private ThirdPersonCamera Rig(out Transform hero)
        {
            hero = new GameObject("Hero").transform;
            _spawned.Add(hero.gameObject);
            var cam = new GameObject("Camera").AddComponent<ThirdPersonCamera>();
            _spawned.Add(cam.gameObject);
            cam.Target = hero;
            cam.SnapBehindTarget();
            return cam;
        }

        // The ruins guardian: scale 2, capsule about 1 m in radius and 4 m tall.
        private GameObject Boss(Vector3 at)
        {
            var boss = new GameObject("Boss");
            _spawned.Add(boss);
            boss.transform.position = at;
            var capsule = boss.AddComponent<CapsuleCollider>();
            capsule.radius = 1f;
            capsule.height = 4f;
            capsule.center = new Vector3(0f, 2f, 0f);
            boss.AddComponent<Rigidbody>().isKinematic = true;
            return boss;
        }

        private static IEnumerator Frames(int n)
        {
            for (var i = 0; i < n; i++) yield return null;
        }

        // Camera motion follows unscaled time: wait (up to 3 s of real time) until the condition holds.
        private static IEnumerator Until(System.Func<bool> done)
        {
            var end = Time.realtimeSinceStartup + 3f;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator A_boss_behind_the_hero_does_not_pull_the_camera_in()
        {
            var cam = Rig(out var hero);
            yield return Frames(3);
            Assert.AreEqual(4.6f, cam.CurrentDistance, 0.01f, "free camera distance");
            Assert.AreEqual(0f, cam.Lift, 0.01f, "no lift without a character");

            Boss(hero.position + Vector3.back * 2.2f);
            Physics.SyncTransforms();
            yield return Until(() => cam.Lift >= 21.9f);

            Assert.AreEqual(4.6f, cam.CurrentDistance, 0.01f, "a character never pulls the camera into the hero");
            Assert.Greater(cam.Lift, 5f, "the camera rises over the boss in the line of sight");
            var toHero = cam.Pivot - cam.transform.position;
            Assert.Greater(toHero.magnitude, 4f, "the camera stays clear of the hero's head");
        }

        [UnityTest]
        public IEnumerator The_lift_settles_back_once_the_boss_has_moved_away()
        {
            var cam = Rig(out var hero);
            var boss = Boss(hero.position + Vector3.back * 2.2f);
            Physics.SyncTransforms();
            yield return Until(() => cam.Lift >= 21.9f);
            Assert.Greater(cam.Lift, 5f);

            boss.transform.position = hero.position + Vector3.right * 8f;
            Physics.SyncTransforms();
            yield return Until(() => cam.Lift <= 0f);
            Assert.AreEqual(0f, cam.Lift, 0.01f, "lift returns to zero");
            Assert.AreEqual(4.6f, cam.CurrentDistance, 0.01f);
        }

        [UnityTest]
        public IEnumerator A_wall_behind_the_hero_still_pulls_the_camera_in()
        {
            var cam = Rig(out var hero);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(wall);
            wall.transform.position = hero.position + Vector3.back * 2.5f + Vector3.up;
            wall.transform.localScale = new Vector3(8f, 8f, 0.5f);
            Physics.SyncTransforms();
            yield return Frames(10);

            Assert.Less(cam.CurrentDistance, 2.5f, "static geometry keeps the camera in front of it");
            Assert.Greater(cam.transform.position.z, wall.transform.position.z + 0.25f, "the camera stays in front of the wall");
            Assert.Less(cam.Lift, 15f, "a wall 2.5 m away only tilts the camera a little");
        }

        // The ruins guardian waits at the closed gate: fighting it, the hero often has the gate right behind him.
        [UnityTest]
        public IEnumerator A_wall_right_behind_the_hero_lifts_the_camera_over_the_shoulder()
        {
            var cam = Rig(out var hero);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(wall);
            wall.name = "Gate";
            wall.transform.position = hero.position + Vector3.back * 0.9f + Vector3.up * 3f;
            wall.transform.localScale = new Vector3(8f, 8f, 0.5f);
            Physics.SyncTransforms();
            yield return Until(() => cam.Lift >= 34.9f);

            var above = cam.transform.position.y - cam.Pivot.y;
            Debug.Log($"CAMERA_WALL lift={cam.Lift:F1} distance={cam.CurrentDistance:F2} above={above:F2}");
            Assert.AreEqual(35f, cam.Lift, 0.1f, "full lift with the wall right behind the hero");
            Assert.Greater(above, 0.5f, "the camera looks down over the hero's head instead of pressing into it");
            Assert.Greater(cam.transform.position.z, wall.transform.position.z + 0.25f, "and stays in front of the wall");

            Object.Destroy(wall);
            yield return null;
            yield return Until(() => cam.Lift <= 0f && cam.CurrentDistance >= 4.59f);
            Assert.AreEqual(0f, cam.Lift, 0.01f, "the lift settles back once there is room");
        }
    }
}
