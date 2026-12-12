using NUnit.Framework;
using UnityEngine;
using Voxelheim.Enemies.AI;

namespace Voxelheim.Enemies.Tests
{
    public class EngagementRingTests
    {
        [Test]
        public void Enemies_from_the_same_side_get_different_slots_at_the_ring_radius()
        {
            var ring = new EngagementRing();
            var target = new Vector3(5f, 0f, 5f);
            var from = target + new Vector3(0f, 0f, 6f);
            var a = ring.Destination("a", from, target, 1f, 2.6f);
            var b = ring.Destination("b", from + Vector3.right * 0.2f, target, 1f, 2.6f);
            var c = ring.Destination("c", from - Vector3.right * 0.2f, target, 1f, 2.6f);

            Assert.AreEqual(1f, Vector3.Distance(a, target), 1e-4f);
            Assert.AreEqual(0f, Vector3.Distance(Vector3.forward, (a - target).normalized), 1e-4f, "first enemy takes the slot facing it");
            Assert.Greater(Vector3.Distance(a, b), 0.7f, "neighbours do not overlap");
            Assert.Greater(Vector3.Distance(a, c), 0.7f);
            Assert.Greater(Vector3.Distance(b, c), 0.7f);
            Assert.AreEqual(3, ring.InnerTaken);
        }

        [Test]
        public void Slot_is_kept_while_engaging_and_freed_on_release()
        {
            var ring = new EngagementRing();
            var first = ring.Destination("a", new Vector3(0f, 0f, 5f), Vector3.zero, 1f, 2.6f);
            var again = ring.Destination("a", new Vector3(3f, 0f, -1f), Vector3.zero, 1f, 2.6f);
            Assert.AreEqual(0f, Vector3.Distance(first, again), 1e-5f, "an engaged enemy keeps its slot");

            ring.Release("a");
            Assert.AreEqual(0, ring.InnerTaken);
            var other = ring.Destination("b", new Vector3(0f, 0f, 5f), Vector3.zero, 1f, 2.6f);
            Assert.AreEqual(0f, Vector3.Distance(first, other), 1e-5f, "the freed slot is reused");
        }

        [Test]
        public void Extra_enemies_wait_on_the_outer_ring_and_move_in_when_a_slot_frees()
        {
            var ring = new EngagementRing();
            var owners = new object[EngagementRing.SlotCount];
            for (var i = 0; i < owners.Length; i++)
            {
                owners[i] = new object();
                ring.Destination(owners[i], new Vector3(0f, 0f, 5f), Vector3.zero, 1f, 2.6f);
            }

            var waiting = ring.Destination("late", new Vector3(0f, 0f, 5f), Vector3.zero, 1f, 2.6f);
            Assert.AreEqual(2.6f, waiting.magnitude, 1e-4f, "outer ring");

            ring.Release(owners[3]);
            var moved = ring.Destination("late", new Vector3(0f, 0f, 5f), Vector3.zero, 1f, 2.6f);
            Assert.AreEqual(1f, moved.magnitude, 1e-4f, "takes the freed inner slot");
            Assert.AreEqual(EngagementRing.SlotCount, ring.InnerTaken);
        }
    }
}
