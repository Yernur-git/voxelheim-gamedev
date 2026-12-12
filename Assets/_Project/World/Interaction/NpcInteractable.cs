using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>
    /// Village NPC. Talking advances TalkTo objectives and shows the NPC's line. The elder hosts the faction choice:
    /// <see cref="WorldProgress"/> (<see cref="IFactionChoice"/>) raises FactionChoiceRequested when he offers it and
    /// UI &amp; Services opens its dialogue, which answers through <see cref="IFactionChoice.TryChooseFaction"/> (the only
    /// way to choose). A vendor (the blacksmith) opens trade through <see cref="IVendorScreen"/>.
    /// </summary>
    public sealed class NpcInteractable : Interactable
    {
        private const string NameLabelName = "NameLabel";

        [SerializeField] private string npcId = WorldIds.Elder;
        [SerializeField] private bool offersFactionChoice;
        [SerializeField, Tooltip("Vendor NPCs (the blacksmith): the trade screen of UI & Services. Empty = only the NPC's line.")]
        private InterfaceRef<IVendorScreen> vendorScreen;
        [SerializeField, Tooltip("UI & Services' dialogue panel. Empty = the line is only shown above the NPC (test scenes).")]
        private InterfaceRef<IDialogueScreen> dialogueScreen;

        private WorldLabel _nameLabel;
        private IDialogueScreen _openDialogue;

        public string NpcId => npcId;
        public bool OffersFactionChoice => offersFactionChoice;
        public bool IsVendor => vendorScreen.Value != null;
        public override string PromptKey => "ui.world.prompt.talk";

        protected override void Awake()
        {
            base.Awake();
            var child = transform.Find(NameLabelName);
            _nameLabel = child != null ? child.GetComponent<WorldLabel>() : null;
        }

        private void Start()
        {
            // The name baked into the scene is English; with the game's language source wired it follows the language.
            if (world != null && world.LanguageSource != null) RefreshNameLabel();
        }

        protected override void OnWorldTextChanged()
        {
            base.OnWorldTextChanged();
            RefreshNameLabel();
        }

        private void RefreshNameLabel()
        {
            var key = LocalizationKeys.NameOf(npcId);
            if (_nameLabel != null && world != null && world.Text.Has(key)) _nameLabel.SetText(T(key));
        }

        private IDialogueScreen _dialogueOverride;
        private bool _hasDialogueOverride;

        public IDialogueScreen DialogueScreen => _hasDialogueOverride ? _dialogueOverride : dialogueScreen.Value;

        /// <summary>Explicit wiring (tests, runtime). Replaces the inspector reference; null = no dialogue panel.</summary>
        public void SetDialogueScreen(IDialogueScreen screen)
        {
            _dialogueOverride = screen;
            _hasDialogueOverride = true;
        }

        public override bool CanInteract => base.CanInteract && _openDialogue == null;

        protected override void OnDisable()
        {
            base.OnDisable();
            UnsubscribeDialogue();
        }

        protected override void OnInteract()
        {
            if (world == null) return;
            var dialogue = DialogueScreen;
            var vendor = vendorScreen.Value;
            // With a dialogue panel the elder's faction choice waits until the conversation is read (no stacked overlays).
            var defer = offersFactionChoice && dialogue != null && vendor == null;
            var line = world.State.TalkTo(npcId, defer); // may raise FactionChoiceRequested (elder, not deferred)
            if (vendor != null)
            {
                if (vendor.TryOpenVendor(npcId))
                {
                    Debug.Log($"[World] {npcId}: vendor screen opened.");
                    return;
                }

                Debug.Log($"[World] {npcId}: the vendor screen refused to open now; showing the NPC's line.");
            }

            var lastLine = WorldDialogues.LineCount(line) > 1 ? line + "." + WorldDialogues.LineCount(line) : line;
            Say(() => T(lastLine), 6f);
            if (dialogue != null && dialogue.TryOpenDialogue(WorldDialogues.Build(npcId, line)))
            {
                _openDialogue = dialogue;
                dialogue.DialogueClosed += OnDialogueClosed;
                RefreshPrompt();
                return;
            }

            if (defer) world.State.RequestFactionChoice();
        }

        private void OnDialogueClosed(string closedNpcId)
        {
            if (closedNpcId != npcId) return;
            UnsubscribeDialogue();
            if (offersFactionChoice && world != null) world.State.RequestFactionChoice();
            RefreshPrompt();
        }

        private void UnsubscribeDialogue()
        {
            if (_openDialogue == null) return;
            _openDialogue.DialogueClosed -= OnDialogueClosed;
            _openDialogue = null;
        }
    }
}
