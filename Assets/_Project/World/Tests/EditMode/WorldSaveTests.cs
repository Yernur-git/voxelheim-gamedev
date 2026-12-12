using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Quests;

namespace Voxelheim.World.Tests
{
    public class WorldSaveTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void World_section_round_trips_through_JsonUtility()
        {
            var s = _c.NewState();
            TestContent.PlayUntilFactionChoice(s);
            s.TryChooseFaction(WorldIds.IronOrder);
            s.MarkFloorCleared(WorldIds.Floor1);
            s.SetCheckpoint(WorldIds.CheckpointRuinsEntrance);
            for (var i = 0; i < 3; i++) s.TakeEncounterSequence();

            var data = new SaveData();
            s.WriteTo(data.world);
            var json = JsonUtility.ToJson(data);
            var loaded = JsonUtility.FromJson<SaveData>(json);

            var copy = new WorldState(_c.Quests, WorldIds.MainQuest);
            var stub = _c.Add<Testing.StubProgression>("SecondProgression");
            copy.BindRewards(stub, null);
            var factionEvents = new List<string>();
            copy.FactionChanged += factionEvents.Add;
            copy.ReadFrom(loaded.world);

            Assert.AreEqual(WorldIds.IronOrder, copy.FactionId);
            CollectionAssert.AreEqual(new[] { WorldIds.IronOrder }, factionEvents, "progression is told about the loaded faction");
            Assert.IsTrue(copy.Quests.IsCompleted(WorldIds.MainQuest));
            Assert.AreEqual(1, copy.Quests.Find(WorldIds.RuinsQuest).StepIndex);
            Assert.AreEqual(WorldIds.Floor1, copy.HighestClearedFloorId);
            Assert.IsTrue(copy.IsFloorCleared(WorldIds.Floor1));
            Assert.AreEqual(WorldIds.CheckpointRuinsEntrance, copy.RespawnPointId);
            Assert.IsFalse(copy.IsGameCompleted);
            Assert.IsTrue(copy.IsRuinsUnlocked);
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_2", copy.CurrentObjective.TextKey);
            Assert.IsEmpty(stub.CallLog, "loading never grants rewards");
            Assert.IsNull(copy.CurrentFloorId);
            Assert.AreEqual(4, copy.NextEncounterSequence, "encounter sequence round-trips");
        }

        [Test]
        public void Mid_step_progress_survives_a_save()
        {
            var s = _c.NewState();
            s.TalkTo(WorldIds.Elder);
            s.ReportGathered(new ItemStack(WorldIds.Wood, 2));
            s.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#1", WorldIds.GoblinRaider, Vector3.zero, 0));
            var data = new WorldSaveData();
            s.WriteTo(data);

            var copy = new WorldState(_c.Quests, WorldIds.MainQuest);
            copy.ReadFrom(data);
            var q = copy.Quests.Find(WorldIds.MainQuest);
            Assert.AreEqual(1, q.StepIndex);
            Assert.AreEqual(2, q.GetCount(0));
            Assert.AreEqual(1, q.GetCount(1));
            Assert.AreEqual(2, copy.CurrentObjective.Current);
        }

        [Test]
        public void Invalid_values_fall_back_to_safe_defaults()
        {
            var data = new WorldSaveData
            {
                factionId = "faction.pirates",
                highestClearedFloorId = "floor.moon",
                checkpointId = "Bad Id",
                quests = new List<QuestSaveData> { new QuestSaveData { questId = "quest.nope", stage = 3 } },
            };
            var s = new WorldState(_c.Quests, WorldIds.MainQuest);
            s.ReadFrom(data);
            Assert.IsNull(s.FactionId);
            Assert.IsNull(s.HighestClearedFloorId);
            Assert.AreEqual(WorldIds.SpawnVillageStart, s.RespawnPointId);
            Assert.AreEqual(WorldIds.MainQuest + ".obj.talk_elder", s.CurrentObjective.TextKey, "main quest restarts when missing");

            s.ReadFrom(null);
            Assert.AreEqual(WorldIds.MainQuest + ".obj.talk_elder", s.CurrentObjective.TextKey);
        }

        [Test]
        public void World_progress_component_is_a_save_participant_of_the_world_phase()
        {
            var wp = _c.Add<WorldProgress>("WorldProgress");
            var so = new SerializedObject(wp);
            var list = so.FindProperty("quests");
            list.arraySize = 2;
            list.GetArrayElementAtIndex(0).objectReferenceValue = _c.MainQuest;
            list.GetArrayElementAtIndex(1).objectReferenceValue = _c.RuinsQuest;
            so.FindProperty("progression.target").objectReferenceValue = _c.Progression;
            so.FindProperty("inventory.target").objectReferenceValue = _c.Inventory;
            so.ApplyModifiedPropertiesWithoutUndo();

            ISaveParticipant participant = wp;
            Assert.AreEqual(SaveLoadPhase.WorldAndQuests, participant.Phase);
            participant.ResetForNewGame();
            wp.State.TalkTo(WorldIds.Elder);
            var data = new SaveData();
            participant.WriteTo(data);
            Assert.AreEqual(1, data.world.quests.Count);
            Assert.AreEqual(1, data.world.quests[0].stage);

            participant.ResetForNewGame();
            Assert.AreEqual(0, wp.State.Quests.Find(WorldIds.MainQuest).StepIndex);
            participant.ReadFrom(data);
            Assert.AreEqual(1, wp.State.Quests.Find(WorldIds.MainQuest).StepIndex);
            IWorldProgress world = wp;
            Assert.AreEqual(WorldIds.MainQuest + ".obj.gather_wood", world.CurrentObjective.TextKey);
        }
    }
}
