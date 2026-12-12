using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Shows the on-screen controls on touch devices only (or always/never for testing). On a touch device they also step
    /// aside while a full-screen UI is open: every in-game menu of the UI pauses the game (inventory, vendor, pause,
    /// dialogue, faction choice, death, victory, settings: <see cref="Time.timeScale"/> 0) and the main menu / race
    /// selection camp registers <see cref="MenuStage.Current"/>. Then the controls fade out (CanvasGroup, ~150 ms),
    /// stop taking touches and let go of the stick and any held button, so they never fight a menu for a finger.
    /// On PC the controls object stays inactive: no virtual gamepad exists at all.
    /// </summary>
    public sealed class MobileControlsVisibility : MonoBehaviour
    {
        public enum Mode
        {
            Auto = 0,
            AlwaysShow = 1,
            AlwaysHide = 2,
        }

        [SerializeField] private GameObject controlsRoot;
        [SerializeField] private Mode mode = Mode.Auto;
        [SerializeField, Tooltip("Fade of the controls when a menu opens or closes (seconds).")]
        private float fadeTime = 0.15f;

        private CanvasGroup _group;
        private MobileControlsHub _hub;
        private bool _blocked;

        /// <summary>True while a menu hides the controls (they do not take touches).</summary>
        public bool IsBlockedByMenu => _blocked;

        public static bool ShouldShow(Mode mode, bool isMobilePlatform, bool hasTouchscreen)
        {
            switch (mode)
            {
                case Mode.AlwaysShow: return true;
                case Mode.AlwaysHide: return false;
                default: return isMobilePlatform || hasTouchscreen;
            }
        }

        /// <summary>A full-screen UI is up: the game is paused by a menu, or the main menu camp is shown.</summary>
        public static bool IsMenuOpen(float timeScale, bool menuStageShown) => timeScale <= 0f || menuStageShown;

        public void SetMode(Mode newMode)
        {
            mode = newMode;
            Apply();
        }

        private void OnEnable()
        {
            InputSystem.onDeviceChange += OnDeviceChange;
            Apply();
            UpdateBlocking(true);
        }

        private void OnDisable() => InputSystem.onDeviceChange -= OnDeviceChange;

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device is Touchscreen) Apply();
        }

        private void Apply()
        {
            if (controlsRoot == null) return;
            controlsRoot.SetActive(ShouldShow(mode, Application.isMobilePlatform, Touchscreen.current != null));
        }

        private void Update() => UpdateBlocking(false);

        private void UpdateBlocking(bool snap)
        {
            if (controlsRoot == null || !controlsRoot.activeInHierarchy) return;
            if (_group == null && !controlsRoot.TryGetComponent(out _group)) return;
            var blocked = IsMenuOpen(Time.timeScale, MenuStage.Current != null);
            if (blocked != _blocked)
            {
                _blocked = blocked;
                _group.blocksRaycasts = !blocked;
                _group.interactable = !blocked;
                if (blocked)
                {
                    if (_hub == null) _hub = GetComponent<MobileControlsHub>();
                    if (_hub != null) _hub.ReleaseAll();
                }
            }

            var want = blocked ? 0f : 1f;
            if (snap)
            {
                _group.alpha = want;
                return;
            }

            if (Mathf.Approximately(_group.alpha, want)) return;
            var step = ThirdPersonCamera.FrameDeltaTime / Mathf.Max(0.01f, fadeTime);
            _group.alpha = Mathf.MoveTowards(_group.alpha, want, step);
        }
    }
}
