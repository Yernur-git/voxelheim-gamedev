using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Services;

namespace Voxelheim.UI
{
    /// <summary>
    /// Shows a localized string in a uGUI <see cref="Text"/> and updates it when the language changes.
    /// The provider is either assigned in the inspector or pushed by <see cref="GameUIController"/>.
    /// Missing keys show the English fallback text, then the key.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class LocalizedText : MonoBehaviour
    {
        [SerializeField] private LocalizationProvider provider;
        [SerializeField] private string key;
        [SerializeField, TextArea, Tooltip("English text shown when the key is missing.")]
        private string fallback;

        private Text _text;
        private LocalizationService _service;

        public string Key => key;
        public Text Target => _text != null ? _text : (_text = GetComponent<Text>());

        private void OnEnable()
        {
            if (provider != null) Bind(provider);
            else if (_service != null) Refresh();
        }

        private void OnDisable()
        {
            if (_service != null) _service.LanguageChanged -= OnLanguageChanged;
            _subscribed = false;
        }

        private bool _subscribed;

        /// <summary>Connects to a provider (idempotent) and refreshes the text.</summary>
        public void Bind(LocalizationProvider newProvider)
        {
            if (newProvider == null) return;
            provider = newProvider;
            Bind(newProvider.Service);
        }

        public void Bind(LocalizationService service)
        {
            if (service == null) return;
            if (_service != service)
            {
                if (_service != null && _subscribed) _service.LanguageChanged -= OnLanguageChanged;
                _subscribed = false;
                _service = service;
            }

            if (!_subscribed)
            {
                _service.LanguageChanged += OnLanguageChanged;
                _subscribed = true;
            }

            Refresh();
        }

        public void SetKey(string newKey, string newFallback = null)
        {
            key = newKey;
            if (newFallback != null) fallback = newFallback;
            Refresh();
        }

        public void Refresh()
        {
            var target = Target;
            if (target == null) return;
            target.text = _service != null ? _service.Get(key, fallback) : (string.IsNullOrEmpty(fallback) ? key : fallback);
        }

        private void OnLanguageChanged(string _) => Refresh();

        private void OnDestroy()
        {
            if (_service != null && _subscribed) _service.LanguageChanged -= OnLanguageChanged;
        }
    }
}
