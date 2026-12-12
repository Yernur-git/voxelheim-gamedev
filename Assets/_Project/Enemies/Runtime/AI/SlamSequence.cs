using UnityEngine;

namespace Voxelheim.Enemies.AI
{
    public enum SlamStage
    {
        Idle = 0,

        /// <summary>The ring is on the ground; the boss winds up (or is in the air for a leap).</summary>
        Telegraph = 1,

        /// <summary>After the impact, a short recovery before the normal AI resumes.</summary>
        Recover = 2,
    }

    public enum SlamEvent
    {
        None = 0,

        /// <summary>The telegraph is over: deal the area damage now (raised once per slam).</summary>
        Impact = 1,

        /// <summary>Recovery is over: hand control back to the normal AI (raised once per slam).</summary>
        Finished = 2,
    }

    /// <summary>
    /// Plain C# timing of one telegraphed ground slam: Begin → Telegraph (<see cref="TelegraphSeconds"/>) →
    /// <see cref="SlamEvent.Impact"/> → Recover (<see cref="RecoverSeconds"/>) → <see cref="SlamEvent.Finished"/> → Idle.
    /// <see cref="Cancel"/> (death, despawn) goes straight to Idle without an impact. Unit-tested, no allocations.
    /// </summary>
    public sealed class SlamSequence
    {
        private float _startTime;

        public SlamSequence(float telegraphSeconds, float recoverSeconds)
        {
            TelegraphSeconds = Mathf.Max(0.05f, telegraphSeconds);
            RecoverSeconds = Mathf.Max(0f, recoverSeconds);
        }

        public float TelegraphSeconds { get; }
        public float RecoverSeconds { get; }
        public SlamStage Stage { get; private set; }
        public Vector3 Origin { get; private set; }
        public Vector3 Point { get; private set; }

        /// <summary>True from Begin until Finished / Cancel: the normal AI must not move or attack.</summary>
        public bool IsBusy => Stage != SlamStage.Idle;

        /// <summary>Time.time of the impact of the current slam.</summary>
        public float ImpactTime => _startTime + TelegraphSeconds;

        /// <summary>Starts a slam that lands on <paramref name="point"/> (from <paramref name="origin"/> for a leap).</summary>
        public void Begin(float now, Vector3 origin, Vector3 point)
        {
            _startTime = now;
            Origin = origin;
            Point = point;
            Stage = SlamStage.Telegraph;
        }

        /// <summary>0 at Begin … 1 at the impact (telegraph fill).</summary>
        public float TelegraphProgress(float now)
        {
            if (Stage != SlamStage.Telegraph) return Stage == SlamStage.Recover ? 1f : 0f;
            return Mathf.Clamp01((now - _startTime) / TelegraphSeconds);
        }

        public SlamEvent Tick(float now)
        {
            switch (Stage)
            {
                case SlamStage.Telegraph:
                    if (now < ImpactTime) return SlamEvent.None;
                    Stage = SlamStage.Recover;
                    return SlamEvent.Impact;
                case SlamStage.Recover:
                    if (now < ImpactTime + RecoverSeconds) return SlamEvent.None;
                    Stage = SlamStage.Idle;
                    return SlamEvent.Finished;
                default:
                    return SlamEvent.None;
            }
        }

        public void Cancel()
        {
            Stage = SlamStage.Idle;
        }
    }
}
