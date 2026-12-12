using UnityEngine;
using UnityEngine.EventSystems;

namespace Voxelheim.Player
{
    /// <summary>
    /// Right-half drag area of the mobile controls. Only a finger that starts inside this area turns the
    /// camera (other touches - stick, buttons, HUD - never do). Needs a raycast-target Graphic (an Image
    /// with alpha 0) on the same object. <see cref="ThirdPersonCamera"/> consumes the accumulated delta.
    /// </summary>
    public sealed class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IMobileControl
    {
        private const int None = int.MinValue;

        private int _pointerId = None;
        private Vector2 _accumulated;

        public bool IsDragging => _pointerId != None;

        /// <summary>Pointer (finger) id that turns the camera, or <see cref="int.MinValue"/>.</summary>
        public int PointerId => _pointerId;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != None) return; // one finger at a time
            _pointerId = eventData.pointerId;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId) _accumulated += eventData.delta;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId) _pointerId = None;
        }

        /// <summary>Screen pixels dragged since the last call.</summary>
        public Vector2 ConsumeDelta()
        {
            var delta = _accumulated;
            _accumulated = Vector2.zero;
            return delta;
        }

        /// <summary>Forgets the dragging finger (the controls were hidden under a menu).</summary>
        public void Release()
        {
            _pointerId = None;
            _accumulated = Vector2.zero;
        }

        private void OnDisable() => Release();
    }
}
