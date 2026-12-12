using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>
    /// Base class for immutable design data (races, items, enemies, quests, floors...).
    /// Definitions are read-only at runtime: mutable state lives in the owning system and in saves,
    /// never written back to the asset.
    /// </summary>
    public abstract class GameDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("Stable ID, e.g. race.human. Do not change after content ships: saves store it.")]
        private string id;

        public string Id => id;

        /// <summary>The StableId category this definition must use, e.g. StableId.Race.</summary>
        public abstract string IdCategory { get; }

        public bool HasValidId => StableId.IsValid(id, IdCategory);

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            // Empty IDs are normal right after creating an asset; warn only about wrong ones.
            if (!string.IsNullOrEmpty(id) && !HasValidId)
            {
                Debug.LogWarning($"{GetType().Name} '{name}': id '{id}' must look like '{IdCategory}.your_name'.", this);
            }
        }
#endif
    }
}
