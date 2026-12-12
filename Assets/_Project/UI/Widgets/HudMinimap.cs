using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// HUD minimap (top-right, north-up) of <see cref="IWorldMap"/>: the area picture (or a plain dark plate), pooled
    /// marker icons per <see cref="MapMarkerKind"/>, the current objective (highlighted, kept on the map edge when it is
    /// outside), the player as an arrow turning with <see cref="IPlayerCharacter.Root"/>, and the area name.
    /// Marker views are rebuilt only on <see cref="IWorldMap.MapChanged"/> (and when shown again); the player arrow and
    /// the objective move in LateUpdate without allocations, and only touch the UI when they actually changed.
    /// Sits on its own nested canvas so the moving arrow does not re-batch the whole HUD. Display only.
    /// </summary>
    public sealed class HudMinimap : MonoBehaviour
    {
        [SerializeField, Tooltip("Hidden while no IWorldMap is wired.")]
        private GameObject view;
        [SerializeField, Tooltip("Area the map picture is fitted into (keeps the aspect of IWorldMap.Bounds).")]
        private RectTransform frameArea;
        [SerializeField] private RawImage mapImage;
        [SerializeField, Tooltip("Colour of the map when IWorldMap.MapTexture is null.")]
        private Color emptyMapColor = new Color(0.1f, 0.12f, 0.15f, 0.92f);
        [SerializeField] private RectTransform markerLayer;
        [SerializeField, Tooltip("Inactive template, cloned into a pool.")]
        private Image markerTemplate;
        [SerializeField] private Image objectiveMarker;
        [SerializeField] private RectTransform playerArrow;
        [SerializeField] private Text areaNameText;
        [SerializeField, Tooltip("Optional plaque behind the area name, hidden when there is no name.")]
        private GameObject areaNamePlate;
        [SerializeField, Tooltip("Icon per MapMarkerKind (index = enum value); empty = the template's sprite.")]
        private Sprite[] kindIcons = new Sprite[0];
        [SerializeField, Tooltip("Colour per MapMarkerKind (index = enum value).")]
        private Color[] kindColors = new Color[0];
        [SerializeField, Range(0f, 0.45f), Tooltip("How far from the map edge an off-map objective is drawn (fraction of the map).")]
        private float edgeInset = 0.07f;
        [SerializeField, Min(0f)] private float objectivePulse = 0.15f;
        [SerializeField, Tooltip("Round minimap (circle mask): the player and an off-map objective are kept inside the circle.")]
        private bool round;

        private readonly List<Image> _pool = new List<Image>();
        private GameUIController _ui;
        private IWorldMap _map;
        private bool _subscribed;
        private bool _dirty = true;
        private Rect _bounds;
        private Vector2 _mapSize;
        private Vector2 _lastPlayerPos = new Vector2(float.NaN, float.NaN);
        private float _lastPlayerAngle = float.NaN;
        private bool _objectiveShown;
        private Vector2 _lastObjectivePos = new Vector2(float.NaN, float.NaN);
        private float _lastObjectiveScale = float.NaN;

        public IWorldMap Map => _map;

        /// <summary>Active marker views (excluding the objective and the player), for tests.</summary>
        public int VisibleMarkerCount { get; private set; }

        public RectTransform PlayerArrow => playerArrow;
        public Image ObjectiveMarker => objectiveMarker;
        public RawImage MapImage => mapImage;
        public string AreaName => areaNameText != null ? areaNameText.text : string.Empty;

        public void Bind(GameUIController ui)
        {
            _ui = ui;
            if (markerTemplate != null) markerTemplate.gameObject.SetActive(false);
            if (isActiveAndEnabled)
            {
                Unsubscribe();
                Subscribe();
            }
        }

        private void OnEnable()
        {
            Subscribe();
            _dirty = true;
        }

        private void OnDisable() => Unsubscribe();

        private void Subscribe()
        {
            if (_subscribed || _ui == null) return;
            _map = _ui.WorldMap;
            if (_map == null) return;
            _map.MapChanged += OnMapChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            _subscribed = false;
            if (_map != null) _map.MapChanged -= OnMapChanged;
        }

        private void OnMapChanged() => _dirty = true;

        /// <summary>Marks the minimap for a rebuild (new language, shown again).</summary>
        public void Refresh() => _dirty = true;

        private void LateUpdate() => Tick(Time.time);

        /// <summary>One frame of the minimap (LateUpdate; called directly by edit-mode tests).</summary>
        public void Tick(float now)
        {
            if (_ui == null) return;
            if (_map == null)
            {
                Subscribe();
                if (_map == null)
                {
                    if (view != null && view.activeSelf) view.SetActive(false);
                    return;
                }
            }

            if (view != null && !view.activeSelf) view.SetActive(true);
            if (_dirty) Rebuild();
            UpdatePlayer();
            UpdateObjective(now);
        }

        private void Rebuild()
        {
            _dirty = false;
            _bounds = _map.Bounds;
            var frame = frameArea != null ? frameArea.rect.size : ((RectTransform)transform).rect.size;
            _mapSize = MinimapMath.FitSize(_bounds, frame);
            if (mapImage != null)
            {
                mapImage.rectTransform.sizeDelta = _mapSize;
                var texture = _map.MapTexture;
                mapImage.texture = texture;
                mapImage.color = texture != null ? Color.white : emptyMapColor;
            }

            var markers = _map.Markers;
            var count = markers != null ? markers.Count : 0;
            var shown = 0;
            for (var i = 0; i < count; i++)
            {
                var marker = markers[i];
                var normalized = MinimapMath.WorldToNormalized(_bounds, marker.Position);
                if (!MinimapMath.IsInside(normalized)) continue; // markers of other areas are not drawn
                if (round && !MinimapMath.IsInsideCircle(normalized)) continue; // hidden by the round mask
                var image = GetMarker(shown++);
                if (image == null) break;
                var kind = (int)marker.Kind;
                var icon = kind >= 0 && kind < kindIcons.Length ? kindIcons[kind] : null;
                image.sprite = icon != null ? icon : markerTemplate.sprite;
                image.color = kind >= 0 && kind < kindColors.Length ? kindColors[kind] : Color.white;
                image.rectTransform.anchoredPosition = MinimapMath.NormalizedToLocal(normalized, _mapSize);
                if (!image.gameObject.activeSelf) image.gameObject.SetActive(true);
            }

            for (var i = shown; i < _pool.Count; i++)
            {
                if (_pool[i].gameObject.activeSelf) _pool[i].gameObject.SetActive(false);
            }

            VisibleMarkerCount = shown;
            if (areaNameText != null)
            {
                var key = _map.AreaNameKey;
                areaNameText.text = string.IsNullOrEmpty(key) ? string.Empty : _ui.Loc(key, string.Empty);
                if (areaNamePlate != null) areaNamePlate.SetActive(areaNameText.text.Length > 0);
            }

            _lastPlayerPos = new Vector2(float.NaN, float.NaN);
            _lastPlayerAngle = float.NaN;
            _lastObjectivePos = new Vector2(float.NaN, float.NaN);
        }

        private Image GetMarker(int index)
        {
            while (_pool.Count <= index)
            {
                if (markerTemplate == null || markerLayer == null) return null;
                var image = Instantiate(markerTemplate, markerLayer);
                image.name = "Marker" + _pool.Count;
                _pool.Add(image);
            }

            return _pool[index];
        }

        private void UpdatePlayer()
        {
            if (playerArrow == null) return;
            var player = _ui.Player;
            var root = player != null ? player.Root : null;
            if (root == null)
            {
                if (playerArrow.gameObject.activeSelf) playerArrow.gameObject.SetActive(false);
                return;
            }

            if (!playerArrow.gameObject.activeSelf) playerArrow.gameObject.SetActive(true);
            var normalized = MinimapMath.WorldToNormalized(_bounds, root.position);
            if (round) MinimapMath.ClampToCircle(ref normalized, 0.02f);
            else MinimapMath.ClampToEdge(ref normalized, 0f);
            var local = MinimapMath.NormalizedToLocal(normalized, _mapSize);
            if ((local - _lastPlayerPos).sqrMagnitude > 0.04f || float.IsNaN(_lastPlayerPos.x))
            {
                _lastPlayerPos = local;
                playerArrow.anchoredPosition = local;
            }

            var angle = MinimapMath.ArrowAngle(root.forward);
            if (float.IsNaN(_lastPlayerAngle) || Mathf.Abs(Mathf.DeltaAngle(angle, _lastPlayerAngle)) > 1f)
            {
                _lastPlayerAngle = angle;
                playerArrow.localEulerAngles = new Vector3(0f, 0f, angle);
            }
        }

        private void UpdateObjective(float now)
        {
            if (objectiveMarker == null) return;
            if (!_map.TryGetObjectiveTarget(out var target))
            {
                if (_objectiveShown)
                {
                    _objectiveShown = false;
                    objectiveMarker.gameObject.SetActive(false);
                }

                return;
            }

            if (!_objectiveShown)
            {
                _objectiveShown = true;
                objectiveMarker.gameObject.SetActive(true);
                _lastObjectivePos = new Vector2(float.NaN, float.NaN);
            }

            var normalized = MinimapMath.WorldToNormalized(_bounds, target);
            if (round) MinimapMath.ClampToCircle(ref normalized, edgeInset);
            else MinimapMath.ClampToEdge(ref normalized, edgeInset);
            var local = MinimapMath.NormalizedToLocal(normalized, _mapSize);
            var rt = objectiveMarker.rectTransform;
            if ((local - _lastObjectivePos).sqrMagnitude > 0.04f || float.IsNaN(_lastObjectivePos.x))
            {
                _lastObjectivePos = local;
                rt.anchoredPosition = local;
            }

            if (objectivePulse <= 0f) return;
            var scale = 1f + objectivePulse * (0.5f + 0.5f * Mathf.Sin(now * 4f));
            if (float.IsNaN(_lastObjectiveScale) || Mathf.Abs(scale - _lastObjectiveScale) > 0.01f)
            {
                _lastObjectiveScale = scale;
                rt.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }
}
