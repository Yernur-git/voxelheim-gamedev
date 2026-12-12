using System;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>The chosen faction. Implemented by World &amp; Quests; read by progression (stat modifiers) and UI.</summary>
    public interface IFactionState
    {
        /// <summary>Null until the player has chosen a faction.</summary>
        string FactionId { get; }

        event Action<string> FactionChanged;
    }

    /// <summary>The objective shown on the HUD.</summary>
    public readonly struct ObjectiveInfo
    {
        public readonly string QuestId;

        /// <summary>Localization key of the objective text.</summary>
        public readonly string TextKey;

        public readonly int Current;
        public readonly int Required;

        public ObjectiveInfo(string questId, string textKey, int current, int required)
        {
            QuestId = questId;
            TextKey = textKey;
            Current = current;
            Required = required;
        }

        public bool HasObjective => !string.IsNullOrEmpty(QuestId);
    }

    /// <summary>
    /// Quests, dungeon floors, checkpoints and the win state. Implemented by World &amp; Quests.
    /// World grants quest rewards itself through <see cref="IProgression.TryGrantXp"/> and <see cref="IInventory"/>;
    /// listeners of these events only display them.
    /// </summary>
    public interface IWorldProgress : IFactionState
    {
        ObjectiveInfo CurrentObjective { get; }
        event Action<ObjectiveInfo> ObjectiveChanged;

        /// <summary>Raised with the quest ID, once per quest.</summary>
        event Action<string> QuestCompleted;

        /// <summary>Floor ID of the current dungeon floor, null in the overworld.</summary>
        string CurrentFloorId { get; }

        /// <summary>Raised with the floor ID when its required enemies are defeated.</summary>
        event Action<string> FloorCleared;

        bool IsGameCompleted { get; }
        event Action GameCompleted;

        /// <summary>Resources the player just gathered (already added to the inventory), for HUD feedback.</summary>
        event Action<ItemStack> ResourceCollected;

        /// <summary>Safe village/checkpoint pose used by the death/retry coordinator.</summary>
        bool TryGetRespawnPoint(out Vector3 position, out Quaternion rotation);
    }
}
