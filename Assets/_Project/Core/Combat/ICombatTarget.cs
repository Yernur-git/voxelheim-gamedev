using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>
    /// Read-only view of an enemy for the HUD target frame (name, level, health above the active enemy).
    /// Display only: nothing here changes combat. Implemented by Enemy &amp; Progression, read by UI &amp; Services.
    /// </summary>
    public interface ICombatTarget
    {
        string NameKey { get; }
        string DefaultName { get; }

        /// <summary>Display level of the enemy type (EnemyDefinition).</summary>
        int Level { get; }

        float Health { get; }
        float MaxHealth { get; }
        bool IsAlive { get; }

        /// <summary>True while it chases or attacks the player.</summary>
        bool IsEngaged { get; }

        /// <summary>Time.time of the last damage it took, or a negative value if never hit since it spawned.</summary>
        float LastDamagedTime { get; }

        /// <summary>World point just above the head, where the frame is drawn.</summary>
        Vector3 LabelPosition { get; }
    }

    /// <summary>The enemies that are currently active in the scene (registered on enable, removed on disable).</summary>
    public static class CombatTargets
    {
        private static readonly List<ICombatTarget> ActiveList = new List<ICombatTarget>();

        public static IReadOnlyList<ICombatTarget> Active => ActiveList;

        public static void Register(ICombatTarget target)
        {
            if (target != null && !ActiveList.Contains(target)) ActiveList.Add(target);
        }

        public static void Unregister(ICombatTarget target) => ActiveList.Remove(target);

        /// <summary>
        /// The target to show: the enemy hit last (within <paramref name="hitMemory"/> seconds), otherwise the nearest
        /// engaged enemy within <paramref name="range"/> of <paramref name="origin"/>; null if none.
        /// </summary>
        public static ICombatTarget Pick(Vector3 origin, float now, float range = 22f, float hitMemory = 6f)
        {
            ICombatTarget best = null;
            var bestHit = float.NegativeInfinity;
            for (var i = 0; i < ActiveList.Count; i++)
            {
                var t = ActiveList[i];
                if (t == null || !t.IsAlive || t.LastDamagedTime < 0f || now - t.LastDamagedTime > hitMemory) continue;
                if ((t.LabelPosition - origin).sqrMagnitude > range * range) continue;
                if (t.LastDamagedTime > bestHit)
                {
                    bestHit = t.LastDamagedTime;
                    best = t;
                }
            }

            if (best != null) return best;
            var bestDistance = range * range;
            for (var i = 0; i < ActiveList.Count; i++)
            {
                var t = ActiveList[i];
                if (t == null || !t.IsAlive || !t.IsEngaged) continue;
                var d = (t.LabelPosition - origin).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = t;
                }
            }

            return best;
        }
    }
}

namespace Voxelheim.Core
{
    /// <summary>
    /// A boss or mini-boss (Enemy &amp; Progression). The UI shows a large health bar with the name and phase while one is
    /// engaged. Display only.
    /// </summary>
    public interface IBossTarget : ICombatTarget
    {
        /// <summary>True for the final boss, false for a mini-boss.</summary>
        bool IsFinalBoss { get; }

        /// <summary>1-based fight phase (changes at HP thresholds).</summary>
        int Phase { get; }
    }

    public static class BossTargets
    {
        /// <summary>The engaged (or recently hit) living boss nearest to <paramref name="origin"/>, or null.</summary>
        public static IBossTarget Find(Vector3 origin, float now, float range = 30f, float hitMemory = 8f)
        {
            IBossTarget best = null;
            var bestDistance = range * range;
            var active = CombatTargets.Active;
            for (var i = 0; i < active.Count; i++)
            {
                if (!(active[i] is IBossTarget boss) || !boss.IsAlive) continue;
                var recentlyHit = boss.LastDamagedTime >= 0f && now - boss.LastDamagedTime <= hitMemory;
                if (!boss.IsEngaged && !recentlyHit) continue;
                var d = (boss.LabelPosition - origin).sqrMagnitude;
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = boss;
                }
            }

            return best;
        }
    }
}
