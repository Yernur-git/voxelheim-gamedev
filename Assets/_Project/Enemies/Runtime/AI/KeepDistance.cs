using System;

namespace Voxelheim.Enemies.AI
{
    /// <summary>What a ranged enemy wants to do about its distance to the target.</summary>
    public enum RangedMove
    {
        /// <summary>Too far to cast: close in (the normal Chase of <see cref="EnemyBrain"/> does this).</summary>
        Approach = 0,

        /// <summary>Good distance: stand and cast.</summary>
        Hold = 1,

        /// <summary>The target is too close: back away before casting again.</summary>
        Retreat = 2,
    }

    /// <summary>
    /// Plain C# spacing rule of a ranged caster (enemy.goblin_shaman), fully unit-tested:
    /// <code>
    ///   distance &lt; retreatBelow            → Retreat (until distance ≥ retreatUntil, hysteresis)
    ///   retreatBelow … castRange            → Hold (cast when the attack cooldown is ready)
    ///   distance &gt; castRange               → Approach
    ///   retreating longer than maxRetreat  → cornered: Hold for restSeconds, then may retreat again
    /// </code>
    /// No Unity calls, no allocations.
    /// </summary>
    public sealed class KeepDistance
    {
        private bool _retreating;
        private float _retreatStarted;
        private float _restUntil = float.NegativeInfinity;

        public KeepDistance(float retreatBelow, float retreatUntil, float castRange, float maxRetreatSeconds = 2.5f, float restSeconds = 2f)
        {
            if (!(retreatBelow > 0f)) throw new ArgumentOutOfRangeException(nameof(retreatBelow));
            RetreatBelow = retreatBelow;
            RetreatUntil = Math.Max(retreatUntil, retreatBelow);
            CastRange = Math.Max(castRange, RetreatUntil);
            MaxRetreatSeconds = Math.Max(0.1f, maxRetreatSeconds);
            RestSeconds = Math.Max(0f, restSeconds);
        }

        public float RetreatBelow { get; }
        public float RetreatUntil { get; }
        public float CastRange { get; }
        public float MaxRetreatSeconds { get; }
        public float RestSeconds { get; }

        /// <summary>The last decision.</summary>
        public RangedMove Move { get; private set; } = RangedMove.Approach;

        public bool IsRetreating => _retreating;

        /// <summary>Spawn / reuse from the pool.</summary>
        public void Reset()
        {
            _retreating = false;
            _retreatStarted = 0f;
            _restUntil = float.NegativeInfinity;
            Move = RangedMove.Approach;
        }

        /// <summary>Decides from the horizontal target distance at time <paramref name="now"/>.</summary>
        public RangedMove Decide(float distance, float now)
        {
            if (float.IsNaN(distance)) distance = float.PositiveInfinity;

            if (_retreating)
            {
                if (distance >= RetreatUntil) _retreating = false;
                else if (now - _retreatStarted >= MaxRetreatSeconds) GiveUp(now);
            }
            else if (distance < RetreatBelow && now >= _restUntil)
            {
                _retreating = true;
                _retreatStarted = now;
            }

            Move = _retreating ? RangedMove.Retreat : distance > CastRange ? RangedMove.Approach : RangedMove.Hold;
            return Move;
        }

        /// <summary>No way to back off (cornered, no NavMesh behind): stand and fight for <see cref="RestSeconds"/>.</summary>
        public void GiveUp(float now)
        {
            _retreating = false;
            _restUntil = now + RestSeconds;
            if (Move == RangedMove.Retreat) Move = RangedMove.Hold;
        }

        /// <summary>True when standing in range (the caller still waits for the attack cooldown).</summary>
        public bool CanCast(float distance) => !_retreating && distance <= CastRange;
    }
}
