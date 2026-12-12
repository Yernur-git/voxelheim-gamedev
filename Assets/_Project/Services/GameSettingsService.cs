using UnityEngine;
using Voxelheim.Audio;
using Voxelheim.Persistence;

namespace Voxelheim.Services
{
    /// <summary>
    /// Scene adapter of <see cref="SettingsSession"/>: loads the settings file from Application.persistentDataPath and
    /// applies them to localization, audio (music/SFX through <see cref="AudioSettingsService"/>, master through
    /// <c>AudioListener.volume</c>), graphics (<see cref="GraphicsApplier"/>) and controls.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameSettingsService : MonoBehaviour
    {
        [SerializeField] private LocalizationProvider localization;
        [SerializeField] private AudioSettingsService audioSettings;
        [SerializeField] private string fileName = SettingsStore.DefaultFileName;
        [SerializeField, Tooltip("Test and preview scenes: keep the settings in a temporary folder, never in the player's file.")]
        private bool temporaryFile;

        /// <summary>Tests: a folder used instead of Application.persistentDataPath (null = the normal rules).</summary>
        public static string DirectoryOverride { get; set; }

        private SettingsSession _session;

        public SettingsSession Session
        {
            get
            {
                if (_session == null)
                {
                    var store = new SettingsStore(new PhysicalFileSystem(), Directory, fileName);
                    _session = new SettingsSession(store, localization != null ? localization.Service : null, ApplyAudio,
                        Languages.FromSystemLanguage(Application.systemLanguage))
                    {
                        ApplyMaster = ApplyMaster,
                        ApplyGraphics = GraphicsApplier.Apply,
                    };
                    _session.Load();
                }

                return _session;
            }
        }

        public SettingsData Current => Session.Current;

        /// <summary>Where the settings file lives (the player's data folder, or a temporary one for tests and previews).</summary>
        public string Directory
        {
            get
            {
                if (!string.IsNullOrEmpty(DirectoryOverride)) return DirectoryOverride;
                if (temporaryFile || IsEditorTestRun()) return System.IO.Path.Combine(Application.temporaryCachePath, "voxelheim-test-settings");
                return Application.persistentDataPath;
            }
        }

        /// <summary>A command-line test run of the editor (-runTests) never writes the real settings file.</summary>
        private static bool IsEditorTestRun()
        {
#if UNITY_EDITOR
            if (_editorTestRun == null)
            {
                _editorTestRun = false;
                foreach (var arg in System.Environment.GetCommandLineArgs())
                {
                    if (string.Equals(arg, "-runTests", System.StringComparison.OrdinalIgnoreCase)) _editorTestRun = true;
                }
            }

            return _editorTestRun.Value;
#else
            return false;
#endif
        }

#if UNITY_EDITOR
        private static bool? _editorTestRun;
#endif

        private void Awake()
        {
            // Load early so the first frame already uses the saved language and volumes.
            _ = Session;
        }

        public void SetLanguage(string language) => Session.SetLanguage(language);
        public void SetMusicVolume(float volume) => Session.SetMusicVolume(volume);
        public void SetSfxVolume(float volume) => Session.SetSfxVolume(volume);
        public void SetMasterVolume(float volume) => Session.SetMasterVolume(volume);
        public void SetGraphicsPreset(int preset) => Session.SetGraphicsPreset(preset);
        public void SetFpsLimit(int fps) => Session.SetFpsLimit(fps);
        public void SetShadowQuality(int quality) => Session.SetShadowQuality(quality);
        public void SetEffectsQuality(int quality) => Session.SetEffectsQuality(quality);
        public void SetCameraSensitivity(float value) => Session.SetCameraSensitivity(value);
        public void SetButtonScale(float value) => Session.SetButtonScale(value);
        public bool Save() => Session.Save();

        private static void ApplyMaster(float master)
        {
            // Edit mode (tests, screenshots): never touch the editor's listener volume.
            if (Application.isPlaying) AudioListener.volume = Mathf.Clamp01(master);
        }

        private void ApplyAudio(float music, float sfx)
        {
            if (audioSettings != null) audioSettings.Apply(music, sfx);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && _session != null) _session.Save();
        }

        private void OnApplicationQuit()
        {
            _session?.Save();
        }
    }
}
