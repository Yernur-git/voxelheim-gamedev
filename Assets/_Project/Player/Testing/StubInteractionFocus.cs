using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Player.Testing
{
    /// <summary>
    /// TEST STUB of World &amp; Quests' <see cref="IInteractionFocus"/>: either one fake interactable in focus
    /// or none. Real focus (nearest usable interactable in range) belongs to World &amp; Quests.
    /// </summary>
    public sealed class StubInteractionFocus : MonoBehaviour, IInteractionFocus
    {
        /// <summary>Fake interactable: counts uses, never changes the game.</summary>
        public sealed class StubInteractable : IInteractable
        {
            public string PromptKey { get; set; } = "ui.world.prompt.talk";
            public Vector3 PromptPosition { get; set; }
            public bool CanInteract { get; set; } = true;
            public int Uses { get; private set; }

            public void Interact()
            {
                if (CanInteract) Uses++;
            }
        }

        [SerializeField, Tooltip("Start with the fake interactable in focus.")]
        private bool focusedOnStart = true;

        private IInteractable _current;
        private bool _started;

        public event Action<IInteractable> CurrentChanged;

        public IInteractable Current
        {
            get
            {
                EnsureStarted();
                return _current;
            }
        }

        /// <summary>Sets the focus (null = nothing in range). Raises <see cref="CurrentChanged"/> on a change only.</summary>
        public void SetCurrent(IInteractable interactable)
        {
            _started = true;
            if (ReferenceEquals(_current, interactable)) return;
            _current = interactable;
            CurrentChanged?.Invoke(_current);
        }

        /// <summary>Test helper: toggles between "a fake interactable in range" and "nothing in range".</summary>
        public void Toggle() => SetCurrent(Current == null ? new StubInteractable { PromptPosition = transform.position } : null);

        private void EnsureStarted()
        {
            if (_started) return;
            _started = true;
            if (focusedOnStart) _current = new StubInteractable { PromptPosition = transform.position };
        }
    }
}
