using NUnit.Framework;
using Voxelheim.Core;

namespace Voxelheim.Dungeons.Tests
{
    public class FloorGateTests
    {
        private const string Floor = "floor.ruins_1";
        private const int Run = 7;

        // The required IDs of one run: "floor.ruins_1.guard_1#7"...
        private static readonly string[] Required =
        {
            EncounterIds.ForFloorSlot(Floor, "guard_1", Run),
            EncounterIds.ForFloorSlot(Floor, "guard_2", Run),
            EncounterIds.ForFloorSlot(Floor, "guard_3", Run),
        };

        [Test]
        public void Opens_only_after_all_required_encounters()
        {
            var gate = new FloorGate("floor.ruins_1", Required);
            var opened = 0;
            gate.Opened += () => opened++;
            Assert.IsFalse(gate.IsOpen);
            Assert.IsTrue(gate.NotifyDefeated(Required[0]));
            Assert.IsTrue(gate.NotifyDefeated(Required[2]));
            Assert.IsFalse(gate.IsOpen);
            Assert.AreEqual(1, gate.Remaining);
            Assert.IsTrue(gate.NotifyDefeated(Required[1]));
            Assert.IsTrue(gate.IsOpen);
            Assert.AreEqual(1, opened);
        }

        [Test]
        public void Duplicate_and_unknown_ids_are_ignored()
        {
            var gate = new FloorGate("floor.ruins_1", Required);
            Assert.IsTrue(gate.NotifyDefeated(Required[0]));
            Assert.IsFalse(gate.NotifyDefeated(Required[0]));
            Assert.IsFalse(gate.NotifyDefeated(Required[0]));
            Assert.IsFalse(gate.NotifyDefeated("spawn.forest_edge#1"));
            Assert.IsFalse(gate.NotifyDefeated("floor.ruins_2.guard_1#7"));
            Assert.IsFalse(gate.NotifyDefeated(null));
            Assert.IsFalse(gate.IsOpen);
            Assert.AreEqual(1, gate.DefeatedCount);
            Assert.AreEqual(2, gate.Remaining);
        }

        [Test]
        public void Opened_is_raised_once_even_with_more_events()
        {
            var gate = new FloorGate("floor.ruins_1", Required);
            var opened = 0;
            gate.Opened += () => opened++;
            foreach (var id in Required) gate.NotifyDefeated(id);
            foreach (var id in Required) Assert.IsFalse(gate.NotifyDefeated(id));
            gate.ForceOpen();
            Assert.AreEqual(1, opened);
        }

        [Test]
        public void Force_open_for_an_already_cleared_floor()
        {
            var gate = new FloorGate("floor.ruins_1", Required);
            var opened = 0;
            gate.Opened += () => opened++;
            gate.ForceOpen();
            Assert.IsTrue(gate.IsOpen);
            Assert.AreEqual(1, opened);
            Assert.IsFalse(gate.NotifyDefeated(Required[0]));
        }

        [Test]
        public void A_gate_only_counts_its_own_run()
        {
            Assert.AreEqual("floor.ruins_1.guard_1#7", Required[0]);
            var gate = new FloorGate(Floor, Required);
            Assert.IsFalse(gate.NotifyDefeated(EncounterIds.ForFloorSlot(Floor, "guard_1", Run - 1)), "previous run");
            Assert.IsFalse(gate.NotifyDefeated(EncounterIds.ForFloorSlot(Floor, "guard_1", Run + 1)), "next run");
            Assert.IsFalse(gate.NotifyDefeated("floor.ruins_1.guard_1"), "stage-1 fixed ID");
            Assert.AreEqual(0, gate.DefeatedCount);
            Assert.AreEqual(3, gate.Remaining);
        }

        [Test]
        public void Floor_without_required_enemies_is_open()
        {
            Assert.IsTrue(new FloorGate("floor.ruins_1", new string[0]).IsOpen);
            Assert.IsTrue(new FloorGate("floor.ruins_1", null).IsOpen);
        }
    }
}
