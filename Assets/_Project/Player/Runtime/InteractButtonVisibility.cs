using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Shows the mobile Interact button only while World's <see cref="IInteractionFocus"/> has a current
    /// interactable. Without a focus source (not wired yet) the button stays visible, as in stage 1.
    /// Sits on the always-active mobile controls root, not on the button it hides.
    /// </summary>
    public sealed class InteractButtonVisibility : MonoBehaviour
    {
        [SerializeField, Tooltip("World & Quests' interaction focus. Empty = the button is always shown.")]
        private InterfaceRef<IInteractionFocus> focus;
        [SerializeField] private GameObject button;

        private IInteractionFocus _focus;
        private IInteractionFocus _subscribed;
        private bool _resolved;

        public GameObject Button
        {
            get => button;
            set
            {
                button = value;
                Refresh();
            }
        }

        public static bool ShouldShow(bool hasFocusSource, IInteractable current)
        {
            return !hasFocusSource || current != null;
        }

        /// <summary>Explicit wiring (tests, runtime spawning). Replaces the inspector reference.</summary>
        public void SetSource(IInteractionFocus source)
        {
            Unsubscribe();
            _focus = source;
            _resolved = true;
            if (isActiveAndEnabled || !Application.isPlaying) Subscribe();
            Refresh();
        }

        private void OnEnable()
        {
            Resolve();
            Subscribe();
            Refresh();
        }

        private void OnDisable() => Unsubscribe();

        public void Refresh()
        {
            Resolve();
            if (button == null) return;
            var show = ShouldShow(_focus != null, _focus?.Current);
            if (button.activeSelf != show) button.SetActive(show);
        }

        private void Resolve()
        {
            if (_resolved) return;
            _focus = focus.Value;
            _resolved = true;
        }

        private void Subscribe()
        {
            if (_focus == null || ReferenceEquals(_subscribed, _focus)) return;
            Unsubscribe();
            _focus.CurrentChanged += OnCurrentChanged;
            _subscribed = _focus;
        }

        private void Unsubscribe()
        {
            if (_subscribed == null) return;
            _subscribed.CurrentChanged -= OnCurrentChanged;
            _subscribed = null;
        }

        private void OnCurrentChanged(IInteractable current) => Refresh();
    }
}
