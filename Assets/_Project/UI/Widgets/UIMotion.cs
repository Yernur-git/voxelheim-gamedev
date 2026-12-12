using UnityEngine;

namespace Voxelheim.UI
{
    /// <summary>Animation timing of the design system: short, ease-out, unscaled time (menus pause the game).</summary>
    public static class UIMotion
    {
        public const float Fast = 0.12f;
        public const float Normal = 0.18f;
        public const float Slow = 0.22f;

        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            var u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>A small overshoot (pop) for badges and toasts.</summary>
        public static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            var u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }
    }

    /// <summary>Cached number strings: HUD texts change without allocating (0..9999).</summary>
    public static class UINumbers
    {
        private const int Size = 10000;
        private static readonly string[] Cache = new string[Size];

        public static string Get(int value)
        {
            if (value < 0 || value >= Size) return value.ToString();
            return Cache[value] ?? (Cache[value] = value.ToString());
        }
    }
}
