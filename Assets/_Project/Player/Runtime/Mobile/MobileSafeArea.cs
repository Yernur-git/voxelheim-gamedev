using UnityEngine;

namespace Voxelheim.Player
{
    /// <summary>
    /// Keeps the mobile controls inside <see cref="Screen.safeArea"/> (notches, rounded corners, gesture bars) on any
    /// aspect ratio: the RectTransform's anchors follow the safe area as a share of the screen, so the controls anchored
    /// to its corners never sit under a notch. Re-applied whenever the safe area or the screen size changes.
    /// <see cref="Simulated"/> stands in for the device value in tests and screenshots.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class MobileSafeArea : MonoBehaviour
    {
        /// <summary>Normalized safe area (0..1 of the screen) used instead of the device value; null = the device.</summary>
        public static Rect? Simulated;

        private Rect _applied = new Rect(-1f, -1f, -1f, -1f);

        /// <summary>Safe area as a share of the screen (0..1), clamped.</summary>
        public static Rect Normalized(Rect safeArea, Vector2 screen)
        {
            if (screen.x <= 0f || screen.y <= 0f) return new Rect(0f, 0f, 1f, 1f);
            var min = new Vector2(Mathf.Clamp01(safeArea.xMin / screen.x), Mathf.Clamp01(safeArea.yMin / screen.y));
            var max = new Vector2(Mathf.Clamp01(safeArea.xMax / screen.x), Mathf.Clamp01(safeArea.yMax / screen.y));
            if (max.x <= min.x || max.y <= min.y) return new Rect(0f, 0f, 1f, 1f);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public static Rect Current => Simulated ?? Normalized(Screen.safeArea, new Vector2(Screen.width, Screen.height));

        private void OnEnable() => Apply();

        private void Update() => Apply();

        public void Apply()
        {
            var area = Current;
            if (area == _applied) return;
            _applied = area;
            var rt = (RectTransform)transform;
            rt.anchorMin = area.min;
            rt.anchorMax = area.max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
