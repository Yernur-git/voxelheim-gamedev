using NUnit.Framework;
using UnityEngine;

namespace Voxelheim.UI.Tests
{
    /// <summary>World → minimap mapping of <see cref="MinimapMath"/> (north-up, +z up), clamping and the arrow angle.</summary>
    public class MinimapMathTests
    {
        private static readonly Rect Village = new Rect(-40f, -20f, 80f, 40f); // x -40..40, z -20..20

        [Test]
        public void Corners_and_centre_map_to_the_unit_square()
        {
            AssertNear(new Vector2(0f, 0f), MinimapMath.WorldToNormalized(Village, new Vector3(-40f, 5f, -20f)), "south-west");
            AssertNear(new Vector2(1f, 1f), MinimapMath.WorldToNormalized(Village, new Vector3(40f, -3f, 20f)), "north-east");
            AssertNear(new Vector2(0.5f, 0.5f), MinimapMath.WorldToNormalized(Village, Vector3.zero), "centre");
            AssertNear(new Vector2(0.75f, 0.25f), MinimapMath.WorldToNormalized(Village, new Vector3(20f, 0f, -10f)), "height is ignored");
        }

        [Test]
        public void Empty_bounds_map_to_the_centre()
        {
            AssertNear(new Vector2(0.5f, 0.5f), MinimapMath.WorldToNormalized(new Rect(3f, 3f, 0f, 0f), new Vector3(100f, 0f, -100f)), "no area");
        }

        [Test]
        public void Normalized_to_local_is_centred()
        {
            var size = new Vector2(200f, 100f);
            AssertNear(new Vector2(-100f, -50f), MinimapMath.NormalizedToLocal(Vector2.zero, size), "bottom-left");
            AssertNear(Vector2.zero, MinimapMath.NormalizedToLocal(new Vector2(0.5f, 0.5f), size), "centre");
            AssertNear(new Vector2(50f, 50f), MinimapMath.NormalizedToLocal(new Vector2(0.75f, 1f), size), "top");
        }

        [Test]
        public void Points_inside_are_not_clamped()
        {
            var p = new Vector2(0.8f, 0.3f);
            Assert.IsFalse(MinimapMath.ClampToEdge(ref p, 0.05f));
            AssertNear(new Vector2(0.8f, 0.3f), p, "unchanged");
            Assert.IsTrue(MinimapMath.IsInside(p));
        }

        [Test]
        public void Points_outside_are_clamped_towards_the_centre_keeping_the_direction()
        {
            var east = new Vector2(3f, 0.5f);
            Assert.IsTrue(MinimapMath.ClampToEdge(ref east, 0.1f));
            AssertNear(new Vector2(0.9f, 0.5f), east, "east edge");

            var northEast = new Vector2(2.5f, 1.5f); // direction (2, 1) from the centre
            Assert.IsTrue(MinimapMath.ClampToEdge(ref northEast, 0f));
            AssertNear(new Vector2(1f, 0.75f), northEast, "same direction, on the edge");
            Assert.IsTrue(MinimapMath.IsInside(northEast));

            var southWest = new Vector2(-1f, -1f);
            MinimapMath.ClampToEdge(ref southWest, 0.05f);
            AssertNear(new Vector2(0.05f, 0.05f), southWest, "corner with inset");

            var nan = new Vector2(float.NaN, 0.2f);
            Assert.IsTrue(MinimapMath.ClampToEdge(ref nan, 0f));
            AssertNear(new Vector2(0.5f, 0.5f), nan, "invalid point goes to the centre");
        }

        [Test]
        public void Map_keeps_the_aspect_of_the_bounds()
        {
            AssertNear(new Vector2(200f, 100f), MinimapMath.FitSize(Village, new Vector2(200f, 200f)), "wide area");
            AssertNear(new Vector2(100f, 200f), MinimapMath.FitSize(new Rect(0f, 0f, 30f, 60f), new Vector2(200f, 200f)), "tall area");
            AssertNear(new Vector2(200f, 200f), MinimapMath.FitSize(new Rect(0f, 0f, 0f, 0f), new Vector2(200f, 200f)), "no area: whole frame");
        }

        [Test]
        public void Arrow_angle_is_zero_for_north_and_turns_clockwise()
        {
            Assert.AreEqual(0f, MinimapMath.ArrowAngle(Vector3.forward), 1e-3f, "north");
            Assert.AreEqual(-90f, MinimapMath.ArrowAngle(Vector3.right), 1e-3f, "east");
            Assert.AreEqual(90f, MinimapMath.ArrowAngle(Vector3.left), 1e-3f, "west");
            Assert.AreEqual(180f, Mathf.Abs(MinimapMath.ArrowAngle(Vector3.back)), 1e-3f, "south");
            Assert.AreEqual(0f, MinimapMath.ArrowAngle(Vector3.up), 1e-3f, "looking straight up: no heading");
        }

        private static void AssertNear(Vector2 expected, Vector2 actual, string message)
        {
            Assert.AreEqual(expected.x, actual.x, 1e-3f, message + " (x)");
            Assert.AreEqual(expected.y, actual.y, 1e-3f, message + " (y)");
        }
    }
}
