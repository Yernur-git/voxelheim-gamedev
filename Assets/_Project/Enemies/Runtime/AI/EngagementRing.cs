using UnityEngine;

namespace Voxelheim.Enemies.AI
{
    /// <summary>
    /// Spreads melee enemies around their target instead of letting them all path to the same point:
    /// the ring has <see cref="SlotCount"/> evenly spaced angles; an enemy that starts chasing takes the free
    /// slot closest to the side it comes from and keeps it until it stops engaging. When every inner slot
    /// is taken, newcomers get an outer slot (a step further out) and move in as soon as an inner one frees.
    /// Only positioning: attack range, timing and damage stay the brain's and the controller's.
    /// Plain C#, no allocations after construction; one ring per target (the player).
    /// </summary>
    public sealed class EngagementRing
    {
        public const int SlotCount = 6; // 60 degrees apart: about 1.2 m between neighbours on a 1.15 m ring
        private const float SlotStep = 360f / SlotCount;

        private readonly object[] _inner = new object[SlotCount];
        private readonly object[] _outer = new object[SlotCount];

        /// <summary>Shared ring of the (single) player target.</summary>
        public static EngagementRing Shared { get; } = new EngagementRing();

        public int InnerTaken
        {
            get
            {
                var n = 0;
                foreach (var o in _inner)
                    if (o != null) n++;
                return n;
            }
        }

        /// <summary>
        /// Where `owner` should stand: on its slot around `target`, `innerRadius` away (or `outerRadius`
        /// when it holds an outer slot). Takes or upgrades a slot as needed.
        /// </summary>
        public Vector3 Destination(object owner, Vector3 self, Vector3 target, float innerRadius, float outerRadius)
        {
            var bearing = Bearing(target, self);
            var inner = Find(_inner, owner);
            if (inner < 0)
            {
                inner = Closest(_inner, bearing);
                if (inner >= 0)
                {
                    Release(owner);
                    _inner[inner] = owner;
                }
            }

            if (inner >= 0) return Point(target, inner, innerRadius);

            var outer = Find(_outer, owner);
            if (outer < 0)
            {
                outer = Closest(_outer, bearing);
                if (outer < 0) return target; // more enemies than slots: plain chase
                _outer[outer] = owner;
            }

            return Point(target, outer, outerRadius);
        }

        /// <summary>Frees every slot `owner` holds (stopped chasing, died, despawned).</summary>
        public void Release(object owner)
        {
            if (owner == null) return;
            for (var i = 0; i < SlotCount; i++)
            {
                if (ReferenceEquals(_inner[i], owner)) _inner[i] = null;
                if (ReferenceEquals(_outer[i], owner)) _outer[i] = null;
            }
        }

        public void Clear()
        {
            for (var i = 0; i < SlotCount; i++) _inner[i] = _outer[i] = null;
        }

        /// <summary>Removes owners that are gone (destroyed Unity objects).</summary>
        public void Prune()
        {
            for (var i = 0; i < SlotCount; i++)
            {
                if (_inner[i] is Object a && a == null) _inner[i] = null;
                if (_outer[i] is Object b && b == null) _outer[i] = null;
            }
        }

        public static Vector3 Point(Vector3 target, int slot, float radius)
        {
            var a = slot * SlotStep * Mathf.Deg2Rad;
            return target + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
        }

        private static float Bearing(Vector3 from, Vector3 to)
        {
            var d = to - from;
            return d.x * d.x + d.z * d.z < 1e-6f ? 0f : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        private static int Find(object[] slots, object owner)
        {
            for (var i = 0; i < SlotCount; i++)
                if (ReferenceEquals(slots[i], owner)) return i;
            return -1;
        }

        private static int Closest(object[] slots, float bearing)
        {
            var best = -1;
            var bestDelta = float.MaxValue;
            for (var i = 0; i < SlotCount; i++)
            {
                if (slots[i] != null && !(slots[i] is Object o && o == null)) continue;
                var delta = Mathf.Abs(Mathf.DeltaAngle(bearing, i * SlotStep));
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = i;
                }
            }

            return best;
        }
    }
}
