using UnityEngine;

namespace Voxelheim.Audio
{
    /// <summary>
    /// Plain C# equal-power cross-fader over a fixed number of voices (one AudioSource each). Every voice has a fade
    /// level 0..1 that moves linearly toward its target; the audible gain is sin(level·π/2). A voice fading in and one
    /// fading out at the same rate therefore have gains sin(x·π/2) and cos(x·π/2): constant total power, no dip.
    /// Interruptions are handled per voice: a new target simply reverses the direction from the current level.
    /// No allocations after construction.
    /// </summary>
    public sealed class CrossfadeMixer
    {
        private readonly string[] _keys;
        private readonly float[] _levels;
        private readonly float[] _targets;
        private readonly float[] _rates;

        public CrossfadeMixer(int voices)
        {
            voices = Mathf.Max(2, voices);
            _keys = new string[voices];
            _levels = new float[voices];
            _targets = new float[voices];
            _rates = new float[voices];
        }

        public int VoiceCount => _keys.Length;

        /// <summary>The key the voice plays (null = free).</summary>
        public string KeyOf(int voice) => _keys[voice];

        public float LevelOf(int voice) => _levels[voice];

        public float TargetOf(int voice) => _targets[voice];

        /// <summary>Equal-power gain of a voice (0..1).</summary>
        public float GainOf(int voice) => Gain(_levels[voice]);

        public static float Gain(float level) => Mathf.Sin(Mathf.Clamp01(level) * Mathf.PI * 0.5f);

        /// <summary>The voice whose target is 1 (the one becoming/being heard), or -1.</summary>
        public int ActiveVoice
        {
            get
            {
                for (var i = 0; i < _keys.Length; i++)
                {
                    if (_keys[i] != null && _targets[i] >= 1f) return i;
                }

                return -1;
            }
        }

        public string ActiveKey
        {
            get
            {
                var v = ActiveVoice;
                return v < 0 ? null : _keys[v];
            }
        }

        /// <summary>
        /// Fades <paramref name="key"/> in over <paramref name="seconds"/> and every other voice out. Returns the voice
        /// index and whether it was (re)assigned to the key (the caller then sets the clip and starts the source).
        /// A null key fades everything out.
        /// </summary>
        public int CrossfadeTo(string key, float seconds, out bool assigned)
        {
            assigned = false;
            var rate = seconds <= 0f ? float.PositiveInfinity : 1f / seconds;
            var voice = -1;
            if (key != null)
            {
                voice = Find(key);
                if (voice < 0)
                {
                    voice = FreeOrQuietest();
                    _keys[voice] = key;
                    _levels[voice] = 0f;
                    assigned = true;
                }
            }

            for (var i = 0; i < _keys.Length; i++)
            {
                if (_keys[i] == null) continue;
                _targets[i] = i == voice ? 1f : 0f;
                _rates[i] = rate;
            }

            return voice;
        }

        /// <summary>Advances the fades. Voices that reached silence are released (their key becomes null).</summary>
        /// <returns>A bit mask of the voices released during this tick (bit i = voice i).</returns>
        public int Tick(float dt)
        {
            var released = 0;
            for (var i = 0; i < _keys.Length; i++)
            {
                if (_keys[i] == null) continue;
                var l = _levels[i];
                var t = _targets[i];
                if (!Mathf.Approximately(l, t))
                {
                    var step = float.IsPositiveInfinity(_rates[i]) ? 1f : _rates[i] * dt;
                    l = t > l ? Mathf.Min(t, l + step) : Mathf.Max(t, l - step);
                    _levels[i] = l;
                }

                if (t <= 0f && l <= 0f)
                {
                    _keys[i] = null;
                    released |= 1 << i;
                }
            }

            return released;
        }

        /// <summary>Sets a voice's level at once (e.g. a fanfare that must start at full level).</summary>
        public void Snap(int voice, float level)
        {
            if (voice < 0 || voice >= _keys.Length || _keys[voice] == null) return;
            _levels[voice] = Mathf.Clamp01(level);
        }

        /// <summary>Immediately frees a voice (e.g. a one-shot that ended).</summary>
        public void Release(int voice)
        {
            _keys[voice] = null;
            _levels[voice] = 0f;
            _targets[voice] = 0f;
        }

        public int Find(string key)
        {
            for (var i = 0; i < _keys.Length; i++)
            {
                if (_keys[i] == key) return i;
            }

            return -1;
        }

        private int FreeOrQuietest()
        {
            var best = 0;
            var bestLevel = float.MaxValue;
            for (var i = 0; i < _keys.Length; i++)
            {
                if (_keys[i] == null) return i;
                // Prefer stealing a voice that is already fading out.
                var score = _levels[i] + (_targets[i] > 0f ? 10f : 0f);
                if (score < bestLevel)
                {
                    bestLevel = score;
                    best = i;
                }
            }

            return best;
        }
    }
}
