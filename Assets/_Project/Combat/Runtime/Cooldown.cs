using UnityEngine;

namespace Voxelheim.Combat
{
    /// <summary>Time-based cooldown. Time is passed in, so the rules are easy to unit-test.</summary>
    public sealed class Cooldown
    {
        private float _readyAt = float.NegativeInfinity;

        public bool IsReady(float now) => now >= _readyAt;

        public float Remaining(float now) => Mathf.Max(0f, _readyAt - now);

        /// <summary>Starts the cooldown if it is ready. Returns false (and changes nothing) otherwise.</summary>
        public bool TryUse(float now, float duration)
        {
            if (!IsReady(now)) return false;
            _readyAt = now + Mathf.Max(0f, duration);
            return true;
        }

        public void Reset() => _readyAt = float.NegativeInfinity;
    }
}
