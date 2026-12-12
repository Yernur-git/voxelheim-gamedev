using System;

namespace Voxelheim.Core
{
    /// <summary>
    /// Graphics settings in effect right now. Written by the settings service (UI &amp; Services) when settings load or
    /// change; read by effect code (particles, hit sparks, screen shake...) to scale how much it spawns.
    /// Named GraphicsQuality (file GraphicsSettings.cs): a class named GraphicsSettings would clash with
    /// UnityEngine.Rendering.GraphicsSettings in every file that uses both namespaces.
    /// </summary>
    public static class GraphicsQuality
    {
        /// <summary>Fewest particles, no optional effects.</summary>
        public const int EffectsLow = 0;
        public const int EffectsMedium = 1;
        /// <summary>Every effect.</summary>
        public const int EffectsHigh = 2;

        public const int DefaultEffectsQuality = EffectsHigh;

        /// <summary>0 (low) .. 2 (high).</summary>
        public static int EffectsQuality { get; private set; } = DefaultEffectsQuality;

        /// <summary>Particle-count multiplier for the current quality: 0.35 / 0.7 / 1.</summary>
        public static float EffectsScale => EffectsQuality <= EffectsLow ? 0.35f : EffectsQuality == EffectsMedium ? 0.7f : 1f;

        /// <summary>
        /// Grass / flower detail meshes: 0 = none, 1 = full. From the graphics tier (Low 0, Medium 1, High 1); the world's
        /// detail chunks follow it.
        /// </summary>
        public static float DetailDensity { get; private set; } = 1f;

        /// <summary>Raised once after <see cref="EffectsQuality"/> or <see cref="DetailDensity"/> changed.</summary>
        public static event Action Changed;

        public static void SetEffectsQuality(int quality) => Apply(quality, DetailDensity);

        public static void SetDetailDensity(float density) => Apply(EffectsQuality, density);

        /// <summary>Sets both values; <see cref="Changed"/> is raised once when anything changed.</summary>
        public static void Apply(int effectsQuality, float detailDensity)
        {
            var q = effectsQuality < EffectsLow ? EffectsLow : effectsQuality > EffectsHigh ? EffectsHigh : effectsQuality;
            var d = float.IsNaN(detailDensity) ? 1f : detailDensity < 0f ? 0f : detailDensity > 1f ? 1f : detailDensity;
            if (q == EffectsQuality && d == DetailDensity) return;
            EffectsQuality = q;
            DetailDensity = d;
            Changed?.Invoke();
        }

        /// <summary>Detail density of a graphics tier (0 low, 1 medium, 2 high).</summary>
        public static float DetailDensityForTier(int tier) => tier <= 0 ? 0f : 1f;

        public static void ResetToDefaults() => Apply(DefaultEffectsQuality, 1f);
    }
}
