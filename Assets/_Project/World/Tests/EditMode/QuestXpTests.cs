using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.World.Testing;

namespace Voxelheim.World.Tests
{
    /// <summary>
    /// Quest XP: grantId = quest ID (persistent per XpGrantIds), granted once, also across save/load, with the
    /// progression stub implementing "once per grantId + persisted grantedXpIds" (SHARED_CONTRACTS rule 3).
    /// </summary>
    public class QuestXpTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        private static SaveData RoundTrip(SaveData data)
        {
            var loaded = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            Assert.IsTrue(loaded.TryUpgradeToCurrentVersion());
            return loaded;
        }

        [Test]
        public void Quest_reward_uses_the_quest_id_as_a_persistent_grant_id()
        {
            var s = _c.NewState();
            TestContent.PlayUntilFactionChoice(s);
            Assert.IsTrue(s.TryChooseFaction(WorldIds.IronOrder));
            CollectionAssert.AreEqual(new[] { WorldIds.MainQuest + ":100 -> granted" }, _c.Progression.CallLog);
            Assert.IsTrue(XpGrantIds.IsPersistent(WorldIds.MainQuest));
            Assert.IsTrue(_c.Progression.HasGranted(WorldIds.MainQuest));
        }

        [Test]
        public void Persistent_grant_ids_are_saved_and_encounter_ids_are_not()
        {
            var p = _c.Progression;
            Assert.IsTrue(p.TryGrantXp(100, WorldIds.MainQuest));
            Assert.IsTrue(p.TryGrantXp(10, "spawn.forest_edge#3"));
            Assert.IsFalse(p.TryGrantXp(100, WorldIds.MainQuest), "once per grantId");

            var data = new SaveData();
            ((ISaveParticipant)p).WriteTo(data);
            CollectionAssert.AreEqual(new[] { WorldIds.MainQuest }, data.character.grantedXpIds);
            Assert.AreEqual(SaveLoadPhase.CharacterAndProgression, ((ISaveParticipant)p).Phase);
        }

        [Test]
        public void Quest_xp_is_granted_once_also_after_save_and_load()
        {
            // Play and complete the main quest, then save every section (progression and world).
            var s = _c.NewState();
            TestContent.PlayUntilFactionChoice(s);
            Assert.IsTrue(s.TryChooseFaction(WorldIds.Wildborn));
            Assert.AreEqual(100, _c.Progression.TotalXpGranted);
            var data = new SaveData();
            ((ISaveParticipant)_c.Progression).WriteTo(data);
            s.WriteTo(data.world);
            var loaded = RoundTrip(data);

            // Load into fresh systems in coordinator order: character -> world.
            var progression = _c.Add<StubProgression>("LoadedProgression");
            ((ISaveParticipant)progression).ReadFrom(loaded);
            var copy = new WorldState(_c.Quests, WorldIds.MainQuest);
            copy.BindRewards(progression, _c.Inventory);
            copy.ReadFrom(loaded.world);

            Assert.IsTrue(copy.Quests.IsCompleted(WorldIds.MainQuest));
            Assert.AreEqual(WorldIds.Wildborn, copy.FactionId);
            Assert.IsEmpty(progression.CallLog, "loading never grants");
            Assert.IsTrue(progression.HasGranted(WorldIds.MainQuest), "grant restored from grantedXpIds");
            Assert.IsFalse(progression.TryGrantXp(100, WorldIds.MainQuest), "the quest reward can never be granted again");
            Assert.AreEqual(0, progression.TotalXpGranted);
        }

        [Test]
        public void A_repeated_completion_after_loading_cannot_grant_xp_twice()
        {
            // Progression remembers the grant, while the loaded world section is from before the choice
            // (worst case: the quest completes a second time). The grant is refused, XP stays the same.
            var s = _c.NewState();
            TestContent.PlayUntilFactionChoice(s);
            var beforeChoice = new SaveData();
            s.WriteTo(beforeChoice.world);
            Assert.IsTrue(s.TryChooseFaction(WorldIds.IronOrder));
            var data = RoundTrip(beforeChoice);
            ((ISaveParticipant)_c.Progression).WriteTo(data);
            var loaded = RoundTrip(data);

            var progression = _c.Add<StubProgression>("LoadedProgression");
            ((ISaveParticipant)progression).ReadFrom(loaded);
            var copy = new WorldState(_c.Quests, WorldIds.MainQuest);
            copy.BindRewards(progression, _c.Inventory);
            copy.ReadFrom(loaded.world);
            Assert.IsTrue(copy.IsAwaitingFactionChoice);

            var completed = new List<string>();
            copy.QuestCompleted += completed.Add;
            Assert.IsTrue(copy.TryChooseFaction(WorldIds.IronOrder));
            CollectionAssert.AreEqual(new[] { WorldIds.MainQuest }, completed);
            CollectionAssert.AreEqual(new[] { WorldIds.MainQuest + ":100 -> refused" }, progression.CallLog);
            Assert.AreEqual(0, progression.TotalXpGranted);
        }
    }
}
