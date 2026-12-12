using NUnit.Framework;
using UnityEngine;

namespace Voxelheim.World.Tests
{
    /// <summary>
    /// World labels stay readable: a label above the top screen edge ("+1 Wood" over a tall tree seen from close by)
    /// slides down inside the screen, a label in the top-right HUD corner (round minimap) fades out, others stay put.
    /// </summary>
    public class WorldLabelTests
    {
        private GameObject _cam, _host;
        private Camera _camera;

        [SetUp]
        public void SetUp()
        {
            _cam = new GameObject("LabelCam");
            _camera = _cam.AddComponent<Camera>();
            _camera.fieldOfView = 60f;
            _camera.pixelRect = new Rect(0f, 0f, 1600f, 900f);
            _host = new GameObject("Host");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host);
            Object.DestroyImmediate(_cam);
        }

        private WorldLabel LabelAt(Vector3 viewport)
        {
            _host.transform.position = _camera.ViewportToWorldPoint(viewport);
            var label = WorldLabel.Create(_host.transform, Vector3.zero, "+1 Wood", 40);
            label.Place(_camera);
            return label;
        }

        private float TopPixels(WorldLabel label)
        {
            var screen = _camera.WorldToScreenPoint(label.transform.position);
            var depth = Vector3.Dot(label.transform.position - _cam.transform.position, _cam.transform.forward);
            var worldPerPixel = 2f * depth * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / _camera.pixelHeight;
            return screen.y + 40 * 1.3f * label.transform.lossyScale.y / worldPerPixel;
        }

        [Test]
        public void A_label_above_the_top_edge_slides_down_into_the_screen()
        {
            var label = LabelAt(new Vector3(0.4f, 0.98f, 8f));
            Assert.LessOrEqual(TopPixels(label), _camera.pixelHeight * (1f - WorldLabel.TopMargin) + 0.5f);
            Assert.AreEqual(1f, label.Alpha, 1e-4f, "outside the minimap corner it stays solid");
        }

        [Test]
        public void A_label_in_the_middle_stays_where_it_is()
        {
            var label = LabelAt(new Vector3(0.5f, 0.5f, 8f));
            Assert.Less((label.transform.position - _host.transform.position).magnitude, 1e-4f);
            Assert.AreEqual(1f, label.Alpha, 1e-4f);
        }

        [Test]
        public void A_label_under_the_minimap_corner_fades_out()
        {
            var label = LabelAt(new Vector3(0.95f, 0.85f, 8f));
            Assert.AreEqual(0f, label.Alpha, 1e-4f);
        }
    }
}
