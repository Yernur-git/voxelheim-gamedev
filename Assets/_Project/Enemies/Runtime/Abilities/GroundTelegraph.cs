using UnityEngine;
using UnityEngine.Rendering;

namespace Voxelheim.Enemies.Abilities
{
    /// <summary>
    /// Flat warning decal for a slam: a thin ring at the full damage radius and a disc that fills it as the impact
    /// approaches. Two small procedural meshes (built once in <see cref="EnsureBuilt"/>) with unlit, opaque materials;
    /// no light, no shadows, no per-frame allocations. While shown it is detached to world space (the owner moves or
    /// leaps); <see cref="Hide"/> puts it back under its owner.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GroundTelegraph : MonoBehaviour
    {
        private const int Segments = 48;

        [SerializeField] private Material ringMaterial;
        [SerializeField] private Material fillMaterial;
        [SerializeField, Range(0.5f, 0.99f), Tooltip("Inner radius of the ring as a fraction of the outer radius.")]
        private float ringInner = 0.86f;
        [SerializeField, Min(0f), Tooltip("Height above the ground point (avoids z-fighting).")]
        private float lift = 0.06f;

        private Transform _home;
        private Transform _fill;
        private MeshRenderer _ringRenderer;
        private MeshRenderer _fillRenderer;
        private float _radius = 1f;

        public bool IsShown { get; private set; }
        public float Radius => _radius;
        public Vector3 Center => transform.position;

        /// <summary>Current fill (0 … 1).</summary>
        public float Progress { get; private set; }

        public void Configure(Material ring, Material fill)
        {
            ringMaterial = ring;
            fillMaterial = fill;
            if (_ringRenderer != null) _ringRenderer.sharedMaterial = ring;
            if (_fillRenderer != null) _fillRenderer.sharedMaterial = fill;
        }

        private void Awake() => EnsureBuilt();

        /// <summary>Creates the ring and fill objects once (also callable before Awake, e.g. from tests).</summary>
        public void EnsureBuilt()
        {
            if (_ringRenderer != null) return;
            _home = transform.parent;
            _ringRenderer = CreatePart("Ring", BuildRing(ringInner, 1f), ringMaterial);
            _fillRenderer = CreatePart("Fill", BuildDisc(ringInner), fillMaterial);
            _fill = _fillRenderer.transform;
            _fill.localPosition = new Vector3(0f, -0.01f, 0f);
            SetVisible(false);
        }

        /// <summary>Shows the warning at <paramref name="groundPoint"/> with the damage <paramref name="radius"/>.</summary>
        public void Show(Vector3 groundPoint, float radius, Transform worldParent)
        {
            EnsureBuilt();
            if (_home == null) _home = transform.parent;
            _radius = Mathf.Max(0.1f, radius);
            transform.SetParent(worldParent, false);
            transform.SetPositionAndRotation(groundPoint + Vector3.up * lift, Quaternion.identity);
            transform.localScale = new Vector3(_radius, 1f, _radius);
            IsShown = true;
            SetProgress(0f);
            SetVisible(true);
        }

        /// <summary>0 … 1: the inner disc grows to the ring.</summary>
        public void SetProgress(float progress)
        {
            Progress = Mathf.Clamp01(progress);
            if (_fill == null) return;
            var s = Mathf.Max(0.02f, Progress);
            _fill.localScale = new Vector3(s, 1f, s);
        }

        public void Hide()
        {
            if (_ringRenderer == null) return;
            SetVisible(false);
            IsShown = false;
            Progress = 0f;
            if (_home != null && transform.parent != _home)
            {
                transform.SetParent(_home, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
                transform.localScale = Vector3.one;
            }
        }

        /// <summary>True when <paramref name="point"/> is inside the shown circle (ground plane).</summary>
        public bool Contains(Vector3 point)
        {
            var c = transform.position;
            var dx = point.x - c.x;
            var dz = point.z - c.z;
            return IsShown && dx * dx + dz * dz <= _radius * _radius;
        }

        private void OnDestroy()
        {
            if (_ringRenderer != null) DestroyMesh(_ringRenderer);
            if (_fillRenderer != null) DestroyMesh(_fillRenderer);
        }

        private static void DestroyMesh(MeshRenderer renderer)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;
            if (Application.isPlaying) Destroy(filter.sharedMesh);
            else DestroyImmediate(filter.sharedMesh);
        }

        private void SetVisible(bool visible)
        {
            if (_ringRenderer != null) _ringRenderer.enabled = visible;
            if (_fillRenderer != null) _fillRenderer.enabled = visible;
        }

        private MeshRenderer CreatePart(string partName, Mesh mesh, Material material)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return renderer;
        }

        /// <summary>Flat annulus in the XZ plane facing up, radius 1 = outer edge.</summary>
        public static Mesh BuildRing(float inner, float outer)
        {
            var vertices = new Vector3[Segments * 2];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[Segments * 6];
            for (var i = 0; i < Segments; i++)
            {
                var a = i * Mathf.PI * 2f / Segments;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                vertices[i * 2] = dir * inner;
                vertices[i * 2 + 1] = dir * outer;
                normals[i * 2] = normals[i * 2 + 1] = Vector3.up;
                var n = (i + 1) % Segments;
                var t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = i * 2 + 1;
                triangles[t + 2] = n * 2 + 1;
                triangles[t + 3] = i * 2;
                triangles[t + 4] = n * 2 + 1;
                triangles[t + 5] = n * 2;
            }

            var mesh = new Mesh { name = "TelegraphRing", vertices = vertices, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Flat disc in the XZ plane facing up.</summary>
        public static Mesh BuildDisc(float radius)
        {
            var vertices = new Vector3[Segments + 1];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[Segments * 3];
            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;
            for (var i = 0; i < Segments; i++)
            {
                var a = i * Mathf.PI * 2f / Segments;
                vertices[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
                normals[i + 1] = Vector3.up;
                var t = i * 3;
                triangles[t] = 0;
                triangles[t + 1] = i + 1;
                triangles[t + 2] = (i + 1) % Segments + 1;
            }

            var mesh = new Mesh { name = "TelegraphFill", vertices = vertices, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
