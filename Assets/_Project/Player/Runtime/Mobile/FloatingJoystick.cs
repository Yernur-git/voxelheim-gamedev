using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.OnScreen;

namespace Voxelheim.Player
{
    /// <summary>
    /// Floating virtual joystick of the mobile controls. Sits on an invisible zone (the left part of the screen): a finger
    /// that lands anywhere in the zone moves the stick base under it, the knob follows the finger inside
    /// <see cref="movementRange"/> and the base trails a finger that goes further (it never "loses" the thumb). The value
    /// goes to a virtual gamepad stick (<c>&lt;Gamepad&gt;/leftStick</c> = Player/Move), so the game reads it like any
    /// gamepad. Exactly one finger owns the stick: other fingers that touch the zone are ignored, and releasing them does
    /// not release the stick. When the finger lifts the base glides back to its rest place.
    /// </summary>
    public sealed class FloatingJoystick : OnScreenControl, IPointerDownHandler, IDragHandler, IPointerUpHandler, IMobileControl
    {
        private const int NoPointer = int.MinValue;

        [InputControl(layout = "Vector2")]
        [SerializeField] private string controlPathValue = "<Gamepad>/leftStick";
        [SerializeField, Tooltip("Stick base (child of this zone, anchored at the zone's lower-left corner).")]
        private RectTransform stickBase;
        [SerializeField] private RectTransform knob;
        [SerializeField, Tooltip("Knob travel (local units) for a full deflection.")]
        private float movementRange = 78f;
        [SerializeField, Range(0f, 0.5f), Tooltip("Deflection below this share of the range counts as zero.")]
        private float deadZone = 0.1f;
        [SerializeField, Tooltip("Base and knob opacity while idle and while held.")]
        private Vector2 alpha = new Vector2(0.55f, 1f);
        [SerializeField, Tooltip("Seconds of the glide back to the rest place and of the fade.")]
        private float settleTime = 0.16f;

        private CanvasGroup _group;
        private Canvas _canvas;
        private Vector2 _restPosition;
        private Vector2 _target;
        private int _pointerId = NoPointer;
        private bool _restCaptured;
        private float _scale = 1f;

        protected override string controlPathInternal
        {
            get => controlPathValue;
            set => controlPathValue = value;
        }

        /// <summary>True while a finger owns the stick.</summary>
        public bool IsHeld => _pointerId != NoPointer;

        /// <summary>Pointer (finger) id that owns the stick, or <see cref="int.MinValue"/>.</summary>
        public int PointerId => _pointerId;

        /// <summary>Last value sent to the virtual stick (-1..1 on both axes, dead zone applied).</summary>
        public Vector2 Value { get; private set; }

        public RectTransform StickBase => stickBase;
        public RectTransform Knob => knob;
        public float MovementRange => movementRange;
        public float Scale => _scale;

        /// <summary>Size of the stick (<see cref="Voxelheim.Core.ControlSettings.ButtonScale"/>); the travel scales with it.</summary>
        public void SetScale(float scale)
        {
            _scale = Mathf.Max(0.1f, scale);
            if (stickBase != null) stickBase.localScale = new Vector3(_scale, _scale, 1f);
        }

        private float Radius => stickBase.rect.width * 0.5f * _scale;
        private float Range => movementRange * _scale;

        public void Configure(RectTransform baseRect, RectTransform knobRect, float range)
        {
            stickBase = baseRect;
            knob = knobRect;
            movementRange = range;
            _restCaptured = false;
            CaptureRest();
        }

        private void Awake() => CaptureRest();

        private void CaptureRest()
        {
            if (_restCaptured || stickBase == null) return;
            _restPosition = stickBase.anchoredPosition;
            _target = _restPosition;
            _group = stickBase.GetComponent<CanvasGroup>();
            if (_group != null) _group.alpha = alpha.x;
            _restCaptured = true;
        }

        protected override void OnDisable()
        {
            Release();
            base.OnDisable();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != NoPointer || stickBase == null) return; // another finger already owns the stick
            CaptureRest();
            _pointerId = eventData.pointerId;
            var local = LocalPoint(eventData);
            var rect = ((RectTransform)transform).rect;
            var radius = Radius;
            // the base appears under the thumb, but stays whole inside the zone
            local.x = Mathf.Clamp(local.x, radius, Mathf.Max(radius, rect.width - radius));
            local.y = Mathf.Clamp(local.y, radius, Mathf.Max(radius, rect.height - radius));
            _target = local;
            stickBase.anchoredPosition = local;
            Apply(LocalPoint(eventData));
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            Apply(LocalPoint(eventData));
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            Release();
        }

        /// <summary>Lets go of the stick (the finger lifted, or the controls were hidden under a menu).</summary>
        public void Release()
        {
            var wasHeld = _pointerId != NoPointer;
            _pointerId = NoPointer;
            _target = _restPosition;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
            if (wasHeld || Value != Vector2.zero)
            {
                Value = Vector2.zero;
                SendValueToControl(Vector2.zero);
            }
        }

        private void Apply(Vector2 finger)
        {
            var center = stickBase.anchoredPosition;
            var delta = finger - center;
            var distance = delta.magnitude;
            var range = Range;
            if (distance > range)
            {
                // the base trails the thumb instead of the thumb sliding off the stick
                var dir = delta / distance;
                center = finger - dir * range;
                var rect = ((RectTransform)transform).rect;
                var radius = Radius;
                center.x = Mathf.Clamp(center.x, radius, Mathf.Max(radius, rect.width - radius));
                center.y = Mathf.Clamp(center.y, radius, Mathf.Max(radius, rect.height - radius));
                stickBase.anchoredPosition = center;
                _target = center;
                delta = Vector2.ClampMagnitude(finger - center, range);
            }

            if (knob != null) knob.anchoredPosition = delta / _scale;
            var value = delta / Mathf.Max(1f, range);
            var m = value.magnitude;
            value = m <= deadZone ? Vector2.zero : value / m * Mathf.Clamp01((m - deadZone) / (1f - deadZone));
            Value = value;
            SendValueToControl(value);
        }

        private Vector2 LocalPoint(PointerEventData eventData)
        {
            var zone = (RectTransform)transform;
            var cam = eventData.pressEventCamera;
            if (cam == null)
            {
                // events sent without a raycast (tests, captures): the canvas's own camera, none for an overlay
                if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
                if (_canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = _canvas.worldCamera;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, eventData.position, cam, out var local);
            // local is relative to the zone pivot; the base is anchored at the zone's lower-left corner
            return local + Vector2.Scale(zone.rect.size, zone.pivot);
        }

        private void Update()
        {
            if (stickBase == null) return;
            var dt = ThirdPersonCamera.FrameDeltaTime;
            var k = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, settleTime * 0.35f));
            if (_pointerId == NoPointer && (stickBase.anchoredPosition - _target).sqrMagnitude > 0.01f)
                stickBase.anchoredPosition = Vector2.Lerp(stickBase.anchoredPosition, _target, k);
            if (_group != null)
            {
                var want = _pointerId != NoPointer ? alpha.y : alpha.x;
                if (Mathf.Abs(_group.alpha - want) > 0.004f) _group.alpha = Mathf.Lerp(_group.alpha, want, k);
            }
        }
    }

    /// <summary>An on-screen control that can be let go of from code (controls hidden under a menu).</summary>
    public interface IMobileControl
    {
        void Release();
    }
}
