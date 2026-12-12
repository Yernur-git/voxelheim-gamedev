using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Persistence;
using Voxelheim.Services;

namespace Voxelheim.UI
{
    /// <summary>
    /// One settings window, opened from the main menu and from the pause menu, with five tabs:
    /// Graphics (Low / Medium / High, FPS 30 / 60 / unlimited — unlimited on PC only, shadows, effects),
    /// Sound (master, music, effects), Controls (camera sensitivity, size of the on-screen buttons),
    /// Language (English / Русский / Қазақша) and Save (Continue, Start over, Delete save; both destructive actions
    /// ask for a confirmation first, Delete save only from the main menu). Every change applies at once through
    /// <see cref="GameSettingsService"/>; the file is written on Back.
    /// </summary>
    public sealed class SettingsScreen : UIScreen
    {
        public enum Tab
        {
            Graphics = 0,
            Sound = 1,
            Controls = 2,
            Language = 3,
            Save = 4,
        }

        private enum Pending
        {
            None,
            StartOver,
            DeleteSave,
        }

        [Header("Tabs")]
        [SerializeField] private Button[] tabButtons = new Button[0];
        [SerializeField] private GameObject[] tabSelected = new GameObject[0];
        [SerializeField] private GameObject[] pages = new GameObject[0];

        [Header("Language")]
        [SerializeField] private Button englishButton;
        [SerializeField] private Button russianButton;
        [SerializeField] private Button kazakhButton;
        [SerializeField] private GameObject englishSelected;
        [SerializeField] private GameObject russianSelected;
        [SerializeField] private GameObject kazakhSelected;

        [Header("Sound")]
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private Text masterValue;
        [SerializeField] private Text musicValue;
        [SerializeField] private Text sfxValue;

        [Header("Graphics (low, medium, high / 30, 60, unlimited / off, low, high)")]
        [SerializeField] private Button[] presetButtons = new Button[0];
        [SerializeField] private GameObject[] presetSelected = new GameObject[0];
        [SerializeField] private Button[] fpsButtons = new Button[0];
        [SerializeField] private GameObject[] fpsSelected = new GameObject[0];
        [SerializeField] private Button[] shadowButtons = new Button[0];
        [SerializeField] private GameObject[] shadowSelected = new GameObject[0];
        [SerializeField] private Button[] effectsButtons = new Button[0];
        [SerializeField] private GameObject[] effectsSelected = new GameObject[0];

        [Header("Controls")]
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private Text sensitivityValue;
        [SerializeField] private Slider buttonScaleSlider;
        [SerializeField] private Text buttonScaleValue;

        [Header("Save")]
        [SerializeField] private Button continueButton;
        [SerializeField] private Button startOverButton;
        [SerializeField] private Button deleteSaveButton;
        [SerializeField] private Text saveInfo;
        [SerializeField] private GameObject confirmRoot;
        [SerializeField] private Text confirmText;
        [SerializeField] private Button confirmYes;
        [SerializeField] private Button confirmNo;

        [SerializeField] private Button backButton;

        private static readonly int[] FpsChoices = { SettingsData.Fps30, SettingsData.Fps60, SettingsData.FpsUnlimited };

        private bool _refreshing;
        private Tab _tab = Tab.Graphics;
        private Pending _pending;

        public Tab CurrentTab => _tab;
        public bool IsConfirming => _pending != Pending.None;

        protected override void OnBind()
        {
            for (var i = 0; i < tabButtons.Length; i++)
            {
                var tab = (Tab)i;
                Listen(tabButtons[i], () => ShowTab(tab));
            }

            Listen(englishButton, () => SetLanguage(Languages.English));
            Listen(russianButton, () => SetLanguage(Languages.Russian));
            Listen(kazakhButton, () => SetLanguage(Languages.Kazakh));
            Listen(backButton, Back);

            for (var i = 0; i < presetButtons.Length; i++)
            {
                var value = i;
                Listen(presetButtons[i], () => Change(s => s.SetGraphicsPreset(value)));
            }

            for (var i = 0; i < fpsButtons.Length && i < FpsChoices.Length; i++)
            {
                var value = FpsChoices[i];
                Listen(fpsButtons[i], () => Change(s => s.SetFpsLimit(value)));
            }

            for (var i = 0; i < shadowButtons.Length; i++)
            {
                var value = i;
                Listen(shadowButtons[i], () => Change(s => s.SetShadowQuality(value)));
            }

            for (var i = 0; i < effectsButtons.Length; i++)
            {
                var value = i;
                Listen(effectsButtons[i], () => Change(s => s.SetEffectsQuality(value)));
            }

            AddSlider(masterSlider, v => Ui.Settings?.SetMasterVolume(v));
            AddSlider(musicSlider, v => Ui.Settings?.SetMusicVolume(v));
            AddSlider(sfxSlider, v => Ui.Settings?.SetSfxVolume(v));
            AddSlider(sensitivitySlider, v => Ui.Settings?.SetCameraSensitivity(v));
            AddSlider(buttonScaleSlider, v => Ui.Settings?.SetButtonScale(v));

            Listen(continueButton, () =>
            {
                Ui.CloseSettings();
                Ui.ContinueGame();
            });
            Listen(startOverButton, () => Ask(Pending.StartOver));
            Listen(deleteSaveButton, () => Ask(Pending.DeleteSave));
            Listen(confirmYes, Confirm);
            Listen(confirmNo, Cancel);
        }

        private void AddSlider(Slider slider, System.Action<float> apply)
        {
            if (slider == null) return;
            slider.onValueChanged.AddListener(v =>
            {
                if (_refreshing) return;
                apply(v);
                RefreshValues();
            });
        }

        protected override void OnShown()
        {
            _pending = Pending.None;
            // From the pause menu the most likely wish is sound or graphics; the save tab opens only on request.
            if (_tab == Tab.Save && Ui.IsInGameSettings) _tab = Tab.Graphics;
        }

        public void ShowTab(Tab tab)
        {
            _tab = tab;
            _pending = Pending.None;
            Refresh();
        }

        private void Change(System.Action<GameSettingsService> change)
        {
            if (Ui.Settings == null) return;
            change(Ui.Settings);
            Refresh();
        }

        private void SetLanguage(string language)
        {
            if (Ui.Settings != null) Ui.Settings.SetLanguage(language);
            else Ui.Localization?.SetLanguage(language);
            Refresh();
        }

        private void Back()
        {
            if (_pending != Pending.None)
            {
                Cancel();
                return;
            }

            Ui.CloseSettings();
        }

        // ---- save tab ------------------------------------------------------------------------------

        private void Ask(Pending action)
        {
            if (action == Pending.DeleteSave && !Ui.CanDeleteSave) return;
            _pending = action;
            Refresh();
        }

        /// <summary>The confirmation's "Yes": runs the pending destructive action.</summary>
        public void Confirm()
        {
            var action = _pending;
            _pending = Pending.None;
            switch (action)
            {
                case Pending.StartOver:
                    Ui.StartOver();
                    return;
                case Pending.DeleteSave:
                    Ui.DeleteSave();
                    break;
            }

            Refresh();
        }

        public void Cancel()
        {
            _pending = Pending.None;
            Refresh();
        }

        /// <summary>Tests and previews: the save tab buttons without clicking.</summary>
        public void RequestDeleteSave() => Ask(Pending.DeleteSave);

        public void RequestStartOver() => Ask(Pending.StartOver);

        // ---- refresh --------------------------------------------------------------------------------

        public override void Refresh()
        {
            _refreshing = true;
            for (var i = 0; i < pages.Length; i++)
                if (pages[i] != null) pages[i].SetActive(i == (int)_tab);
            for (var i = 0; i < tabSelected.Length; i++)
                if (tabSelected[i] != null) tabSelected[i].SetActive(i == (int)_tab);

            var service = Ui.Settings;
            var data = service != null ? service.Current : null;
            if (masterSlider != null) masterSlider.SetValueWithoutNotify(data?.masterVolume ?? SettingsData.DefaultMasterVolume);
            if (musicSlider != null) musicSlider.SetValueWithoutNotify(data?.musicVolume ?? 1f);
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(data?.sfxVolume ?? 1f);
            if (sensitivitySlider != null)
            {
                sensitivitySlider.minValue = ControlSettings.MinCameraSensitivity;
                sensitivitySlider.maxValue = ControlSettings.MaxCameraSensitivity;
                sensitivitySlider.SetValueWithoutNotify(data?.cameraSensitivity ?? ControlSettings.DefaultCameraSensitivity);
            }

            if (buttonScaleSlider != null)
            {
                buttonScaleSlider.minValue = ControlSettings.MinButtonScale;
                buttonScaleSlider.maxValue = ControlSettings.MaxButtonScale;
                buttonScaleSlider.SetValueWithoutNotify(data?.buttonScale ?? ControlSettings.DefaultButtonScale);
            }

            RefreshValues();

            var session = service != null ? service.Session : null;
            var mobile = session?.IsMobile ?? Application.isMobilePlatform;
            Choose(presetSelected, session?.GraphicsPreset ?? SettingsData.GraphicsHigh);
            var fps = session?.FpsLimit ?? SettingsData.Fps60;
            Choose(fpsSelected, fps == SettingsData.Fps30 ? 0 : fps == SettingsData.FpsUnlimited ? 2 : 1);
            if (fpsButtons.Length > 2 && fpsButtons[2] != null) fpsButtons[2].gameObject.SetActive(!mobile); // unlimited: PC only
            Choose(shadowSelected, session?.ShadowQuality ?? SettingsData.ShadowsHigh);
            Choose(effectsSelected, session?.EffectsQuality ?? GraphicsQuality.EffectsHigh);

            var language = Ui.CurrentLanguage;
            if (englishSelected != null) englishSelected.SetActive(language == Languages.English);
            if (russianSelected != null) russianSelected.SetActive(language == Languages.Russian);
            if (kazakhSelected != null) kazakhSelected.SetActive(language == Languages.Kazakh);

            RefreshSave();
            _refreshing = false;
        }

        private void RefreshSave()
        {
            var inGame = Ui.IsInGameSettings;
            if (continueButton != null) continueButton.gameObject.SetActive(!inGame && Ui.HasValidSave);
            if (deleteSaveButton != null)
            {
                deleteSaveButton.gameObject.SetActive(!inGame);
                SetInteractable(deleteSaveButton, Ui.CanDeleteSave);
            }

            if (saveInfo != null)
                saveInfo.text = inGame ? L("ui.settings.save_info_game", "Start over ends this game; your last save stays until a new hero is created.")
                    : Ui.HasValidSave ? L("ui.settings.save_info_ok", "A saved game was found.")
                    : Ui.CanDeleteSave ? L("ui.settings.save_info_broken", "The save file is damaged. It is kept until you delete it.")
                    : L("ui.settings.save_info_none", "No saved game yet.");

            if (confirmRoot != null) confirmRoot.SetActive(_pending != Pending.None);
            if (confirmText != null)
                confirmText.text = _pending == Pending.DeleteSave
                    ? L("ui.settings.confirm_delete", "Delete the saved game? This cannot be undone.")
                    : L("ui.settings.confirm_start_over", "Start a new game? Progress since your last save will be lost.");
        }

        private void RefreshValues()
        {
            var data = Ui.Settings != null ? Ui.Settings.Current : null;
            Percent(masterValue, data?.masterVolume ?? SettingsData.DefaultMasterVolume);
            Percent(musicValue, data?.musicVolume ?? 1f);
            Percent(sfxValue, data?.sfxVolume ?? 1f);
            Percent(sensitivityValue, data?.cameraSensitivity ?? ControlSettings.DefaultCameraSensitivity);
            Percent(buttonScaleValue, data?.buttonScale ?? ControlSettings.DefaultButtonScale);
        }

        private static void Choose(GameObject[] marks, int index)
        {
            for (var i = 0; i < marks.Length; i++)
                if (marks[i] != null) marks[i].SetActive(i == index);
        }

        private static void Percent(Text text, float value)
        {
            if (text != null) text.text = UINumbers.Get(Mathf.RoundToInt(value * 100f)) + "%";
        }
    }
}
