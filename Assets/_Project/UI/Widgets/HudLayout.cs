using System;
using UnityEngine;

namespace Voxelheim.UI
{
    /// <summary>
    /// Moves HUD elements between the PC layout and the landscape touch layout (bigger menu icons and gold; the
    /// bottom-centre hotbar is the same on both, its combat slots are display-only on touch).
    /// Re-applies when <see cref="UILayoutMode.IsTouch"/> changes.
    /// </summary>
    public sealed class HudLayout : MonoBehaviour
    {
        [Serializable]
        public struct Placement
        {
            public RectTransform target;
            public Vector2 pcAnchor;
            public Vector2 pcPosition;
            public float pcScale;
            public Vector2 touchAnchor;
            public Vector2 touchPosition;
            public float touchScale;
        }

        [SerializeField] private Placement[] placements = new Placement[0];

        private bool? _applied;

        public bool IsTouchLayout => _applied == true;

        private void OnEnable() => Apply(UILayoutMode.IsTouch);

        private void Update()
        {
            var touch = UILayoutMode.IsTouch;
            if (_applied != touch) Apply(touch);
        }

        public void Apply(bool touch)
        {
            _applied = touch;
            foreach (var p in placements)
            {
                if (p.target == null) continue;
                var anchor = touch ? p.touchAnchor : p.pcAnchor;
                p.target.anchorMin = anchor;
                p.target.anchorMax = anchor;
                p.target.anchoredPosition = touch ? p.touchPosition : p.pcPosition;
                var scale = touch ? p.touchScale : p.pcScale;
                p.target.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }
}
