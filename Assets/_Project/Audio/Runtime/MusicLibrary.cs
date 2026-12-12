using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Audio
{
    /// <summary>
    /// Music per <see cref="Voxelheim.Core.MusicMoods"/> mood and ambience per place (<see cref="AmbienceKeys"/>).
    /// Built by <c>AudioContentBuilder</c>.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Audio/Music Library", fileName = "MusicLibrary")]
    public sealed class MusicLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("A MusicMoods ID (music) or an AmbienceKeys ID (ambience).")]
            public string key;

            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.8f;

            [Tooltip("Music loops except the victory fanfare.")]
            public bool loop = true;
        }

        [SerializeField] private List<Entry> music = new List<Entry>();
        [SerializeField] private List<Entry> ambience = new List<Entry>();

        public IReadOnlyList<Entry> Music => music;
        public IReadOnlyList<Entry> Ambience => ambience;

        public Entry FindMusic(string mood) => Find(music, mood);

        public Entry FindAmbience(string key) => Find(ambience, key);

        public void Set(IEnumerable<Entry> musicEntries, IEnumerable<Entry> ambienceEntries)
        {
            music = new List<Entry>(musicEntries);
            ambience = new List<Entry>(ambienceEntries);
        }

        private static Entry Find(List<Entry> list, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].key == key && list[i].clip != null) return list[i];
            }

            return null;
        }
    }
}
