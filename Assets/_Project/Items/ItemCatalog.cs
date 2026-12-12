using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Items
{
    /// <summary>Lookup of item specs by ID, used by the inventory logic.</summary>
    public interface IItemLookup
    {
        bool TryGet(string itemId, out ItemSpec spec);
        IEnumerable<ItemSpec> All { get; }
    }

    /// <summary>Plain dictionary-based lookup (also used directly by tests).</summary>
    public sealed class ItemLookup : IItemLookup
    {
        private readonly Dictionary<string, ItemSpec> _byId = new Dictionary<string, ItemSpec>();
        private readonly List<ItemSpec> _ordered = new List<ItemSpec>();

        public ItemLookup(IEnumerable<ItemSpec> specs)
        {
            if (specs == null) return;
            foreach (var spec in specs)
            {
                if (spec == null) continue;
                if (_byId.ContainsKey(spec.Id))
                {
                    Debug.LogWarning($"ItemLookup: duplicate item id '{spec.Id}', keeping the first one.");
                    continue;
                }

                _byId.Add(spec.Id, spec);
                _ordered.Add(spec);
            }
        }

        public bool TryGet(string itemId, out ItemSpec spec)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                spec = null;
                return false;
            }

            return _byId.TryGetValue(itemId, out spec);
        }

        public IEnumerable<ItemSpec> All => _ordered;
    }

    /// <summary>The list of all item definitions of the game.</summary>
    [CreateAssetMenu(menuName = "Voxelheim/Items/Item Catalog", fileName = "ItemCatalog")]
    public sealed class ItemCatalog : ScriptableObject
    {
        [SerializeField] private List<ItemDefinition> items = new List<ItemDefinition>();

        public IReadOnlyList<ItemDefinition> Items => items;

        public bool TryGetDefinition(string itemId, out ItemDefinition definition)
        {
            if (!string.IsNullOrEmpty(itemId))
            {
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item != null && item.Id == itemId)
                    {
                        definition = item;
                        return true;
                    }
                }
            }

            definition = null;
            return false;
        }

        /// <summary>Builds a runtime lookup; invalid definitions are skipped with a warning.</summary>
        public ItemLookup CreateLookup()
        {
            var specs = new List<ItemSpec>(items.Count);
            foreach (var item in items)
            {
                if (item == null) continue;
                if (!item.HasValidId)
                {
                    Debug.LogWarning($"ItemCatalog '{name}': item asset '{item.name}' has an invalid id '{item.Id}' and is skipped.", this);
                    continue;
                }

                specs.Add(item.ToSpec());
            }

            return new ItemLookup(specs);
        }
    }
}
