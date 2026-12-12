#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.ArtDirection.Polish;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.PlayModeTests
{
    /// <summary>
    /// A wall right behind the hero (the ruins guardian waits at a closed gate) leaves the orbit camera almost no room:
    /// the hero dissolves (AD_VoxelLit _DitherFade) so the head does not fill the screen, and turns solid again once
    /// the camera has room.
    /// </summary>
    public class HeroCloseFadeTests
    {
        private static readonly int DitherFadeId = Shader.PropertyToID("_DitherFade");
        private readonly List<Object> _spawned = new List<Object>();

        [UnitySetUp]
        public IEnumerator EmptyScene()
        {
            var scene = SceneManager.CreateScene("HeroCloseFade_" + Time.frameCount);
            SceneManager.SetActiveScene(scene);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene", System.StringComparison.Ordinal))
                    yield return SceneManager.UnloadSceneAsync(other);
            }
        }

        [TearDown]
        public void Clean()
        {
            foreach (var o in _spawned)
                if (o != null) Object.Destroy(o);
            _spawned.Clear();
        }

        private static IEnumerator Until(System.Func<bool> done)
        {
            var end = Time.realtimeSinceStartup + 3f;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator The_hero_dissolves_when_a_wall_presses_the_camera_close_and_comes_back()
        {
            var voxel = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/ArtDirection/Materials/M_AD_Voxel.mat");
            Assert.IsNotNull(voxel);
            var hero = new GameObject("Hero").transform;
            _spawned.Add(hero.gameObject);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(hero, false);
            body.transform.localPosition = new Vector3(0f, 1f, 0f);
            var renderer = body.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = voxel;

            var camGo = new GameObject("Camera");
            _spawned.Add(camGo);
            camGo.AddComponent<Camera>();
            var orbit = camGo.AddComponent<ThirdPersonCamera>();
            orbit.Target = hero;
            orbit.SnapBehindTarget();
            var fader = camGo.AddComponent<CameraOcclusionFader>();
            fader.Configure(orbit);
            yield return Until(() => orbit.CurrentDistance > 4.5f);
            Assert.AreEqual(0f, fader.HeroFade, 0.001f, "solid hero with room behind");

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(wall);
            wall.transform.position = hero.position + Vector3.back * 0.9f + Vector3.up * 3f;
            wall.transform.localScale = new Vector3(8f, 8f, 0.5f);
            Physics.SyncTransforms();
            yield return Until(() => fader.HeroFade >= 0.69f);

            Assert.Less(orbit.CurrentDistance, 1.2f, "the wall presses the camera close to the hero");
            Assert.AreEqual(0.7f, fader.HeroFade, 0.01f, "the hero dissolves");
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(0.7f, block.GetFloat(DitherFadeId), 0.01f, "the dither reaches the hero's renderer");

            Object.Destroy(wall);
            yield return null;
            yield return Until(() => fader.HeroFade <= 0f && orbit.CurrentDistance > 4.5f);
            Assert.AreEqual(0f, fader.HeroFade, 0.001f, "solid again once the camera has room");
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetFloat(DitherFadeId), 0.001f, "the property block is cleared");
        }

        [UnityTest]
        public IEnumerator A_tree_crown_the_camera_has_entered_dissolves()
        {
            // Only trunks collide, so the orbit camera can end up inside a crown: the leaves then filled the view
            // although no sight line to the hero crossed the (shrunk) crown bounds.
            var voxel = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/ArtDirection/Materials/M_AD_Voxel.mat");
            var hero = new GameObject("Hero").transform;
            _spawned.Add(hero.gameObject);
            var camGo = new GameObject("Camera");
            _spawned.Add(camGo);
            camGo.AddComponent<Camera>();
            var orbit = camGo.AddComponent<ThirdPersonCamera>();
            orbit.Target = hero;
            orbit.SnapBehindTarget();
            yield return Until(() => orbit.CurrentDistance > 4.5f);
            var cam = camGo.transform.position;

            // A crown just above and behind the camera: the camera is 0.1 m under it, every sight line runs forward
            // and down to the hero, away from the crown.
            var tree = new GameObject("AD_Tree_Test");
            _spawned.Add(tree);
            var crown = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(crown.GetComponent<Collider>());
            crown.transform.SetParent(tree.transform, false);
            crown.transform.position = cam + new Vector3(0f, 1.6f, -1.2f);
            crown.transform.localScale = Vector3.one * 3f;
            var leaves = crown.GetComponent<MeshRenderer>();
            leaves.sharedMaterial = voxel;
            tree.AddComponent<LODGroup>().SetLODs(new[] { new LOD(0.01f, new Renderer[] { leaves }) });

            var fader = camGo.AddComponent<CameraOcclusionFader>();
            fader.Configure(orbit);
            yield return Until(() => fader.FadedCount > 0);
            Assert.AreEqual(1, fader.FadedCount, "the crown around the camera dissolves");
            var block = new MaterialPropertyBlock();
            leaves.GetPropertyBlock(block);
            Assert.Greater(block.GetFloat(DitherFadeId), 0f, "the dither reaches the leaves");

            hero.position += Vector3.forward * 10f; // the camera follows the hero out of the crown (bounds are cached)
            yield return Until(() => fader.FadedCount == 0);
            Assert.AreEqual(0, fader.FadedCount, "solid again once the camera is out");
        }
    }
}
#endif
