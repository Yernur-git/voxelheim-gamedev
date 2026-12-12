using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.UI;

namespace Voxelheim.Player
{
    /// <summary>
    /// Round pixel-art action button of the mobile controls (attack, magic, jump, roll, interact). Presses a virtual
    /// gamepad button (the same Player actions as the keyboard and a real gamepad), so gameplay code does not know
    /// about touch. One finger owns the button: a second finger on it changes nothing and only the owning finger's lift
    /// releases it. Feedback: the face sinks (scale) and the gold rim lights up for the press (~120 ms ease-out); a
    /// shown button pops in. A combat slot button also shows the slot's icon, a cooldown sweep and a dimmed face while
    /// the slot is not ready (filled in by <see cref="MobileControlsHub"/>).
    /// </summary>
    public sealed class MobileActionButton : OnScreenControl, IPointerDownHandler, IPointerUpHandler, IMobileControl
    {
        private const int NoPointer = int.MinValue;

        [InputControl(layout = "Button")]
        [SerializeField] private string controlPathValue = "<Gamepad>/buttonSouth";
        [SerializeField, Tooltip("Scaled for the press feedback (the button root keeps its layout scale).")]
        private RectTransform face;
        [SerializeField] private Image icon;
        [SerializeField, Tooltip("Gold rim shown while pressed.")] private Image pressRim;
        [SerializeField, Tooltip("Radial cooldown sweep (Filled image) over the face; optional.")] private Image cooldown;
        [SerializeField, Tooltip("Combat slot this button uses (0 or 1), -1 = none.")] private int combatSlot = -1;
        [SerializeField] private float pressedScale = 0.9f;
        [SerializeField, Tooltip("Seconds of the press / release and pop-in animation.")] private float animTime = 0.12f;
        [SerializeField, Tooltip("While held, press again every this many seconds (0 = one press per touch). The attack " +
                                 "button repeats so holding it chains swings as soon as the weapon is ready; cooldowns stay the game's.")]
        private float repeatInterval;

        private int _pointerId = NoPointer;
        private float _scale = 1f;
        private float _rim;
        private float _dim = 1f;
        private bool _ready = true;
        private Color _iconColor = Color.white;
        private bool _repeatUp;
        private float _nextRepeat;

        protected override string controlPathInternal
        {
            get => controlPathValue;
            set => controlPathValue = value;
        }

        public bool IsPressed => _pointerId != NoPointer;
        public int PointerId => _pointerId;
        public int CombatSlot => combatSlot;
        public Image Icon => icon;
        public Image Cooldown => cooldown;
        public RectTransform Face => face;
        public float RepeatInterval
        {
            get => repeatInterval;
            set => repeatInterval = Mathf.Max(0f, value);
        }

        /// <summary>Set by the hub from the combat slot state: false dims the face (no mana, cooldown, empty slot).</summary>
        public bool Ready
        {
            get => _ready;
            set => _ready = value;
        }

        public void Configure(RectTransform faceRect, Image iconImage, Image rim, Image cooldownImage, int slot)
        {
            face = faceRect;
            icon = iconImage;
            pressRim = rim;
            cooldown = cooldownImage;
            combatSlot = slot;
            if (icon != null) _iconColor = icon.color;
        }

        private void Awake()
        {
            if (icon != null) _iconColor = icon.color;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            // pop in when shown (the Interact button appears when something is in reach)
            _scale = 0.6f;
            if (face != null) face.localScale = new Vector3(_scale, _scale, 1f);
        }

        protected override void OnDisable()
        {
            Release();
            base.OnDisable();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != NoPointer) return; // another finger already holds this button
            _pointerId = eventData.pointerId;
            _repeatUp = false;
            _nextRepeat = Time.unscaledTime + repeatInterval;
            SendValueToControl(1f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            Release();
        }

        public void Release()
        {
            if (_pointerId == NoPointer) return;
            _pointerId = NoPointer;
            SendValueToControl(0f);
        }

        private void Update()
        {
            if (_pointerId != NoPointer && repeatInterval > 0f) Repeat(Time.unscaledTime);
            ApplyVisuals(ThirdPersonCamera.FrameDeltaTime);
        }

        // Hold-to-repeat: up on one frame, down on the next, so the action sees a fresh press.
        private void Repeat(float now)
        {
            if (_repeatUp)
            {
                _repeatUp = false;
                _nextRepeat = now + repeatInterval;
                SendValueToControl(1f);
            }
            else if (now >= _nextRepeat)
            {
                _repeatUp = true;
                SendValueToControl(0f);
            }
        }

        private void ApplyVisuals(float dt)
        {
            var k = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, animTime * 0.33f));
            var pressed = _pointerId != NoPointer;
            _scale = Mathf.Lerp(_scale, pressed ? pressedScale : 1f, k);
            _rim = Mathf.Lerp(_rim, pressed ? 1f : 0f, k);
            _dim = Mathf.Lerp(_dim, _ready ? 1f : 0.45f, k);
            if (face != null && Mathf.Abs(face.localScale.x - _scale) > 0.0005f) face.localScale = new Vector3(_scale, _scale, 1f);
            if (pressRim != null)
            {
                var c = pressRim.color;
                if (Mathf.Abs(c.a - _rim) > 0.004f)
                {
                    c.a = _rim;
                    pressRim.color = c;
                }
            }

            if (icon != null)
            {
                var c = _iconColor;
                c.r *= Mathf.Lerp(0.55f, 1f, _dim);
                c.g *= Mathf.Lerp(0.55f, 1f, _dim);
                c.b *= Mathf.Lerp(0.55f, 1f, _dim);
                c.a *= Mathf.Lerp(0.6f, 1f, _dim);
                if (icon.color != c) icon.color = c;
            }
        }

        /// <summary>Cooldown sweep: 0 = ready (hidden), 1 = just started.</summary>
        public void SetCooldown(float fraction)
        {
            if (cooldown == null) return;
            fraction = Mathf.Clamp01(fraction);
            if (Mathf.Abs(cooldown.fillAmount - fraction) < 0.005f && cooldown.enabled == fraction > 0f) return;
            cooldown.fillAmount = fraction;
            cooldown.enabled = fraction > 0f;
        }

        public void SetIcon(Sprite sprite)
        {
            if (icon == null || sprite == null || icon.sprite == sprite) return;
            icon.sprite = sprite;
        }
    }
}
