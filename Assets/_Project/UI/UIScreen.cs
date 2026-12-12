using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>Base class of a screen. The <see cref="GameUIController"/> binds, shows and hides it.</summary>
    public abstract class UIScreen : MonoBehaviour
    {
        [SerializeField, Tooltip("Sound cue when the screen opens (empty: none).")]
        private string openCue;
        [SerializeField, Tooltip("Sound cue when the screen closes (empty: none).")]
        private string closeCue;

        private bool _bound;

        protected GameUIController Ui { get; private set; }

        public bool IsVisible => gameObject.activeSelf;

        public void Bind(GameUIController ui)
        {
            if (_bound) return;
            _bound = true;
            Ui = ui;
            OnBind();
        }

        public void SetVisible(bool visible)
        {
            if (!visible)
            {
                if (!gameObject.activeSelf) return;
                gameObject.SetActive(false);
                if (Application.isPlaying && !string.IsNullOrEmpty(closeCue)) SoundCues.Play(closeCue);
                return;
            }

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
                var transition = GetComponent<UIPanelTransition>();
                if (transition != null) transition.Play();
                if (Application.isPlaying && !string.IsNullOrEmpty(openCue)) SoundCues.Play(openCue);
                OnShown();
            }

            Refresh();
        }

        /// <summary>Re-reads all data and texts. Called when shown and when data or language change.</summary>
        public virtual void Refresh()
        {
        }

        protected virtual void OnBind()
        {
        }

        protected virtual void OnShown()
        {
        }

        protected string L(string key, string fallback) => Ui.Loc(key, fallback);

        protected string F(string key, string fallback, params object[] args) => Ui.Format(key, fallback, args);

        protected static void Listen(Button button, UnityAction action)
        {
            if (button != null) button.onClick.AddListener(action);
        }

        protected static void SetInteractable(Button button, bool interactable)
        {
            if (button == null) return;
            button.interactable = interactable;
            var group = button.GetComponent<CanvasGroup>();
            if (group != null) group.alpha = interactable ? 1f : 0.45f;
        }
    }
}
