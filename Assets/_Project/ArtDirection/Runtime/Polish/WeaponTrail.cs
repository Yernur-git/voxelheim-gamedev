using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Swoosh ribbon behind the weapon edge: samples a base and a tip point every frame while emitting,
    /// keeps them for `lifetime` seconds and builds a smoothed strip (Catmull-Rom subdivision, so the arc
    /// stays round at 30 fps). World-space mesh on its own object, one draw call, no allocations.
    /// </summary>
    public sealed class WeaponTrail : MonoBehaviour
    {
        private struct Sample
        {
            public Vector3 Base;
            public Vector3 Tip;
            public float Time;
        }

        [SerializeField] private float lifetime = 0.12f;
        [SerializeField, Range(1, 6)] private int subdivisions = 4;
        [SerializeField] private Material material;

        private readonly List<Sample> _samples = new List<Sample>(32);
        private readonly List<Vector3> _verts = new List<Vector3>(512);
        private readonly List<Color> _colors = new List<Color>(512);
        private readonly List<Vector2> _uvs = new List<Vector2>(512);
        private readonly List<int> _tris = new List<int>(1536);
        private Mesh _mesh;
        private GameObject _ribbon;
        private Transform _source;
        private Vector3 _localBase;
        private Vector3 _localTip;
        private Color _color = Color.white;
        private float _emitUntil = -1f;

        public bool Emitting => Time.time < _emitUntil;

        public void Setup(Material trailMaterial) => material = trailMaterial;

        private static readonly System.Collections.Generic.List<MeshFilter> s_filters = new System.Collections.Generic.List<MeshFilter>(8);

        /// <summary>
        /// Far end of the weapon held by `socket` (local to the socket): the mesh corner farthest from the grip. The blade
        /// tip of a sword / axe, the head of a staff. Measured on weapon change only.
        /// </summary>
        public static Vector3 MeasureTip(Transform socket)
        {
            var tip = Vector3.zero;
            var best = 0f;
            socket.GetComponentsInChildren(false, s_filters);
            foreach (var mf in s_filters)
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = socket.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (p.sqrMagnitude > best)
                    {
                        best = p.sqrMagnitude;
                        tip = p;
                    }
                }
            }

            s_filters.Clear();
            return tip;
        }

        /// <summary>Points of the weapon (in `source` local space) the ribbon spans.</summary>
        public void Attach(Transform source, Vector3 localBase, Vector3 localTip)
        {
            _source = source;
            _localBase = localBase;
            _localTip = localTip;
            _samples.Clear();
        }

        public void Emit(float seconds, Color color)
        {
            if (_source == null) return;
            if (!Emitting) _samples.Clear();
            _emitUntil = Time.time + seconds;
            _color = color;
        }

        private void Awake()
        {
            _ribbon = new GameObject("WeaponTrail");
            _ribbon.hideFlags = HideFlags.DontSave;
            _mesh = new Mesh { name = "WeaponTrail" };
            _mesh.MarkDynamic();
            _ribbon.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _ribbon.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = material;
        }

        private void OnDestroy()
        {
            if (_ribbon != null) Destroy(_ribbon);
            if (_mesh != null) Destroy(_mesh);
        }

        private void OnDisable()
        {
            _samples.Clear();
            if (_mesh != null) _mesh.Clear();
        }

        private void LateUpdate()
        {
            var now = Time.time;
            var r = _ribbon.GetComponent<MeshRenderer>();
            if (r.sharedMaterial != material) r.sharedMaterial = material;
            if (_source != null && Emitting && _source.gameObject.activeInHierarchy)
            {
                var s = new Sample { Base = _source.TransformPoint(_localBase), Tip = _source.TransformPoint(_localTip), Time = now };
                if (_samples.Count == 0 || (_samples[_samples.Count - 1].Tip - s.Tip).sqrMagnitude > 1e-6f) _samples.Add(s);
                else _samples[_samples.Count - 1] = s;
            }

            while (_samples.Count > 0 && now - _samples[0].Time > lifetime) _samples.RemoveAt(0);
            Build(now);
        }

        private void Build(float now)
        {
            _mesh.Clear();
            if (_samples.Count < 2) return;
            _verts.Clear();
            _colors.Clear();
            _uvs.Clear();
            _tris.Clear();
            var n = _samples.Count;
            for (var i = 0; i < n - 1; i++)
            {
                var s0 = _samples[Mathf.Max(0, i - 1)];
                var s1 = _samples[i];
                var s2 = _samples[i + 1];
                var s3 = _samples[Mathf.Min(n - 1, i + 2)];
                var steps = i == n - 2 ? subdivisions + 1 : subdivisions;
                for (var k = 0; k < steps; k++)
                {
                    var u = k / (float)subdivisions;
                    var b = CatmullRom(s0.Base, s1.Base, s2.Base, s3.Base, u);
                    var t = CatmullRom(s0.Tip, s1.Tip, s2.Tip, s3.Tip, u);
                    var time = Mathf.Lerp(s1.Time, s2.Time, u);
                    var age = Mathf.Clamp01((now - time) / lifetime);
                    var a = (1f - age) * (1f - age);
                    _verts.Add(b);
                    _verts.Add(t);
                    var c = _color;
                    c.a *= a;
                    _colors.Add(c);
                    _colors.Add(c);
                    _uvs.Add(new Vector2(age, 0f));
                    _uvs.Add(new Vector2(age, 1f));
                }
            }

            for (var v = 0; v + 3 < _verts.Count; v += 2)
            {
                _tris.Add(v);
                _tris.Add(v + 1);
                _tris.Add(v + 2);
                _tris.Add(v + 2);
                _tris.Add(v + 1);
                _tris.Add(v + 3);
            }

            _mesh.SetVertices(_verts);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
    }
}
