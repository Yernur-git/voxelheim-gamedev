#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.UI;
using Voxelheim.World.MenuCamp;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Defense video 1 (only with VOXELHEIM_GAME_VIDEO): the main menu over the 3D evening camp (MenuCamp.unity, loaded
    /// additively by MenuCampLoader), Play (the menu fades, the camera moves to the fire), the race select with each race
    /// focused (cards, and one click on a hero in the 3D camp with a virtual mouse), Back (the reverse camera move), Play
    /// again, a race, Start → the start transition into the world → the first HUD frames.
    /// </summary>
    public partial class GameLoopPlayTests
    {
        [UnityTest, Timeout(1800000)]
        public IEnumerator Video01_menu_and_race_select()
        {
            var root = VideoRootOrIgnore();
            yield return VideoSession(root, "01_menu_and_race_select", Orc, false, MenuVideo);
        }

        private IEnumerator MenuVideo()
        {
            var loader = Single<MenuCampLoader>();
            yield return FramesUntil(() => loader.CampShown, 900);
            Assert.IsTrue(loader.CampShown, "the camp behind the main menu");
            var stage = MenuCampStage.Instance;
            Assert.IsNotNull(stage);
            Assert.AreEqual(UIState.MainMenu, _ui.State);
            _mouse = InputSystem.AddDevice<Mouse>("VideoMouse");
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = new Vector2(8f, 8f) });
            yield return Frames(45); // the camp's own fade-in, not filmed
            var menu = Field<MainMenuScreen>(_ui, "mainMenu");
            var raceScreen = Field<RaceSelectScreen>(_ui, "raceSelect");
            var races = _prog.Races.Select(r => r.RaceId).ToList();
            Log("VIDEO races in order: " + string.Join(", ", races));
            Button Card(string race) => raceScreen.GetComponentsInChildren<RaceCardView>(true).Single(c => c.name == "RaceCard" + races.IndexOf(race)).Button;

            StartRecording();
            Mark("Главное меню: 3D-лагерь у костра");
            yield return Frames(60);
            Still("01_main_menu_camp");
            yield return Frames(120);

            Mark("Играть: меню исчезает, камера едет к костру");
            Click(Field<Button>(menu, "newGameButton"));
            yield return Frames(12);
            Still("01_play_fade");
            yield return Frames(48);
            Assert.AreEqual(UIState.RaceSelect, _ui.State);

            Mark("Выбор расы: карточки и характеристики", "mid");
            yield return Frames(45);
            foreach (var race in new[] { "race.human", "race.elf" })
            {
                Click(Card(race));
                yield return Frames(70);
                Assert.AreEqual(race, raceScreen.SelectedRaceId);
            }

            Still("01_race_select_elf");

            // A click on the orc in the 3D camp (the hero stands up): virtual mouse hovers, presses and releases.
            Mark("Клик по герою в 3D-сцене: орк", "mid");
            var orc = stage.HeroOf(Orc);
            var orcCollider = orc.GetComponent<Collider>();
            var target = (Vector2)_cam.WorldToScreenPoint(orcCollider != null ? orcCollider.bounds.center : orc.transform.position + Vector3.up);
            Log($"VIDEO orc hero at {target} (hit: {(stage.HeroAt(target) != null ? stage.HeroAt(target).RaceId : "none")})");
            for (var i = 1; i <= 20; i++)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = Vector2.Lerp(new Vector2(_rw * 0.5f, 40f), target, i / 20f) });
                yield return Frame();
            }

            yield return Frames(10);
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = target }.WithButton(MouseButton.Left));
            yield return Frame();
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = target });
            yield return Frame();
            if (raceScreen.SelectedRaceId != Orc)
            {
                // The camp's own tap path (the same raycast) if the virtual mouse did not reach it.
                Log("VIDEO the virtual mouse click did not select the orc; using MenuCampStage.TryClickScreen");
                Assert.IsTrue(stage.TryClickScreen(target), "the orc hero is under the click");
            }

            Assert.AreEqual(Orc, raceScreen.SelectedRaceId, "a click on the hero selects its race");
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = new Vector2(8f, 8f) });
            yield return Frames(70);
            Still("01_race_select_orc_clicked");

            Click(Card("race.human"));
            yield return Frames(60);

            Mark("Назад: камера возвращается", "mid");
            Click(Field<Button>(raceScreen, "backButton"));
            yield return Frames(75);
            Assert.AreEqual(UIState.MainMenu, _ui.State);

            Mark("Играть ещё раз → орк → Начать приключение", "mid");
            Click(Field<Button>(menu, "newGameButton"));
            yield return Frames(60);
            Click(Card(Orc));
            yield return Frames(55);
            Click(Field<Button>(raceScreen, "confirmButton"));
            yield return Frames(18);
            Still("01_start_transition");
            yield return FramesUntil(() => _ui.State == UIState.Hud, 240);
            Assert.AreEqual(UIState.Hud, _ui.State, "the game started after the transition");
            Mark("Мир: первые кадры HUD");
            yield return Frames(40);
            Still("01_first_hud");
            yield return Frames(110);
            Assert.AreEqual(Orc, _prog.Snapshot.RaceId);
            Assert.IsFalse(loader.CampShown, "the camp is gone in the world");
        }
    }
}
#endif
