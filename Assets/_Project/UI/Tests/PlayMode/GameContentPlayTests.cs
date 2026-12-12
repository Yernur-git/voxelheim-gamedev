using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.UI.Testing;

namespace Voxelheim.UI.PlayModeTests
{
    /// <summary>
    /// Stage 6 UI in play mode (UITest.unity): the dialogue pauses game time and reports its close once, the victory
    /// screen opens about 2 s (real time) after the live GameCompleted event and pauses time, and the minimap follows
    /// IWorldMap.MapChanged only while the HUD is shown.
    /// </summary>
    public class GameContentPlayTests
    {
        private const string ScenePath = "Assets/_Project/UI/Scenes/UITest.unity";

        private GameUIController _ui;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            yield return null;
            yield return null;
            _ui = Object.FindAnyObjectByType<GameUIController>();
            Assert.IsNotNull(_ui);
        }

        [TearDown]
        public void TearDown() => Time.timeScale = 1f;

        [UnityTest]
        public IEnumerator Dialogue_pauses_time_and_closes_once()
        {
            var closed = new List<string>();
            _ui.DialogueClosed += closed.Add;
            _ui.ShowState(UIState.Hud);
            Assert.AreEqual(1f, Time.timeScale);

            var dialogue = new DialogueInfo("npc.elder", new[]
            {
                new DialogueLine("npc.elder.name", "ui.debug.sample_objective"),
                new DialogueLine("npc.elder.name", "ui.victory.epilogue"),
            });
            Assert.IsTrue(_ui.TryOpenDialogue(dialogue));
            Assert.AreEqual(0f, Time.timeScale, "game time stops while the panel is open");
            yield return null;
            Assert.AreEqual(UIState.Dialogue, _ui.State, "the opening frame does not skip a line");
            Assert.AreEqual(0, _ui.DialogueLineIndex);

            _ui.AdvanceDialogue();
            yield return null;
            Assert.AreEqual(1, _ui.DialogueLineIndex);
            Assert.AreEqual(0f, Time.timeScale);

            _ui.AdvanceDialogue();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(1f, Time.timeScale, "time runs again");
            CollectionAssert.AreEqual(new[] { "npc.elder" }, closed);
            yield return null;
            Assert.AreEqual(1, closed.Count);
        }

        [UnityTest]
        public IEnumerator Victory_opens_after_a_real_time_delay_and_pauses_time()
        {
            var world = Object.FindAnyObjectByType<StubWorldProgress>();
            Assert.IsNotNull(world);
            _ui.ShowState(UIState.Hud);
            var start = Time.realtimeSinceStartup;
            world.CompleteGame();
            yield return null;
            Assert.AreEqual(UIState.Hud, _ui.State, "the boss death plays first");

            while (_ui.State != UIState.Victory && Time.realtimeSinceStartup - start < 6f) yield return null;
            var waited = Time.realtimeSinceStartup - start;
            Assert.AreEqual(UIState.Victory, _ui.State);
            Assert.GreaterOrEqual(waited, 1.5f, "about 2 s after GameCompleted");
            Assert.AreEqual(0f, Time.timeScale);

            _ui.ContinueExploring();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(1f, Time.timeScale);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.AreEqual(UIState.Hud, _ui.State, "shown once");
        }

        [UnityTest]
        public IEnumerator Minimap_listens_only_while_the_hud_is_shown()
        {
            var map = Object.FindAnyObjectByType<StubWorldMap>();
            Assert.IsNotNull(map);
            _ui.ShowState(UIState.Hud);
            yield return null;
            var minimap = Object.FindAnyObjectByType<HudMinimap>();
            Assert.IsNotNull(minimap);
            Assert.AreEqual(1, map.SubscriberCount, "subscribed while shown");
            Assert.AreEqual(4, minimap.VisibleMarkerCount);

            map.SetMarkers(new[] { new MapMarker("npc.scout", MapMarkerKind.QuestGiver, new Vector3(0f, 0f, 30f)) });
            yield return null;
            Assert.AreEqual(1, minimap.VisibleMarkerCount, "rebuilt on MapChanged");

            _ui.ShowState(UIState.MainMenu);
            yield return null;
            Assert.AreEqual(0, map.SubscriberCount, "unsubscribed when the HUD is hidden");
        }
    }
}
