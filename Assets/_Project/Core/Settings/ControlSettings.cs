using System;

namespace Voxelheim.Core
{
    /// <summary>
    /// Player control settings in effect right now. Written by the settings service (UI &amp; Services) when settings
    /// load or change; read by the camera and the mobile controls (Player &amp; Combat).
    /// </summary>
    public static class ControlSettings
    {
        public const float DefaultCameraSensitivity = 1f;
        public const float MinCameraSensitivity = 0.3f;
        public const float MaxCameraSensitivity = 2.5f;

        public const float DefaultButtonScale = 1f;
        public const float MinButtonScale = 0.75f;
        public const float MaxButtonScale = 1.4f;

        /// <summary>Multiplier of the camera look speed (mouse and touch).</summary>
        public static float CameraSensitivity { get; private set; } = DefaultCameraSensitivity;

        /// <summary>Scale of the on-screen mobile buttons and joystick.</summary>
        public static float ButtonScale { get; private set; } = DefaultButtonScale;

        public static event Action Changed;

        public static void Apply(float cameraSensitivity, float buttonScale)
        {
            var s = Clamp(cameraSensitivity, MinCameraSensitivity, MaxCameraSensitivity, DefaultCameraSensitivity);
            var b = Clamp(buttonScale, MinButtonScale, MaxButtonScale, DefaultButtonScale);
            if (s == CameraSensitivity && b == ButtonScale) return;
            CameraSensitivity = s;
            ButtonScale = b;
            Changed?.Invoke();
        }

        public static void ResetToDefaults() => Apply(DefaultCameraSensitivity, DefaultButtonScale);

        private static float Clamp(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return fallback;
            return value < min ? min : value > max ? max : value;
        }
    }
}
