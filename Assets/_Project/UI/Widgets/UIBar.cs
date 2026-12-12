using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// A horizontal bar (HP, MP, XP) with an optional value label. The label string is rebuilt only when the shown whole
    /// numbers change (no per-frame allocations). A lost chunk stays visible for a moment as a pale "trail" that then
    /// slides down, and <see cref="Shake"/> jolts the bar (damage taken). Animation runs on unscaled time and stops
    /// itself when idle.
    /// </summary>
    public sealed class UIBar : MonoBehaviour
    {
        [SerializeField] private Image fill;
        [SerializeField] private Text valueText;
        [SerializeField, Tooltip("Optional pale fill behind the main fill that follows it down after a delay.")]
        private Image trail;
        [SerializeField, Tooltip("Optional part moved by Shake (default: this transform).")]
        private RectTransform shakeTarget;

        private int _shownCurrent = int.MinValue;
        private int _shownMax = int.MinValue;
        private string _shownLabel;
        private float _fraction = -1f;
        private float _trailFraction;
        private float _trailHold;
        private float _shake;
        private float _shakeStrength;
        private Vector2 _shakeBase;
        private bool _hasShakeBase;

        public float Fraction => fill != null ? fill.fillAmount : 0f;
        public string Label => valueText != null ? valueText.text : string.Empty;

        public void Set(float current, float max)
        {
            SetFill(max > 0f ? Mathf.Clamp01(current / max) : 0f);
            if (valueText == null) return;
            var c = Mathf.CeilToInt(Mathf.Max(0f, current));
            var m = Mathf.CeilToInt(Mathf.Max(0f, max));
            if (c == _shownCurrent && m == _shownMax && _shownLabel == null) return;
            _shownCurrent = c;
            _shownMax = m;
            _shownLabel = null;
            valueText.text = UINumbers.Get(c) + " / " + UINumbers.Get(m);
        }

        public void SetFraction(float fraction, string label)
        {
            SetFill(Mathf.Clamp01(fraction));
            if (valueText == null || ReferenceEquals(label, _shownLabel) || label == _shownLabel) return;
            _shownLabel = label;
            _shownCurrent = int.MinValue;
            valueText.text = label;
        }

        /// <summary>Jolts the bar sideways for a moment (strength in canvas units).</summary>
        public void Shake(float strength)
        {
            var target = shakeTarget != null ? shakeTarget : (RectTransform)transform;
            if (!_hasShakeBase)
            {
                _shakeBase = target.anchoredPosition;
                _hasShakeBase = true;
            }

            if (!Application.isPlaying) return;
            _shake = 1f;
            _shakeStrength = Mathf.Clamp(strength, 2f, 10f);
        }

        private void SetFill(float fraction)
        {
            if (fill != null) fill.fillAmount = fraction;
            if (trail == null)
            {
                _fraction = fraction;
                return;
            }

            if (_fraction < 0f || !Application.isPlaying || fraction >= _trailFraction)
            {
                _trailFraction = fraction;
                trail.fillAmount = fraction;
            }
            else
            {
                _trailHold = 0.35f; // the lost part stays for a moment, then slides down
            }

            _fraction = fraction;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (trail != null && _trailFraction > _fraction)
            {
                if (_trailHold > 0f) _trailHold -= dt;
                else
                {
                    _trailFraction = Mathf.MoveTowards(_trailFraction, _fraction, dt * 1.2f);
                    trail.fillAmount = _trailFraction;
                }
            }

            if (_shake > 0f)
            {
                var target = shakeTarget != null ? shakeTarget : (RectTransform)transform;
                _shake = Mathf.Max(0f, _shake - dt / UIMotion.Slow);
                var offset = _shake > 0f ? Mathf.Sin(_shake * 40f) * _shakeStrength * _shake : 0f;
                target.anchoredPosition = _shakeBase + new Vector2(offset, 0f);
            }
        }
    }
}
