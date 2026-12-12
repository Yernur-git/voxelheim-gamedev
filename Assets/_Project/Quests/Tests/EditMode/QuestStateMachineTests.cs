using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Quests.Tests
{
    public class QuestStateMachineTests
    {
        private const string Main = "quest.main_village_threat";
        private const string Ruins = "quest.main_ruins";
        private readonly List<Object> _assets = new List<Object>();

        private QuestDefinition Make(string id, int xp, int gold, string next, params QuestStepDefinition[] steps)
        {
            var q = ScriptableObject.CreateInstance<QuestDefinition>();
            q.SetContentForTooling(id + ".name", steps, xp, gold, next);
            var so = new SerializedObject(q);
            so.FindProperty("id").stringValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            _assets.Add(q);
            return q;
        }

        private QuestLog MakeLog()
        {
            var main = Make(Main, 100, 50, Ruins,
                new QuestStepDefinition("talk_elder", new QuestObjectiveDefinition(ObjectiveType.TalkTo, "npc.elder", 1, Main + ".obj.talk_elder")),
                new QuestStepDefinition("village_threat",
                    new QuestObjectiveDefinition(ObjectiveType.Gather, "item.wood", 3, Main + ".obj.gather_wood"),
                    new QuestObjectiveDefinition(ObjectiveType.Defeat, "enemy.goblin_raider", 3, Main + ".obj.defeat_goblins")),
                new QuestStepDefinition("return_elder", new QuestObjectiveDefinition(ObjectiveType.TalkTo, "npc.elder", 1, Main + ".obj.return_elder")),
                new QuestStepDefinition("choose_faction", new QuestObjectiveDefinition(ObjectiveType.ChooseFaction, null, 1, Main + ".obj.choose_faction")));
            var ruins = Make(Ruins, 300, 150, null,
                new QuestStepDefinition("clear_ruins_1", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, "floor.ruins_1", 1, Ruins + ".obj.clear_ruins_1")));
            return new QuestLog(new[] { main, ruins });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var a in _assets) Object.DestroyImmediate(a);
            _assets.Clear();
        }

        [Test]
        public void Main_quest_runs_through_all_steps_and_completes_once()
        {
            var log = MakeLog();
            var completed = new List<string>();
            log.QuestCompleted += q => completed.Add(q.QuestId);
            Assert.IsTrue(log.TryStart(Main));
            var q = log.Find(Main);

            Assert.AreEqual(Main + ".obj.talk_elder", log.CurrentObjective.TextKey);
            Assert.IsFalse(log.NotifyGathered("item.wood", 1), "gathering before the step is active must not count");
            Assert.IsFalse(log.NotifyTalkedTo("npc.blacksmith"));
            Assert.IsTrue(log.NotifyTalkedTo("npc.elder"));
            Assert.AreEqual(1, q.StepIndex);

            log.NotifyGathered("item.wood", 1);
            log.NotifyGathered("item.stone", 5);
            Assert.AreEqual(new[] { 1, 0 }, new[] { q.GetCount(0), q.GetCount(1) });
            var obj = log.CurrentObjective;
            Assert.AreEqual(Main + ".obj.gather_wood", obj.TextKey);
            Assert.AreEqual(1, obj.Current);
            Assert.AreEqual(3, obj.Required);

            log.NotifyGathered("item.wood", 5); // clamps at the requirement
            Assert.AreEqual(3, q.GetCount(0));
            Assert.AreEqual(Main + ".obj.defeat_goblins", log.CurrentObjective.TextKey);
            log.NotifyEnemyDefeated("spawn.forest_edge#1", "enemy.goblin_raider");
            log.NotifyEnemyDefeated("spawn.forest_edge#2", "enemy.skeleton_guard"); // wrong type
            log.NotifyEnemyDefeated("spawn.forest_edge#3", "enemy.goblin_raider");
            Assert.AreEqual(1, q.StepIndex);
            log.NotifyEnemyDefeated("spawn.forest_edge#4", "enemy.goblin_raider");
            Assert.AreEqual(2, q.StepIndex, "both objectives done -> return to the elder");

            Assert.IsFalse(log.IsAwaiting(ObjectiveType.ChooseFaction));
            log.NotifyTalkedTo("npc.elder");
            Assert.AreEqual(3, q.StepIndex);
            Assert.IsTrue(log.IsAwaiting(ObjectiveType.ChooseFaction));
            Assert.IsEmpty(completed);

            Assert.IsTrue(log.NotifyFactionChosen("faction.iron_order"));
            Assert.IsTrue(q.IsCompleted);
            CollectionAssert.AreEqual(new[] { Main }, completed);
            Assert.IsNotNull(log.Find(Ruins), "follow-up quest starts automatically");
            Assert.AreEqual(Ruins + ".obj.clear_ruins_1", log.CurrentObjective.TextKey);

            Assert.IsFalse(log.NotifyFactionChosen("faction.wildborn"));
            log.NotifyTalkedTo("npc.elder");
            CollectionAssert.AreEqual(new[] { Main }, completed, "QuestCompleted fires once");
        }

        [Test]
        public void Objectives_of_one_step_can_be_done_in_any_order()
        {
            var log = MakeLog();
            log.TryStart(Main);
            log.NotifyTalkedTo("npc.elder");
            for (var i = 0; i < 3; i++) log.NotifyEnemyDefeated("e" + i, "enemy.goblin_raider");
            Assert.AreEqual(Main + ".obj.gather_wood", log.CurrentObjective.TextKey);
            log.NotifyGathered("item.wood", 3);
            Assert.AreEqual(2, log.Find(Main).StepIndex);
        }

        [Test]
        public void Same_encounter_id_counts_only_once()
        {
            var log = MakeLog();
            log.TryStart(Main);
            log.NotifyTalkedTo("npc.elder");
            Assert.IsTrue(log.NotifyEnemyDefeated("spawn.forest_edge#7", "enemy.goblin_raider"));
            Assert.IsFalse(log.NotifyEnemyDefeated("spawn.forest_edge#7", "enemy.goblin_raider"));
            Assert.IsFalse(log.NotifyEnemyDefeated(null, "enemy.goblin_raider"));
            Assert.IsFalse(log.NotifyEnemyDefeated("", "enemy.goblin_raider"));
            Assert.AreEqual(1, log.Find(Main).GetCount(1));
        }

        [Test]
        public void Save_round_trip_keeps_step_and_counters_without_events()
        {
            var log = MakeLog();
            log.TryStart(Main);
            log.NotifyTalkedTo("npc.elder");
            log.NotifyGathered("item.wood", 2);
            log.NotifyEnemyDefeated("a", "enemy.goblin_raider");
            var saved = new List<QuestSaveData>();
            log.WriteTo(saved);

            var copy = MakeLog();
            var events = 0;
            copy.QuestCompleted += _ => events++;
            copy.ReadFrom(saved);
            var q = copy.Find(Main);
            Assert.AreEqual(1, q.StepIndex);
            Assert.AreEqual(2, q.GetCount(0));
            Assert.AreEqual(1, q.GetCount(1));
            Assert.IsFalse(q.IsCompleted);
            Assert.AreEqual(0, events);
        }

        [Test]
        public void Loading_a_completed_quest_does_not_raise_completion()
        {
            var log = MakeLog();
            var events = 0;
            log.QuestCompleted += _ => events++;
            log.ReadFrom(new List<QuestSaveData>
            {
                new QuestSaveData { questId = Main, stage = 4, completed = true },
                new QuestSaveData { questId = "quest.unknown", stage = 0 },
                new QuestSaveData { questId = Main, stage = 0 },
            });
            Assert.IsTrue(log.IsCompleted(Main));
            Assert.AreEqual(1, log.Quests.Count, "unknown and duplicate entries are skipped");
            Assert.AreEqual(0, events);
        }
    }
}
