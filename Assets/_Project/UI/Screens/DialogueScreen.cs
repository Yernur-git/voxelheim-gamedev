using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// NPC conversation panel at the bottom of the screen (<see cref="Voxelheim.Core.IDialogueScreen"/>): speaker name,
    /// the current line, "2 / 4" and a Next button that becomes Close on the last line. A tap anywhere, Interact or
    /// Submit also advance (<see cref="GameUIController.AdvanceDialogue"/>). World decides what is said; the panel only
    /// shows the lines. Own canvas above the on-screen controls, like the inventory window.
    /// </summary>
    public sealed class DialogueScreen : UIScreen
    {
        [SerializeField] private Text speakerText;
        [SerializeField] private Text lineText;
        [SerializeField] private Text progressText;
        [SerializeField] private Button nextButton;
        [SerializeField] private Text nextButtonText;
        [SerializeField, Tooltip("Full-screen catcher: a tap anywhere advances.")]
        private Button tapCatcher;

        public Button NextButton => nextButton;
        public Button TapCatcher => tapCatcher;
        public string SpeakerText => speakerText != null ? speakerText.text : string.Empty;
        public string LineText => lineText != null ? lineText.text : string.Empty;
        public string NextLabel => nextButtonText != null ? nextButtonText.text : string.Empty;

        protected override void OnBind()
        {
            Listen(nextButton, Ui.AdvanceDialogue);
            Listen(tapCatcher, Ui.AdvanceDialogue);
        }

        public override void Refresh()
        {
            var dialogue = Ui.CurrentDialogue;
            var count = dialogue != null ? dialogue.Lines.Count : 0;
            var index = Mathf.Clamp(Ui.DialogueLineIndex, 0, Mathf.Max(0, count - 1));
            var line = count > 0 ? dialogue.Lines[index] : default;

            var hasSpeaker = !string.IsNullOrEmpty(line.SpeakerKey);
            if (speakerText != null)
            {
                speakerText.gameObject.SetActive(hasSpeaker);
                speakerText.text = hasSpeaker ? L(line.SpeakerKey, line.SpeakerKey) : string.Empty;
            }

            if (lineText != null) lineText.text = string.IsNullOrEmpty(line.TextKey) ? string.Empty : L(line.TextKey, line.TextKey);
            if (progressText != null) progressText.text = count > 1 ? F("ui.dialogue.progress", "{0} / {1}", index + 1, count) : string.Empty;
            var last = index >= count - 1;
            if (nextButtonText != null) nextButtonText.text = last ? L("ui.dialogue.close", "Close") : L("ui.dialogue.next", "Next");

            // A clicked button stays selected in the EventSystem; Submit would then click it and advance twice.
            var events = EventSystem.current;
            if (events != null && Application.isPlaying) events.SetSelectedGameObject(null);
        }
    }
}
