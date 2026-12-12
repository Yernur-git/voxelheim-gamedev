using System;

namespace Voxelheim.Core
{
    /// <summary>Language codes used by every localization table ("en", "ru", "kk").</summary>
    public static class LanguageCodes
    {
        public const string English = "en";
        public const string Russian = "ru";
        public const string Kazakh = "kk";

        public static bool IsSupported(string code)
        {
            return code == English || code == Russian || code == Kazakh;
        }
    }

    /// <summary>
    /// The language the player selected. Implemented by UI &amp; Services (settings + localization service);
    /// read by every system that shows its own text (Player's mobile labels, World's labels), so they never
    /// guess the language from the OS (Unity cannot detect Kazakh).
    /// </summary>
    public interface ILanguageSource
    {
        /// <summary>One of <see cref="LanguageCodes"/>.</summary>
        string Language { get; }

        /// <summary>Raised with the new code after the language changed.</summary>
        event Action<string> LanguageChanged;
    }
}
