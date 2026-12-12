using System;
using Voxelheim.Core;

namespace Voxelheim.World
{
    public enum GatherResult
    {
        Gathered = 0,
        /// <summary>The inventory refused (full): the node keeps its charge and nothing is lost.</summary>
        InventoryFull,
        /// <summary>No charges left; the node is regrowing.</summary>
        Depleted,
        /// <summary>No inventory bound, or it refused for another reason (see <see cref="ResourceNodeLogic.LastInventoryResult"/>).</summary>
        Failed,
    }

    /// <summary>
    /// Gatherable node state (plain C#, unit-tested): a few charges, each giving <see cref="Amount"/> items through
    /// <see cref="IInventory.TryAdd"/>. When empty it regrows after a cooldown. A refused add changes nothing.
    /// </summary>
    public sealed class ResourceNodeLogic
    {
        public ResourceNodeLogic(string itemId, int amount, int charges, float regrowSeconds)
        {
            if (string.IsNullOrEmpty(itemId)) throw new ArgumentException("Item id required.", nameof(itemId));
            ItemId = itemId;
            Amount = Math.Max(1, amount);
            MaxCharges = Math.Max(1, charges);
            Charges = MaxCharges;
            RegrowSeconds = Math.Max(0f, regrowSeconds);
        }

        public string ItemId { get; }
        public int Amount { get; }
        public int MaxCharges { get; }
        public int Charges { get; private set; }
        public float RegrowSeconds { get; }
        public float RegrowAt { get; private set; } = float.MaxValue;
        public bool IsAvailable => Charges > 0;
        public InventoryResult LastInventoryResult { get; private set; }

        public GatherResult TryGather(IInventory inventory, float now)
        {
            Tick(now);
            if (!IsAvailable) return GatherResult.Depleted;
            if (inventory == null) return GatherResult.Failed;

            LastInventoryResult = inventory.TryAdd(ItemId, Amount);
            switch (LastInventoryResult)
            {
                case InventoryResult.Success:
                    Charges--;
                    if (Charges == 0) RegrowAt = now + RegrowSeconds;
                    return GatherResult.Gathered;
                case InventoryResult.InventoryFull:
                    return GatherResult.InventoryFull;
                default:
                    return GatherResult.Failed;
            }
        }

        /// <summary>Restores all charges once the cooldown has passed. Returns true on the frame it regrows.</summary>
        public bool Tick(float now)
        {
            if (IsAvailable || now < RegrowAt) return false;
            Charges = MaxCharges;
            RegrowAt = float.MaxValue;
            return true;
        }
    }
}
