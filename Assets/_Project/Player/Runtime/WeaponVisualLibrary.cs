using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Player
{
    /// <summary>Item ID -> weapon model shown in the hero's right hand. Read-only at runtime.</summary>
    [CreateAssetMenu(menuName = "Voxelheim/Player/Weapon Visual Library", fileName = "WeaponVisualLibrary")]
    public sealed class WeaponVisualLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string itemId;
            public GameObject prefab;
            [Tooltip("Pose relative to the hand socket (grip at the origin, weapon along +Y).")]
            public Vector3 localPosition;
            public Vector3 localEulerAngles;
            [Tooltip("Base weapon whose attack clips, trail and hit timing this model shares (e.g. item.sword for item.knight_sword). Empty = the item itself.")]
            public string family;
            [Tooltip("Uniform scale of the model on the socket. 0 = 1 (entries built before this field existed).")]
            public float scale;
            [Tooltip("Optional material that replaces the model's materials (tinted variants of a shared model).")]
            public Material material;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();

        public IReadOnlyList<Entry> Entries => entries;

        public bool TryGet(string itemId, out Entry entry)
        {
            if (!string.IsNullOrEmpty(itemId))
            {
                foreach (var e in entries)
                {
                    if (e.itemId == itemId && e.prefab != null)
                    {
                        entry = e;
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Base weapon id of <paramref name="itemId"/> (its <see cref="Entry.family"/>), or the id itself.</summary>
        public string FamilyOf(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return itemId;
            foreach (var e in entries)
            {
                if (e.itemId == itemId) return string.IsNullOrEmpty(e.family) ? itemId : e.family;
            }

            return itemId;
        }

        /// <summary>Spawns the weapon model under the socket with the entry's pose (runtime and editor previews).</summary>
        public static GameObject Spawn(in Entry entry, Transform socket)
        {
            var go = Instantiate(entry.prefab, socket, false);
            go.name = entry.itemId;
            go.transform.localPosition = entry.localPosition;
            go.transform.localRotation = Quaternion.Euler(entry.localEulerAngles);
            if (entry.scale > 0f && !Mathf.Approximately(entry.scale, 1f)) go.transform.localScale *= entry.scale;
            if (entry.material != null)
            {
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = r.sharedMaterials;
                    for (var i = 0; i < materials.Length; i++) materials[i] = entry.material;
                    r.sharedMaterials = materials;
                }
            }

            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroySafe(c);
            return go;
        }

        private static void DestroySafe(UnityEngine.Object o)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
