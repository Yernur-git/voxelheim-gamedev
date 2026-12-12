using System;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Localizes the mobile control labels from the <c>ui.mobile_controls.*</c> keys of Player &amp; Combat's
    /// own table (<see cref="PlayerLocalizationTable"/>). The text stored in the prefab is the English fallback.
    /// The language comes from the game's <see cref="ILanguageSource"/> (UI &amp; Services) when it is wired: the labels
    /// follow <see cref="ILanguageSource.Language"/> and switch on <see cref="ILanguageSource.LanguageChanged"/>.
    /// Without a source (test scenes) the stage-2 behaviour stays: <see cref="SetLanguage"/>, else the system language
    /// (English or Russian; Unity cannot detect Kazakh).
    /// </summary>
    public sealed class MobileControlLabels : MonoBehaviour
    {
        [Serializable]
        public struct Label
        {
            public Text text;
            public string key;
            [Tooltip("Shown when the key is missing from the table.")]
            public string fallback;
        }

        [SerializeField] private Label[] labels = Array.Empty<Label>();
        [SerializeField, Tooltip("UI & Services' language source (LocalizationProvider). Empty = the field below.")]
        private InterfaceRef<ILanguageSource> languageSource;
        [SerializeField, Tooltip("Used only without a language source: en, ru or kk. Empty = from the system language.")]
        private string language;

        private ILanguageSource _source;
        private ILanguageSource _subscribed;
        private bool _resolved;

        public string Language
        {
            get
            {
                Resolve();
                if (_source != null && LanguageCodes.IsSupported(_source.Language)) return _source.Language;
                return string.IsNullOrEmpty(language)
                    ? PlayerLocalizationTable.FromSystemLanguage(Application.systemLanguage)
                    : PlayerLocalizationTable.Normalize(language);
            }
        }

        public Label[] Labels => labels;

        private void OnEnable()
        {
            Resolve();
            Subscribe();
            Apply();
        }

        private void OnDisable() => Unsubscribe();

        /// <summary>Explicit wiring (tests, runtime spawning). Replaces the inspector reference; null = no source.</summary>
        public void SetLanguageSource(ILanguageSource source)
        {
            Unsubscribe();
            _source = source;
            _resolved = true;
            if (isActiveAndEnabled || !Application.isPlaying) Subscribe();
            Apply();
        }

        /// <summary>Language used while no <see cref="ILanguageSource"/> is wired (a wired source wins).</summary>
        public void SetLanguage(string code)
        {
            language = PlayerLocalizationTable.Normalize(code);
            Apply();
        }

        public void Apply()
        {
            if (labels == null) return;
            var lang = Language;
            foreach (var label in labels)
            {
                if (label.text == null) continue;
                label.text.text = PlayerLocalizationTable.Get(label.key, lang,
                    string.IsNullOrEmpty(label.fallback) ? label.text.text : label.fallback);
            }
        }

        private void Resolve()
        {
            if (_resolved) return;
            _source = languageSource.Value;
            _resolved = true;
        }

        private void Subscribe()
        {
            if (_source == null || ReferenceEquals(_subscribed, _source)) return;
            Unsubscribe();
            _source.LanguageChanged += OnLanguageChanged;
            _subscribed = _source;
        }

        private void Unsubscribe()
        {
            if (_subscribed == null) return;
            _subscribed.LanguageChanged -= OnLanguageChanged;
            _subscribed = null;
        }

        private void OnLanguageChanged(string _) => Apply();
    }
}
