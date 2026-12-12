using System;
using Voxelheim.Core;
using Voxelheim.Persistence;

namespace Voxelheim.Services
{
    /// <summary>
    /// Plain C# settings logic: loads <see cref="SettingsData"/>, applies language, volumes, graphics and controls, and
    /// saves them. The audio callback receives (music, sfx) in 0..1; the master volume, the graphics (preset, FPS limit,
    /// shadows) go to <see cref="ApplyMaster"/> / <see cref="ApplyGraphics"/> (set by the scene service). Effects quality
    /// (<see cref="GraphicsQuality"/>) and controls (<see cref="ControlSettings"/>) are Core statics applied here.
    /// </summary>
    public sealed class SettingsSession
    {
        private readonly SettingsStore _store;
        private readonly LocalizationService _localization;
        private readonly Action<float, float> _applyAudio;
        private readonly string _defaultLanguage;

        public SettingsSession(SettingsStore store, LocalizationService localization, Action<float, float> applyAudio,
            string defaultLanguage = Languages.English)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _localization = localization;
            _applyAudio = applyAudio;
            _defaultLanguage = Languages.IsSupported(defaultLanguage) ? defaultLanguage : Languages.English;
            Current = new SettingsData { language = _defaultLanguage };
        }

        public SettingsData Current { get; private set; }
        public bool IsDirty { get; private set; }

        /// <summary>Phone/tablet rules (default presets, no "unlimited" FPS). Default: <c>Application.isMobilePlatform</c>.</summary>
        public bool IsMobile { get; set; } = UnityEngine.Application.isMobilePlatform;

        /// <summary>Master volume 0..1 (the scene service sets <c>AudioListener.volume</c>).</summary>
        public Action<float> ApplyMaster { get; set; }

        /// <summary>(preset 0..2, FPS limit 30/60/0, shadow quality 0..2), already resolved for the platform.</summary>
        public Action<int, int, int> ApplyGraphics { get; set; }

        public int GraphicsPreset => Current.EffectiveGraphicsPreset(IsMobile);
        public int FpsLimit => Current.EffectiveFpsLimit(IsMobile);
        public int ShadowQuality => Current.EffectiveShadowQuality(IsMobile);
        public int EffectsQuality => Current.EffectiveEffectsQuality(IsMobile);

        public event Action<SettingsData> Changed;

        public void Load()
        {
            Current = _store.Load(_defaultLanguage);
            if (!Languages.IsSupported(Current.language)) Current.language = _defaultLanguage;
            IsDirty = false;
            Apply();
        }

        public void SetLanguage(string language)
        {
            if (!Languages.IsSupported(language) || language == Current.language) return;
            Current.language = language;
            MarkChanged();
        }

        public void SetMusicVolume(float volume)
        {
            volume = Clamp01(volume);
            if (Math.Abs(volume - Current.musicVolume) < 0.0001f) return;
            Current.musicVolume = volume;
            MarkChanged();
        }

        public void SetSfxVolume(float volume)
        {
            volume = Clamp01(volume);
            if (Math.Abs(volume - Current.sfxVolume) < 0.0001f) return;
            Current.sfxVolume = volume;
            MarkChanged();
        }

        public void SetMasterVolume(float volume)
        {
            volume = Clamp01(volume);
            if (Math.Abs(volume - Current.masterVolume) < 0.0001f) return;
            Current.masterVolume = volume;
            MarkChanged();
        }

        /// <summary>Low / medium / high. Shadows and effects follow the preset until the player changes them.</summary>
        public void SetGraphicsPreset(int preset)
        {
            preset = Clamp(preset, SettingsData.GraphicsLow, SettingsData.GraphicsHigh);
            if (preset == Current.graphicsPreset) return;
            Current.graphicsPreset = preset;
            Current.shadowQuality = SettingsData.PlatformDefault;
            Current.effectsQuality = SettingsData.PlatformDefault;
            MarkChanged();
        }

        /// <summary>30, 60 or 0 (unlimited; PC only, phones keep 60).</summary>
        public void SetFpsLimit(int fps)
        {
            if (fps != SettingsData.Fps30 && fps != SettingsData.Fps60 && fps != SettingsData.FpsUnlimited) return;
            if (IsMobile && fps == SettingsData.FpsUnlimited) fps = SettingsData.Fps60;
            if (fps == Current.fpsLimit) return;
            Current.fpsLimit = fps;
            MarkChanged();
        }

        public void SetShadowQuality(int quality)
        {
            quality = Clamp(quality, SettingsData.ShadowsOff, SettingsData.ShadowsHigh);
            if (quality == Current.shadowQuality) return;
            Current.shadowQuality = quality;
            MarkChanged();
        }

        public void SetEffectsQuality(int quality)
        {
            quality = Clamp(quality, GraphicsQuality.EffectsLow, GraphicsQuality.EffectsHigh);
            if (quality == Current.effectsQuality) return;
            Current.effectsQuality = quality;
            MarkChanged();
        }

        public void SetCameraSensitivity(float value)
        {
            if (float.IsNaN(value)) return;
            value = Math.Max(ControlSettings.MinCameraSensitivity, Math.Min(ControlSettings.MaxCameraSensitivity, value));
            if (Math.Abs(value - Current.cameraSensitivity) < 0.0001f) return;
            Current.cameraSensitivity = value;
            MarkChanged();
        }

        public void SetButtonScale(float value)
        {
            if (float.IsNaN(value)) return;
            value = Math.Max(ControlSettings.MinButtonScale, Math.Min(ControlSettings.MaxButtonScale, value));
            if (Math.Abs(value - Current.buttonScale) < 0.0001f) return;
            Current.buttonScale = value;
            MarkChanged();
        }

        /// <summary>Back to the default graphics, sound and controls (the language stays).</summary>
        public void ResetToDefaults()
        {
            var language = Current.language;
            Current = new SettingsData { language = language };
            MarkChanged();
        }

        /// <summary>Writes the file when something changed (or when forced).</summary>
        public bool Save(bool force = false)
        {
            if (!IsDirty && !force) return true;
            var ok = _store.Save(Current);
            if (ok) IsDirty = false;
            return ok;
        }

        private void MarkChanged()
        {
            IsDirty = true;
            Apply();
            Changed?.Invoke(Current);
        }

        /// <summary>Applies every setting again (e.g. after the scene service set its callbacks).</summary>
        public void Apply()
        {
            _localization?.SetLanguage(Current.language);
            _applyAudio?.Invoke(Current.musicVolume, Current.sfxVolume);
            ApplyMaster?.Invoke(Current.masterVolume);
            ApplyGraphics?.Invoke(GraphicsPreset, FpsLimit, ShadowQuality);
            GraphicsQuality.Apply(EffectsQuality, GraphicsQuality.DetailDensityForTier(GraphicsPreset));
            ControlSettings.Apply(Current.cameraSensitivity, Current.buttonScale);
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            return value < 0f ? 0f : value > 1f ? 1f : value;
        }
    }
}
