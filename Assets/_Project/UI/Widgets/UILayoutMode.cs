using UnityEngine;
using UnityEngine.InputSystem;

namespace Voxelheim.UI
{
    /// <summary>
    /// PC or touch layout of the HUD and inventory. Touch = a mobile platform or any touchscreen (the same rule as the
    /// on-screen controls). <see cref="ForceTouch"/> overrides it for tests, screenshots and video.
    /// </summary>
    public static class UILayoutMode
    {
        public static bool? ForceTouch { get; set; }

        public static bool IsTouch => ForceTouch ?? (Application.isMobilePlatform || Touchscreen.current != null);
    }
}
