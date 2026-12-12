#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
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
    /// The camp inside the release scene Game.unity (MenuCampLoader wired by GameSceneBuilder): shown behind the
    /// main menu with the game camera lent to it (still exactly one Camera and one AudioListener), unloaded when
    /// a new game starts, the camera and player input given back. The save file goes to a temp directory.
    /// Game types are reached by name (this test assembly references only Core and World).
    /// </summary>
    public class MenuCampGameTests
    {
        private const string GameScene = "Assets/_Project/Scenes/Game.unity";
        private string tempDir;

        [UnityTearDown]
        public IEnumerator UnloadGame()
        {
            Time.timeScale = 1f;
            var game = SceneManager.GetSceneByPath(GameScene);
            if (game.IsValid() && game.isLoaded)
            {
                var empty = SceneManager.CreateScene("AfterMenuCampGameTest" + Time.frameCount);
                SceneManager.SetActiveScene(empty);
                var camp = SceneManager.GetSceneByPath(MenuCampLayout.ScenePath);
                if (camp.IsValid() && camp.isLoaded) yield return SceneManager.UnloadSceneAsync(camp);
                yield return SceneManager.UnloadSceneAsync(game);
            }

            if (tempDir != null && Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        private static MonoBehaviour ByTypeName(string name) =>
            Object.FindObjectsByType<MonoBehaviour>().SingleOrDefault(b => b != null && b.GetType().Name == name);

        private static void SetField(object target, string field, object value)
        {
            var f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?? throw new InvalidOperationException(target.GetType().Name + "." + field);
            f.SetValue(target, value);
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

        [UnityTest]
        public IEnumerator Camp_shows_behind_the_menu_and_unloads_when_the_game_starts()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(GameScene, new LoadSceneParameters(LoadSceneMode.Single));
            var loader = Object.FindObjectsByType<MenuCampLoader>().SingleOrDefault();
            Assert.IsNotNull(loader, "GameSceneBuilder wires one MenuCampLoader into Game.unity");

            // the save goes to a temp file (like GameLoopPlayTests)
            tempDir = Path.Combine(Path.GetTempPath(), "voxelheim-menucamp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var save = ByTypeName("SaveCoordinatorBehaviour");
            SetField(save, "saveFileName", Path.Combine(tempDir, "menucamp_save.json"));
            SetField(save, "_coordinator", null);

            var gameCamera = Object.FindObjectsByType<Camera>().Single();
            var player = ByTypeName("PlayerController");
            yield return WaitFor(() => loader.CampShown, 10f, "the camp behind the main menu");
            var stage = MenuCampStage.Instance;
            Assert.IsNotNull(stage);
            Assert.AreSame(stage, MenuStage.Current, "the camp is the menu stage");
            Assert.AreEqual(1, Object.FindObjectsByType<Camera>().Length, "still exactly one Camera (the game camera is lent)");
            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>().Count(l => l.enabled), "exactly one enabled AudioListener");
            Assert.AreSame(gameCamera, stage.Camera);
            yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(gameCamera.transform.position, stage.CampRoot.position), 15f, "the game camera shows the camp");
            Assert.IsFalse(player.enabled, "no player input behind the menu");
            Assert.AreEqual(MusicMoods.Menu, SoundCues.RequestedMood);

            var ui = ByTypeName("GameUIController");
            ui.GetType().GetMethod("BeginNewGame").Invoke(ui, null);
            yield return null;
            Assert.IsTrue(loader.CampShown, "the camp stays during the race selection");
            ui.GetType().GetMethod("ConfirmRace").Invoke(ui, new object[] { MenuCampLayout.OrcId });
            yield return WaitFor(() => !SceneManager.GetSceneByPath(MenuCampLayout.ScenePath).isLoaded, 10f, "the camp unloads when the game starts");
            yield return null;
            Assert.IsFalse(loader.CampShown);
            Assert.IsNull(MenuStage.Current, "no menu stage in the game");
            Assert.IsTrue(player.enabled, "player input is back");
            Assert.Greater(Vector3.Distance(gameCamera.transform.position, MenuCampLayout.CampOrigin), 500f, "the camera is back in the world");
            Assert.AreEqual(1, Object.FindObjectsByType<Camera>().Length);
        }
    }
}
#endif
