using System;
using System.Collections.Generic;

namespace Voxelheim.Core
{
    /// <summary>A faction the player can join, for the choice dialogue.</summary>
    public readonly struct FactionInfo
    {
        public readonly string FactionId;

        /// <summary>Localization key of the display name ("&lt;factionId&gt;.name").</summary>
        public readonly string NameKey;

        /// <summary>Localization key of the description ("&lt;factionId&gt;.desc").</summary>
        public readonly string DescriptionKey;

        public FactionInfo(string factionId, string nameKey, string descriptionKey)
        {
            FactionId = factionId;
            NameKey = nameKey;
            DescriptionKey = descriptionKey;
        }

        /// <summary>Builds the info with the standard keys from <see cref="LocalizationKeys"/>.</summary>
        public static FactionInfo FromId(string factionId)
        {
            return new FactionInfo(factionId, LocalizationKeys.NameOf(factionId), LocalizationKeys.DescriptionOf(factionId));
        }
    }

    /// <summary>
    /// The one-time faction choice. Implemented by World &amp; Quests (which owns the rule of when the choice is
    /// offered); UI &amp; Services shows the dialogue and sends the answer back. Replaces temporary key bindings.
    /// </summary>
    public interface IFactionChoice : IFactionState
    {
        /// <summary>True while the quest waits for the player to pick a faction.</summary>
        bool IsAwaitingFactionChoice { get; }

        IReadOnlyList<FactionInfo> Factions { get; }

        /// <summary>Raised when the choice becomes available (e.g. after talking to the elder): open the dialogue.</summary>
        event Action FactionChoiceRequested;

        /// <summary>
        /// Picks a faction. False and nothing changes when no choice is pending, the ID is unknown or a faction
        /// is already chosen. On success <see cref="IFactionState.FactionChanged"/> is raised once.
        /// </summary>
        bool TryChooseFaction(string factionId);
    }
}
