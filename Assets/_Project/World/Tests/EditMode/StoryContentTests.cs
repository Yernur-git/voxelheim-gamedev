using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Quests;

namespace Voxelheim.World.Tests
{
    /// <summary>The full story (Docs/STORY_AND_CONTENT.md): faction quests, the scout, floor rewards and kept rewards.</summary>
    public class StoryContentTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent(story: true);
        [TearDown] public void TearDown() => _c.Dispose();

        private WorldState ChooseFaction(string factionId)
        {
            var s = _c.NewState();
            TestContent.PlayUntilFactionChoice(s);
            Assert.IsTrue(s.TryChooseFaction(factionId));
            return s;
        }

        private static void Gather(WorldState s, string itemId, int count)
        {
            for (var i = 0; i < count; i++) s.ReportGathered(new ItemStack(itemId, 1));
        }

        [Test]
        public void Iron_order_path_runs_from_the_choice_to_the_open_ruins()
        {
            var s = ChooseFaction(WorldIds.IronOrder);
            Assert.AreEqual(WorldIds.IronQuest + ".obj.talk_captain", s.CurrentObjective.TextKey, "the chosen faction's quest follows the main quest");
            Assert.IsNull(s.Quests.Find(WorldIds.WildQuest), "the other faction's quest never starts");
            Assert.IsFalse(s.IsRuinsUnlocked);
            Assert.AreEqual("npc.elder.line.see_captain", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual("npc.ranger.line.other_faction", s.TalkTo(WorldIds.Ranger));
            Assert.AreEqual("npc.scout.line.greet", s.TalkTo(WorldIds.Scout), "the scout waits until the faction quest is done");
            Assert.IsFalse(s.IsRuinsUnlocked);

            Assert.AreEqual("npc.captain.line.quest_start", s.TalkTo(WorldIds.Captain));
            Assert.AreEqual("npc.captain.line.in_progress", s.TalkTo(WorldIds.Captain));
            Assert.IsTrue(s.TryGetCurrentObjectiveTarget(out var type, out var target));
            Assert.AreEqual(ObjectiveType.Gather, type);
            Assert.AreEqual(WorldIds.IronOre, target);
            Gather(s, WorldIds.IronOre, 3);
            Assert.IsTrue(s.TryGetCurrentObjectiveTarget(out type, out target));
            Assert.AreEqual(WorldIds.Stone, target, "the next unfinished objective of the same step");
            Gather(s, WorldIds.Stone, 2);
            Assert.AreEqual(WorldIds.IronQuest + ".obj.return_captain", s.CurrentObjective.TextKey);

            var goldBefore = _c.Inventory.Gold;
            Assert.AreEqual("npc.captain.line.reward", s.TalkTo(WorldIds.Captain));
            Assert.IsTrue(s.Quests.IsCompleted(WorldIds.IronQuest));
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.KnightSword), "the Knight's Blade");
            Assert.AreEqual(goldBefore + 60, _c.Inventory.Gold);
            Assert.AreEqual(100 + 120, _c.Progression.TotalXpGranted);
            Assert.AreEqual("npc.captain.line.after", s.TalkTo(WorldIds.Captain));

            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.talk_scout", s.CurrentObjective.TextKey);
            Assert.IsFalse(s.IsRuinsUnlocked, "the scout opens the ruins");
            Assert.AreEqual("npc.elder.line.see_scout", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual("npc.scout.line.quest_start", s.TalkTo(WorldIds.Scout));
            Assert.IsTrue(s.IsRuinsUnlocked);
            Assert.AreEqual("npc.scout.line.in_progress", s.TalkTo(WorldIds.Scout));
            Assert.AreEqual("npc.elder.line.go_ruins", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual(WorldIds.Floor1, s.FirstUnclearedFloorId);
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.KnightSword), "no second reward");
        }

        [Test]
        public void Wildborn_path_hunts_raiders_and_gives_the_hunters_axe()
        {
            var s = ChooseFaction(WorldIds.Wildborn);
            Assert.AreEqual("npc.elder.line.see_ranger", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual("npc.captain.line.other_faction", s.TalkTo(WorldIds.Captain));
            Assert.AreEqual("npc.ranger.line.quest_start", s.TalkTo(WorldIds.Ranger));

            // Kills of the main quest do not count again: only new encounter IDs.
            s.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#1", WorldIds.GoblinRaider, Vector3.zero, 10));
            Assert.AreEqual(0, s.CurrentObjective.Current);
            for (var i = 11; i <= 13; i++) s.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#" + i, WorldIds.GoblinRaider, Vector3.zero, 10));
            Gather(s, WorldIds.Wood, 2);
            Assert.AreEqual(WorldIds.WildQuest + ".obj.return_ranger", s.CurrentObjective.TextKey);
            Assert.AreEqual("npc.ranger.line.reward", s.TalkTo(WorldIds.Ranger));
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.HunterAxe));
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.KnightSword));
            Assert.AreEqual("npc.scout.line.quest_start", s.TalkTo(WorldIds.Scout));
            Assert.IsTrue(s.IsRuinsUnlocked);
        }

        [Test]
        public void Leaders_before_the_choice_only_greet()
        {
            var s = _c.NewState();
            Assert.AreEqual("npc.captain.line.greet", s.TalkTo(WorldIds.Captain));
            Assert.AreEqual("npc.ranger.line.greet", s.TalkTo(WorldIds.Ranger));
            Assert.AreEqual("npc.scout.line.greet", s.TalkTo(WorldIds.Scout));
            Assert.AreEqual(WorldIds.MainQuest + ".obj.talk_elder", s.CurrentObjective.TextKey);
        }

        [Test]
        public void Elder_choice_waits_for_the_dialogue_when_deferred()
        {
            var s = _c.NewState();
            var requests = 0;
            s.FactionChoiceRequested += () => requests++;
            s.TalkTo(WorldIds.Elder);
            Gather(s, WorldIds.Wood, 3);
            for (var i = 1; i <= 3; i++) s.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#" + i, WorldIds.GoblinRaider, Vector3.zero, 10));
            Assert.AreEqual("npc.elder.line.choose_faction", s.TalkTo(WorldIds.Elder, deferFactionChoice: true));
            Assert.AreEqual(0, requests, "the choice opens after the conversation");
            Assert.IsTrue(s.RequestFactionChoice());
            Assert.AreEqual(1, requests);
            Assert.IsTrue(s.TryChooseFaction(WorldIds.IronOrder));
            Assert.IsFalse(s.RequestFactionChoice(), "nothing to ask once chosen");
        }

        private WorldState OpenRuins()
        {
            var s = ChooseFaction(WorldIds.IronOrder);
            s.TalkTo(WorldIds.Captain);
            Gather(s, WorldIds.IronOre, 3);
            Gather(s, WorldIds.Stone, 2);
            s.TalkTo(WorldIds.Captain);
            s.TalkTo(WorldIds.Scout);
            Assert.IsTrue(s.IsRuinsUnlocked);
            return s;
        }

        [Test]
        public void Floors_give_their_reward_once_and_the_last_one_wins_the_game()
        {
            var s = OpenRuins();
            var won = 0;
            s.GameCompleted += () => won++;
            var gold = _c.Inventory.Gold;

            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor1));
            Assert.AreEqual(gold + 40, _c.Inventory.Gold);
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.ManaPotion));
            Assert.AreEqual(WorldIds.Floor2, s.FirstUnclearedFloorId);
            Assert.IsFalse(s.MarkFloorCleared(WorldIds.Floor1), "once");
            Assert.AreEqual(gold + 40, _c.Inventory.Gold);

            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor2));
            Assert.AreEqual(gold + 120, _c.Inventory.Gold);
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.RuneStaff));
            Assert.AreEqual(WorldIds.Floor3, s.FirstUnclearedFloorId);
            Assert.AreEqual(0, won);

            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor3));
            Assert.AreEqual(1, won);
            Assert.IsTrue(s.IsGameCompleted);
            Assert.IsTrue(s.Quests.IsCompleted(WorldIds.RuinsQuest));
            Assert.AreEqual(WorldIds.Floor3, s.FirstUnclearedFloorId, "all cleared: the last floor");
            Assert.AreEqual("npc.elder.line.victory", s.TalkTo(WorldIds.Elder));
            Assert.AreEqual("npc.scout.line.victory", s.TalkTo(WorldIds.Scout));
            Assert.AreEqual("npc.captain.line.victory", s.TalkTo(WorldIds.Captain));

            // Loading never grants floor rewards again.
            var data = new SaveData();
            s.WriteTo(data.world);
            var loaded = _c.NewState();
            var goldBeforeLoad = _c.Inventory.Gold;
            loaded.ReadFrom(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)).world);
            Assert.IsTrue(loaded.IsGameCompleted);
            Assert.AreEqual(goldBeforeLoad, _c.Inventory.Gold);
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.RuneStaff));
        }

        [Test]
        public void A_reward_that_does_not_fit_is_kept_saved_and_delivered_later()
        {
            var s = ChooseFaction(WorldIds.IronOrder);
            var feedback = new List<string>();
            s.Feedback += feedback.Add;
            s.TalkTo(WorldIds.Captain);
            Gather(s, WorldIds.IronOre, 3);
            Gather(s, WorldIds.Stone, 2);
            _c.Inventory.SimulateFull = true;
            s.TalkTo(WorldIds.Captain);
            Assert.IsTrue(s.Quests.IsCompleted(WorldIds.IronQuest));
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.KnightSword));
            Assert.AreEqual(1, s.PendingRewards.Count);
            CollectionAssert.Contains(feedback, "ui.world.feedback.reward_kept");

            var data = new SaveData();
            s.WriteTo(data.world);
            var loaded = _c.NewState();
            loaded.ReadFrom(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)).world);
            Assert.AreEqual(1, loaded.PendingRewards.Count, "kept rewards are saved");
            Assert.AreEqual(0, loaded.TryDeliverPendingRewards(), "still full");

            _c.Inventory.SimulateFull = false;
            Assert.AreEqual(1, loaded.TryDeliverPendingRewards());
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.KnightSword));
            Assert.AreEqual(0, loaded.PendingRewards.Count);
            Assert.AreEqual(0, loaded.TryDeliverPendingRewards(), "delivered once");
        }

        [Test]
        public void An_old_save_with_a_faction_but_no_faction_quest_gets_it_on_load()
        {
            var s = ChooseFaction(WorldIds.Wildborn);
            var data = new SaveData();
            s.WriteTo(data.world);
            data.world.quests.RemoveAll(q => q.questId == WorldIds.WildQuest);
            var loaded = _c.NewState();
            loaded.ReadFrom(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)).world);
            Assert.AreEqual(WorldIds.Wildborn, loaded.FactionId);
            Assert.IsNotNull(loaded.Quests.Find(WorldIds.WildQuest));
            Assert.AreEqual(WorldIds.WildQuest + ".obj.talk_ranger", loaded.CurrentObjective.TextKey);
        }

        [Test]
        public void A_floor_cleared_before_the_scout_step_existed_is_counted_on_entry()
        {
            var s = OpenRuins();
            Assert.IsTrue(s.MarkFloorCleared(WorldIds.Floor1));
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_2", s.CurrentObjective.TextKey);
            Assert.IsFalse(s.SyncClearedFloorObjective(WorldIds.Floor1), "nothing waits for it any more");
        }

        [Test]
        public void Conversations_alternate_npc_and_player_lines()
        {
            var talk = WorldDialogues.Build(WorldIds.Captain, "npc.captain.line.quest_start");
            Assert.AreEqual(WorldIds.Captain, talk.NpcId);
            Assert.AreEqual(4, talk.Lines.Count);
            Assert.AreEqual("npc.captain.name", talk.Lines[0].SpeakerKey);
            Assert.AreEqual("npc.captain.line.quest_start.1", talk.Lines[0].TextKey);
            Assert.AreEqual(WorldDialogues.PlayerSpeakerKey, talk.Lines[2].SpeakerKey);
            Assert.AreEqual("npc.captain.line.quest_start.4", talk.Lines[3].TextKey);

            var single = WorldDialogues.Build(WorldIds.Blacksmith, "npc.blacksmith.line.greet");
            Assert.AreEqual(1, single.Lines.Count);
            Assert.AreEqual("npc.blacksmith.line.greet", single.Lines[0].TextKey);
            Assert.AreEqual(5, WorldDialogues.LineCount("npc.scout.line.quest_start"));
            Assert.AreEqual(1, WorldDialogues.LineCount(null));
        }
    }
}
