using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>Resume, Save, Settings, Save and exit to menu.</summary>
    public sealed class PauseScreen : UIScreen
    {
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button mainMenuButton;

        protected override void OnBind()
        {
            Listen(resumeButton, Ui.Resume);
            Listen(saveButton, Ui.SaveFromPause);
            Listen(settingsButton, Ui.OpenSettings);
            Listen(mainMenuButton, Ui.SaveAndExitToMenu);
        }
    }
}
