using System;

namespace Voxelheim.Core
{
    public enum ConsumableUseResult
    {
        Used = 0,

        /// <summary>The player is dead; nothing was consumed.</summary>
        Dead,

        /// <summary>
        /// The item's effect would restore nothing (see <see cref="Consumables.WouldRestore"/>): e.g. a health
        /// potion with full HP, even when MP is not full. Nothing was consumed.
        /// </summary>
        AlreadyFull,

        /// <summary>The user has no inventory wired; nothing was consumed.</summary>
        NoInventory,

        /// <summary><see cref="IInventory.TryConsume"/> failed; see the returned <see cref="InventoryResult"/>.</summary>
        InventoryRefused,
    }

    /// <summary>Shared rule for whether a consumable is worth using.</summary>
    public static class Consumables
    {
        /// <summary>
        /// True when the effect would restore something: health with HP below max, or mana with MP below max.
        /// A living target is assumed; the user checks death separately.
        /// </summary>
        public static bool WouldRestore(in ConsumableEffect effect, in VitalsSnapshot vitals)
        {
            var heals = effect.RestoreHealth > 0f && vitals.Health < vitals.MaxHealth;
            var restoresMana = effect.RestoreMana > 0f && vitals.Mana < vitals.MaxMana;
            return heals || restoresMana;
        }
    }

    /// <summary>
    /// "Use this potion" for anyone who is not the player: the inventory screen, a quick slot, a test.
    /// Implemented by Player &amp; Combat, the only system that changes HP/MP. The implementation calls
    /// <see cref="IInventory.TryConsume"/> and applies the effect capped at the maximums, so callers never
    /// touch HP/MP and never call TryConsume themselves (that would remove the item without an effect).
    /// The implementation first reads <see cref="IInventory.TryGetConsumableEffect"/> and refuses with
    /// <see cref="ConsumableUseResult.AlreadyFull"/> when <see cref="Consumables.WouldRestore"/> is false.
    /// </summary>
    public interface IConsumableUser
    {
        /// <param name="inventoryResult">
        /// The inventory's answer when it was asked (<see cref="InventoryResult.Success"/> on use), otherwise
        /// <see cref="InventoryResult.InvalidItem"/>. Lets the UI show the exact reason.
        /// </param>
        ConsumableUseResult TryUseConsumable(string itemId, out InventoryResult inventoryResult);

        /// <summary>
        /// Raised after a successful use with the item ID and the HP/MP actually restored (after capping),
        /// for HUD feedback. Never raised for a refused use.
        /// </summary>
        event Action<string, ConsumableEffect> ConsumableUsed;
    }
}
