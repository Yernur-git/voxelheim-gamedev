#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.World.MenuCamp;
using Object = UnityEngine.Object;

namespace Voxelheim.MenuCamp.PlayModeTests
{
    /// <summary>
    /// MenuCamp.unity on its own (no loader: the stage activates itself with its standalone camera): the stage
    /// registers, the heroes animate, focus stands the right hero up, taps raise RaceClicked, the start
    /// transition completes, back returns to the title. Set MENUCAMP_SHOTS=1 to also write the screenshots and
    /// render statistics to Logs/polish/ (Menu_camp_screenshots).
    /// </summary>
    public class MenuCampPlayTests
    {
        private MenuCampStage stage;

        [UnitySetUp]
        public IEnumerator LoadCamp()
        {
            MenuStage.Unregister(MenuStage.Current);
            SoundCues.ResetForTests();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MenuCampLayout.ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return null;
            yield return null;
            stage = MenuCampStage.Instance;
            Assert.IsNotNull(stage, "MenuCampStage in MenuCamp.unity");
        }

        [UnityTearDown]
        public IEnumerator UnloadCamp()
        {
            Time.timeScale = 1f;
            var scene = SceneManager.GetSceneByPath(MenuCampLayout.ScenePath);
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            yield return null;
        }

        private static IEnumerator WaitFor(Func<bool> condition, float timeout, string what)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("timed out waiting for " + what);
                yield return null;
            }
        }

        private static IEnumerator Seconds(float s)
        {
            var end = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static Transform Bone(MenuHeroActor hero, string name) =>
            hero.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        [UnityTest]
        public IEnumerator Stage_registers_and_the_seated_heroes_animate()
        {
            Assert.AreSame(stage, MenuStage.Current, "registered with MenuStage while shown");
            Assert.IsTrue(stage.IsShown);
            Assert.AreEqual(MusicMoods.Menu, SoundCues.RequestedMood, "menu music mood while shown");
            Assert.IsNotNull(stage.Camera, "the standalone camera shows the camp without a loader");
            Assert.AreEqual(3, stage.Heroes.Count);
            CollectionAssert.AreEquivalent(MenuCampLayout.RaceIds, stage.Heroes.Select(h => h.RaceId));
            Assert.AreEqual(MenuShot.Title, stage.Shot);

            var bones = stage.Heroes.Select(h => Bone(h, "Spine")).ToArray();
            var heads = stage.Heroes.Select(h => Bone(h, "Head")).ToArray();
            var before = bones.Select(b => b.localRotation).ToArray();
            var headsBefore = heads.Select(b => b.rotation).ToArray();
            yield return Seconds(1.0f);
            for (var i = 0; i < 3; i++)
            {
                Assert.Greater(Quaternion.Angle(before[i], bones[i].localRotation) + Quaternion.Angle(headsBefore[i], heads[i].rotation), 0.2f,
                    stage.Heroes[i].RaceId + " moves (seated idle)");
                Assert.AreEqual(MenuHeroActor.Pose.Seated, stage.Heroes[i].CurrentPose);
                var hips = Bone(stage.Heroes[i], "Hips").position.y - stage.CampRoot.position.y;
                Assert.Less(hips, 0.6f, stage.Heroes[i].RaceId + " sits (hips " + hips + ")");
            }

            var states = stage.Heroes.Select(h => h.CurrentState).ToArray();
            Assert.IsTrue(states.All(s => s.StartsWith("Sit_", StringComparison.Ordinal)), string.Join(", ", states));
        }

        [UnityTest]
        public IEnumerator Focus_stands_the_right_hero_and_switching_sits_the_previous_down()
        {
            stage.ShowRaceSelect();
            stage.ShowRaceSelect();
            Assert.IsTrue(stage.IsTransitioning, "the camera moves closer");
            stage.FocusRace(MenuCampLayout.ElfId);
            yield return Seconds(2.6f);
            var elf = stage.HeroOf(MenuCampLayout.ElfId);
            var human = stage.HeroOf(MenuCampLayout.HumanId);
            var orc = stage.HeroOf(MenuCampLayout.OrcId);
            Assert.AreEqual(MenuHeroActor.Pose.Standing, elf.CurrentPose);
            Assert.AreEqual(MenuHeroActor.Pose.Seated, human.CurrentPose);
            Assert.AreEqual(MenuHeroActor.Pose.Seated, orc.CurrentPose);
            var hips = Bone(elf, "Hips").position.y - stage.CampRoot.position.y;
            Assert.Greater(hips, 0.6f, "the elf stands (hips " + hips + ")");
            var toCamera = stage.Camera.transform.position - elf.transform.position;
            toCamera.y = 0f;
            Assert.Greater(Vector3.Dot(elf.GetComponentsInChildren<Transform>().First(t => t.name == "Turn").forward, toCamera.normalized), 0.8f,
                "the standing hero turns to the camera");

            stage.FocusRace(MenuCampLayout.OrcId);
            yield return Seconds(2.8f);
            Assert.AreEqual(MenuHeroActor.Pose.Seated, elf.CurrentPose, "switching sits the previous hero down");
            Assert.AreEqual(MenuHeroActor.Pose.Standing, orc.CurrentPose);
            Assert.AreEqual(MenuCampLayout.OrcId, stage.FocusedRace);

            // mid-motion reversal is safe
            stage.FocusRace(MenuCampLayout.HumanId);
            yield return Seconds(0.4f);
            stage.FocusRace(null);
            yield return Seconds(2.8f);
            foreach (var h in stage.Heroes) Assert.AreEqual(MenuHeroActor.Pose.Seated, h.CurrentPose, h.RaceId + " sits (null focus)");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("unknown race"));
            stage.FocusRace("race.goblin");
            Assert.IsNull(stage.FocusedRace);
        }

        [UnityTest]
        public IEnumerator Tapping_a_hero_raises_RaceClicked()
        {
            stage.ShowRaceSelect();
            yield return WaitFor(() => !stage.IsTransitioning, 4f, "the race select shot");
            var clicked = new List<string>();
            stage.RaceClicked += clicked.Add;
            var cam = stage.Camera;
            foreach (var race in MenuCampLayout.RaceIds)
            {
                var hero = stage.HeroOf(race);
                var p = cam.WorldToScreenPoint(Bone(hero, "Spine").position);
                Assert.Greater(p.z, 0f);
                Assert.IsTrue(stage.TryClickScreen(p), "tap on " + race);
            }

            CollectionAssert.AreEqual(MenuCampLayout.RaceIds, clicked);
            Assert.IsFalse(stage.TryClickScreen(new Vector2(cam.pixelWidth * 0.5f, cam.pixelHeight * 0.97f)), "the sky is no hero");
            Assert.AreEqual(3, clicked.Count);
        }

        [UnityTest]
        public IEnumerator Start_transition_calls_done_and_back_returns_to_the_title()
        {
            stage.ShowRaceSelect();
            stage.FocusRace(MenuCampLayout.HumanId);
            yield return Seconds(1.5f);
            var doneCount = 0;
            var lateCount = 0;
            var started = Time.realtimeSinceStartup;
            stage.PlayStartTransition(() => doneCount++);
            Assert.IsTrue(stage.IsTransitioning);
            yield return Seconds(0.3f);
            stage.PlayStartTransition(() => lateCount++);
            stage.ShowTitle();
            Assert.AreEqual(MenuShot.RaceSelect, stage.Shot, "no shot change while the game starts");
            yield return WaitFor(() => doneCount > 0, 3f, "done()");
            var took = Time.realtimeSinceStartup - started;
            Assert.AreEqual(1, doneCount);
            Assert.AreEqual(1, lateCount, "a repeated call is completed too");
            Assert.That(took, Is.InRange(1.0f, 1.8f), "about 1.2 s");
            Assert.Greater(stage.Fade.Alpha, 0.95f, "faded to black");
            Assert.IsFalse(stage.StartPlaying);

            // back in the menu (the UI calls ShowTitle): the fade clears and the camera returns to the wide shot
            stage.ShowTitle();
            yield return WaitFor(() => !stage.IsTransitioning, 3f, "the title shot");
            yield return Seconds(0.5f);
            Assert.Less(stage.Fade.Alpha, 0.01f);
            Assert.AreEqual(MenuShot.Title, stage.Shot);
            var fire = stage.FirePosition;
            var titleDistance = Vector3.Distance(stage.Camera.transform.position, fire);
            stage.ShowRaceSelect();
            yield return WaitFor(() => !stage.IsTransitioning, 3f, "the race select shot");
            var closeDistance = Vector3.Distance(stage.Camera.transform.position, fire);
            Assert.Less(closeDistance, titleDistance - 1.5f, "race select is closer than the title");
            stage.ShowTitle();
            yield return Seconds(0.65f);
            Assert.IsTrue(stage.IsTransitioning, "the move back takes a moment (ease in-out)");
            yield return WaitFor(() => !stage.IsTransitioning, 3f, "back to the title");
            Assert.AreEqual(titleDistance, Vector3.Distance(stage.Camera.transform.position, fire), 0.6f, "back on the wide shot");
        }

        // ------------------------------------------------------------------ screenshots and render statistics

        private static string ShotDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "polish"));

        /// <summary>Renders the stage camera to a PNG; <paramref name="withFade"/> composites the fade overlay (a screen canvas).</summary>
        private void Capture(string name, int width = 1600, int height = 900, bool withFade = false)
        {
            var cam = stage.Camera;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            if (withFade && stage.Fade != null && stage.Fade.Alpha > 0f)
            {
                var fade = stage.Fade.Colour;
                var px = tex.GetPixels();
                for (var i = 0; i < px.Length; i++) px[i] = Color.Lerp(px[i], new Color(fade.r, fade.g, fade.b, 1f), fade.a);
                tex.SetPixels(px);
            }

            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            Directory.CreateDirectory(ShotDir);
            File.WriteAllBytes(Path.Combine(ShotDir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        [UnityTest]
        public IEnumerator Menu_camp_screenshots()
        {
            if (Environment.GetEnvironmentVariable("MENUCAMP_SHOTS") != "1")
            {
                Assert.Ignore("set MENUCAMP_SHOTS=1 to write the menu camp screenshots to Logs/polish/");
            }

            var log = new StringBuilder();
            yield return Seconds(2.5f);
            Capture("menucamp-title");
            yield return Seconds(3.1f);
            Capture("menucamp-title-b");

            // render statistics of the title shot (ProfilerRecorder) and the triangles of the visible renderers
            var calls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var verts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            for (var i = 0; i < 3; i++)
            {
                Capture("menucamp-stats-frame");
                yield return null;
            }

            log.AppendLine($"ProfilerRecorder (title, 1600x900 render): draw calls {calls.LastValue}, batches {batches.LastValue}, set pass {setPass.LastValue}, triangles {tris.LastValue}, vertices {verts.LastValue}");
            calls.Dispose();
            batches.Dispose();
            setPass.Dispose();
            tris.Dispose();
            verts.Dispose();
            File.Delete(Path.Combine(ShotDir, "menucamp-stats-frame.png"));
            var planes = GeometryUtility.CalculateFrustumPlanes(stage.Camera);
            long visibleTris = 0, allTris = 0;
            var renderers = 0;
            foreach (var r in stage.CampRoot.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                long t = 0;
                for (var s = 0; s < mesh.subMeshCount; s++) t += mesh.GetIndexCount(s) / 3;
                allTris += t;
                if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                visibleTris += t;
                renderers++;
            }

            var particles = stage.CampRoot.GetComponentsInChildren<ParticleSystem>().Sum(p => p.particleCount);
            log.AppendLine($"camp meshes: {allTris} triangles in total, {visibleTris} in {renderers} renderers inside the title frustum; live particles {particles}");

            // camera move title -> race select (frame sequence)
            stage.ShowRaceSelect();
            var start = Time.realtimeSinceStartup;
            for (var i = 0; i < 6; i++)
            {
                var target = start + i * (MenuCampLayout.ShotBlendSeconds / 5f);
                while (Time.realtimeSinceStartup < target) yield return null;
                Capture($"menucamp-move-{i}", 800, 450);
            }

            yield return Seconds(1.0f);
            Capture("menucamp-raceselect");
            foreach (var race in MenuCampLayout.RaceIds)
            {
                stage.FocusRace(race);
                yield return Seconds(1.0f);
                if (race == MenuCampLayout.HumanId) Capture("menucamp-standup-human");
                yield return Seconds(2.4f);
                Capture("menucamp-focus-" + race.Substring(5));
            }

            stage.PlayStartTransition(null);
            yield return Seconds(0.45f);
            Capture("menucamp-transition-push");               // the camera push alone
            Capture("menucamp-transition", withFade: true);   // with the warm fade overlay
            log.AppendLine($"transition frame: fade colour {stage.Fade.Colour}");
            yield return Seconds(0.4f);
            Capture("menucamp-transition-late", withFade: true);
            yield return WaitFor(() => !stage.StartPlaying, 3f, "start transition");
            File.WriteAllText(Path.Combine(ShotDir, "menucamp-stats.txt"), log.ToString());
            Debug.Log("MENUCAMP_STATS\n" + log);
        }
    }
}
#endif
