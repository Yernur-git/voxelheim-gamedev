using System;

namespace Voxelheim.Core
{
    /// <summary>
    /// Opens the trade screen. Implemented by UI &amp; Services; called by World &amp; Quests when the player
    /// talks to a vendor NPC (the blacksmith). Prices and trade stay in <see cref="IInventory"/>.
    /// </summary>
    public interface IVendorScreen
    {
        /// <summary>True while the trade screen is shown.</summary>
        bool IsVendorOpen { get; }

        /// <summary>
        /// Shows the trade screen for <paramref name="vendorNpcId"/> (e.g. "npc.blacksmith"). Returns false and
        /// does nothing when the ID is invalid or the UI cannot open it now (another menu is open, game over).
        /// </summary>
        bool TryOpenVendor(string vendorNpcId);

        /// <summary>Raised with the vendor NPC ID when the trade screen closes (NPC dialogue can continue).</summary>
        event Action<string> VendorClosed;
    }
}
