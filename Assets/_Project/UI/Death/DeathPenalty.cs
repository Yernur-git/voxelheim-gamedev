using System;
using System.Collections.Generic;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// GDD rule: "On death lose 30% of gathered resource quantities (round down), not equipment, XP or quest progress."
    /// Only items of category Resource count (wood, stone, ore); weapons, the equipped weapon and potions never do.
    /// </summary>
    public static class DeathPenalty
    {
        /// <summary>Lost share in tenths (3/10 = 30 %), integer maths so 10 wood is exactly 3, never 2.99.</summary>
        public const int LossTenths = 3;

        /// <summary>floor(quantity × 30 %) for one resource.</summary>
        public static int LossFor(int quantity) => quantity <= 0 ? 0 : (int)((long)quantity * LossTenths / 10);

        /// <summary>
        /// The losses for the current bag: one entry per resource item ID (its stacks are added up first, so the result
        /// does not depend on how the inventory splits stacks into slots), in first-seen order, without zero entries.
        /// </summary>
        public static List<ItemStack> Compute(IReadOnlyList<ItemStack> items, Predicate<string> isResource)
        {
            var totals = new List<ItemStack>();
            if (items == null || isResource == null) return totals;

            var order = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var stack in items)
            {
                if (string.IsNullOrEmpty(stack.ItemId) || stack.Quantity <= 0 || !isResource(stack.ItemId)) continue;
                if (!counts.ContainsKey(stack.ItemId))
                {
                    order.Add(stack.ItemId);
                    counts[stack.ItemId] = 0;
                }

                counts[stack.ItemId] += stack.Quantity;
            }

            foreach (var id in order)
            {
                var loss = LossFor(counts[id]);
                if (loss > 0) totals.Add(new ItemStack(id, loss));
            }

            return totals;
        }
    }
}
