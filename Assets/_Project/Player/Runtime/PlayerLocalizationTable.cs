using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Player
{
    /// <summary>
    /// Minimal reader of Player &amp; Combat's own table <c>Player/Resources/Localization/player.json</c>
    /// (<c>{"entries":[{"key","en","ru","kk"}]}</c>). The game's localization service belongs to UI &amp; Services
    /// (another assembly), so the mobile control labels read their few keys here. Falls back to English, then
    /// to the given default. Language codes: "en", "ru", "kk".
    /// </summary>
    public static class PlayerLocalizationTable
    {
        public const string ResourcePath = "Localization/player";
        public const string English = "en";
        public const string Russian = "ru";
        public const string Kazakh = "kk";

        [Serializable]
        public sealed class Entry
        {
            public string key;
            public string en;
            public string ru;
            public string kk;

            public string Get(string language)
            {
                switch (Normalize(language))
                {
                    case Russian: return ru;
                    case Kazakh: return kk;
                    default: return en;
                }
            }
        }

        [Serializable]
        private sealed class Table
        {
            public Entry[] entries;
        }

        private static Dictionary<string, Entry> _loaded;

        /// <summary>Parses a table; unknown/empty input gives an empty dictionary. Later duplicates are ignored.</summary>
        public static Dictionary<string, Entry> Parse(string json)
        {
            var result = new Dictionary<string, Entry>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json)) return result;
            Table table;
            try
            {
                table = JsonUtility.FromJson<Table>(json);
            }
            catch (ArgumentException)
            {
                return result;
            }

            if (table?.entries == null) return result;
            foreach (var e in table.entries)
            {
                if (e != null && !string.IsNullOrEmpty(e.key) && !result.ContainsKey(e.key)) result.Add(e.key, e);
            }

            return result;
        }

        /// <summary>The table from Resources (cached).</summary>
        public static Dictionary<string, Entry> Loaded
        {
            get
            {
                if (_loaded != null) return _loaded;
                var asset = Resources.Load<TextAsset>(ResourcePath);
                _loaded = Parse(asset != null ? asset.text : null);
                return _loaded;
            }
        }

        /// <summary>Text for <paramref name="key"/> in <paramref name="language"/>, else English, else <paramref name="fallback"/>.</summary>
        public static string Get(IReadOnlyDictionary<string, Entry> table, string key, string language, string fallback)
        {
            if (table == null || string.IsNullOrEmpty(key) || !table.TryGetValue(key, out var entry)) return fallback;
            var text = entry.Get(language);
            if (string.IsNullOrEmpty(text)) text = entry.en;
            return string.IsNullOrEmpty(text) ? fallback : text;
        }

        public static string Get(string key, string language, string fallback) => Get(Loaded, key, language, fallback);

        /// <summary>"kk-KZ", "RU", "en_US" → "kk", "ru", "en"; anything else → "en".</summary>
        public static string Normalize(string language)
        {
            if (string.IsNullOrEmpty(language) || language.Length < 2) return English;
            var code = language.Substring(0, 2).ToLowerInvariant();
            return code == Russian || code == Kazakh ? code : English;
        }

        /// <summary>
        /// Best guess without the UI's language setting. Unity has no Kazakh <see cref="SystemLanguage"/>, so
        /// "kk" only comes from <see cref="MobileControlLabels.SetLanguage"/>.
        /// </summary>
        public static string FromSystemLanguage(SystemLanguage language)
        {
            return language == SystemLanguage.Russian ? Russian : English;
        }
    }
}
