using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>
    /// Base for things the player uses with <c>Player/Interact</c> (<see cref="IInteractable"/>). It only knows
    /// whether the player is in range (distance to <see cref="IPlayerCharacter.Root"/>, no physics layers needed) and
    /// shows its world-space prompt. The Interact input is read in ONE place, <see cref="InteractionFocus"/>, which
    /// picks the nearest usable interactable, so one press triggers exactly one interaction.
    /// Interaction logic lives in plain classes; this stays thin.
    /// </summary>
    public abstract class Interactable : MonoBehaviour, IInteractable
    {
        private static readonly List<Interactable> EnabledList = new List<Interactable>();

        [SerializeField] protected WorldProgress world;
        [SerializeField, Tooltip("Optional; defaults to WorldProgress' player.")]
        private InterfaceRef<IPlayerCharacter> player;
        [SerializeField, Min(0.5f)] private float radius = 2.5f;
        [SerializeField] private Vector3 labelOffset = new Vector3(0f, 2.2f, 0f);

        private IPlayerCharacter _player;
        private string _keyName = "E";
        private System.Func<string> _spoken; // the text shown by the last Say, re-read when the language changes
        private float _spokenUntil;

        /// <summary>Every enabled interactable (candidates of <see cref="InteractionFocus"/>).</summary>
        public static IReadOnlyList<Interactable> AllEnabled => EnabledList;

        protected WorldLabel Label { get; private set; }
        public bool PlayerInRange { get; private set; }

        /// <summary>True while <see cref="InteractionFocus"/> has chosen this object (its prompt shows the key).</summary>
        public bool IsFocused { get; private set; }

        public float Radius => radius;

        // ------------------------------------------------------------------ IInteractable
        public abstract string PromptKey { get; }
        public Vector3 PromptPosition => transform.position + labelOffset;

        /// <summary>False while disabled; subclasses add their own rule (depleted node, sealed entrance).</summary>
        public virtual bool CanInteract => enabled && gameObject.activeInHierarchy;

        /// <summary>Performs the interaction; does nothing when <see cref="CanInteract"/> is false.</summary>
        public void Interact()
        {
            if (CanInteract) OnInteract();
        }

        protected abstract void OnInteract();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => EnabledList.Clear();

        public bool IsInRange(Vector3 position) => (position - transform.position).sqrMagnitude <= radius * radius;

        protected virtual void Awake()
        {
            _player = player.Value ?? (world != null ? world.Player : null);
            _keyName = InputActions.KeyName(InputActions.Interact(), "E");
            Label = WorldLabel.Create(transform, labelOffset, string.Empty, 36, new Color(1f, 0.95f, 0.7f), world != null ? world.LabelFont : null);
            Label.SetVisible(false);
        }

        protected virtual void OnEnable()
        {
            if (!EnabledList.Contains(this)) EnabledList.Add(this);
            if (world != null) world.TextChanged += OnWorldTextChanged;
        }

        protected virtual void OnDisable()
        {
            EnabledList.Remove(this);
            if (world != null) world.TextChanged -= OnWorldTextChanged;
        }

        /// <summary>The game language changed (<see cref="WorldProgress.TextChanged"/>): re-read the visible texts.</summary>
        protected virtual void OnWorldTextChanged()
        {
            RefreshPrompt();
            // A line still above the NPC switches language with the game instead of staying in the old one.
            if (_spoken != null && Label != null && Time.time < _spokenUntil) Label.Flash(_spoken(), _spokenUntil - Time.time);
        }

        protected virtual void Update()
        {
            var root = _player?.Root;
            var inRange = root != null && IsInRange(root.position);
            if (inRange != PlayerInRange)
            {
                PlayerInRange = inRange;
                RefreshPrompt();
            }
        }

        /// <summary>Called by <see cref="InteractionFocus"/> when it chooses or drops this object.</summary>
        internal void SetFocused(bool focused)
        {
            if (IsFocused == focused) return;
            IsFocused = focused;
            RefreshPrompt();
        }

        protected void RefreshPrompt()
        {
            if (Label == null) return;
            var verb = T(PromptKey);
            // Phones have no keyboard: the contextual Interact button is the hint there, so no "[E]" in the label.
            Label.SetText(IsFocused && CanInteract && !Application.isMobilePlatform ? $"[{_keyName}] {verb}" : verb);
            Label.SetVisible(PlayerInRange);
        }

        protected string T(string key) => world != null ? world.Text.Get(key) : key;

        /// <summary>
        /// Short feedback above the object plus a console line (UI owns real notifications). <paramref name="text"/>
        /// builds the localized text; it runs again if the game language changes while the line is shown.
        /// </summary>
        protected void Say(System.Func<string> text, float seconds = 3f)
        {
            _spoken = text;
            _spokenUntil = Time.time + seconds;
            var message = text();
            if (Label != null) Label.Flash(message, seconds);
            Debug.Log($"[World] {name}: {message}");
        }

        /// <summary>The text shown above the object right now (prompt or a line said by <see cref="Say"/>).</summary>
        public string ShownText => Label != null && Label.IsShown ? Label.CurrentText : string.Empty;

        protected virtual void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
