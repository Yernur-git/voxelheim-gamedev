using UnityEngine;

namespace Voxelheim.UI
{
    /// <summary>
    /// Plain maths of the HUD minimap (north-up, +z up): world XZ → normalised map point (0..1 inside
    /// <see cref="Voxelheim.Core.IWorldMap.Bounds"/>), clamping a point to the map edge, the aspect-fitted map size and the
    /// player arrow angle. No Unity objects, no allocations.
    /// </summary>
    public static class MinimapMath
    {
        /// <summary>World XZ → (0,0) bottom-left .. (1,1) top-right of <paramref name="bounds"/>; the centre for empty bounds.</summary>
        public static Vector2 WorldToNormalized(Rect bounds, Vector3 world)
        {
            var x = bounds.width > 1e-4f ? (world.x - bounds.xMin) / bounds.width : 0.5f;
            var y = bounds.height > 1e-4f ? (world.z - bounds.yMin) / bounds.height : 0.5f;
            return new Vector2(x, y);
        }

        /// <summary>Normalised point → local position in a centre-pivoted rect of <paramref name="size"/>.</summary>
        public static Vector2 NormalizedToLocal(Vector2 normalized, Vector2 size)
        {
            return new Vector2((normalized.x - 0.5f) * size.x, (normalized.y - 0.5f) * size.y);
        }

        public static bool IsInside(Vector2 normalized, float inset = 0f)
        {
            return normalized.x >= inset && normalized.x <= 1f - inset && normalized.y >= inset && normalized.y <= 1f - inset;
        }

        /// <summary>
        /// Keeps a point inside the map, <paramref name="inset"/> (0..0.5) from the edge, moving it towards the centre along
        /// the line from the centre (so an off-map objective points in its real direction). True when it was clamped.
        /// </summary>
        public static bool ClampToEdge(ref Vector2 normalized, float inset)
        {
            if (float.IsNaN(normalized.x) || float.IsNaN(normalized.y) || float.IsInfinity(normalized.x) || float.IsInfinity(normalized.y))
            {
                normalized = new Vector2(0.5f, 0.5f);
                return true;
            }

            var half = Mathf.Clamp(0.5f - inset, 0.001f, 0.5f);
            var dx = normalized.x - 0.5f;
            var dy = normalized.y - 0.5f;
            var reach = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) / half;

            if (reach <= 1f) return false;
            normalized = new Vector2(0.5f + dx / reach, 0.5f + dy / reach);
            return true;
        }

        /// <summary>
        /// Round minimap: keeps a point inside the circle inscribed in the map, <paramref name="inset"/> (0..0.5) from its
        /// rim, moving it towards the centre along its direction. True when it was clamped.
        /// </summary>
        public static bool ClampToCircle(ref Vector2 normalized, float inset)
        {
            if (float.IsNaN(normalized.x) || float.IsNaN(normalized.y) || float.IsInfinity(normalized.x) || float.IsInfinity(normalized.y))
            {
                normalized = new Vector2(0.5f, 0.5f);
                return true;
            }

            var radius = Mathf.Clamp(0.5f - inset, 0.001f, 0.5f);
            var d = normalized - new Vector2(0.5f, 0.5f);
            var length = d.magnitude;
            if (length <= radius) return false;
            normalized = new Vector2(0.5f, 0.5f) + d * (radius / length);
            return true;
        }

        /// <summary>True when the point lies inside the circle inscribed in the map.</summary>
        public static bool IsInsideCircle(Vector2 normalized) => (normalized - new Vector2(0.5f, 0.5f)).sqrMagnitude <= 0.25f;

        /// <summary>Largest size with the aspect of <paramref name="bounds"/> that fits into <paramref name="frame"/>.</summary>
        public static Vector2 FitSize(Rect bounds, Vector2 frame)
        {
            if (bounds.width <= 1e-4f || bounds.height <= 1e-4f) return frame;
            var scale = Mathf.Min(frame.x / bounds.width, frame.y / bounds.height);
            return new Vector2(bounds.width * scale, bounds.height * scale);
        }

        /// <summary>
        /// UI z rotation (degrees, counter-clockwise) of an up-pointing arrow for a facing direction: north (+z) = 0,
        /// east (+x) = -90.
        /// </summary>
        public static float ArrowAngle(Vector3 forward)
        {
            if (Mathf.Abs(forward.x) < 1e-5f && Mathf.Abs(forward.z) < 1e-5f) return 0f;
            return -Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }
    }
}
