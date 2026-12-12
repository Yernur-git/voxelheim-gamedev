using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// Title screen over the menu camp: the pixel logo, Continue (only with a valid save), Play / New Game, Settings,
    /// Quit (hidden on phones and WebGL) and the version. Play switches to the race selection at once while the logo and
    /// the buttons fade out through <see cref="UIFadeGhost"/>. No full-screen blocker: clicks outside the buttons reach
    /// the 3D camp.
    /// </summary>
    public sealed class MainMenuScreen : UIScreen
    {
        [SerializeField] private Button newGameButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button quitButton;
        [SerializeField, Tooltip("Logo and buttons: faded out when Play is pressed.")]
        private RectTransform content;
        [SerializeField] private UIFadeGhost fadeGhost;
        [SerializeField] private Text versionText;

        protected override void OnBind()
        {
            Listen(newGameButton, Play);
            Listen(continueButton, Ui.ContinueGame);
            Listen(settingsButton, Ui.OpenSettings);
            Listen(quitButton, Ui.QuitGame);
        }

        protected override void OnShown()
        {
            if (fadeGhost != null) fadeGhost.ReturnNow();
        }

        private void Play()
        {
            if (fadeGhost != null && content != null) fadeGhost.FadeOut(content);
            Ui.BeginNewGame();
        }

        public override void Refresh()
        {
            if (continueButton != null) continueButton.gameObject.SetActive(Ui.HasValidSave);
            if (quitButton != null) quitButton.gameObject.SetActive(Ui.ShowQuitButton);
            if (versionText != null) versionText.text = "v" + Application.version;
        }
    }
}
