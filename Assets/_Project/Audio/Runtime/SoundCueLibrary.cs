using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Audio
{
    /// <summary>
    /// Maps every <see cref="Voxelheim.Core.SoundCueIds"/> cue to its clips and playback rules. Built by
    /// <c>AudioContentBuilder</c> (Voxelheim/Audio/Build Audio Libraries); the EditMode test checks that every cue ID
    /// has clips.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Audio/Sound Cue Library", fileName = "SoundCueLibrary")]
    public sealed class SoundCueLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Cue
        {
            public string id;

            [Tooltip("Random variations (never the same one twice in a row when there are several).")]
            public AudioClip[] clips = Array.Empty<AudioClip>();

            [Tooltip("Optional variations used underground (e.g. stone footsteps in the dungeon).")]
            public AudioClip[] dungeonClips = Array.Empty<AudioClip>();

            [Range(0f, 1f)] public float volume = 0.8f;
            [Range(0f, 0.5f)] public float volumeJitter = 0.1f;
            [Range(0f, 0.5f)] public float pitchJitter = 0.05f;

            [Tooltip("Minimum seconds between two starts of this cue (0 = none).")]
            public float cooldown;

            [Tooltip("Simultaneous voices of this cue (the oldest is replaced). 0 = no limit.")]
            public int maxVoices = 3;

            [Tooltip("Higher priority sounds may take a voice from lower ones when the pool is full.")]
            public int priority;

            [Header("3D (PlayAt)")]
            [Range(0f, 1f)] public float spatialBlend = 0.85f;
            public float minDistance = 3f;
            public float maxDistance = 40f;

            [Header("Loop (ambient emitters such as the campfire)")]
            public bool loop;

            [Tooltip("A loop stops (fades out) when the music mood is no longer this one. Empty = plays until stopped.")]
            public string stopWhenMoodNot;
        }

        [SerializeField] private List<Cue> cues = new List<Cue>();

        public IReadOnlyList<Cue> Cues => cues;

        public Cue Find(string id)
        {
            for (var i = 0; i < cues.Count; i++)
            {
                if (cues[i] != null && cues[i].id == id) return cues[i];
            }

            return null;
        }

        /// <summary>Editor builder / tests: replaces the table.</summary>
        public void SetCues(IEnumerable<Cue> entries)
        {
            cues = new List<Cue>(entries);
        }
    }
}
