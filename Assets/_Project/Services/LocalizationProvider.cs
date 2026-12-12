using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Services
{
    /// <summary>
    /// Scene holder of the <see cref="LocalizationService"/>. Created lazily on first access, so
    /// components may use it from Awake/OnEnable in any order. Wire it by inspector reference.
    /// Also the game's <see cref="ILanguageSource"/>: other systems (Player's mobile labels, World's labels) wire an
    /// <c>InterfaceRef&lt;ILanguageSource&gt;</c> to this component and follow the selected language.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalizationProvider : MonoBehaviour, ILanguageSource
    {
        [SerializeField] private string startLanguage = Languages.English;

        private LocalizationService _service;

        public LocalizationService Service
        {
            get
            {
                if (_service == null)
                {
                    _service = new LocalizationService();
                    var tables = _service.LoadAllFromResources();
                    if (tables == 0) Debug.LogWarning("Localization: no tables found in Resources/Localization.", this);
                    _service.SetLanguage(startLanguage);
                }

                return _service;
            }
        }

        /// <summary><see cref="ILanguageSource"/>: the current language code ("en", "ru" or "kk").</summary>
        public string Language => Service.Language;

        /// <summary><see cref="ILanguageSource"/>: forwards <see cref="LocalizationService.LanguageChanged"/>.</summary>
        public event Action<string> LanguageChanged
        {
            add => Service.LanguageChanged += value;
            remove
            {
                if (_service != null) _service.LanguageChanged -= value;
            }
        }
    }
}
