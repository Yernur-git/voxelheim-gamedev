using UnityEngine;
using UnityEngine.EventSystems;

namespace Voxelheim.UI
{
    /// <summary>
    /// A draggable inventory cell (PC): a weapon or spell dragged onto a combat slot is assigned to it, a weapon dragged
    /// onto the weapon slot is equipped. Cell -1 is the equipped weapon. On touch screens dragging is off and the
    /// screen uses tap-to-assign instead (<see cref="UILayoutMode"/>).
    /// </summary>
    public sealed class InventoryDragSource : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] private int cell;

        private InventoryScreen _screen;
        private bool _dragging;

        public int Cell => cell;

        private InventoryScreen Screen => _screen != null ? _screen : _screen = GetComponentInParent<InventoryScreen>(true);

        public void OnBeginDrag(PointerEventData eventData)
        {
            _dragging = Screen != null && Screen.BeginDrag(cell, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_dragging) Screen.MoveDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_dragging) return;
            _dragging = false;
            Screen.EndDrag();
        }
    }
}
