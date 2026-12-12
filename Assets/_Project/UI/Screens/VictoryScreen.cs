using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// Victory screen after the Ruins Guardian falls (<see cref="Voxelheim.Core.IWorldProgress.GameCompleted"/>, live event
    /// only): title, a short epilogue, the hero's race, level and faction, "Continue exploring" (back to the HUD) and
    /// "Main menu" (save and exit). Same widgets and look as the death screen; own canvas above the on-screen controls.
    /// </summary>
    public sealed class VictoryScreen : UIScreen
    {
        [SerializeField] private Text summaryText;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button mainMenuButton;

        private readonly StringBuilder _builder = new StringBuilder();

        public Button ContinueButton => continueButton;
        public Button MainMenuButton => mainMenuButton;
        public string SummaryText => summaryText != null ? summaryText.text : string.Empty;

        protected override void OnBind()
        {
            Listen(continueButton, Ui.ContinueExploring);
            Listen(mainMenuButton, Ui.SaveAndExitToMenu);
        }

        public override void Refresh()
        {
            if (summaryText == null) return;
            _builder.Clear();
            var race = Ui.RaceName();
            if (!string.IsNullOrEmpty(race)) _builder.Append(F("ui.victory.race", "Race: {0}", race)).Append('\n');
            if (Ui.Progression != null) _builder.Append(F("ui.victory.level", "Level: {0}", Ui.Progression.Snapshot.Level)).Append('\n');
            var faction = Ui.ChosenFactionName();
            _builder.Append(F("ui.victory.faction", "Faction: {0}", faction ?? L("ui.victory.no_faction", "none")));
            summaryText.text = _builder.ToString();
        }
    }
}
