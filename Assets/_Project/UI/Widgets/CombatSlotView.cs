using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// One active combat slot on the HUD (<see cref="ICombatSlots"/>): icon of the weapon or spell, a radial
    /// cooldown with whole seconds, the mana cost, a desaturated look without enough mana and a dimmed look for a weapon
    /// that is no longer owned. A click uses the slot on PC (the same path as keys 1 and 2); on touch screens the slot is
    /// display-only (no raycast), because the on-screen controls own the Attack / Magic buttons. Pressing a spell without
    /// enough mana flashes the slot red, shakes it, plays <see cref="SoundCueIds.NoMana"/> and shows a short message.
    /// A short gold flash marks the moment the cooldown ends. Polls the state every frame and writes the UI only when a
    /// shown value changed; texts come from cached strings, so the steady state allocates nothing.
    /// </summary>
    public sealed class CombatSlotView : MonoBehaviour, IPointerDownHandler
    {
        [SerializeField, Range(0, 1)] private int slot;
        [SerializeField] private Image icon;
        [SerializeField] private Image cooldownFill;
        [SerializeField] private Text cooldownText;
        [SerializeField] private Text costText;
        [SerializeField] private Text keyText;
        [SerializeField] private Image noManaTint;
        [SerializeField] private Image frame;
        [SerializeField] private Image pressFlash;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Color readyFrame = new Color(0.95f, 0.78f, 0.36f, 1f);
        [SerializeField] private Color idleFrame = new Color(0.55f, 0.48f, 0.38f, 1f);
        [SerializeField, Tooltip("Red overlay of the \"not enough mana\" feedback.")]
        private Image errorFlash;
        [SerializeField, Tooltip("Part moved by the error shake (the slot content).")]
        private RectTransform shakeTarget;
        [SerializeField] private Color costColor = new Color(0.62f, 0.8f, 1f);
        [SerializeField] private Color costMissingColor = new Color(1f, 0.42f, 0.38f);

        private GameUIController _ui;
        private Image _hit;
        private string _shownId;
        private int _shownCost = -1;
        private int _shownSeconds = -1;
        private bool _shownMana = true;
        private bool _shownOwned = true;
        private bool _shownReady;
        private bool _shownTouch;
        private float _flash;
        private float _error;
        private float _readyFlash;
        private bool _wasCooling;
        private Vector2 _shakeBase;
        private bool _hasShakeBase;

        public int Slot => slot;

        public void Bind(GameUIController ui)
        {
            _ui = ui;
            _shownId = null;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            var slots = _ui != null ? _ui.CombatSlots : null;
            if (slots == null) return;
            var state = slot < slots.Count ? slots.GetState(slot) : default;
            slots.RequestUse(slot);
            NotifyPressed(state);
        }

        /// <summary>
        /// The slot was used (touch, click or its key; the key is read by <see cref="GameUIController"/>): a light press
        /// flash, or the "not enough mana" feedback for a spell that cannot be paid.
        /// </summary>
        public void NotifyPressed(in CombatSlotState state)
        {
            _flash = 1f;
            if (!ShowsNoManaFeedback(state)) return;
            _error = 1f;
            SoundCues.Play(SoundCueIds.NoMana);
            if (_ui != null) _ui.ShowMessage(_ui.Loc("ui.hud.no_mana", "Not enough mana"), true, false);
            if (shakeTarget != null && !_hasShakeBase)
            {
                _shakeBase = shakeTarget.anchoredPosition;
                _hasShakeBase = true;
            }
        }

        /// <summary>
        /// True when a press of this slot fails for lack of mana: a spell without enough mana that is off cooldown. A spell
        /// on cooldown is refused for the cooldown first (<c>SpellRules.Check</c>), and a key press is read here after the
        /// player may already have cast it this frame (mana spent, cooldown running): that successful cast must not show
        /// "not enough mana".
        /// </summary>
        public static bool ShowsNoManaFeedback(in CombatSlotState state) =>
            !state.IsEmpty && state.Kind == CombatSlotKind.Spell && !state.EnoughMana && state.CooldownRemaining <= 0f;

        /// <summary>Key press of this slot (from the input action).</summary>
        public void NotifyKeyPressed()
        {
            var slots = _ui != null ? _ui.CombatSlots : null;
            if (slots == null || slot >= slots.Count) return;
            NotifyPressed(slots.GetState(slot));
        }

        private void Update() => Tick();

        /// <summary>Drops pending flashes and shakes (e.g. when the HUD is shown again or for previews).</summary>
        public void ResetFeedback()
        {
            _flash = 0f;
            _readyFlash = 0f;
            _error = 0f;
            if (pressFlash != null) pressFlash.enabled = false;
            if (errorFlash != null) errorFlash.enabled = false;
            if (shakeTarget != null && _hasShakeBase) shakeTarget.anchoredPosition = _shakeBase;
        }

        /// <summary>Updates icon, cooldown, cost and feedback (every frame; public for edit-mode previews). No allocations.</summary>
        public void Tick()
        {
            var touch = UILayoutMode.IsTouch;
            if (touch != _shownTouch)
            {
                _shownTouch = touch;
                if (keyText != null) keyText.enabled = !touch; // the key hint (1 / 2) only on PC
                if (_hit == null) _hit = GetComponent<Image>();
                if (_hit != null) _hit.raycastTarget = !touch; // touch: display only, a tap passes to the controls / look area
            }

            var slots = _ui != null ? _ui.CombatSlots : null;
            if (slots == null || slot >= slots.Count)
            {
                if (group != null) group.alpha = 0f;
                return;
            }

            var state = slots.GetState(slot);
            if (state.Id != _shownId)
            {
                _shownId = state.Id;
                var sprite = state.IsEmpty ? null : state.Kind == CombatSlotKind.Spell ? state.Icon : _ui.ItemIcon(state.Id);
                if (icon != null)
                {
                    icon.sprite = sprite;
                    icon.enabled = sprite != null;
                }
            }

            var cost = state.Kind == CombatSlotKind.Spell ? state.ManaCost : 0;
            if (cost != _shownCost && costText != null)
            {
                _shownCost = cost;
                costText.text = cost > 0 ? UINumbers.Get(cost) : string.Empty;
            }

            if (state.EnoughMana != _shownMana)
            {
                _shownMana = state.EnoughMana;
                if (noManaTint != null) noManaTint.enabled = !state.EnoughMana && !state.IsEmpty;
                if (costText != null) costText.color = state.EnoughMana ? costColor : costMissingColor;
                _shownOwned = !_shownOwned; // re-tint the icon below
            }

            var owned = state.IsEmpty || state.Owned;
            if (owned != _shownOwned)
            {
                _shownOwned = owned;
                if (icon != null)
                    icon.color = !owned ? new Color(1f, 1f, 1f, 0.35f)
                        : state.EnoughMana ? Color.white
                        : new Color(0.45f, 0.5f, 0.62f, 1f); // desaturated: the spell cannot be paid
            }

            if (cooldownFill != null) cooldownFill.fillAmount = state.CooldownFraction;
            var seconds = state.CooldownRemaining >= 0.95f ? Mathf.CeilToInt(state.CooldownRemaining) : 0;
            if (seconds != _shownSeconds && cooldownText != null)
            {
                _shownSeconds = seconds;
                cooldownText.text = seconds > 0 ? UINumbers.Get(seconds) : string.Empty;
            }

            var cooling = state.CooldownRemaining > 0f;
            if (_wasCooling && !cooling) _readyFlash = 1f; // ready again
            _wasCooling = cooling;

            var ready = state.Ready;
            if (ready != _shownReady && frame != null)
            {
                _shownReady = ready;
                frame.color = ready ? readyFrame : idleFrame;
            }

            if (group != null) group.alpha = 1f;
            var dt = Time.unscaledDeltaTime;
            if (pressFlash != null && (_flash > 0f || _readyFlash > 0f || pressFlash.enabled))
            {
                _flash = Mathf.Max(0f, _flash - dt * 6f);
                _readyFlash = Mathf.Max(0f, _readyFlash - dt * 4f);
                var c = pressFlash.color;
                c.a = Mathf.Max(_flash * 0.35f, _readyFlash * 0.45f);
                pressFlash.color = c;
                pressFlash.enabled = c.a > 0f;
            }

            if (_error > 0f || (errorFlash != null && errorFlash.enabled))
            {
                _error = Mathf.Max(0f, _error - dt / 0.4f);
                if (errorFlash != null)
                {
                    var c = errorFlash.color;
                    c.a = _error * 0.6f;
                    errorFlash.color = c;
                    errorFlash.enabled = _error > 0f;
                }

                if (shakeTarget != null && _hasShakeBase)
                    shakeTarget.anchoredPosition = _shakeBase + new Vector2(_error > 0f ? Mathf.Sin(_error * 38f) * 6f * _error : 0f, 0f);
            }
        }
    }
}
