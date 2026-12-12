using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Voxelheim.World.MenuCamp;

namespace Voxelheim.MenuCamp.Tests
{
    /// <summary>The menu stage's state rules (MenuStageLogic) and the built menu camp content.</summary>
    public class MenuStageLogicTests
    {
        [Test]
        public void Starts_on_the_title_with_everyone_seated()
        {
            var logic = new MenuStageLogic();
            Assert.AreEqual(MenuShot.Title, logic.Shot);
            Assert.IsNull(logic.FocusedRace);
            Assert.IsFalse(logic.StartPlaying);
        }

        [Test]
        public void Race_select_focus_and_back_to_title()
        {
            var logic = new MenuStageLogic();
            var changes = 0;
            logic.Changed += () => changes++;
            Assert.IsTrue(logic.ShowRaceSelect());
            Assert.IsFalse(logic.ShowRaceSelect(), "repeating a call changes nothing");
            Assert.IsTrue(logic.FocusRace(MenuCampLayout.ElfId));
            Assert.IsFalse(logic.FocusRace(MenuCampLayout.ElfId));
            Assert.AreEqual(MenuCampLayout.ElfId, logic.FocusedRace);
            Assert.IsTrue(logic.FocusRace(MenuCampLayout.OrcId), "switching sits the previous hero down");
            Assert.AreEqual(MenuCampLayout.OrcId, logic.FocusedRace);
            Assert.IsTrue(logic.FocusRace(null));
            Assert.IsNull(logic.FocusedRace, "null: all sit");
            logic.FocusRace(MenuCampLayout.HumanId);
            Assert.IsTrue(logic.ShowTitle());
            Assert.AreEqual(MenuShot.Title, logic.Shot);
            Assert.IsNull(logic.FocusedRace, "the title shot has everyone seated");
            Assert.AreEqual(6, changes);
        }

        [Test]
        public void Unknown_races_are_ignored()
        {
            var logic = new MenuStageLogic();
            logic.FocusRace(MenuCampLayout.HumanId);
            Assert.IsFalse(logic.FocusRace("race.goblin"));
            Assert.IsFalse(logic.FocusRace(""));
            Assert.AreEqual(MenuCampLayout.HumanId, logic.FocusedRace);
        }

        [Test]
        public void Start_transition_runs_every_callback_once_and_blocks_shot_changes()
        {
            var logic = new MenuStageLogic();
            logic.ShowRaceSelect();
            logic.FocusRace(MenuCampLayout.OrcId);
            int a = 0, b = 0;
            Assert.IsTrue(logic.BeginStart(() => a++));
            Assert.IsFalse(logic.BeginStart(() => b++), "a second request joins the running transition");
            Assert.IsTrue(logic.StartPlaying);
            Assert.IsFalse(logic.ShowTitle(), "no shot change while the game starts");
            Assert.IsFalse(logic.FocusRace(MenuCampLayout.ElfId));
            Assert.AreEqual(MenuShot.RaceSelect, logic.Shot);
            Assert.AreEqual(0, a + b);
            logic.CompleteStart();
            Assert.AreEqual(1, a);
            Assert.AreEqual(1, b);
            Assert.IsFalse(logic.StartPlaying);
            Assert.IsTrue(logic.Started);
            logic.CompleteStart();
            Assert.AreEqual(1, a, "completing twice runs nothing again");

            var c = 0;
            Assert.IsFalse(logic.BeginStart(() => c++));
            Assert.AreEqual(1, c, "after the transition a new request completes at once");
            Assert.IsTrue(logic.ShowTitle(), "back in the menu");
            Assert.IsFalse(logic.Started);
        }

        [Test]
        public void Callback_errors_do_not_stop_the_others()
        {
            var logic = new MenuStageLogic();
            var ran = 0;
            var errors = 0;
            logic.BeginStart(() => throw new System.InvalidOperationException("boom"));
            logic.BeginStart(() => ran++);
            logic.CompleteStart(e => errors++);
            Assert.AreEqual(1, ran);
            Assert.AreEqual(1, errors);
        }

        [Test]
        public void Layout_seats_each_race_around_the_fire()
        {
            CollectionAssert.AreEqual(new[] { "race.human", "race.elf", "race.orc" }, MenuCampLayout.RaceIds);
            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(i, MenuCampLayout.SeatOf(MenuCampLayout.RaceIds[i]));
                var p = MenuCampLayout.HeroPosition(i);
                Assert.AreEqual(MenuCampLayout.HeroRadius, new Vector2(p.x, p.z).magnitude, 1e-4f);
                var facing = Quaternion.Euler(0f, MenuCampLayout.SeatedYaw(i), 0f) * Vector3.forward;
                // Final polish: the side heroes are turned ~26 degrees towards the camera (faces in 3/4, not profile).
                // Was: Dot > 0.99 (exactly at the fire). They still face the fire side and open towards the camera.
                Assert.Greater(Vector3.Dot(facing, -p.normalized), 0.85f, "faces the fire");
                Assert.LessOrEqual(facing.z, -p.normalized.z + 1e-4f, "turned towards the camera side, not away");
            }

            Assert.Less(MenuCampLayout.HeroPosition(0).x, 0f, "human on the left");
            Assert.Greater(MenuCampLayout.HeroPosition(2).x, 0f, "orc on the right");
            Assert.AreEqual(-1, MenuCampLayout.SeatOf("race.goblin"));
        }

        [Test]
        public void Camera_ease_is_monotonic_from_0_to_1()
        {
            Assert.AreEqual(0f, MenuCampCameraRig.Ease(0f), 1e-6f);
            Assert.AreEqual(1f, MenuCampCameraRig.Ease(1f), 1e-6f);
            Assert.AreEqual(0.5f, MenuCampCameraRig.Ease(0.5f), 1e-6f);
            var last = 0f;
            for (var t = 0.05f; t <= 1f; t += 0.05f)
            {
                Assert.GreaterOrEqual(MenuCampCameraRig.Ease(t), last);
                last = MenuCampCameraRig.Ease(t);
            }
        }
    }

    /// <summary>The generated content: animator controller, clips, scene and Build Settings.</summary>
    public class MenuCampContentTests
    {
        private const string ControllerPath = "Assets/_Project/ArtDirection/Animation/Menu/AC_HeroMenu.controller";
        private const string ClipsPath = "Assets/_Project/ArtDirection/Animation/Menu/AD_HeroMenuAnim.fbx";

        [Test]
        public void Menu_controller_has_one_state_per_clip()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.IsNotNull(controller, ControllerPath + " (MenuCampBuilder)");
            var states = controller.layers[0].stateMachine.states.Select(s => s.state).ToDictionary(s => s.name);
            foreach (var name in MenuHeroActor.AllStates)
            {
                Assert.IsTrue(states.ContainsKey(name), "state " + name);
                Assert.IsNotNull(states[name].motion, "clip of " + name);
                Assert.AreEqual(name, states[name].motion.name);
            }

            Assert.AreEqual(MenuHeroActor.SitIdleA, controller.layers[0].stateMachine.defaultState.name);
        }

        [Test]
        public void Seated_and_standing_idles_loop_and_transitions_do_not()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(ClipsPath).OfType<AnimationClip>().ToDictionary(c => c.name);
            foreach (var loop in new[] { "Sit_Idle_A", "Sit_Idle_B", "Sit_Idle_C", "Stand_Idle" }) Assert.IsTrue(clips[loop].isLooping, loop);
            foreach (var once in new[] { "Stand_Up", "Sit_Down", "Sit_Laugh", "Sit_Talk", "Stand_Greet_A" }) Assert.IsFalse(clips[once].isLooping, once);
            Assert.AreEqual(clips["Stand_Up"].length, clips["Sit_Down"].length, 1e-3f, "Sit_Down mirrors Stand_Up (reversible mid-way)");
            var bound = AnimationUtility.GetCurveBindings(clips["Sit_Idle_A"]).Select(b => b.path).Distinct().ToList();
            Assert.IsTrue(bound.Any(p => p.EndsWith("/Head")), "clips animate the hero rig's bones (" + string.Join(", ", bound.Take(5)) + ")");
        }

        [Test]
        public void Menu_camp_scene_is_in_the_build()
        {
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == MenuCampLayout.ScenePath), MenuCampLayout.ScenePath + " in Build Settings");
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuCampLayout.ScenePath));
        }
    }
}
