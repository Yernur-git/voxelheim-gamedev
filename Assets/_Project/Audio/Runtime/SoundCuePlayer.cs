using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Audio
{
    /// <summary>
    /// Plays every <see cref="SoundCues"/> request: looks the cue up in the <see cref="SoundCueLibrary"/>, picks a
    /// random variation (not the same twice in a row), applies random pitch/volume variation, the per-cue cooldown and
    /// voice limit (<see cref="VoicePool"/>) and plays it on a pooled AudioSource — 2D for <see cref="SoundCues.Play"/>,
    /// 3D at the position for <see cref="SoundCues.PlayAt"/>. Loop cues (the campfire) get their own looping source
    /// that follows the latest position and fades out when the music mood they belong to ends. Volume follows the
    /// SFX setting of <see cref="AudioSettingsService"/>. No allocations per sound.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoundCuePlayer : MonoBehaviour
    {
        [SerializeField] private SoundCueLibrary library;
        [SerializeField, Tooltip("Empty = found in the scene.")] private AudioSettingsService audioSettings;
        [SerializeField, Tooltip("Optional: dungeon variations and the mood of loop cues. Empty = found in the scene.")]
        private MusicDirector director;
        [SerializeField, Range(4, 32)] private int voices = 16;
        [SerializeField, Tooltip("Seconds a loop cue may play before its mood is checked (it may be requested before the mood).")]
        private float loopMoodGrace = 2f;

        private sealed class LoopState
        {
            public SoundCueLibrary.Cue Cue;
            public AudioSource Source;
            public float Level;
            public float Target;
            public float StartedAt;
        }

        private readonly Dictionary<string, int> _index = new Dictionary<string, int>();
        private readonly List<LoopState> _loops = new List<LoopState>();
        private readonly HashSet<string> _warned = new HashSet<string>();
        private SoundCueLibrary.Cue[] _cues = new SoundCueLibrary.Cue[0];
        private int[] _lastClip = new int[0];
        private VoicePool _pool;
        private AudioSource[] _sources;
        private float[] _baseVolume;
        private bool _subscribed;

        /// <summary>Sounds started (tests, diagnostics).</summary>
        public int PlayedCount { get; private set; }

        /// <summary>Requests dropped by a cooldown or a full pool (tests, diagnostics).</summary>
        public int RejectedCount { get; private set; }

        public VoicePool Pool => _pool;

        /// <summary>Tests: set the library (and rebuild the index) without the inspector.</summary>
        public void Configure(SoundCueLibrary cueLibrary, AudioSettingsService settings = null, MusicDirector musicDirector = null)
        {
            library = cueLibrary;
            audioSettings = settings;
            director = musicDirector;
            BuildIndex();
            EnsureSources();
        }

        private void Awake()
        {
            if (audioSettings == null) audioSettings = FindAnyObjectByType<AudioSettingsService>();
            if (director == null) director = FindAnyObjectByType<MusicDirector>();
            BuildIndex();
            EnsureSources();
        }

        private void OnEnable()
        {
            if (_subscribed) return;
            _subscribed = true;
            SoundCues.Played += OnPlayed;
            if (audioSettings != null) audioSettings.Changed += OnVolumeChanged;
        }

        private void OnVolumeChanged()
        {
            if (_sources == null) return;
            var v = SfxVolume;
            for (var i = 0; i < _sources.Length; i++) _sources[i].volume = _baseVolume[i] * v;
        }

        private void OnDisable()
        {
            if (!_subscribed) return;
            _subscribed = false;
            SoundCues.Played -= OnPlayed;
            if (audioSettings != null) audioSettings.Changed -= OnVolumeChanged;
            for (var i = 0; i < _loops.Count; i++)
            {
                if (_loops[i].Source != null) _loops[i].Source.Stop();
                _loops[i].Level = 0f;
                _loops[i].Target = 0f;
            }
        }

        public bool HasCue(string id) => _index.ContainsKey(id);

        /// <summary>True while the loop cue is audible or fading.</summary>
        public bool IsLoopPlaying(string id)
        {
            for (var i = 0; i < _loops.Count; i++)
            {
                if (_loops[i].Cue.id == id) return _loops[i].Target > 0f || _loops[i].Level > 0f;
            }

            return false;
        }

        public void StopLoop(string id)
        {
            for (var i = 0; i < _loops.Count; i++)
            {
                if (_loops[i].Cue.id == id) _loops[i].Target = 0f;
            }
        }

        /// <summary>Handler of <see cref="SoundCues.Played"/> (public for tests). Never throws.</summary>
        public void OnPlayed(string id, Vector3 position, bool positional)
        {
            if (id == null || !_index.TryGetValue(id, out var cueIndex))
            {
                if (id != null && _warned.Add(id)) Debug.LogWarning($"SoundCuePlayer: no clips for cue '{id}'.");
                return;
            }

            var cue = _cues[cueIndex];
            if (cue.loop)
            {
                PlayLoop(cue, position, positional);
                return;
            }

            var clip = PickClip(cue, cueIndex);
            if (clip == null) return;
            var pitch = 1f + Random.Range(-cue.pitchJitter, cue.pitchJitter);
            var now = Time.unscaledTime;
            var voice = _pool.Acquire(cueIndex, now, clip.length / Mathf.Max(pitch, 0.1f), cue.maxVoices, cue.cooldown, cue.priority);
            if (voice < 0)
            {
                RejectedCount++;
                return;
            }

            var src = _sources[voice];
            src.Stop();
            src.clip = clip;
            src.pitch = pitch;
            _baseVolume[voice] = cue.volume * (1f + Random.Range(-cue.volumeJitter, cue.volumeJitter));
            src.volume = _baseVolume[voice] * SfxVolume;
            if (positional)
            {
                src.transform.position = position;
                src.spatialBlend = cue.spatialBlend;
                src.minDistance = cue.minDistance;
                src.maxDistance = cue.maxDistance;
            }
            else
            {
                src.transform.localPosition = Vector3.zero;
                src.spatialBlend = 0f;
            }

            src.Play();
            PlayedCount++;
        }

        private float SfxVolume => audioSettings != null ? audioSettings.SfxVolume : 1f;

        private void Update()
        {
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var now = Time.unscaledTime;
            var mood = director != null ? director.CurrentMood : null;
            for (var i = 0; i < _loops.Count; i++)
            {
                var loop = _loops[i];
                if (loop.Target > 0f && !string.IsNullOrEmpty(loop.Cue.stopWhenMoodNot) && director != null &&
                    now - loop.StartedAt > loopMoodGrace && mood != loop.Cue.stopWhenMoodNot)
                {
                    loop.Target = 0f;
                }

                if (Mathf.Approximately(loop.Level, loop.Target) && loop.Level <= 0f) continue;
                loop.Level = Mathf.MoveTowards(loop.Level, loop.Target, dt / 1.2f);
                loop.Source.volume = loop.Level * loop.Cue.volume * SfxVolume;
                if (loop.Level <= 0f && loop.Target <= 0f) loop.Source.Stop();
            }
        }

        private void PlayLoop(SoundCueLibrary.Cue cue, Vector3 position, bool positional)
        {
            LoopState state = null;
            for (var i = 0; i < _loops.Count; i++)
            {
                if (_loops[i].Cue == cue) state = _loops[i];
            }

            if (state == null)
            {
                var go = new GameObject("Loop " + cue.id);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = true;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                state = new LoopState { Cue = cue, Source = src };
                _loops.Add(state);
            }

            var s = state.Source;
            if (positional)
            {
                s.transform.position = position;
                s.spatialBlend = cue.spatialBlend;
                s.minDistance = cue.minDistance;
                s.maxDistance = cue.maxDistance;
            }
            else
            {
                s.spatialBlend = 0f;
            }

            if (state.Target <= 0f) state.StartedAt = Time.unscaledTime;
            state.Target = 1f;
            if (!s.isPlaying)
            {
                s.clip = cue.clips != null && cue.clips.Length > 0 ? cue.clips[0] : null;
                if (s.clip == null) return;
                s.time = Random.Range(0f, s.clip.length * 0.9f);
                s.volume = 0f;
                s.Play();
                PlayedCount++;
            }
        }

        private AudioClip PickClip(SoundCueLibrary.Cue cue, int cueIndex)
        {
            var set = cue.clips;
            if (director != null && director.IsUnderground && cue.dungeonClips != null && cue.dungeonClips.Length > 0) set = cue.dungeonClips;
            if (set == null || set.Length == 0) return null;
            if (set.Length == 1) return set[0];
            var last = _lastClip[cueIndex];
            int pick;
            if (last < 0 || last >= set.Length)
            {
                pick = Random.Range(0, set.Length);
            }
            else
            {
                pick = Random.Range(0, set.Length - 1);
                if (pick >= last) pick++; // never the same variation twice in a row
            }

            _lastClip[cueIndex] = pick;
            return set[pick];
        }

        private void BuildIndex()
        {
            _index.Clear();
            var cues = library != null ? library.Cues : null;
            var count = cues != null ? cues.Count : 0;
            _cues = new SoundCueLibrary.Cue[count];
            _lastClip = new int[count];
            for (var i = 0; i < count; i++)
            {
                _cues[i] = cues[i];
                _lastClip[i] = -1;
                if (cues[i] != null && !string.IsNullOrEmpty(cues[i].id) && !_index.ContainsKey(cues[i].id)) _index.Add(cues[i].id, i);
            }

            _pool = new VoicePool(voices, Mathf.Max(1, count));
        }

        private void EnsureSources()
        {
            if (_sources != null && _sources.Length == voices) return;
            _sources = new AudioSource[voices];
            _baseVolume = new float[voices];
            for (var i = 0; i < voices; i++)
            {
                var go = new GameObject("Sfx " + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.dopplerLevel = 0f;
                src.priority = 64;
                _sources[i] = src;
            }
        }

        private void OnValidate()
        {
            if (voices < 4) voices = 4;
        }
    }
}
