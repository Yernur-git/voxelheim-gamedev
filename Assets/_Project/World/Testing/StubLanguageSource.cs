using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Test stand-in for UI &amp; Services' <see cref="ILanguageSource"/> (the real one is LocalizationProvider). Switch the
    /// language from a test or the context menu.
    /// </summary>
    public sealed class StubLanguageSource : MonoBehaviour, ILanguageSource
    {
        [SerializeField] private string language = LanguageCodes.English;

        public string Language => language;
        public event Action<string> LanguageChanged;

        /// <summary>Sets a supported code and raises <see cref="LanguageChanged"/> when it changed. False for an unknown code.</summary>
        public bool SetLanguage(string code)
        {
            if (!LanguageCodes.IsSupported(code)) return false;
            if (code == language) return true;
            language = code;
            LanguageChanged?.Invoke(code);
            return true;
        }

        [ContextMenu("Language: English")] private void English() => SetLanguage(LanguageCodes.English);
        [ContextMenu("Language: Russian")] private void Russian() => SetLanguage(LanguageCodes.Russian);
        [ContextMenu("Language: Kazakh")] private void Kazakh() => SetLanguage(LanguageCodes.Kazakh);
    }
}
