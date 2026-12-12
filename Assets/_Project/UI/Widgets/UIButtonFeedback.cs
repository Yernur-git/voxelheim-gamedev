using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// Press and hover feedback of a button: shrinks a little while pressed (unscaled, ease-out), plays the UI click
    /// (or the error cue for a disabled button) and, with a mouse, the hover tick. The frame states (normal, hover,
    /// pressed, disabled) are sprite swaps of the <see cref="Button"/> itself.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class UIButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler,
        IPointerClickHandler
    {
        [SerializeField] private Selectable target;
        [SerializeField, Range(0.85f, 1f)] private float pressedScale = 0.95f;
        [SerializeField] private string clickCue = SoundCueIds.UiClick;
        [SerializeField] private bool hoverSound = true;

        private Vector3 _baseScale;
        private bool _pressed;
        private float _k = 1f;
        private float _targetK = 1f;
        private bool _animating;

        private void Awake()
        {
            if (target == null) target = GetComponent<Selectable>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (target != null && !target.IsInteractable()) return;
            if (!_pressed) _baseScale = transform.localScale / Mathf.Max(0.01f, _k);
            _pressed = true;
            Animate(pressedScale);
        }

        public void OnPointerUp(PointerEventData eventData) => Release();

        public void OnPointerExit(PointerEventData eventData) => Release();

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!hoverSound || UILayoutMode.IsTouch || eventData.pointerId < -3) return;
            if (target != null && target.IsInteractable()) SoundCues.Play(SoundCueIds.UiHover);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (target != null && !target.IsInteractable())
            {
                SoundCues.Play(SoundCueIds.UiError);
                return;
            }

            SoundCues.Play(clickCue);
        }

        private void Release()
        {
            if (!_pressed) return;
            _pressed = false;
            Animate(1f);
        }

        private void Animate(float to)
        {
            _targetK = to;
            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                _k = to;
                transform.localScale = _baseScale * _k;
                return;
            }

            _animating = true;
        }

        private void OnDisable()
        {
            // Hidden mid-press: back to the normal size.
            if (_k != 1f && _baseScale != Vector3.zero) transform.localScale = _baseScale;
            _k = 1f;
            _targetK = 1f;
            _pressed = false;
            _animating = false;
        }

        private void Update()
        {
            if (!_animating) return;
            var step = Time.unscaledDeltaTime / UIMotion.Fast * (1f - pressedScale);
            _k = Mathf.MoveTowards(_k, _targetK, step);
            transform.localScale = _baseScale * _k;
            if (Mathf.Approximately(_k, _targetK)) _animating = false;
        }
    }
}
