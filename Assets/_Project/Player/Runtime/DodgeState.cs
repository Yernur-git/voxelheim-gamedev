using System;
using UnityEngine;

namespace Voxelheim.Player
{
    [Serializable]
    public struct DodgeSettings
    {
        [Tooltip("Length of the dodge roll in seconds.")] public float duration;
        [Tooltip("Roll speed in m/s.")] public float speed;
        [Tooltip("Invulnerability starts this many seconds after the dodge starts.")] public float invulnerableFrom;
        [Tooltip("Invulnerability ends this many seconds after the dodge starts.")] public float invulnerableTo;
        [Tooltip("Seconds from one dodge start to the next possible one (at least the duration).")] public float cooldown;

        public static DodgeSettings Default => new DodgeSettings
        {
            duration = 0.45f, speed = 8.5f, invulnerableFrom = 0.05f, invulnerableTo = 0.35f, cooldown = 1.0f,
        };
    }

    /// <summary>Pure dodge timing: active window, short invulnerability window and cooldown.</summary>
    public sealed class DodgeState
    {
        private DodgeSettings _settings;
        private float _startedAt = float.NegativeInfinity;
        private float _readyAt = float.NegativeInfinity;

        public DodgeState(DodgeSettings settings) => _settings = settings;

        public DodgeSettings Settings
        {
            get => _settings;
            set => _settings = value;
        }

        public bool CanStart(float now) => now >= _readyAt && !IsDodging(now);

        public bool TryStart(float now)
        {
            if (!CanStart(now)) return false;
            _startedAt = now;
            _readyAt = now + Mathf.Max(_settings.cooldown, _settings.duration);
            return true;
        }

        public bool IsDodging(float now) => now >= _startedAt && now < _startedAt + _settings.duration;

        public bool IsInvulnerable(float now)
        {
            var t = now - _startedAt;
            return t >= _settings.invulnerableFrom && t < _settings.invulnerableTo && t < _settings.duration;
        }

        public float CooldownRemaining(float now) => Mathf.Max(0f, _readyAt - now);

        public void Reset()
        {
            _startedAt = float.NegativeInfinity;
            _readyAt = float.NegativeInfinity;
        }
    }
}
