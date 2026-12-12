using UnityEngine;

namespace Voxelheim.UI
{
    /// <summary>
    /// Always-active layer that lets a part of a screen fade out after the screen itself was already switched off: the
    /// part is moved here, fades and slides away (unscaled, ease-out) and then goes back to its screen. Used for the main
    /// menu buttons when Play is pressed, so the state change stays immediate while the menu leaves smoothly.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class UIFadeGhost : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float duration = UIMotion.Normal;
        [SerializeField] private Vector2 slide = new Vector2(-48f, 0f);

        private CanvasGroup _group;
        private RectTransform _part;
        private Transform _home;
        private int _homeIndex;
        private Vector2 _homePosition;
        private float _t = -1f;

        public bool IsFading => _part != null;

        private CanvasGroup Group => _group != null ? _group : (_group = GetComponent<CanvasGroup>());

        /// <summary>Fades <paramref name="part"/> out from its current place. Edit mode: nothing (it simply hides with its screen).</summary>
        public void FadeOut(RectTransform part)
        {
            if (part == null || !Application.isPlaying) return;
            ReturnNow();
            _part = part;
            _home = part.parent;
            _homeIndex = part.GetSiblingIndex();
            _homePosition = part.anchoredPosition;
            part.SetParent(transform, true);
            Group.alpha = 1f;
            Group.blocksRaycasts = false;
            _t = 0f;
        }

        /// <summary>Puts the part back at once (its screen is shown again).</summary>
        public void ReturnNow()
        {
            if (_part == null) return;
            _part.SetParent(_home, true);
            _part.SetSiblingIndex(_homeIndex);
            _part.anchoredPosition = _homePosition;
            _part = null;
            _home = null;
            _t = -1f;
            Group.alpha = 1f;
        }

        private void Update()
        {
            if (_part == null) return;
            _t += Time.unscaledDeltaTime / duration;
            if (_t >= 1f)
            {
                ReturnNow();
                return;
            }

            var k = UIMotion.EaseOut(_t);
            Group.alpha = 1f - k;
            _part.anchoredPosition = _homePosition + slide * k;
        }
    }
}
