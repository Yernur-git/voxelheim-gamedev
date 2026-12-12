using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.World.Testing;

namespace Voxelheim.World.Tests
{
    /// <summary>WorldState owns WorldSaveData.nextEncounterSequence (W2): IDs are never reused within a save, also after loading.</summary>
    public class EncounterSequenceTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void Sequence_starts_at_first_value_increments_and_resets_for_a_new_game()
        {
            var s = _c.NewState();
            Assert.AreEqual(EncounterIds.FirstSequence, s.NextEncounterSequence);
            Assert.AreEqual(1, s.TakeEncounterSequence());
            Assert.AreEqual(2, s.TakeEncounterSequence());
            Assert.AreEqual(3, s.NextEncounterSequence);
            s.ResetForNewGame();
            Assert.AreEqual(EncounterIds.FirstSequence, s.TakeEncounterSequence());
        }

        [Test]
        public void Sequence_survives_save_and_load_so_no_encounter_id_repeats()
        {
            var s = _c.NewState();
            var used = new HashSet<string>();
            for (var i = 0; i < 5; i++) Assert.IsTrue(used.Add(EncounterIds.Create(WorldIds.SpawnForestEdge, s.TakeEncounterSequence())));
            var run = s.TakeEncounterSequence();
            for (var i = 1; i <= 3; i++) Assert.IsTrue(used.Add(EncounterIds.ForFloorSlot(WorldIds.Floor1, "guard_" + i, run)));

            var data = new SaveData();
            s.WriteTo(data.world);
            var loaded = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            Assert.IsTrue(loaded.TryUpgradeToCurrentVersion());
            Assert.AreEqual(7, loaded.world.nextEncounterSequence);

            // Load into a fresh state in coordinator order; the encounter stub forgets its defeated IDs on load.
            var encounters = _c.Add<StubEnemyEncounters>("LoadedEncounters");
            encounters.SpawnVisuals = false;
            ((ISaveParticipant)encounters).ReadFrom(loaded);
            var copy = new WorldState(_c.Quests, WorldIds.MainQuest);
            copy.ResetForNewGame();
            copy.ReadFrom(loaded.world);
            Assert.AreEqual(7, copy.NextEncounterSequence);

            for (var i = 0; i < 10; i++)
                Assert.IsTrue(used.Add(EncounterIds.Create(WorldIds.SpawnForestEdge, copy.TakeEncounterSequence())), "repeated encounter ID after load");
            var run2 = copy.TakeEncounterSequence();
            for (var i = 1; i <= 3; i++) Assert.IsTrue(used.Add(EncounterIds.ForFloorSlot(WorldIds.Floor1, "guard_" + i, run2)));
        }

        [Test]
        public void Missing_or_broken_sequence_in_a_save_starts_at_the_first_value()
        {
            var s = _c.NewState();
            s.TakeEncounterSequence();
            s.ReadFrom(new WorldSaveData { nextEncounterSequence = -4 });
            Assert.AreEqual(EncounterIds.FirstSequence, s.NextEncounterSequence);

            // A version-1 file has no nextEncounterSequence: Core's upgrade fills it before World reads it.
            var v1 = JsonUtility.FromJson<SaveData>(
                "{\"version\":1,\"world\":{\"factionId\":\"faction.wildborn\",\"quests\":[],\"highestClearedFloorId\":\"\",\"checkpointId\":\"\",\"gameCompleted\":false}}");
            Assert.IsTrue(v1.TryUpgradeToCurrentVersion());
            s.ReadFrom(v1.world);
            Assert.AreEqual(EncounterIds.FirstSequence, s.NextEncounterSequence);
        }

        [Test]
        public void Encounter_stub_follows_the_real_rules_for_defeated_ids()
        {
            var enc = _c.Encounters;
            var request = new EncounterRequest("spawn.forest_edge#1", WorldIds.GoblinRaider, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(enc.TryActivate(request));
            Assert.IsFalse(enc.TryActivate(request), "already active");
            var defeated = 0;
            enc.EnemyDefeated += _ => defeated++;
            Assert.IsTrue(enc.DebugDefeat(request.EncounterId));
            Assert.IsFalse(enc.DebugDefeat(request.EncounterId));
            Assert.AreEqual(1, defeated);
            Assert.IsFalse(enc.TryActivate(request), "a defeated ID is never activated again in this session");

            ISaveParticipant participant = enc;
            Assert.AreEqual(SaveLoadPhase.CharacterAndProgression, participant.Phase);
            var data = new SaveData();
            var before = JsonUtility.ToJson(data);
            participant.WriteTo(data);
            Assert.AreEqual(before, JsonUtility.ToJson(data), "writes nothing");

            Assert.IsTrue(enc.TryActivate(new EncounterRequest("spawn.forest_edge#2", WorldIds.GoblinRaider, Vector3.zero, Quaternion.identity)));
            participant.ReadFrom(data);
            Assert.AreEqual(0, enc.ActiveCount, "load returns every enemy to the pool");
            Assert.AreEqual(0, enc.DefeatedCount, "load forgets defeated IDs");
            Assert.IsTrue(enc.TryActivate(request));
            participant.ResetForNewGame();
            Assert.AreEqual(0, enc.ActiveCount);
        }
    }
}
