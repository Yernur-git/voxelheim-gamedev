using UnityEngine;
using UnityEngine.EventSystems;

namespace Voxelheim.UI
{
    /// <summary>Drop target of an inventory drag: a combat slot (0 / 1) or the weapon slot.</summary>
    public sealed class InventoryDropTarget : MonoBehaviour, IDropHandler
    {
        public enum Kind
        {
            CombatSlot = 0,
            WeaponSlot = 1,
        }

        [SerializeField] private Kind kind;
        [SerializeField] private int slot;

        public Kind TargetKind => kind;
        public int Slot => slot;

        public void OnDrop(PointerEventData eventData)
        {
            var screen = GetComponentInParent<InventoryScreen>(true);
            if (screen != null) screen.Drop(kind, slot);
        }
    }
}
