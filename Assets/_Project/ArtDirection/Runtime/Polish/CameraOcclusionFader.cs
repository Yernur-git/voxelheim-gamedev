using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Keeps the hero visible behind trees: every frame three sight lines (feet, chest, head) run from the
    /// camera to the hero; trees whose (slightly shrunk) bounds cut a line, or whose crown the camera is inside of,
    /// dissolve with a screen-door dither
    /// (AD_VoxelLit _DitherFade) and come back once the line is clear. Smoothed both ways, shadows kept.
    /// Houses, rocks and terrain are not faded: the orbit camera slides in front of them instead.
    /// When a wall right behind the hero (a boss fight at a closed gate) leaves the camera less than ~1.5 m of room,
    /// the hero dissolves the same way, so the hero's head does not fill the screen and the enemy stays visible.
    /// Runs after ThirdPersonCamera (order 100) has placed the camera. No allocations per frame.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class CameraOcclusionFader : MonoBehaviour
    {
        private static readonly int DitherFadeId = Shader.PropertyToID("_DitherFade");

        private sealed class Group
        {
            public Renderer[] Renderers;
            public Bounds Bounds;
            public Bounds Around; // full bounds plus a margin: the camera inside it sees the crown from within
            public float Fade;
            public float Applied;
        }

        [SerializeField] private ThirdPersonCamera orbit;
        [SerializeField, Tooltip("Name prefixes of world objects that may be dissolved.")]
        private string[] prefixes = { "AD_Tree" };
        [SerializeField, Range(0f, 1f)] private float fadedAmount = 0.8f;
        [SerializeField] private float fadeInTime = 0.12f;
        [SerializeField] private float fadeOutTime = 0.3f;
        [SerializeField, Tooltip("Bounds shrink so near misses past the canopy edge do not trigger.")]
        private float boundsShrink = 0.82f;
        [SerializeField, Tooltip("A tree also dissolves while the camera is inside its full bounds grown by this margin (m): " +
                                 "the orbit camera may pass through a crown (only trunks collide), which otherwise " +
                                 "fills the view with leaves.")]
        private float cameraInsideMargin = 0.4f;

        [Header("Hero at close range")]
        [SerializeField, Tooltip("Camera distance (m) where the hero starts to dissolve.")]
        private float heroFadeStartDistance = 1.5f;
        [SerializeField, Tooltip("Camera distance (m) of the full hero fade.")]
        private float heroFadeFullDistance = 0.9f;
        [SerializeField, Range(0f, 1f)] private float heroFadedAmount = 0.7f;

        private readonly List<Group> _groups = new List<Group>();
        private readonly List<Renderer> _heroRenderers = new List<Renderer>();
        private float _heroFade;
        private float _heroApplied;
        private readonly Vector3[] _points = new Vector3[3];
        private MaterialPropertyBlock _block;
        private bool _collected;

        /// <summary>How much the hero is dissolved right now (0 = solid), for tests and debugging.</summary>
        public float HeroFade => _heroFade;

        /// <summary>Trees dissolved right now (tests, debug).</summary>
        public int FadedCount { get; private set; }
        public int GroupCount => _groups.Count;

        public void Configure(ThirdPersonCamera camera) => orbit = camera;

        private void Collect()
        {
            _collected = true;
            _groups.Clear();
            var seen = new HashSet<Renderer>();
            foreach (var lod in FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!Matches(lod.name)) continue;
                var list = new List<Renderer>();
                foreach (var l in lod.GetLODs())
                foreach (var r in l.renderers)
                    if (r != null && seen.Add(r)) list.Add(r);
                Add(list);
            }

            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (seen.Contains(r) || !Matches(r.name)) continue;
                seen.Add(r);
                Add(new List<Renderer> { r });
            }
        }

        private void Add(List<Renderer> renderers)
        {
            if (renderers.Count == 0) return;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            var around = b;
            around.Expand(cameraInsideMargin * 2f);
            b.extents *= boundsShrink;
            _groups.Add(new Group { Renderers = renderers.ToArray(), Bounds = b, Around = around });
        }

        private bool Matches(string n)
        {
            foreach (var p in prefixes)
                if (n.StartsWith(p, System.StringComparison.Ordinal)) return true;
            return false;
        }

        private void LateUpdate()
        {
            if (orbit == null || orbit.Target == null) return;
            if (!_collected) Collect();
            var cam = transform.position;
            var root = orbit.Target.position;
            _points[0] = root + Vector3.up * 0.4f;
            _points[1] = root + Vector3.up * 1.1f;
            _points[2] = root + Vector3.up * 1.75f;
            var dt = ThirdPersonCamera.FrameDeltaTime; // unscaled; follows the fixed step in capture mode
            var faded = 0;
            foreach (var g in _groups)
            {
                var hit = g.Around.Contains(cam) || CutsSightLine(g, cam);

                var goal = hit ? fadedAmount : 0f;
                var time = hit ? fadeInTime : fadeOutTime;
                g.Fade = Mathf.MoveTowards(g.Fade, goal, dt / Mathf.Max(0.01f, time) * fadedAmount);
                if (g.Fade > 0f) faded++;
                if (!Mathf.Approximately(g.Fade, g.Applied)) Apply(g);
            }

            FadedCount = faded;
            UpdateHeroFade(dt);
        }

        private bool CutsSightLine(Group g, Vector3 cam)
        {
            foreach (var p in _points)
            {
                var d = p - cam;
                var len = d.magnitude;
                if (len < 1e-3f) continue;
                if (g.Bounds.IntersectRay(new Ray(cam, d / len), out var at) && at < len - 0.2f) return true;
            }

            return false;
        }

        private void UpdateHeroFade(float dt)
        {
            var span = Mathf.Max(0.01f, heroFadeStartDistance - heroFadeFullDistance);
            var goal = heroFadedAmount * Mathf.Clamp01((heroFadeStartDistance - orbit.CurrentDistance) / span);
            _heroFade = Mathf.MoveTowards(_heroFade, goal, dt / Mathf.Max(0.01f, goal > _heroFade ? fadeInTime : fadeOutTime) * heroFadedAmount);
            // Re-applied every frame while dissolved: HitFlash clears the hero's property blocks when a flash ends.
            if (_heroFade <= 0f && _heroApplied <= 0f) return;
            _heroApplied = _heroFade;
            orbit.Target.GetComponentsInChildren(false, _heroRenderers); // re-read: the weapon model can change
            _block ??= new MaterialPropertyBlock();
            foreach (var r in _heroRenderers)
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                if (_heroFade <= 0f)
                {
                    r.SetPropertyBlock(null);
                    continue;
                }

                r.GetPropertyBlock(_block);
                _block.SetFloat(DitherFadeId, _heroFade);
                r.SetPropertyBlock(_block);
            }
        }

        private void Apply(Group g)
        {
            g.Applied = g.Fade;
            _block ??= new MaterialPropertyBlock();
            foreach (var r in g.Renderers)
            {
                if (r == null) continue;
                if (g.Fade <= 0f)
                {
                    r.SetPropertyBlock(null); // back to the SRP-batched path
                    continue;
                }

                r.GetPropertyBlock(_block);
                _block.SetFloat(DitherFadeId, g.Fade);
                r.SetPropertyBlock(_block);
            }
        }

        private void OnDisable()
        {
            if (_heroApplied > 0f)
            {
                foreach (var r in _heroRenderers)
                    if (r != null && !(r is ParticleSystemRenderer) && !(r is TrailRenderer)) r.SetPropertyBlock(null);
                _heroFade = _heroApplied = 0f;
            }

            foreach (var g in _groups)
            {
                if (g.Fade <= 0f) continue;
                g.Fade = 0f;
                Apply(g);
            }
        }
    }
}
