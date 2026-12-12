using UnityEngine;

namespace Voxelheim.UI
{
    /// <summary>
    /// Opening animation of a screen: its window fades in and grows from <see cref="fromScale"/> (ease-out, unscaled time,
    /// <see cref="UIMotion.Normal"/>). Played by <see cref="UIScreen"/> when the screen is shown; instant in edit mode.
    /// </summary>
    public sealed class UIPanelTransition : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform panel;
        [SerializeField, Range(0.8f, 1f)] private float fromScale = 0.96f;
        [SerializeField, Min(0.01f)] private float duration = UIMotion.Normal;

        private float _t = 1f;
        private Vector3 _baseScale = Vector3.one;
        private bool _hasBase;

        public bool IsPlaying => _t < 1f;

        public void Play()
        {
            // The resting scale is taken when a new opening starts (HudLayout may have changed it for touch screens).
            if (panel != null && !IsPlaying)
            {
                _baseScale = panel.localScale;
                _hasBase = true;
            }

            if (!Application.isPlaying)
            {
                Finish();
                return;
            }

            _t = 0f;
            Apply(0f);
            enabled = true;
        }

        public void Finish()
        {
            _t = 1f;
            Apply(1f);
            enabled = false;
        }

        private void OnDisable()
        {
            if (_t < 1f) Finish();
        }

        private void Update()
        {
            _t += Time.unscaledDeltaTime / duration;
            if (_t >= 1f)
            {
                Finish();
                return;
            }

            Apply(UIMotion.EaseOut(_t));
        }

        private void Apply(float k)
        {
            if (group != null) group.alpha = k;
            if (panel != null && _hasBase) panel.localScale = _baseScale * Mathf.LerpUnclamped(fromScale, 1f, k);
        }
    }
}
