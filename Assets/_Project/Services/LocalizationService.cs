using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Voxelheim.Services
{
    /// <summary>Supported language codes.</summary>
    public static class Languages
    {
        public const string English = "en";
        public const string Russian = "ru";
        public const string Kazakh = "kk";

        public static readonly string[] All = { English, Russian, Kazakh };

        public static bool IsSupported(string code) => Array.IndexOf(All, code) >= 0;

        public static string FromSystemLanguage(SystemLanguage language)
        {
            // Unity has no SystemLanguage for Kazakh; Kazakh-locale phones usually report Russian or English.
            return language == SystemLanguage.Russian ? Russian : English;
        }
    }

    [Serializable]
    public sealed class LocalizationEntry
    {
        public string key;
        public string en;
        public string ru;
        public string kk;

        public string Get(string language)
        {
            switch (language)
            {
                case Languages.Russian: return ru;
                case Languages.Kazakh: return kk;
                default: return en;
            }
        }
    }

    /// <summary>JSON format of Resources/Localization/*.json: {"entries":[{"key":..,"en":..,"ru":..,"kk":..}]}.</summary>
    [Serializable]
    public sealed class LocalizationTable
    {
        public List<LocalizationEntry> entries = new List<LocalizationEntry>();
    }

    /// <summary>
    /// Plain C# string table for en/ru/kk. Lookup falls back to English, then to the given
    /// fallback text, then to the key itself.
    /// </summary>
    public sealed class LocalizationService
    {
        public const string ResourcesFolder = "Localization";

        private readonly Dictionary<string, LocalizationEntry> _entries = new Dictionary<string, LocalizationEntry>();
        private string _language = Languages.English;

        public event Action<string> LanguageChanged;

        public string Language => _language;
        public int Count => _entries.Count;
        public IEnumerable<string> Keys => _entries.Keys;

        /// <summary>Culture for number formatting of the current language.</summary>
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <summary>Adds all entries of one JSON table. Returns the number of entries, or -1 if the JSON is invalid.</summary>
        public int AddTableJson(string json, string sourceName)
        {
            LocalizationTable table;
            try
            {
                table = JsonUtility.FromJson<LocalizationTable>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Localization: '{sourceName}' is not valid JSON: {e.Message}");
                return -1;
            }

            if (table?.entries == null)
            {
                Debug.LogWarning($"Localization: '{sourceName}' has no 'entries' list.");
                return -1;
            }

            var added = 0;
            foreach (var entry in table.entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.key)) continue;
                if (_entries.TryGetValue(entry.key, out var existing) && !SameText(existing, entry))
                {
                    Debug.LogWarning($"Localization: key '{entry.key}' from '{sourceName}' overrides an earlier different text.");
                }

                _entries[entry.key] = entry;
                added++;
            }

            return added;
        }

        /// <summary>Loads every TextAsset in any Resources/Localization folder. Returns the number of tables.</summary>
        public int LoadAllFromResources()
        {
            var assets = Resources.LoadAll<TextAsset>(ResourcesFolder);
            // Deterministic order regardless of the asset database.
            Array.Sort(assets, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var asset in assets) AddTableJson(asset.text, asset.name);
            return assets.Length;
        }

        public bool SetLanguage(string language)
        {
            if (!Languages.IsSupported(language)) return false;
            if (language == _language) return true;
            _language = language;
            LanguageChanged?.Invoke(_language);
            return true;
        }

        public bool HasKey(string key) => !string.IsNullOrEmpty(key) && _entries.ContainsKey(key);

        public bool TryGetEntry(string key, out LocalizationEntry entry)
        {
            entry = null;
            return !string.IsNullOrEmpty(key) && _entries.TryGetValue(key, out entry);
        }

        public string Get(string key) => Get(key, null);

        /// <summary>Current language → English → <paramref name="fallback"/> → key.</summary>
        public string Get(string key, string fallback)
        {
            if (!string.IsNullOrEmpty(key) && _entries.TryGetValue(key, out var entry))
            {
                var text = entry.Get(_language);
                if (!string.IsNullOrEmpty(text)) return text;
                if (!string.IsNullOrEmpty(entry.en)) return entry.en;
            }

            if (!string.IsNullOrEmpty(fallback)) return fallback;
            return key ?? string.Empty;
        }

        /// <summary>string.Format over the localized pattern; a broken pattern returns the pattern.</summary>
        public string Format(string key, string fallbackPattern, params object[] args)
        {
            var pattern = Get(key, fallbackPattern);
            try
            {
                return string.Format(Culture, pattern, args);
            }
            catch (FormatException)
            {
                Debug.LogWarning($"Localization: bad format pattern for '{key}' in '{_language}'.");
                return pattern;
            }
        }

        private static bool SameText(LocalizationEntry a, LocalizationEntry b)
        {
            return a.en == b.en && a.ru == b.ru && a.kk == b.kk;
        }
    }
}
