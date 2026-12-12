using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Dungeons;

namespace Voxelheim.World.Tests
{
    /// <summary>
    /// DungeonFloor + stub encounters (real rule: a defeated ID is never activated again) + world state:
    /// one encounter sequence per run, the gate of floor 1, FloorCleared and repeated runs.
    /// </summary>
    public class DungeonFloorTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        private DungeonFloor MakeFloor()
        {
            var floor = _c.Add<DungeonFloor>("Ruins_Floor1");
            var so = new SerializedObject(floor);
            var slots = so.FindProperty("requiredEnemies");
            slots.arraySize = 3;
            for (var i = 0; i < 3; i++) slots.GetArrayElementAtIndex(i).FindPropertyRelative("slot").stringValue = "guard_" + (i + 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            return floor;
        }

        private void DefeatAll(DungeonFloor floor)
        {
            foreach (var id in floor.RequiredEncounterIds.ToArray()) Assert.IsTrue(_c.Encounters.DebugDefeat(id), id);
        }

        [Test]
        public void Floor_requests_its_enemies_with_run_ids_and_clears_once_after_all_are_defeated()
        {
            var floor = MakeFloor();
            var state = _c.NewState();
            var cleared = new List<string>();
            floor.Cleared += id =>
            {
                cleared.Add(id);
                state.MarkFloorCleared(id);
            };
            var worldCleared = new List<string>();
            state.FloorCleared += worldCleared.Add;

            floor.Begin(_c.Encounters, null, false, state.TakeEncounterSequence);
            Assert.AreEqual(EncounterIds.FirstSequence, floor.RunSequence);
            Assert.AreEqual(EncounterIds.FirstSequence + 1, state.NextEncounterSequence, "one sequence per floor entry");
            CollectionAssert.AreEqual(new[] { "floor.ruins_1.guard_1#1", "floor.ruins_1.guard_2#1", "floor.ruins_1.guard_3#1" }, floor.RequiredEncounterIds);
            Assert.AreEqual(3, _c.Encounters.ActiveCount);
            foreach (var id in floor.RequiredEncounterIds) Assert.IsTrue(_c.Encounters.IsActive(id), id);

            var g1 = floor.EncounterIdFor("guard_1");
            Assert.IsTrue(_c.Encounters.DebugDefeat(g1));
            _c.Encounters.DebugRaiseDefeated(g1, WorldIds.SkeletonGuard);                         // duplicate
            _c.Encounters.DebugRaiseDefeated("spawn.forest_edge#1", WorldIds.GoblinRaider);       // unrelated
            _c.Encounters.DebugRaiseDefeated("floor.ruins_2.guard_2#1", WorldIds.SkeletonGuard);  // other floor
            _c.Encounters.DebugRaiseDefeated("floor.ruins_1.guard_2", WorldIds.SkeletonGuard);    // stage-1 fixed ID: no longer valid
            Assert.IsTrue(_c.Encounters.DebugDefeat(floor.EncounterIdFor("guard_2")));
            Assert.IsFalse(floor.IsGateOpen);
            Assert.AreEqual(1, floor.RemainingEnemies);
            Assert.IsEmpty(cleared);

            Assert.IsTrue(_c.Encounters.DebugDefeat(floor.EncounterIdFor("guard_3")));
            Assert.IsTrue(floor.IsGateOpen);
            _c.Encounters.DebugRaiseDefeated(floor.EncounterIdFor("guard_3"), WorldIds.SkeletonGuard);
            CollectionAssert.AreEqual(new[] { WorldIds.Floor1 }, cleared);
            CollectionAssert.AreEqual(new[] { WorldIds.Floor1 }, worldCleared);
            Assert.IsTrue(state.IsFloorCleared(WorldIds.Floor1));
            floor.End();
        }

        [Test]
        public void Second_run_activates_three_enemies_with_new_ids_and_clears_again()
        {
            var floor = MakeFloor();
            var state = _c.NewState();
            var cleared = 0;
            floor.Cleared += _ => cleared++;

            floor.Begin(_c.Encounters, null, false, state.TakeEncounterSequence);
            var run1 = floor.RequiredEncounterIds.ToArray();
            DefeatAll(floor);
            Assert.AreEqual(1, cleared);
            floor.End();

            // The defeated IDs of run 1 can never be activated again (the stage-1 fixed IDs blocked here).
            foreach (var id in run1)
                Assert.IsFalse(_c.Encounters.TryActivate(new EncounterRequest(id, WorldIds.SkeletonGuard, Vector3.zero, Quaternion.identity)), id);

            floor.Begin(_c.Encounters, null, false, state.TakeEncounterSequence);
            var run2 = floor.RequiredEncounterIds.ToArray();
            Assert.AreEqual(3, run2.Length);
            Assert.AreEqual(3, _c.Encounters.ActiveCount, "3 enemies active in the second run");
            CollectionAssert.IsEmpty(run2.Intersect(run1), "second run uses new IDs");
            foreach (var id in run2)
            {
                Assert.IsTrue(EncounterIds.TryParse(id, out var baseId, out var seq));
                StringAssert.StartsWith(WorldIds.Floor1 + ".guard_", baseId);
                Assert.AreEqual(floor.RunSequence, seq, "the slots of one run share its sequence");
            }

            Assert.IsFalse(floor.IsGateOpen);
            DefeatAll(floor);
            Assert.IsTrue(floor.IsGateOpen);
            Assert.AreEqual(2, cleared, "the second run clears again");
            floor.End();
        }

        [Test]
        public void Reentering_after_a_partial_run_spawns_three_new_enemies_and_the_floor_can_be_cleared()
        {
            var floor = MakeFloor();
            var state = _c.NewState();
            floor.Cleared += id => state.MarkFloorCleared(id);

            floor.Begin(_c.Encounters, null, state.IsFloorCleared(WorldIds.Floor1), state.TakeEncounterSequence);
            Assert.IsTrue(_c.Encounters.DebugDefeat(floor.EncounterIdFor("guard_1")));
            Assert.IsTrue(_c.Encounters.DebugDefeat(floor.EncounterIdFor("guard_2")));
            floor.End(); // the player left (or died) with guard_3 alive: it goes back to the pool
            Assert.AreEqual(0, _c.Encounters.ActiveCount);

            floor.Begin(_c.Encounters, null, state.IsFloorCleared(WorldIds.Floor1), state.TakeEncounterSequence);
            Assert.AreEqual(3, _c.Encounters.ActiveCount);
            Assert.AreEqual(3, floor.RemainingEnemies);
            DefeatAll(floor);
            Assert.IsTrue(state.IsFloorCleared(WorldIds.Floor1));
            floor.End();

            // Cleared for good: a later entry keeps the gate open and spawns nothing (and takes no sequence).
            var next = state.NextEncounterSequence;
            floor.Begin(_c.Encounters, null, state.IsFloorCleared(WorldIds.Floor1), state.TakeEncounterSequence);
            Assert.IsTrue(floor.IsGateOpen);
            Assert.AreEqual(0, _c.Encounters.ActiveCount);
            Assert.AreEqual(next, state.NextEncounterSequence);
            floor.End();
        }

        [Test]
        public void Already_cleared_floor_spawns_nothing_and_does_not_clear_again()
        {
            var floor = MakeFloor();
            var cleared = 0;
            floor.Cleared += _ => cleared++;
            floor.Begin(_c.Encounters, null, true, () => throw new AssertionException("no sequence for a cleared floor"));
            Assert.IsTrue(floor.IsGateOpen);
            Assert.AreEqual(0, _c.Encounters.ActiveCount);
            Assert.AreEqual(0, cleared);
            Assert.AreEqual(0, floor.RunSequence);
        }

        [Test]
        public void Leaving_the_floor_returns_active_enemies_without_rewards()
        {
            var floor = MakeFloor();
            var defeated = 0;
            _c.Encounters.EnemyDefeated += _ => defeated++;
            floor.Begin(_c.Encounters, null, false, _c.NewState().TakeEncounterSequence);
            _c.Encounters.DebugDefeat(floor.EncounterIdFor("guard_2"));
            floor.End();
            Assert.AreEqual(0, _c.Encounters.ActiveCount);
            Assert.AreEqual(1, defeated);
        }

        [Test]
        public void Encounter_ids_follow_the_core_convention()
        {
            Assert.AreEqual("spawn.forest_edge#3", EncounterIds.Create(WorldIds.SpawnForestEdge, 3));
            var floor = MakeFloor();
            Assert.IsNull(floor.EncounterIdFor("guard_2"), "no run yet");
            floor.Begin(_c.Encounters, null, false, () => 18);
            Assert.AreEqual("floor.ruins_1.guard_2#18", floor.EncounterIdFor("guard_2"));
            floor.End();
        }
    }
}
