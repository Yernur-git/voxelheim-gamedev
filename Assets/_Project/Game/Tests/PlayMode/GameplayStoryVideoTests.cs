#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.Dungeons;
using Voxelheim.Services;
using Voxelheim.UI;
using Voxelheim.World;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Defense video 5 (only with VOXELHEIM_GAME_VIDEO): the ruins — floor 1 (raiders and skeletons), floor 2 with the
    /// warchief and its boss bar, floor 3 with the Ruins Guardian and its adds, the victory screen (Russian, then Kazakh).
    /// Before the recording starts, the village and the faction quest are played through World's API and the Iron Order
    /// captain and the scout are talked to (Interact), and the hero gets review XP (one grant) and potions so the three
    /// floors fit in one take. Not a balance test: the full loop test plays every step for real.
    /// </summary>
    public partial class GameLoopPlayTests
    {
        [UnityTest, Timeout(2400000)]
        public IEnumerator Video05_dungeon_and_victory()
        {
            var root = VideoRootOrIgnore();
            yield return VideoSession(root, "05_dungeon_and_victory", Orc, true, StoryVideo);
        }

        private IEnumerator StoryVideo()
        {
            // The village and the faction quest (filmed elsewhere): through World's API, then the captain and the scout.
            var s = _world.State;
            s.TalkTo(WorldIds.Elder);
            for (var i = 0; i < 3; i++) s.ReportGathered(new ItemStack(WorldIds.Wood, 1));
            for (var i = 1; i <= 3; i++) s.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#" + (900 + i), WorldIds.GoblinRaider, Vector3.zero, 0));
            s.TalkTo(WorldIds.Elder, true); // deferred: no faction screen, the choice is made below
            Assert.IsTrue(_world.TryChooseFaction(WorldIds.IronOrder));
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.IsTrue(_prog.TryGrantXp(1600, "video.review_boost"), "review XP");
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(HealthPotion, 10)); // what the hero buys before the ruins

            var captain = Npc(WorldIds.Captain);
            yield return Place(captain.transform.position + new Vector3(-2f, 0f, -2f), captain.transform.position);
            yield return Frames(5);
            yield return Press(GamepadButton.North);
            yield return AdvanceDialogue();
            for (var i = 0; i < 3; i++) s.ReportGathered(new ItemStack(WorldIds.IronOre, 1));
            for (var i = 0; i < 2; i++) s.ReportGathered(new ItemStack(WorldIds.Stone, 1));
            yield return Frames(5);
            yield return Press(GamepadButton.North);
            yield return AdvanceDialogue();
            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(WorldIds.KnightSword));
            Assert.IsTrue(_slots.TryAssign(0, WorldIds.KnightSword));

            var scout = Npc(WorldIds.Scout);
            yield return Place(scout.transform.position + new Vector3(-2f, 0f, -2f), scout.transform.position);
            yield return Frames(5);
            yield return Press(GamepadButton.North);
            yield return AdvanceDialogue();
            Assert.IsTrue(s.IsRuinsUnlocked, "the scout opened the ruins");

            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnRuinsEntrance, out var ruins));
            var entrance = Single<DungeonEntrance>();
            yield return Place(ruins.position + (ruins.position - entrance.transform.position).normalized * 5f, entrance.transform.position);
            yield return Frames(20);

            StartRecording();
            Mark("Руины: вход в подземелье");
            yield return Frames(20);
            yield return WalkTo(entrance.transform.position, 2.2f, 15f);
            yield return Press(GamepadButton.North);
            yield return WaitForVideoFloor(WorldIds.Floor1);
            Mark("Этаж 1: рейдеры и скелеты");
            yield return Frames(30);
            Still("05_floor1");
            yield return FightFloor(_travel.ActiveFloor, 150f, null);
            Assert.IsTrue(_travel.ActiveFloor.IsGateOpen, "floor 1 cleared on video");
            yield return Recover();

            Mark("Лестница вниз");
            yield return WalkDownstairs();
            yield return WaitForVideoFloor(WorldIds.Floor2);
            Mark("Этаж 2: логово вождя");
            yield return Frames(30);
            Still("05_floor2");
            Mark("Мини-босс: вождь гоблинов");
            yield return FightFloor(_travel.ActiveFloor, 180f, "05_warchief_boss_bar");
            Assert.IsTrue(_travel.ActiveFloor.IsGateOpen, "floor 2 cleared on video");
            yield return Recover();

            Mark("Этаж 3: хранилище");
            yield return WalkDownstairs();
            yield return WaitForVideoFloor(WorldIds.Floor3);
            yield return Frames(30);
            yield return Recover();
            Mark("Финальный босс: Страж руин");
            yield return FightFloor(_travel.ActiveFloor, 240f, "05_guardian_boss_bar");
            Assert.IsTrue(_world.IsGameCompleted, "the guardian fell on video");

            Mark("Победа");
            yield return FramesUntil(() => _ui.State == UIState.Victory, 300);
            Assert.AreEqual(UIState.Victory, _ui.State);
            yield return Frames(75);
            Still("05_victory_ru");
            yield return Frames(30);
            SwitchLanguage(Languages.Kazakh);
            yield return Frames(60);
            Still("05_victory_kk");
            SwitchLanguage(Languages.Russian);
            yield return Frames(15);
            Click(Field<VictoryScreen>(_ui, "victoryScreen").ContinueButton);
            yield return Frames(45);
        }

        /// <summary>Walks to the floor's stairs and stops steering as soon as the travel to the next floor starts.</summary>
        private IEnumerator WalkDownstairs()
        {
            var from = _travel.ActiveFloorId;
            yield return WalkTo(Field<Transform>(_travel.ActiveFloor, "nextFloorPoint").position, 0.6f, 25f,
                () => _travel.IsBusy || _travel.ActiveFloorId != from);
        }

        private IEnumerator WaitForVideoFloor(string floorId)
        {
            yield return FramesUntil(() => _travel.IsInFloor && _travel.ActiveFloorId == floorId && !_travel.IsBusy, 900);
            Assert.AreEqual(floorId, _travel.ActiveFloorId, floorId + " loaded");
        }

        /// <summary>Drinks health potions (D-pad up) until 90 % HP, as a player does between fights.</summary>
        private IEnumerator Recover()
        {
            for (var i = 0; i < 6 && _player.Vitals.Health < _player.Vitals.MaxHealth * 0.9f && _inv.GetCount(HealthPotion) > 0; i++)
            {
                yield return Press(GamepadButton.DpadUp);
                yield return Frames(20);
            }
        }

        /// <summary>Clicks "next" through the open conversation, one line every ~1 s.</summary>
        private IEnumerator AdvanceDialogue()
        {
            yield return FramesUntil(() => _ui.State == UIState.Dialogue, 30);
            Assert.AreEqual(UIState.Dialogue, _ui.State, "a conversation opened");
            var screen = Field<DialogueScreen>(_ui, "dialogueScreen");
            for (var line = 0; line < 10 && _ui.State == UIState.Dialogue; line++)
            {
                yield return Frames(30);
                Click(screen.NextButton);
                yield return Frame();
            }

            Assert.AreNotEqual(UIState.Dialogue, _ui.State, "the conversation closed");
            yield return Frames(10);
        }

        /// <summary>Fights the floor's enemies on camera until its gate opens; drinks a potion when HP is low.</summary>
        private IEnumerator FightFloor(DungeonFloor floor, float seconds, string bossStill)
        {
            var end = Time.frameCount + Mathf.RoundToInt(seconds * VideoFps);
            var hud = Field<HudScreen>(_ui, "hud");
            while (!floor.IsGateOpen && Time.frameCount < end)
            {
                Assert.IsTrue(_player.IsAlive, "the hero survives the filmed fight");
                if (_player.Vitals.Health < _player.Vitals.MaxHealth * 0.5f && _inv.GetCount(HealthPotion) > 0)
                    yield return Press(GamepadButton.DpadUp);
                yield return Fight(2f, 1, FightInput.Keys, null, true, 40f);
                if (bossStill != null && hud.BossBar != null && hud.BossBar.IsShown)
                {
                    yield return Frames(20);
                    Still(bossStill);
                    bossStill = null;
                }
            }

            yield return Frames(45);
        }
    }
}
#endif
