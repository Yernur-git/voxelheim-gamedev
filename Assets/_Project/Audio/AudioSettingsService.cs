using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Voxelheim.Audio
{
    /// <summary>
    /// Applies the music and SFX volumes (0..1). Uses an AudioMixer when one is assigned (exposed
    /// parameters in dB), otherwise sets the volume of the listed AudioSources directly. Sources that mix their own
    /// gain (MusicDirector, SoundCuePlayer) read <see cref="MusicVolume"/>/<see cref="SfxVolume"/> and listen to
    /// <see cref="Changed"/> instead of being listed.
    /// </summary>
    public sealed class AudioSettingsService : MonoBehaviour
    {
        [SerializeField, Tooltip("Optional. Exposed parameters must exist on the mixer.")]
        private AudioMixer mixer;

        [SerializeField] private string musicVolumeParameter = "MusicVolume";
        [SerializeField] private string sfxVolumeParameter = "SfxVolume";
        [SerializeField] private List<AudioSource> musicSources = new List<AudioSource>();
        [SerializeField] private List<AudioSource> sfxSources = new List<AudioSource>();

        public float MusicVolume { get; private set; } = 1f;
        public float SfxVolume { get; private set; } = 1f;

        /// <summary>Raised after <see cref="Apply"/> changed the volumes.</summary>
        public event Action Changed;

        public void Apply(float music, float sfx)
        {
            MusicVolume = Mathf.Clamp01(music);
            SfxVolume = Mathf.Clamp01(sfx);

            if (mixer != null)
            {
                if (!string.IsNullOrEmpty(musicVolumeParameter)) mixer.SetFloat(musicVolumeParameter, ToDecibels(MusicVolume));
                if (!string.IsNullOrEmpty(sfxVolumeParameter)) mixer.SetFloat(sfxVolumeParameter, ToDecibels(SfxVolume));
                Changed?.Invoke();
                return;
            }

            SetVolume(musicSources, MusicVolume);
            SetVolume(sfxSources, SfxVolume);
            Changed?.Invoke();
        }

        /// <summary>For sources created at runtime (pooled SFX players).</summary>
        public void RegisterSfxSource(AudioSource source)
        {
            if (source == null || sfxSources.Contains(source)) return;
            sfxSources.Add(source);
            if (mixer == null) source.volume = SfxVolume;
        }

        /// <summary>Linear 0..1 to decibels for an AudioMixer (0 → -80 dB).</summary>
        public static float ToDecibels(float linear)
        {
            return linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
        }

        private static void SetVolume(List<AudioSource> sources, float volume)
        {
            for (var i = 0; i < sources.Count; i++)
            {
                if (sources[i] != null) sources[i].volume = volume;
            }
        }
    }
}
