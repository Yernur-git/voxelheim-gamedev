using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World.Tests
{
    public class WorldStateTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void New_game_starts_the_main_quest_at_talk_to_the_elder()
        {
            var s = _c.NewState();
            Assert.AreEqual(WorldIds.MainQuest, s.CurrentObjective.QuestId);
            Assert.AreEqual(WorldIds.MainQuest + ".obj.talk_elder", s.CurrentObjective.TextKey);
            Assert.IsNull(s.FactionId);
            Assert.IsFalse(s.IsRuinsUnlocked);
            Assert.AreEqual(WorldIds.SpawnVillageStart, s.RespawnPointId);
        }

        [Test]
        public void Elder_lines_follow_the_quest()
        {
            var s = _c.NewState();
            Assert.AreEqual("npc.elder.line.quest_start", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual("npc.elder.line.in_progress", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual("npc.blacksmith.line.greet", s.TalkTo(WorldIds.Blacksmith));
        }

        [Test]
        public void Quest_rewards_are_granted_exactly_once()
        {
            var s = _c.NewState();
            var completed = new List<string>();
            s.QuestCompleted += completed.Add;
            TestContent.PlayUntilFactionChoice(s);
            Assert.AreEqual(0, _c.Progression.CallLog.Count, "no reward before the last step");
            Assert.AreEqual(0, _c.Inventory.AddGoldCalls);

            Assert.IsTrue(s.TryChooseFaction(WorldIds.Wildborn));
            CollectionAssert.AreEqual(new[] { WorldIds.MainQuest }, completed);
            CollectionAssert.AreEqual(new[] { WorldIds.MainQuest + ":100 -> granted" }, _c.Progression.CallLog);
            Assert.AreEqual(100, _c.Progression.TotalXpGranted);
            Assert.AreEqual(1, _c.Inventory.AddGoldCalls);
            Assert.AreEqual(50, _c.Inventory.Gold);
            Assert.IsTrue(s.IsRuinsUnlocked);

            // Anything after completion — repeated choices, talks, kills, a save/load — must not reward again.
            Assert.IsFalse(s.TryChooseFaction(WorldIds.IronOrder));
            s.TalkTo(WorldIds.Elder);
            s.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#9", WorldIds.GoblinRaider, Vector3.zero, 0));
            var data = new SaveData();
            s.WriteTo(data.world);
            s.ReadFrom(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)).world);
            s.TalkTo(WorldIds.Elder);
            Assert.AreEqual(1, _c.Progression.CallLog.Count);
            Assert.AreEqual(1, _c.Inventory.AddGoldCalls);
            Assert.AreEqual(1, completed.Count);
        }

        [Test]
        public void Faction_can_be_chosen_only_once_and_only_when_asked()
        {
            var s = _c.NewState();
            var changes = new List<string>();
            s.FactionChanged += changes.Add;
            Assert.IsFalse(s.TryChooseFaction(WorldIds.IronOrder), "no choice before the quest asks for it");
            TestContent.PlayUntilFactionChoice(s);
            Assert.IsTrue(s.IsAwaitingFactionChoice);
            Assert.IsFalse(s.TryChooseFaction("faction.unknown"));
            Assert.IsFalse(s.TryChooseFaction(null));
            Assert.IsTrue(s.TryChooseFaction(WorldIds.IronOrder));
            Assert.IsFalse(s.TryChooseFaction(WorldIds.Wildborn));
            Assert.IsFalse(s.TryChooseFaction(WorldIds.IronOrder));
            Assert.AreEqual(WorldIds.IronOrder, s.FactionId);
            CollectionAssert.AreEqual(new[] { WorldIds.IronOrder }, changes);
            Assert.IsFalse(s.IsAwaitingFactionChoice);
        }

        [Test]
        public void Duplicate_enemy_defeats_do_not_advance_the_kill_objective()
        {
            var s = _c.NewState();
            s.TalkTo(WorldIds.Elder);
            var info = new EnemyDefeatedInfo("spawn.forest_edge#1", WorldIds.GoblinRaider, Vector3.zero, 0);
            Assert.IsTrue(s.ReportEnemyDefeated(info));
            Assert.IsFalse(s.ReportEnemyDefeated(info));
            Assert.AreEqual(1, s.Quests.Find(WorldIds.MainQuest).GetCount(1));
        }

        [Test]
        public void Floors_clear_once_and_the_last_floor_completes_the_game_once()
        {
            var s = _c.NewState();
            var cleared = new List<string>();
            var gameCompleted = 0;
            s.FloorCleared += cleared.Add;
            s.GameCompleted += () => gameCompleted++;

            Assert.IsFalse(s.MarkFloorCleared("floor.unknown"));
            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor1));
            Assert.IsFalse(s.MarkFloorCleared(WorldIds.Floor1));
            Assert.IsTrue(s.IsFloorCleared(WorldIds.Floor1));
            Assert.IsFalse(s.IsFloorCleared(WorldIds.Floor2));
            Assert.IsFalse(s.IsGameCompleted);
            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor2));
            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor3));
            Assert.IsFalse(s.MarkFloorCleared(WorldIds.Floor3));
            Assert.IsTrue(s.IsGameCompleted);
            Assert.AreEqual(1, gameCompleted);
            CollectionAssert.AreEqual(new[] { WorldIds.Floor1, WorldIds.Floor2, WorldIds.Floor3 }, cleared);
        }

        [Test]
        public void Ruins_quest_follows_cleared_floors_and_rewards_once()
        {
            var s = _c.NewState();
            TestContent.PlayUntilFactionChoice(s);
            s.TryChooseFaction(WorldIds.IronOrder);
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_1", s.CurrentObjective.TextKey);
            s.MarkFloorCleared(WorldIds.Floor1);
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_2", s.CurrentObjective.TextKey);
            s.MarkFloorCleared(WorldIds.Floor2);
            s.MarkFloorCleared(WorldIds.Floor3);
            Assert.IsTrue(s.Quests.IsCompleted(WorldIds.RuinsQuest));
            Assert.AreEqual(400, _c.Progression.TotalXpGranted);
            // Two quest rewards (village, ruins) and, since stage 4, the first-clear rewards of floors 1 and 2 (40 + 80 gold).
            Assert.AreEqual(4, _c.Inventory.AddGoldCalls);
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.ManaPotion), "floor 1 reward");
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.RuneStaff), "floor 2 reward");
            Assert.IsFalse(s.MarkFloorCleared(WorldIds.Floor2), "rewards once");
            Assert.AreEqual(4, _c.Inventory.AddGoldCalls);
            Assert.IsFalse(s.CurrentObjective.HasObjective);
        }

        [Test]
        public void Checkpoint_changes_the_respawn_point()
        {
            var s = _c.NewState();
            Assert.IsFalse(s.SetCheckpoint("not an id"));
            Assert.IsTrue(s.SetCheckpoint(WorldIds.CheckpointRuinsEntrance));
            Assert.AreEqual(WorldIds.CheckpointRuinsEntrance, s.RespawnPointId);
            s.ResetForNewGame();
            Assert.AreEqual(WorldIds.SpawnVillageStart, s.RespawnPointId);
        }
    }
}
