using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Voxelheim.Persistence
{
    /// <summary>
    /// Player settings, stored in their own file (not in the game save). Version 2 (final polish) adds the master
    /// volume, graphics (preset, FPS limit, shadows, effects) and controls (camera sensitivity, mobile button size).
    /// A version 1 file is upgraded on load: its language and volumes are kept, the new fields get their defaults.
    /// </summary>
    [Serializable]
    public sealed class SettingsData
    {
        public const int CurrentVersion = 2;
        public const float DefaultVolume = 0.8f;
        public const float DefaultMasterVolume = 1f;

        /// <summary>Stored in an int field: "use the platform default" (Android: medium, PC: high).</summary>
        public const int PlatformDefault = -1;

        public const int GraphicsLow = 0;
        public const int GraphicsMedium = 1;
        public const int GraphicsHigh = 2;

        /// <summary>FPS limits offered by the settings screen (0 = unlimited, PC only).</summary>
        public const int Fps30 = 30;
        public const int Fps60 = 60;
        public const int FpsUnlimited = 0;

        public const int ShadowsOff = 0;
        public const int ShadowsLow = 1;
        public const int ShadowsHigh = 2;

        public int version = CurrentVersion;

        /// <summary>"en", "ru" or "kk".</summary>
        public string language;

        [Range(0f, 1f)] public float masterVolume = DefaultMasterVolume;
        [Range(0f, 1f)] public float musicVolume = DefaultVolume;
        [Range(0f, 1f)] public float sfxVolume = DefaultVolume;

        /// <summary>0 low, 1 medium, 2 high; <see cref="PlatformDefault"/> until the player picks one.</summary>
        public int graphicsPreset = PlatformDefault;

        /// <summary>30, 60 or 0 (unlimited, PC only); <see cref="PlatformDefault"/> = 60.</summary>
        public int fpsLimit = PlatformDefault;

        /// <summary>0 off, 1 low, 2 high; <see cref="PlatformDefault"/> = from the graphics preset.</summary>
        public int shadowQuality = PlatformDefault;

        /// <summary>0 low, 1 medium, 2 high (<see cref="Voxelheim.Core.GraphicsQuality"/>); <see cref="PlatformDefault"/> = from the preset.</summary>
        public int effectsQuality = PlatformDefault;

        public float cameraSensitivity = Voxelheim.Core.ControlSettings.DefaultCameraSensitivity;
        public float buttonScale = Voxelheim.Core.ControlSettings.DefaultButtonScale;

        public SettingsData Clone() => (SettingsData)MemberwiseClone();

        /// <summary>
        /// Upgrades an older version (v1: no master volume, graphics or controls; their fields keep the defaults),
        /// clamps every value to its range and fills a missing language. Never throws.
        /// </summary>
        public void Sanitize(string defaultLanguage)
        {
            if (version < 2)
            {
                // v1 → v2: JsonUtility left the new fields at their defaults (they were not in the file); make it explicit.
                masterVolume = DefaultMasterVolume;
                graphicsPreset = PlatformDefault;
                fpsLimit = PlatformDefault;
                shadowQuality = PlatformDefault;
                effectsQuality = PlatformDefault;
                cameraSensitivity = Voxelheim.Core.ControlSettings.DefaultCameraSensitivity;
                buttonScale = Voxelheim.Core.ControlSettings.DefaultButtonScale;
            }

            version = CurrentVersion;
            masterVolume = SanitizeVolume(masterVolume, DefaultMasterVolume);
            musicVolume = SanitizeVolume(musicVolume, DefaultVolume);
            sfxVolume = SanitizeVolume(sfxVolume, DefaultVolume);
            graphicsPreset = SanitizeLevel(graphicsPreset, GraphicsHigh);
            shadowQuality = SanitizeLevel(shadowQuality, ShadowsHigh);
            effectsQuality = SanitizeLevel(effectsQuality, Voxelheim.Core.GraphicsQuality.EffectsHigh);
            if (fpsLimit != PlatformDefault && fpsLimit != Fps30 && fpsLimit != Fps60 && fpsLimit != FpsUnlimited) fpsLimit = PlatformDefault;
            cameraSensitivity = SanitizeRange(cameraSensitivity, Voxelheim.Core.ControlSettings.MinCameraSensitivity,
                Voxelheim.Core.ControlSettings.MaxCameraSensitivity, Voxelheim.Core.ControlSettings.DefaultCameraSensitivity);
            buttonScale = SanitizeRange(buttonScale, Voxelheim.Core.ControlSettings.MinButtonScale,
                Voxelheim.Core.ControlSettings.MaxButtonScale, Voxelheim.Core.ControlSettings.DefaultButtonScale);
            if (string.IsNullOrEmpty(language)) language = defaultLanguage;
        }

        /// <summary>The preset in effect: the stored one, or the platform default (mobile: medium, PC: high).</summary>
        public int EffectiveGraphicsPreset(bool mobile) => graphicsPreset == PlatformDefault ? (mobile ? GraphicsMedium : GraphicsHigh) : graphicsPreset;

        /// <summary>The FPS limit in effect: 60 by default; "unlimited" is a PC option (60 on phones).</summary>
        public int EffectiveFpsLimit(bool mobile)
        {
            if (fpsLimit == PlatformDefault) return Fps60;
            return mobile && fpsLimit == FpsUnlimited ? Fps60 : fpsLimit;
        }

        /// <summary>Shadows in effect: the stored choice, or off / low / high for the low / medium / high preset.</summary>
        public int EffectiveShadowQuality(bool mobile) => shadowQuality == PlatformDefault ? EffectiveGraphicsPreset(mobile) : shadowQuality;

        /// <summary>Effects in effect: the stored choice, or the same level as the preset.</summary>
        public int EffectiveEffectsQuality(bool mobile) => effectsQuality == PlatformDefault ? EffectiveGraphicsPreset(mobile) : effectsQuality;

        private static float SanitizeVolume(float value, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp01(value);
        }

        private static int SanitizeLevel(int value, int max) => value == PlatformDefault ? PlatformDefault : Mathf.Clamp(value, 0, max);

        private static float SanitizeRange(float value, float min, float max, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
        }
    }

    /// <summary>Loads and saves <see cref="SettingsData"/> safely (same temp/replace rules as the save file).</summary>
    public sealed class SettingsStore
    {
        public const string DefaultFileName = "voxelheim_settings.json";

        private readonly IFileSystem _fs;

        public SettingsStore(IFileSystem fileSystem, string directory, string fileName = DefaultFileName)
        {
            _fs = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("Empty settings directory.", nameof(directory));
            FilePath = Path.Combine(directory, string.IsNullOrEmpty(fileName) ? DefaultFileName : fileName);
        }

        public string FilePath { get; }

        /// <summary>Never throws: a missing or broken file gives defaults (a broken file is kept aside).</summary>
        public SettingsData Load(string defaultLanguage)
        {
            var defaults = new SettingsData { language = defaultLanguage };
            if (!_fs.FileExists(FilePath)) return defaults;

            try
            {
                var json = _fs.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{", StringComparison.Ordinal))
                {
                    throw new FormatException("not a JSON object");
                }

                var data = JsonUtility.FromJson<SettingsData>(json);
                if (data == null) throw new FormatException("parsed to null");
                data.Sanitize(defaultLanguage);
                return data;
            }
            catch (Exception e)
            {
                var kept = FilePath + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                try
                {
                    if (!_fs.FileExists(kept)) _fs.MoveFile(FilePath, kept);
                }
                catch (Exception moveError)
                {
                    kept = "(could not move: " + moveError.Message + ")";
                }

                Debug.LogWarning($"SettingsStore: settings file is invalid ({e.Message}); using defaults. Old file: {kept}");
                return defaults;
            }
        }

        public bool Save(SettingsData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            try
            {
                var copy = data.Clone();
                copy.Sanitize(data.language);
                SafeFileWriter.Write(_fs, FilePath, JsonUtility.ToJson(copy, true));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SettingsStore: could not save settings: {e.Message}");
                return false;
            }
        }
    }
}
