using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// Rotatable 3D model of the hero in the inventory. While the inventory is open it mirrors the hero's visible
    /// model (transforms, meshes, skinned meshes with their bones, the equipped weapon and the Animator in idle;
    /// no scripts, colliders or audio) far below the world on its own layer, and renders it with a private camera into
    /// a RenderTexture shown by a RawImage. Everything is destroyed when the inventory closes, so the scene keeps a
    /// single camera at rest. Drag (mouse or finger) turns the model.
    /// </summary>
    public sealed class CharacterPreview : MonoBehaviour, IDragHandler
    {
        [SerializeField] private RawImage image;
        [SerializeField] private Vector2Int textureSize = new Vector2Int(448, 576);
        [SerializeField] private Color background = new Color(0.05f, 0.06f, 0.085f, 1f);
        [SerializeField, Range(8, 31)] private int previewLayer = 31;
        [SerializeField] private Vector3 stageOrigin = new Vector3(0f, -1500f, 0f);
        [SerializeField] private float startYaw = 155f;
        [SerializeField] private float degreesPerPixel = 0.45f;

        private GameObject _stage;
        private Transform _pivot;
        private Camera _camera;
        private RenderTexture _texture;
        private Transform _source;
        private string _key;
        private bool _dirty;
        private int _dirtyFrame;
        private float _yaw;

        public bool HasModel => _stage != null && _pivot != null && _pivot.childCount > 0;
        public float Yaw => _yaw;
        public Camera PreviewCamera => _camera;

        private void Awake() => _yaw = startYaw;

        /// <summary>Shows <paramref name="source"/> (the hero root); rebuilt next frame when the key (e.g. weapon) changes.</summary>
        public void Show(Transform source, string key)
        {
            if (!Application.isPlaying) return;
            if (source == _source && key == _key && _stage != null) return;
            _source = source;
            _key = key;
            _dirty = true;
            _dirtyFrame = Time.frameCount;
        }

        public void OnDrag(PointerEventData eventData) => Rotate(-eventData.delta.x * degreesPerPixel);

        public void Rotate(float degrees)
        {
            _yaw = Mathf.Repeat(_yaw + degrees, 360f);
            if (_pivot != null) _pivot.localRotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void LateUpdate()
        {
            // One frame later, so the hero's own visuals (weapon socket) have reacted to an Equip first.
            if (_dirty && Time.frameCount > _dirtyFrame) Rebuild();
        }

        private void OnDisable() => Teardown();

        private void OnDestroy() => Teardown();

        private void Rebuild()
        {
            _dirty = false;
            Teardown();
            if (_source == null || image == null) return;

            var sourceAnimator = FindAnimator(_source);
            var sourceRoot = sourceAnimator != null ? sourceAnimator.transform : _source;

            _stage = new GameObject("InventoryPreviewStage") { hideFlags = HideFlags.DontSave, layer = previewLayer };
            _stage.transform.position = stageOrigin;
            _pivot = new GameObject("Pivot") { layer = previewLayer }.transform;
            _pivot.SetParent(_stage.transform, false);
            _pivot.localRotation = Quaternion.Euler(0f, _yaw, 0f);

            var map = new Dictionary<Transform, Transform>();
            var clone = Mirror(sourceRoot, _pivot, map);
            clone.localPosition = Vector3.zero;
            clone.localRotation = Quaternion.identity;
            clone.localScale = sourceRoot.lossyScale;
            foreach (var pair in map) CopyRenderers(pair.Key, pair.Value, map);

            if (sourceAnimator != null && sourceAnimator.runtimeAnimatorController != null)
            {
                var animator = clone.gameObject.AddComponent<Animator>();
                animator.avatar = sourceAnimator.avatar;
                animator.runtimeAnimatorController = sourceAnimator.runtimeAnimatorController;
                animator.applyRootMotion = false;
                animator.updateMode = AnimatorUpdateMode.UnscaledTime; // the game is paused in the inventory
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.fireEvents = false; // footstep / hit events have no receivers here
            }

            var bounds = ModelBounds(clone);
            _texture = new RenderTexture(textureSize.x, textureSize.y, 24, RenderTextureFormat.ARGB32) { name = "InventoryPreview", antiAliasing = 2 };
            _texture.Create();

            var cameraGo = new GameObject("PreviewCamera") { layer = previewLayer };
            cameraGo.transform.SetParent(_stage.transform, false);
            _camera = cameraGo.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = background;
            _camera.cullingMask = 1 << previewLayer;
            _camera.fieldOfView = 24f;
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 40f;
            _camera.allowHDR = false;
            _camera.targetTexture = _texture;
            _camera.depth = -50f;
            var height = Mathf.Max(0.5f, bounds.size.y);
            var distance = height * 0.62f / Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var look = bounds.center + Vector3.up * (height * 0.02f);
            cameraGo.transform.position = look + new Vector3(0f, height * 0.08f, distance);
            cameraGo.transform.LookAt(look);

            // A soft key light that only reaches the model (far below the world), so it reads well on the dark background.
            var lightGo = new GameObject("PreviewLight") { layer = previewLayer };
            lightGo.transform.SetParent(_stage.transform, false);
            lightGo.transform.position = look + new Vector3(-1.2f, height * 0.9f, distance * 0.6f);
            var key = lightGo.AddComponent<Light>();
            key.type = LightType.Point;
            key.range = distance * 2.5f;
            key.intensity = 2.2f;
            key.color = new Color(1f, 0.96f, 0.9f);
            key.shadows = LightShadows.None;
            key.cullingMask = 1 << previewLayer;

            image.texture = _texture;
            image.color = Color.white;
        }

        private Animator FindAnimator(Transform root)
        {
            foreach (var animator in root.GetComponentsInChildren<Animator>(false))
            {
                if (animator.isActiveAndEnabled && animator.runtimeAnimatorController != null) return animator;
            }

            return null;
        }

        private Transform Mirror(Transform source, Transform parent, Dictionary<Transform, Transform> map)
        {
            var copy = new GameObject(source.name) { layer = previewLayer }.transform;
            copy.SetParent(parent, false);
            copy.localPosition = source.localPosition;
            copy.localRotation = source.localRotation;
            copy.localScale = source.localScale;
            map[source] = copy;
            for (var i = 0; i < source.childCount; i++)
            {
                var child = source.GetChild(i);
                if (child.gameObject.activeSelf) Mirror(child, copy, map);
            }

            return copy;
        }

        private static void CopyRenderers(Transform source, Transform copy, Dictionary<Transform, Transform> map)
        {
            var meshRenderer = source.GetComponent<MeshRenderer>();
            var meshFilter = source.GetComponent<MeshFilter>();
            if (meshRenderer != null && meshRenderer.enabled && meshFilter != null && meshFilter.sharedMesh != null)
            {
                copy.gameObject.AddComponent<MeshFilter>().sharedMesh = meshFilter.sharedMesh;
                var r = copy.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = meshRenderer.sharedMaterials;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            var skinned = source.GetComponent<SkinnedMeshRenderer>();
            if (skinned != null && skinned.enabled && skinned.sharedMesh != null)
            {
                var r = copy.gameObject.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = skinned.sharedMesh;
                r.sharedMaterials = skinned.sharedMaterials;
                var bones = skinned.bones;
                var mapped = new Transform[bones.Length];
                for (var i = 0; i < bones.Length; i++) mapped[i] = bones[i] != null && map.TryGetValue(bones[i], out var b) ? b : copy;
                r.bones = mapped;
                r.rootBone = skinned.rootBone != null && map.TryGetValue(skinned.rootBone, out var root) ? root : copy;
                r.localBounds = skinned.localBounds;
                r.updateWhenOffscreen = true;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static Bounds ModelBounds(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(root.position + Vector3.up * 0.9f, new Vector3(1f, 1.8f, 1f));
            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private void Teardown()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_stage != null) Destroy(_stage);
            _stage = null;
            _pivot = null;
            _camera = null;
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
                _texture = null;
            }

            if (image != null) image.texture = null;
        }
    }
}
