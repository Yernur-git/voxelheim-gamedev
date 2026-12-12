using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.World
{
    /// <summary>
    /// Tiny world-space text (uGUI legacy Text) used for prompts, NPC names and short feedback. The font is the
    /// shared Noto Sans passed in by the caller from a serialized reference (it is not in Resources); the built-in
    /// LegacyRuntime font is only a fallback when none is assigned. Real HUD/UI screens belong to UI &amp; Services. Faces the main camera.
    /// Stays readable on screen: a label that would rise above the top edge (a "+1 Wood" over a tall tree seen from
    /// close by) slides down until it fits, and a label under the round minimap in the top-right corner fades out.
    /// </summary>
    public sealed class WorldLabel : MonoBehaviour
    {
        [SerializeField] private Text text;
        [SerializeField] private bool billboard = true;
        [SerializeField, Tooltip("Slide down below the top screen edge and fade out under the minimap corner.")]
        private bool keepOnScreen = true;

        /// <summary>Free band at the top of the screen (share of its height) that a label never enters.</summary>
        public const float TopMargin = 0.07f;
        /// <summary>Size of the top-right HUD corner (minimap, location name, inventory / pause buttons) as a share of the
        /// screen height; the HUD scales with the height, so the corner does too.</summary>
        public const float MinimapCorner = 0.34f;

        private string _persistent = string.Empty;
        private bool _visible = true;
        private float _flashUntil = -1f;
        private Vector3 _baseLocal;
        private float _alpha = 1f;

        /// <summary>Current opacity (1 = solid; lower under the minimap corner). Tests and debugging.</summary>
        public float Alpha => _alpha;

        private void Awake() => _baseLocal = transform.localPosition;

        public string CurrentText => text != null ? text.text : string.Empty;
        public bool IsShown => text != null && text.enabled;

        public string FontName => text != null && text.font != null ? text.font.name : null;

        public static Font FallbackFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static WorldLabel Create(Transform parent, Vector3 localOffset, string initial, int fontSize = 40, Color? colour = null, Font font = null)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOffset;
            go.transform.localScale = Vector3.one * 0.0075f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(800f, 200f);
            rt.pivot = new Vector2(0.5f, 0f); // text sits on top of the offset point
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)textGo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            var t = textGo.AddComponent<Text>();
            t.font = font != null ? font : FallbackFont;
            t.fontSize = fontSize;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.LowerCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = colour ?? Color.white;
            t.raycastTarget = false;
            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);

            var label = go.AddComponent<WorldLabel>();
            label.text = t;
            label.SetText(initial);
            return label;
        }

        public void SetText(string value)
        {
            _persistent = value ?? string.Empty;
            if (Time.time >= _flashUntil) Apply(_persistent, _visible);
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (Time.time >= _flashUntil) Apply(_persistent, visible);
        }

        /// <summary>Shows a message for a few seconds, then returns to the persistent text/visibility.</summary>
        public void Flash(string message, float seconds)
        {
            _flashUntil = Time.time + seconds;
            Apply(message, true);
        }

        /// <summary>Turns the label towards a camera (also used by the editor screenshot tool).</summary>
        public void FaceCamera(Camera cam)
        {
            if (cam != null) transform.rotation = cam.transform.rotation;
        }

        private void LateUpdate()
        {
            if (_flashUntil > 0f && Time.time >= _flashUntil)
            {
                _flashUntil = -1f;
                Apply(_persistent, _visible);
            }

            if (text == null || !text.enabled) return;
            var cam = Camera.main;
            if (billboard) FaceCamera(cam);
            if (keepOnScreen) Place(cam);
        }

        /// <summary>Moves the label inside the screen and fades it under the minimap corner (no allocations).</summary>
        public void Place(Camera cam)
        {
            if (cam == null || text == null) return;
            var parent = transform.parent;
            var anchor = parent != null ? parent.TransformPoint(_baseLocal) : _baseLocal;
            var camT = cam.transform;
            var depth = Vector3.Dot(anchor - camT.position, camT.forward);
            var goal = 1f;
            var position = anchor;
            if (depth > cam.nearClipPlane && cam.pixelHeight > 0)
            {
                var worldPerPixel = 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / cam.pixelHeight;
                var labelHeight = text.fontSize * 1.3f * transform.lossyScale.y / worldPerPixel; // pixels, one line
                var screen = cam.WorldToScreenPoint(anchor);
                var top = screen.y + labelHeight;
                var maxTop = cam.pixelHeight * (1f - TopMargin);
                if (top > maxTop)
                {
                    position = anchor - camT.up * ((top - maxTop) * worldPerPixel);
                    top = maxTop;
                }

                var corner = cam.pixelHeight * MinimapCorner;
                if (screen.x > cam.pixelWidth - corner && top > cam.pixelHeight - corner) goal = 0f;
            }

            transform.position = position;
            _alpha = Application.isPlaying ? Mathf.MoveTowards(_alpha, goal, Time.unscaledDeltaTime * 6f) : goal;
            text.canvasRenderer.SetAlpha(_alpha);
        }

        private void Apply(string value, bool visible)
        {
            if (text == null) return;
            text.text = value;
            text.enabled = visible && !string.IsNullOrEmpty(value);
        }
    }
}
