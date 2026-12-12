using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Local hitstop: the attacker's and the victim's animators nearly stop for a few hundredths of a
    /// second, the rest of the game (movement, AI, timers, other enemies) keeps running. Short and
    /// bounded (<see cref="MaxDuration"/>), restored even if an animator is disabled meanwhile.
    /// </summary>
    public sealed class Hitstop : MonoBehaviour
    {
        public const float MaxDuration = 0.14f;
        private const float FrozenSpeed = 0.04f;

        private static Hitstop _runner;
        private readonly Dictionary<Animator, float> _until = new Dictionary<Animator, float>();
        private readonly List<Animator> _done = new List<Animator>();

        /// <summary>Freezes `animator` for `duration` seconds (game time).</summary>
        public static void Freeze(Animator animator, float duration)
        {
            if (animator == null || duration <= 0f) return;
            if (_runner == null)
            {
                _runner = new GameObject("Hitstop").AddComponent<Hitstop>();
                _runner.gameObject.hideFlags = HideFlags.DontSave;
            }

            var end = Time.time + Mathf.Min(duration, MaxDuration);
            if (_runner._until.TryGetValue(animator, out var current) && current >= end) return;
            _runner._until[animator] = end;
            animator.speed = FrozenSpeed;
        }

        public static bool IsFrozen(Animator animator) => _runner != null && animator != null && _runner._until.ContainsKey(animator);

        private void Update()
        {
            var now = Time.time;
            _done.Clear();
            foreach (var kv in _until)
            {
                if (kv.Key == null || now >= kv.Value || !kv.Key.isActiveAndEnabled) _done.Add(kv.Key);
            }

            foreach (var a in _done)
            {
                if (a != null) a.speed = 1f;
                _until.Remove(a);
            }
        }

        private void OnDestroy()
        {
            foreach (var a in _until.Keys)
            {
                if (a != null) a.speed = 1f;
            }

            _until.Clear();
            if (_runner == this) _runner = null;
        }
    }
}
