using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>Test stand-in for World &amp; Quests' <see cref="IWorldProgress"/>: one objective for the HUD.</summary>
    public sealed class StubWorldProgress : MonoBehaviour, IWorldProgress
    {
        [SerializeField] private string questId = "quest.main_village_threat";
        [SerializeField] private string objectiveKey = "ui.debug.sample_objective";
        [SerializeField, Min(0)] private int current = 2;
        [SerializeField, Min(0)] private int required = 5;
        [SerializeField] private string factionId;
        [SerializeField] private bool gameCompleted;

        public string FactionId => string.IsNullOrEmpty(factionId) ? null : factionId;
        public ObjectiveInfo CurrentObjective => new ObjectiveInfo(questId, objectiveKey, current, required);
        public string CurrentFloorId => null;
        public bool IsGameCompleted => gameCompleted;

        public event Action<string> FactionChanged;
        public event Action<ObjectiveInfo> ObjectiveChanged;
        public event Action<string> QuestCompleted;
        public event Action<string> FloorCleared;
        public event Action GameCompleted;
        public event Action<ItemStack> ResourceCollected;

        public bool TryGetRespawnPoint(out Vector3 position, out Quaternion rotation)
        {
            position = transform.position;
            rotation = transform.rotation;
            return true;
        }

        [ContextMenu("Advance objective")]
        public void AdvanceObjective()
        {
            if (current >= required) return;
            current++;
            ObjectiveChanged?.Invoke(CurrentObjective);
            if (current < required) return;
            QuestCompleted?.Invoke(questId);
        }

        public void SetFaction(string id)
        {
            factionId = id;
            FactionChanged?.Invoke(FactionId);
        }

        /// <summary>The final boss fell (live): sets the win state and raises <see cref="GameCompleted"/> once.</summary>
        public void CompleteGame()
        {
            if (gameCompleted) return;
            gameCompleted = true;
            GameCompleted?.Invoke();
        }

        /// <summary>A loaded completed save: the win state without the live event.</summary>
        public void SetCompletedWithoutEvent(bool completed) => gameCompleted = completed;

        /// <summary>Raises the remaining events once, so listeners can be tested.</summary>
        public void DebugRaiseWorldEvents()
        {
            FloorCleared?.Invoke("floor.ruins_1");
            ResourceCollected?.Invoke(new ItemStack("item.wood", 3));
            GameCompleted?.Invoke();
        }
    }
}
