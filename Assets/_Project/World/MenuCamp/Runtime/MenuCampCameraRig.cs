using UnityEngine;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// Drives the camera that shows the camp (the game's own camera while MenuCampLoader shows the camp, so the
    /// game never has a second Camera or AudioListener; the camp's standalone camera without a loader): a slow
    /// cinematic drift on the title shot, an ease in-out move to the closer race select shot (and back), a small
    /// shift towards the focused hero, and the push into the fire glow of the start transition. Moves blend from
    /// wherever the camera is, so every request is interruptible.
    /// </summary>
    public sealed class MenuCampCameraRig : MonoBehaviour
    {
        [SerializeField, Tooltip("Camp root: shots are camp-local.")] private Transform campRoot;

        private Camera cam;
        private MenuShot shot = MenuShot.Title;
        private Vector3 focusX;
        private CameraPose from;
        private float blendStart;
        private float blendSeconds;
        private bool blending;
        private float pushStart = -1f;
        private float pushSeconds = 1.2f;
        private float time0;
        private CameraPose applied;

        public bool IsMoving => cam != null && (blending || pushStart >= 0f);
        public MenuShot Shot => shot;
        /// <summary>The camera being driven (null when none is bound).</summary>
        public Camera Camera => cam;

        /// <summary>0..1 progress of the start push (0 when not pushing).</summary>
        public float PushProgress => pushStart < 0f ? 0f : Mathf.Clamp01((Time.unscaledTime - pushStart) / pushSeconds);

        public void Configure(Transform root) => campRoot = root;

        /// <summary>Starts driving <paramref name="camera"/> (null: stop). The current shot is applied at once.</summary>
        public void Bind(Camera camera)
        {
            cam = camera;
            if (cam == null) return;
            time0 = Time.unscaledTime;
            blending = false;
            pushStart = -1f;
            from = Live();
            Apply(from);
        }

        /// <summary>Set the target shot; snap (no blend) for the first shot after activation.</summary>
        public void SetShot(MenuShot next, Vector3 focusLocalPosition, bool focused, bool snap)
        {
            var newFocus = focused ? focusLocalPosition : Vector3.zero;
            if (next == shot && newFocus == focusX && !snap) return;
            var shotChanged = next != shot;
            from = Current();
            shot = next;
            focusX = newFocus;
            pushStart = -1f;
            if (snap || cam == null)
            {
                blending = false;
                Apply(Live());
                return;
            }

            blending = true;
            blendStart = Time.unscaledTime;
            blendSeconds = shotChanged ? MenuCampLayout.ShotBlendSeconds : MenuCampLayout.FocusBlendSeconds;
        }

        public void BeginPush(float seconds)
        {
            if (pushStart >= 0f) return;
            from = Current();
            blending = false;
            pushStart = Time.unscaledTime;
            pushSeconds = Mathf.Max(0.05f, seconds);
        }

        public void ResetPush()
        {
            if (pushStart < 0f) return;
            pushStart = -1f;
            from = Current();
            blending = true;
            blendStart = Time.unscaledTime;
            blendSeconds = MenuCampLayout.FocusBlendSeconds;
        }

        private CameraPose Current() => applied;

        /// <summary>The live target pose of the current shot (the title shot drifts slowly).</summary>
        private CameraPose Live()
        {
            if (shot == MenuShot.Title)
            {
                var p = MenuCampLayout.Title;
                var t = Time.unscaledTime - time0;
                var yaw = Mathf.Sin(t * 2f * Mathf.PI / MenuCampLayout.TitleOrbitPeriod) * MenuCampLayout.TitleOrbitDegrees;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var pos = rot * p.Position + new Vector3(0f, Mathf.Sin(t * 0.21f) * 0.06f, 0f);
                var look = p.LookAt + new Vector3(Mathf.Sin(t * 0.13f) * 0.08f, Mathf.Sin(t * 0.17f) * 0.03f, 0f);
                return new CameraPose(pos, look, p.Fov);
            }

            var r = MenuCampLayout.RaceSelect;
            var lookAt = r.LookAt + new Vector3(focusX.x * MenuCampLayout.FocusFollowLook, 0f, focusX.z * 0.12f);
            var position = r.Position + new Vector3(focusX.x * MenuCampLayout.FocusFollowPosition, 0f, 0f);
            var breathe = Time.unscaledTime - time0;
            position += new Vector3(Mathf.Sin(breathe * 0.23f) * 0.025f, Mathf.Sin(breathe * 0.31f) * 0.015f, 0f);
            return new CameraPose(position, lookAt, focusX == Vector3.zero ? r.Fov : r.Fov - 3f);
        }

        private void LateUpdate()
        {
            if (cam == null) return;
            var live = Live();
            if (pushStart >= 0f)
            {
                var k = Ease(PushProgress);
                var fire = MenuCampLayout.FirePosition;
                var push = new CameraPose(Vector3.Lerp(from.Position, fire + new Vector3(0f, 0.35f, 0f), 0.62f), fire, from.Fov - 8f);
                Apply(CameraPose.Lerp(from, push, k));
                return;
            }

            if (blending)
            {
                var k = Mathf.Clamp01((Time.unscaledTime - blendStart) / Mathf.Max(blendSeconds, 0.01f));
                Apply(CameraPose.Lerp(from, live, Ease(k)));
                if (k >= 1f) blending = false;
                return;
            }

            Apply(live);
        }

        /// <summary>Ease in-out (smootherstep).</summary>
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        private void Apply(CameraPose p)
        {
            applied = p;
            var pos = campRoot != null ? campRoot.TransformPoint(p.Position) : p.Position;
            var look = campRoot != null ? campRoot.TransformPoint(p.LookAt) : p.LookAt;
            if (cam == null) return;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            cam.fieldOfView = p.Fov;
        }
    }
}
