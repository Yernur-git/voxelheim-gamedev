using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Voxelheim.Core;

namespace Voxelheim.Audio
{
    /// <summary>
    /// Plays the music and ambience of the current mood with smooth equal-power cross-fades (unscaled time, so the
    /// menus that pause the game do not freeze a fade). Mood choice (<see cref="MoodSelector"/>): an explicit
    /// <see cref="SoundCues.SetMood"/> override (menu, victory) wins; otherwise the menu camp while
    /// <see cref="MenuStage.Current"/> exists, the boss music while a boss is engaged (<see cref="BossTargets"/>), the
    /// dungeon while a floor is active (<see cref="IWorldProgress.CurrentFloorId"/> or a loaded floor scene), the
    /// village inside the village area, else the overworld. Completing the game plays the victory fanfare once.
    /// Lives in Game.unity (built by GameSceneBuilder); the additive menu camp scene only requests the menu mood.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MusicDirector : MonoBehaviour
    {
        [SerializeField] private MusicLibrary library;
        [SerializeField, Tooltip("Music/SFX volume settings (ambience follows the SFX volume). Empty = found in the scene.")]
        private AudioSettingsService audioSettings;

        [Header("Signals (Core interfaces)")]
        [SerializeField, Tooltip("Player & Combat: PlayerVitals (position for the village area and the boss search).")]
        private InterfaceRef<IPlayerCharacter> player;
        [SerializeField, Tooltip("World & Quests: WorldProgress (current floor, game completed).")]
        private InterfaceRef<IWorldProgress> world;

        [Header("Village area (world XZ, set by GameSceneBuilder from the Village props)")]
        [SerializeField] private Rect villageArea = new Rect(16f, 4f, 28f, 34f);
        [SerializeField, Tooltip("Leave the village only this far outside the area (no flapping at the fence).")]
        private float villageMargin = 4f;

        [SerializeField, Tooltip("A loaded scene whose name starts with this is a dungeon floor (fallback signal).")]
        private string floorScenePrefix = "Ruins_Floor";

        [Header("Mixing")]
        [SerializeField, Range(0.5f, 4f)] private float crossfadeSeconds = 2f;
        [SerializeField, Range(0.1f, 2f)] private float victoryFadeOutSeconds = 0.8f;
        [SerializeField, Range(0f, 1f), Tooltip("Ambience relative to the SFX volume.")]
        private float ambienceLevel = 0.7f;
        [SerializeField, Tooltip("Seconds before the first mood is chosen (lets the menu request its mood first).")]
        private float startDelay = 0.35f;
        [SerializeField] private float evaluateInterval = 0.25f;

        private const int MusicVoices = 3;
        private const int AmbienceVoices = 2;

        private readonly MoodSelector _selector = new MoodSelector();
        private readonly CrossfadeMixer _music = new CrossfadeMixer(MusicVoices);
        private readonly CrossfadeMixer _ambience = new CrossfadeMixer(AmbienceVoices);
        private readonly System.Collections.Generic.Dictionary<string, float> _resumeAt =
            new System.Collections.Generic.Dictionary<string, float>();

        private AudioSource[] _musicSources;
        private AudioSource[] _ambienceSources;
        private MusicLibrary.Entry[] _musicEntries;
        private MusicLibrary.Entry[] _ambienceEntries;
        private AreaHysteresis _village;
        private IPlayerCharacter _player;
        private IWorldProgress _world;
        private bool _floorSceneLoaded;
        private float _clock;
        private float _nextEvaluate;
        private bool _subscribed;

        /// <summary>The mood being played (null before the first choice).</summary>
        private float _victoryElapsed;

        public string CurrentMood { get; private set; }

        /// <summary>The ambience place being played (<see cref="AmbienceKeys"/>).</summary>
        public string CurrentAmbience { get; private set; }

        /// <summary>True while the player is underground (used by SoundCuePlayer for stone footsteps).</summary>
        public bool IsUnderground { get; private set; }

        public event Action<string> MoodChanged;

        public MoodSelector Selector => _selector;
        public CrossfadeMixer MusicMixer => _music;
        public CrossfadeMixer AmbienceMixer => _ambience;

        /// <summary>Tests: library, settings and signals without the inspector.</summary>
        public void Configure(MusicLibrary musicLibrary, AudioSettingsService settings, IPlayerCharacter playerCharacter,
            IWorldProgress worldProgress, float fadeSeconds = 2f, float delay = 0f)
        {
            if (_subscribed) OnDisable();
            library = musicLibrary;
            audioSettings = settings;
            _player = playerCharacter;
            _world = worldProgress;
            crossfadeSeconds = fadeSeconds;
            startDelay = delay;
            EnsureSources();
            OnEnable(); // also in EditMode tests, where Unity does not call OnEnable
        }

        private void Awake()
        {
            if (_player == null) _player = player.Value;
            if (_world == null) _world = world.Value;
            if (audioSettings == null) audioSettings = FindAnyObjectByType<AudioSettingsService>();
            EnsureSources();
        }

        private void OnEnable()
        {
            if (_subscribed) return;
            _subscribed = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            if (_world != null) _world.GameCompleted += OnGameCompleted;
            RefreshFloorScene();
        }

        /// <summary>Stops listening to scene/world events (tests in EditMode, where Unity calls no OnDisable).</summary>
        public void Detach() => OnDisable();

        private void OnDisable()
        {
            if (!_subscribed) return;
            _subscribed = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (_world != null) _world.GameCompleted -= OnGameCompleted;
        }

        private void Update()
        {
            Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        /// <summary>One step (public for tests): choose the mood when due, advance the fades, apply volumes.</summary>
        public void Tick(float dt)
        {
            _clock += dt;
            if (_clock >= startDelay && _clock >= _nextEvaluate)
            {
                _nextEvaluate = _clock + evaluateInterval;
                Evaluate();
            }

            var released = _music.Tick(dt);
            if (released != 0) StopReleased(released, _musicSources, _musicEntries);
            released = _ambience.Tick(dt);
            if (released != 0) StopReleased(released, _ambienceSources, _ambienceEntries);
            CheckVictoryEnd(dt);
            ApplyVolumes();
        }

        /// <summary>Forces a new mood choice now (tests, after a load).</summary>
        public void Evaluate()
        {
            var inputs = SampleInputs();
            var mood = _selector.Select(inputs, _clock);
            if (mood != CurrentMood) SwitchMusic(mood);
            var amb = MoodSelector.AmbienceFor(mood, inputs);
            if (amb != CurrentAmbience) SwitchAmbience(amb);
            IsUnderground = inputs.InDungeon;
        }

        public MoodInputs SampleInputs()
        {
            var inputs = new MoodInputs
            {
                Override = SoundCues.RequestedMood,
                MenuStageActive = MenuStage.Current != null,
                InDungeon = _floorSceneLoaded || (_world != null && !string.IsNullOrEmpty(_world.CurrentFloorId)),
            };

            var root = _player != null ? _player.Root : null;
            if (root != null)
            {
                var pos = root.position;
                if (_village == null) _village = new AreaHysteresis(villageArea, villageMargin);
                inputs.InVillage = !inputs.InDungeon && _village.Update(pos);
                inputs.BossEngaged = BossTargets.Find(pos, Time.time) != null;
            }

            return inputs;
        }

        private void SwitchMusic(string mood)
        {
            var previous = CurrentMood;
            CurrentMood = mood;
            var entry = library != null ? library.FindMusic(mood) : null;
            var isVictory = mood == MusicMoods.Victory;
            var fade = isVictory ? victoryFadeOutSeconds : crossfadeSeconds;
            if (previous == null) fade = Mathf.Max(fade, 1.5f); // first start: fade in from silence

            var voice = _music.CrossfadeTo(entry != null ? mood : null, fade, out var assigned);
            if (voice >= 0 && (assigned || isVictory)) StartVoice(_musicSources, _musicEntries, voice, entry, mood, !isVictory);
            // The fanfare starts at full level right away (the other music fades out under it).
            if (isVictory)
            {
                _music.Snap(voice, 1f);
                _victoryElapsed = 0f;
            }

            MoodChanged?.Invoke(mood);
        }

        private void SwitchAmbience(string key)
        {
            CurrentAmbience = key;
            var entry = library != null ? library.FindAmbience(key) : null;
            var voice = _ambience.CrossfadeTo(entry != null ? key : null, crossfadeSeconds + 1f, out var assigned);
            if (voice >= 0 && assigned) StartVoice(_ambienceSources, _ambienceEntries, voice, entry, key, true);
        }

        private void StartVoice(AudioSource[] sources, MusicLibrary.Entry[] entries, int voice, MusicLibrary.Entry entry,
            string key, bool resume)
        {
            var src = sources[voice];
            RememberPosition(src, entries[voice]);
            entries[voice] = entry;
            src.clip = entry.clip;
            src.loop = entry.loop;
            src.volume = 0f;
            var at = 0f;
            if (resume && entry.loop && _resumeAt.TryGetValue(key, out var t) && entry.clip != null && t < entry.clip.length) at = t;
            src.time = at;
            src.Play();
        }

        private void StopReleased(int mask, AudioSource[] sources, MusicLibrary.Entry[] entries)
        {
            for (var i = 0; i < sources.Length; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                RememberPosition(sources[i], entries[i]);
                sources[i].Stop();
                sources[i].clip = null;
                entries[i] = null;
            }
        }

        private void RememberPosition(AudioSource src, MusicLibrary.Entry entry)
        {
            if (src == null || entry == null || src.clip == null || !entry.loop) return;
            _resumeAt[entry.key] = src.time;
        }

        private void CheckVictoryEnd(float dt)
        {
            if (!_selector.VictoryPending || CurrentMood != MusicMoods.Victory) return;
            var voice = _music.Find(MusicMoods.Victory);
            if (voice < 0)
            {
                // No fanfare clip: nothing to wait for.
                _selector.VictoryFinished();
                return;
            }

            // Own clock (not AudioSource.isPlaying, which is false for a moment while a clip loads); stands still
            // while the audio is paused (rewarded ad).
            var src = _musicSources[voice];
            if (AudioListener.pause || src.clip == null) return;
            _victoryElapsed += dt;
            if (_victoryElapsed >= src.clip.length + 0.1f)
            {
                _selector.VictoryFinished();
                _nextEvaluate = 0f; // pick the next mood right away
            }
        }

        private void ApplyVolumes()
        {
            var musicVolume = audioSettings != null ? audioSettings.MusicVolume : 1f;
            var sfxVolume = audioSettings != null ? audioSettings.SfxVolume : 1f;
            for (var i = 0; i < _musicSources.Length; i++)
            {
                var e = _musicEntries[i];
                _musicSources[i].volume = e == null ? 0f : _music.GainOf(i) * e.volume * musicVolume;
            }

            for (var i = 0; i < _ambienceSources.Length; i++)
            {
                var e = _ambienceEntries[i];
                _ambienceSources[i].volume = e == null ? 0f : _ambience.GainOf(i) * e.volume * sfxVolume * ambienceLevel;
            }
        }

        private void EnsureSources()
        {
            if (_musicSources != null) return;
            _musicSources = CreateSources("Music", MusicVoices);
            _ambienceSources = CreateSources("Ambience", AmbienceVoices);
            _musicEntries = new MusicLibrary.Entry[MusicVoices];
            _ambienceEntries = new MusicLibrary.Entry[AmbienceVoices];
        }

        private AudioSource[] CreateSources(string label, int count)
        {
            var list = new AudioSource[count];
            for (var i = 0; i < count; i++)
            {
                var go = new GameObject($"{label} {i}");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.priority = 16; // music and ambience are never culled for effects
                src.volume = 0f;
                list[i] = src;
            }

            return list;
        }

        private void OnGameCompleted()
        {
            _selector.TriggerVictory();
            _nextEvaluate = 0f;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => RefreshFloorScene();

        private void OnSceneUnloaded(Scene scene) => RefreshFloorScene();

        private void RefreshFloorScene()
        {
            var found = false;
            if (!string.IsNullOrEmpty(floorScenePrefix))
            {
                for (var i = 0; i < SceneManager.sceneCount; i++)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (s.isLoaded && s.name.StartsWith(floorScenePrefix, StringComparison.Ordinal))
                    {
                        found = true;
                        break;
                    }
                }
            }

            _floorSceneLoaded = found;
            _nextEvaluate = 0f;
        }
    }
}
