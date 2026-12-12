using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.World
{
    /// <summary>
    /// Read-only lookup of World's own localization file (Resources/Localization/world.json) for the small
    /// world-space labels. The game-wide localization service belongs to UI &amp; Services and loads the same file.
    /// </summary>
    public sealed class WorldText
    {
        [Serializable]
        private sealed class Entry
        {
            public string key;
            public string en;
            public string ru;
            public string kk;
        }

        [Serializable]
        private sealed class File
        {
            public List<Entry> entries = new List<Entry>();
        }

        public const string ResourcePath = "Localization/world";

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        public WorldText(string json, string language)
        {
            Language = string.IsNullOrEmpty(language) ? "en" : language;
            if (string.IsNullOrEmpty(json)) return;
            var file = JsonUtility.FromJson<File>(json);
            if (file?.entries == null) return;
            foreach (var e in file.entries)
            {
                if (e != null && !string.IsNullOrEmpty(e.key)) _entries[e.key] = e;
            }
        }

        public string Language { get; }
        public int Count => _entries.Count;

        public static WorldText Load(string language)
        {
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null) Debug.LogWarning("WorldText: Resources/" + ResourcePath + ".json not found; keys are shown.");
            return new WorldText(asset != null ? asset.text : null, language);
        }

        public bool Has(string key) => key != null && _entries.ContainsKey(key);

        /// <summary>Text in the current language, falling back to English, then to the key itself.</summary>
        public string Get(string key)
        {
            if (key == null || !_entries.TryGetValue(key, out var e)) return key ?? string.Empty;
            var text = Language == "ru" ? e.ru : Language == "kk" ? e.kk : e.en;
            return string.IsNullOrEmpty(text) ? (string.IsNullOrEmpty(e.en) ? key : e.en) : text;
        }
    }
}
