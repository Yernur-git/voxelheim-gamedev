using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// Short message line (success or error) that fades in, stays a few seconds and fades out (unscaled time).
    /// Errors are drawn in the danger colour with a warning icon and play <see cref="SoundCueIds.UiError"/>
    /// (except the "not enough mana" message, which has its own cue).
    /// </summary>
    public sealed class MessageBanner : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Text text;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image icon;
        [SerializeField] private Sprite errorIcon;
        [SerializeField] private Sprite infoIcon;
        [SerializeField] private float duration = 2.8f;

        private static readonly Color ErrorColor = UIPalette.Hex(0xFF8A6A);

        private float _shownAt = -1f;
        private float _hideAt = -1f;

        public string Text => text != null ? text.text : string.Empty;

        public void Show(string message, bool isError) => Show(message, isError, true);

        public void Show(string message, bool isError, bool sound)
        {
            if (text != null)
            {
                text.text = message;
                text.color = isError ? ErrorColor : UIPalette.Accent;
            }

            if (icon != null)
            {
                icon.sprite = isError ? errorIcon : infoIcon;
                icon.enabled = icon.sprite != null;
            }

            if (root != null) root.SetActive(true);
            _shownAt = Time.unscaledTime;
            _hideAt = _shownAt + duration;
            if (group != null) group.alpha = Application.isPlaying ? 0f : 1f;
            if (isError && sound && Application.isPlaying) SoundCues.Play(SoundCueIds.UiError);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
            _hideAt = -1f;
        }

        private void Update()
        {
            if (_hideAt < 0f) return;
            var now = Time.unscaledTime;
            if (now >= _hideAt)
            {
                Hide();
                return;
            }

            if (group == null) return;
            var fadeIn = Mathf.Clamp01((now - _shownAt) / UIMotion.Fast);
            var fadeOut = Mathf.Clamp01((_hideAt - now) / UIMotion.Slow);
            group.alpha = Mathf.Min(UIMotion.EaseOut(fadeIn), fadeOut);
        }
    }
}
