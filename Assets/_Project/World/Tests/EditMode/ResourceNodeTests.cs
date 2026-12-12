using NUnit.Framework;
using Voxelheim.Core;

namespace Voxelheim.World.Tests
{
    public class ResourceNodeTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void Full_inventory_keeps_the_node_and_loses_nothing()
        {
            var node = new ResourceNodeLogic(WorldIds.Wood, 1, 2, 30f);
            _c.Inventory.SimulateFull = true;
            Assert.AreEqual(GatherResult.InventoryFull, node.TryGather(_c.Inventory, 0f));
            Assert.AreEqual(GatherResult.InventoryFull, node.TryGather(_c.Inventory, 1f));
            Assert.AreEqual(2, node.Charges, "a refused add does not use a charge");
            Assert.IsTrue(node.IsAvailable);
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.Wood));
            Assert.AreEqual(InventoryResult.InventoryFull, node.LastInventoryResult);

            _c.Inventory.SimulateFull = false;
            Assert.AreEqual(GatherResult.Gathered, node.TryGather(_c.Inventory, 2f));
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.Wood));
            Assert.AreEqual(1, node.Charges);
        }

        [Test]
        public void Real_slot_limit_also_refuses_without_side_effects()
        {
            _c.Inventory.SlotCapacity = 1;
            Assert.AreEqual(InventoryResult.Success, _c.Inventory.TryAdd(WorldIds.Stone, 5));
            var node = new ResourceNodeLogic(WorldIds.IronOre, 1, 1, 10f);
            Assert.AreEqual(GatherResult.InventoryFull, node.TryGather(_c.Inventory, 0f));
            Assert.AreEqual(1, node.Charges);
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.IronOre));
            Assert.AreEqual(5, _c.Inventory.GetCount(WorldIds.Stone));
        }

        [Test]
        public void Node_depletes_and_regrows_after_the_cooldown()
        {
            var node = new ResourceNodeLogic(WorldIds.Stone, 2, 2, 30f);
            Assert.AreEqual(GatherResult.Gathered, node.TryGather(_c.Inventory, 0f));
            Assert.AreEqual(GatherResult.Gathered, node.TryGather(_c.Inventory, 1f));
            Assert.AreEqual(4, _c.Inventory.GetCount(WorldIds.Stone));
            Assert.IsFalse(node.IsAvailable);
            Assert.AreEqual(GatherResult.Depleted, node.TryGather(_c.Inventory, 10f));
            Assert.IsFalse(node.Tick(30f));
            Assert.IsTrue(node.Tick(31f));
            Assert.AreEqual(2, node.Charges);
            Assert.AreEqual(GatherResult.Gathered, node.TryGather(_c.Inventory, 32f));
        }

        [Test]
        public void Unknown_item_or_missing_inventory_fails_without_using_a_charge()
        {
            var node = new ResourceNodeLogic("item.moon_rock", 1, 1, 10f);
            Assert.AreEqual(GatherResult.Failed, node.TryGather(_c.Inventory, 0f));
            Assert.AreEqual(InventoryResult.InvalidItem, node.LastInventoryResult);
            Assert.AreEqual(GatherResult.Failed, node.TryGather(null, 0f));
            Assert.AreEqual(1, node.Charges);
        }
    }
}
