namespace Voxelheim.Audio
{
    /// <summary>
    /// Plain C# bookkeeping of a fixed pool of one-shot voices: per-cue cooldown and voice limit, voice stealing.
    /// Times are in seconds of any monotonic clock (the player uses unscaled time). No allocations after construction.
    /// </summary>
    public sealed class VoicePool
    {
        private readonly int[] _cue;
        private readonly float[] _start;
        private readonly float[] _end;
        private readonly int[] _priority;
        private readonly float[] _lastStart;

        public VoicePool(int voices, int cues)
        {
            _cue = new int[voices];
            _start = new float[voices];
            _end = new float[voices];
            _priority = new int[voices];
            _lastStart = new float[cues];
            for (var i = 0; i < voices; i++)
            {
                _cue[i] = -1;
                _end[i] = float.NegativeInfinity;
            }

            for (var i = 0; i < cues; i++) _lastStart[i] = float.NegativeInfinity;
        }

        public int VoiceCount => _cue.Length;

        /// <summary>Cue index played by a voice, or -1 when the voice is free at <paramref name="now"/>.</summary>
        public int CueOf(int voice, float now) => _end[voice] > now ? _cue[voice] : -1;

        public int ActiveVoices(int cue, float now)
        {
            var n = 0;
            for (var i = 0; i < _cue.Length; i++)
            {
                if (_cue[i] == cue && _end[i] > now) n++;
            }

            return n;
        }

        /// <summary>
        /// Picks the voice for a new sound of <paramref name="cue"/>, or -1 when the cue is still in its cooldown.
        /// At the voice limit the oldest voice of the same cue is reused; otherwise a free voice, otherwise the oldest
        /// voice of the lowest priority (never one with a higher priority than the new sound: then -1).
        /// </summary>
        public int Acquire(int cue, float now, float duration, int maxVoices, float cooldown, int priority = 0)
        {
            if (cue < 0 || cue >= _lastStart.Length) return -1;
            if (now - _lastStart[cue] < cooldown) return -1;

            var voice = -1;
            if (maxVoices > 0 && ActiveVoices(cue, now) >= maxVoices) voice = Oldest(cue, now);
            if (voice < 0)
            {
                for (var i = 0; i < _cue.Length; i++)
                {
                    if (_end[i] <= now)
                    {
                        voice = i;
                        break;
                    }
                }
            }

            if (voice < 0)
            {
                // Steal: lowest priority first, then the oldest.
                var bestPriority = int.MaxValue;
                var bestStart = float.MaxValue;
                for (var i = 0; i < _cue.Length; i++)
                {
                    if (_priority[i] < bestPriority || (_priority[i] == bestPriority && _start[i] < bestStart))
                    {
                        bestPriority = _priority[i];
                        bestStart = _start[i];
                        voice = i;
                    }
                }

                if (bestPriority > priority) return -1;
            }

            _cue[voice] = cue;
            _start[voice] = now;
            _end[voice] = now + (duration > 0f ? duration : 0.01f);
            _priority[voice] = priority;
            _lastStart[cue] = now;
            return voice;
        }

        /// <summary>Marks a voice free (its source was stopped).</summary>
        public void Free(int voice)
        {
            _cue[voice] = -1;
            _end[voice] = float.NegativeInfinity;
        }

        private int Oldest(int cue, float now)
        {
            var best = -1;
            var bestStart = float.MaxValue;
            for (var i = 0; i < _cue.Length; i++)
            {
                if (_cue[i] != cue || _end[i] <= now) continue;
                if (_start[i] < bestStart)
                {
                    bestStart = _start[i];
                    best = i;
                }
            }

            return best;
        }
    }
}
