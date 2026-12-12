using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Voxelheim.Core
{
    /// <summary>
    /// Inspector field that holds a reference to "something implementing T" (Unity cannot serialize
    /// interface fields directly). Drag a component, a GameObject that has one, or a ScriptableObject.
    /// This is how systems are wired in scenes: no service locator, no DI container.
    /// </summary>
    /// <example>
    /// [SerializeField] private InterfaceRef&lt;IInventory&gt; inventory;
    /// void Awake() { _inventory = inventory.Value; }
    /// </example>
    [Serializable]
    public struct InterfaceRef<T> where T : class
    {
        [SerializeField] private Object target;

        public InterfaceRef(Object target)
        {
            this.target = target;
        }

        /// <summary>The referenced implementation, or null when unassigned, destroyed or of the wrong type.</summary>
        public T Value
        {
            get
            {
                if (target == null) return null; // Unity null check also covers destroyed objects.
                if (target is T direct) return direct;
                if (target is GameObject go) return go.GetComponent<T>();
                return null;
            }
        }

        public bool IsAssigned => target != null;
        public bool IsValid => Value != null;
    }
}
