using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Voxelheim.Persistence;

namespace Voxelheim.Services
{
    /// <summary>
    /// Applies the graphics settings at runtime: the preset selects the quality level named "Low", "Medium" or "High"
    /// (each with its own URP asset, see the UI's GraphicsTiersBuilder). A shadow choice that differs from the preset's
    /// own shadows runs on a runtime copy of that level's URP asset (never on the asset on disk). FPS limit:
    /// <c>Application.targetFrameRate</c> with <c>vSyncCount = 0</c>. In the editor the original quality level and
    /// pipelines are restored when play mode ends; in edit mode (tests, builders) nothing is changed. Low also turns bloom
    /// off through a runtime volume.
    /// </summary>
    public static class GraphicsApplier
    {
        public static readonly string[] LevelNames = { "Low", "Medium", "High" };

        private static readonly Dictionary<int, RenderPipelineAsset> OriginalPipelines = new Dictionary<int, RenderPipelineAsset>();
        private static int _originalLevel = -1;
        private static UniversalRenderPipelineAsset _clone;
        private static int _cloneLevel = -1;

        public static int AppliedPreset { get; private set; } = -1;
        public static int AppliedShadows { get; private set; } = -1;
        public static int AppliedFps { get; private set; } = -1;

        /// <summary>The shadow quality a preset has by itself: off / low / high.</summary>
        public static int PresetShadows(int preset) => Mathf.Clamp(preset, SettingsData.ShadowsOff, SettingsData.ShadowsHigh);

        /// <summary>Index of the quality level of a preset, or -1 when the level does not exist.</summary>
        public static int LevelIndex(int preset)
        {
            var name = LevelNames[Mathf.Clamp(preset, 0, LevelNames.Length - 1)];
            var names = QualitySettings.names;
            for (var i = 0; i < names.Length; i++)
                if (names[i] == name) return i;
            return -1;
        }

        public static void Apply(int preset, int fps, int shadows)
        {
            AppliedPreset = preset;
            AppliedShadows = shadows;
            AppliedFps = fps;
            if (!Application.isPlaying) return;

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fps <= 0 ? -1 : fps;

            ApplyPostProcessing(preset);
            var level = LevelIndex(preset);
            if (level < 0) return;
            Capture();
            if (QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);

            var levelAsset = OriginalPipelines.TryGetValue(level, out var own) ? own as UniversalRenderPipelineAsset : null;
            if (levelAsset == null) levelAsset = QualitySettings.GetRenderPipelineAssetAt(level) as UniversalRenderPipelineAsset;
            if (levelAsset == null) return;

            if (shadows == PresetShadows(preset))
            {
                // Only undo our own runtime copy: re-assigning a pipeline rebuilds the renderer (and the GPU resident
                // drawer) and must never happen while a scene loads for nothing.
                if (_clone != null && QualitySettings.renderPipeline == _clone)
                {
                    QualitySettings.renderPipeline = levelAsset;
                    Object.Destroy(_clone);
                    _clone = null;
                    _cloneLevel = -1;
                }

                return;
            }

            // The same runtime copy is already in use (e.g. the settings are applied again when a scene loads).
            if (_clone != null && _cloneLevel == level && _cloneShadows == shadows && QualitySettings.renderPipeline == _clone) return;

            // A different shadow choice: a runtime copy. Shadows on a level whose asset has none start from Medium's asset.
            var source = levelAsset;
            if (shadows > SettingsData.ShadowsOff && !levelAsset.supportsMainLightShadows)
            {
                var medium = LevelIndex(SettingsData.GraphicsMedium);
                if (medium >= 0 && OriginalPipelines.TryGetValue(medium, out var m) && m is UniversalRenderPipelineAsset mediumAsset) source = mediumAsset;
            }

            if (_clone != null) Object.Destroy(_clone);
            _clone = Object.Instantiate(source);
            _clone.name = source.name + " (runtime shadows)";
            _cloneLevel = level;
            _cloneShadows = shadows;
            _clone.renderScale = levelAsset.renderScale;
            _clone.supportsHDR = levelAsset.supportsHDR;
            _clone.shadowDistance = shadows <= SettingsData.ShadowsOff ? 0f : shadows == SettingsData.ShadowsLow ? 30f : 50f;
            _clone.shadowCascadeCount = shadows >= SettingsData.ShadowsHigh ? 2 : 1;
            _clone.mainLightShadowmapResolution = shadows >= SettingsData.ShadowsHigh ? 2048 : 1024;
            QualitySettings.renderPipeline = _clone;
        }

        private static Volume _lowPost;
        private static int _cloneShadows = -1;

        /// <summary>
        /// Low tier: minimal post-processing — a runtime global volume (top priority) switches bloom off; other tiers keep
        /// the scene's own profile untouched.
        /// </summary>
        private static void ApplyPostProcessing(int preset)
        {
            var low = preset <= SettingsData.GraphicsLow;
            if (!low)
            {
                if (_lowPost != null) _lowPost.enabled = false;
                return;
            }

            if (_lowPost == null)
            {
                var go = new GameObject("GraphicsTier_LowPost") { hideFlags = HideFlags.DontSave };
                Object.DontDestroyOnLoad(go);
                _lowPost = go.AddComponent<Volume>();
                _lowPost.isGlobal = true;
                _lowPost.priority = 1000f;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.hideFlags = HideFlags.DontSave;
                var bloom = profile.Add<Bloom>(true);
                bloom.intensity.Override(0f);
                _lowPost.sharedProfile = profile;
            }

            _lowPost.enabled = true;
        }

        private static void Capture()
        {
            if (_originalLevel >= 0) return;
            _originalLevel = QualitySettings.GetQualityLevel();
            for (var i = 0; i < QualitySettings.names.Length; i++) OriginalPipelines[i] = QualitySettings.GetRenderPipelineAssetAt(i);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
#endif
        }

        /// <summary>Puts the original level and pipelines back (editor play mode exit).</summary>
        public static void Restore()
        {
            if (_originalLevel < 0) return;
            if (_cloneLevel >= 0 && OriginalPipelines.TryGetValue(_cloneLevel, out var own))
            {
                if (QualitySettings.GetQualityLevel() != _cloneLevel) QualitySettings.SetQualityLevel(_cloneLevel, false);
                QualitySettings.renderPipeline = own;
            }

            if (QualitySettings.GetQualityLevel() != _originalLevel) QualitySettings.SetQualityLevel(_originalLevel, true);
            if (OriginalPipelines.TryGetValue(_originalLevel, out var original) && QualitySettings.renderPipeline != original)
                QualitySettings.renderPipeline = original;
            if (_clone != null) Object.DestroyImmediate(_clone);
            _clone = null;
            if (_lowPost != null)
            {
                Object.DestroyImmediate(_lowPost.sharedProfile);
                Object.DestroyImmediate(_lowPost.gameObject);
            }

            _lowPost = null;
            _cloneLevel = -1;
            _cloneShadows = -1;
            _originalLevel = -1;
            OriginalPipelines.Clear();
        }

#if UNITY_EDITOR
        private static void OnPlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            if (change != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Restore();
        }
#endif
    }
}
