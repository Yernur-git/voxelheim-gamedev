using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>
    /// <see cref="IInteractionFocus"/>: the nearest usable <see cref="Interactable"/> whose radius contains the player,
    /// or null. UI shows its prompt and Player &amp; Combat shows the mobile Interact button while it is not null.
    /// This is also the ONLY reader of <c>Player/Interact</c> in World: a press interacts with <see cref="Current"/>
    /// once, so two interactables in range never fire together. One per scene, next to <see cref="WorldProgress"/>.
    /// </summary>
    [DefaultExecutionOrder(50)] // after Interactable/Player updates: uses this frame's positions and availability
    public sealed class InteractionFocus : MonoBehaviour, IInteractionFocus
    {
        [SerializeField] private WorldProgress world;
        [SerializeField, Tooltip("Optional; defaults to WorldProgress' player.")]
        private InterfaceRef<IPlayerCharacter> player;

        private InputAction _interact;
        private Interactable _current;

        public IInteractable Current => _current != null ? _current : null;

        /// <summary>The same object as <see cref="Current"/>, typed for World code and tests.</summary>
        public Interactable CurrentInteractable => _current;

        public event Action<IInteractable> CurrentChanged;

        private IPlayerCharacter Player => player.Value ?? (world != null ? world.Player : null);

        private void Awake() => _interact = InputActions.Interact();

        private void Update()
        {
            var root = Player?.Root;
            Refresh(root != null ? root.position : (Vector3?)null, Interactable.AllEnabled);
            if (_interact != null && _interact.WasPressedThisFrame()) TryInteract();
        }

        private void OnDisable() => SetCurrent(null);

        /// <summary>
        /// Picks the nearest candidate that <see cref="Interactable.CanInteract"/> and has the player inside its radius
        /// (null without a player) and raises <see cref="CurrentChanged"/> when the choice changes.
        /// </summary>
        public void Refresh(Vector3? playerPosition, IReadOnlyList<Interactable> candidates)
        {
            Interactable best = null;
            if (playerPosition.HasValue && candidates != null)
            {
                var p = playerPosition.Value;
                var bestSqr = float.MaxValue;
                for (var i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    if (c == null || !c.CanInteract || !c.IsInRange(p)) continue;
                    var sqr = (c.transform.position - p).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = c;
                    }
                }
            }

            SetCurrent(best);
        }

        /// <summary>One Interact press: uses <see cref="Current"/> once. False when nothing usable is focused.</summary>
        public bool TryInteract()
        {
            if (_current == null || !_current.CanInteract) return false;
            _current.Interact();
            return true;
        }

        private void SetCurrent(Interactable next)
        {
            if (ReferenceEquals(next, _current)) return; // a destroyed focus (Unity "== null") still changes to null
            if (_current != null) _current.SetFocused(false);
            _current = next;
            if (_current != null) _current.SetFocused(true);
            CurrentChanged?.Invoke(_current);
        }
    }
}
