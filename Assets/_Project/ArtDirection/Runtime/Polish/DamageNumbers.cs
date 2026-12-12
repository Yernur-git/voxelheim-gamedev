using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.ArtDirection.Polish
{
    public enum DamageNumberStyle
    {
        /// <summary>An ordinary hit of the hero (parchment white).</summary>
        Normal = 0,
        /// <summary>Heavy blow: axe, sword combo finisher, killing blow (gold, bigger, harder pop).</summary>
        Heavy = 1,
        /// <summary>Magic damage: staff bolts, fireballs (light blue).</summary>
        Magic = 2,
        /// <summary>Damage the hero takes (danger red).</summary>
        Hurt = 3,
    }

    /// <summary>
    /// Pixel damage numbers that pop above the target and float up (Animation &amp; Combat Polish, final stage).
    /// One screen-space canvas under the HUD (sorting order 5; the HUD and the mobile controls are 10+), a pool of
    /// <see cref="PoolSize"/> numbers made up front and digits drawn by code: 5 x 7 glyphs with a dark 1 px outline on a
    /// point-filtered atlas, shown at 5-7 screen px per glyph pixel at 1080p so they stay readable on a phone.
    /// No allocations per number after the pool exists (the oldest number is reused when all are busy).
    /// </summary>
    public sealed class DamageNumbers : MonoBehaviour
    {
        public const int PoolSize = 24;
        private const int MaxDigits = 4;
        private const int GlyphW = 7; // 5 + outline
        private const int GlyphH = 9; // 7 + outline
        private const int Advance = 6; // outlines of neighbours overlap by one pixel

        private sealed class Entry
        {
            public RectTransform Root;
            public readonly Image[] Digits = new Image[MaxDigits];
            public int Count;
            public Vector3 World;
            public float Age;
            public float Life;
            public float Pixel;
            public float Pop;
            public float Drift;
            public Color Color;
            public bool Active;
            public float LastAlpha = -1f;
        }

        // shared tokens: text #F2E6CC, gold-light #FFD98A, danger #E0563A; magic light blue (local)
        private static readonly Color[] StyleColors =
        {
            new Color32(0xF2, 0xE6, 0xCC, 0xFF),
            new Color32(0xFF, 0xD9, 0x8A, 0xFF),
            new Color32(0x9F, 0xD0, 0xFF, 0xFF),
            new Color32(0xE0, 0x56, 0x3A, 0xFF),
        };

        private static readonly float[] StylePixel = { 5.5f, 7f, 6f, 5f }; // ~38-50 px tall digits at 1080p (>= 2.5 mm on a phone)
        private static readonly float[] StylePop = { 1.45f, 1.8f, 1.5f, 1.3f };

        private static DamageNumbers _instance;
        private static Sprite[] _glyphs;

        private readonly Entry[] _entries = new Entry[PoolSize];
        private Canvas _canvas;
        private Camera _camera;
        private Camera _pinned;
        private int _next;

        /// <summary>Numbers on screen right now (tests).</summary>
        public static int ActiveCount
        {
            get
            {
                if (_instance == null) return 0;
                var n = 0;
                foreach (var e in _instance._entries)
                    if (e != null && e.Active) n++;
                return n;
            }
        }

        /// <summary>Total numbers shown since the pool was made (tests).</summary>
        public static int ShownCount { get; private set; }

        public static DamageNumbers Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("DamageNumbers", typeof(RectTransform));
                _instance = go.AddComponent<DamageNumbers>();
                _instance.Build();
                return _instance;
            }
        }

        /// <summary>
        /// Draws the numbers for one camera through its own target (screenshots of a camera rendering into a texture):
        /// the canvas becomes ScreenSpaceCamera on `cam`. Null returns to the screen overlay and Camera.main.
        /// </summary>
        public static void UseCamera(Camera cam)
        {
            var dn = Instance;
            dn._pinned = cam;
            dn._camera = cam;
            dn._canvas.renderMode = cam != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            dn._canvas.worldCamera = cam;
            dn._canvas.planeDistance = 0.4f;
        }

        /// <summary>Makes the canvas and the pool now (call at load so the first hit does not pay for it).</summary>
        public static void Warm() => _ = Instance;

        /// <summary>Shows `amount` (rounded, at least 1) above `world`.</summary>
        public static void Show(Vector3 world, float amount, DamageNumberStyle style)
        {
            if (amount <= 0f) return;
            Instance.Spawn(world, Mathf.Clamp(Mathf.RoundToInt(amount), 1, 9999), style);
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 5;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            var glyphs = Glyphs();
            for (var i = 0; i < PoolSize; i++)
            {
                var e = new Entry();
                var root = new GameObject("Number", typeof(RectTransform)).GetComponent<RectTransform>();
                root.SetParent(transform, false);
                root.anchorMin = root.anchorMax = Vector2.zero;
                root.pivot = new Vector2(0.5f, 0.5f);
                root.sizeDelta = Vector2.zero;
                e.Root = root;
                for (var d = 0; d < MaxDigits; d++)
                {
                    var img = new GameObject("D" + d, typeof(RectTransform)).AddComponent<Image>();
                    img.rectTransform.SetParent(root, false);
                    img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    img.raycastTarget = false;
                    img.sprite = glyphs[0];
                    e.Digits[d] = img;
                }

                root.gameObject.SetActive(false);
                _entries[i] = e;
            }
        }

        private void Spawn(Vector3 world, int value, DamageNumberStyle style)
        {
            // a free entry, else the oldest one
            Entry e = null;
            for (var i = 0; i < PoolSize && e == null; i++)
            {
                var c = _entries[(_next + i) % PoolSize];
                if (!c.Active) e = c;
            }

            if (e == null) e = _entries[_next];
            _next = (_next + 1) % PoolSize;

            var s = (int)style;
            e.World = world;
            e.Age = 0f;
            e.Life = style == DamageNumberStyle.Heavy ? 1.05f : 0.9f;
            e.Pixel = StylePixel[s];
            e.Pop = StylePop[s];
            e.Color = StyleColors[s];
            e.Drift = Random.Range(-28f, 28f);
            e.LastAlpha = -1f;

            // digits, most significant first
            var n = value >= 1000 ? 4 : value >= 100 ? 3 : value >= 10 ? 2 : 1;
            e.Count = n;
            var glyphs = Glyphs();
            var width = (n - 1) * Advance + GlyphW;
            for (var d = 0; d < MaxDigits; d++)
            {
                var img = e.Digits[d];
                if (d >= n)
                {
                    if (img.enabled) img.enabled = false;
                    continue;
                }

                var digit = value;
                for (var k = 0; k < n - 1 - d; k++) digit /= 10;
                digit %= 10;
                img.sprite = glyphs[digit];
                img.enabled = true;
                img.color = e.Color;
                var rt = img.rectTransform;
                rt.sizeDelta = new Vector2(GlyphW * e.Pixel, GlyphH * e.Pixel);
                rt.anchoredPosition = new Vector2((d * Advance + GlyphW * 0.5f - width * 0.5f) * e.Pixel, 0f);
            }

            e.Active = true;
            e.Root.gameObject.SetActive(true);
            ShownCount++;
            Place(e);
        }

        private void LateUpdate()
        {
            var dt = Time.deltaTime;
            for (var i = 0; i < PoolSize; i++)
            {
                var e = _entries[i];
                if (!e.Active) continue;
                e.Age += dt;
                if (e.Age >= e.Life)
                {
                    e.Active = false;
                    e.Root.gameObject.SetActive(false);
                    continue;
                }

                Place(e);
            }
        }

        private void Place(Entry e)
        {
            if (_pinned != null) _camera = _pinned;
            else if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            if (_camera == null) return;
            var t = e.Age / e.Life;
            var rise = 1f - (1f - t) * (1f - t); // ease-out
            var world = e.World + Vector3.up * (0.25f + 0.85f * rise);
            var screen = _camera.WorldToScreenPoint(world);
            if (screen.z <= 0.05f)
            {
                e.Root.localScale = Vector3.zero;
                return;
            }

            var scale = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
            e.Root.anchoredPosition = new Vector2(screen.x / scale + e.Drift * rise, screen.y / scale);
            // pop: starts big, settles in ~120 ms (ease-out), then holds
            var pop = t < 0.13f ? Mathf.Lerp(e.Pop, 1f, 1f - (1f - t / 0.13f) * (1f - t / 0.13f)) : 1f;
            e.Root.localScale = new Vector3(pop, pop, 1f);
            var alpha = t < 0.62f ? 1f : 1f - (t - 0.62f) / 0.38f;
            if (Mathf.Abs(alpha - e.LastAlpha) < 0.02f) return;
            e.LastAlpha = alpha;
            var c = e.Color;
            c.a = alpha;
            for (var d = 0; d < e.Count; d++) e.Digits[d].color = c;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        // ------------------------------------------------------------------ glyphs

        // 5 x 7 digits, rows from the top ('#' = ink)
        private static readonly string[][] Digits =
        {
            new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
            new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
            new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." },
            new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." },
        };

        private static Sprite[] Glyphs()
        {
            if (_glyphs != null && _glyphs[0] != null) return _glyphs;
            var tex = new Texture2D(GlyphW * 10, GlyphH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "DamageDigits",
                hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[GlyphW * 10 * GlyphH];
            var ink = new Color32(255, 255, 255, 255);
            var outline = new Color32(0x0D, 0x09, 0x06, 0xF0);
            for (var g = 0; g < 10; g++)
            {
                var rows = Digits[g];
                bool Ink(int x, int y) => x >= 0 && y >= 0 && x < 5 && y < 7 && rows[y][x] == '#';
                for (var cy = 0; cy < GlyphH; cy++)
                for (var cx = 0; cx < GlyphW; cx++)
                {
                    int gx = cx - 1, gy = cy - 1;
                    Color32 c = default;
                    if (Ink(gx, gy)) c = ink;
                    else
                    {
                        for (var oy = -1; oy <= 1 && c.a == 0; oy++)
                        for (var ox = -1; ox <= 1 && c.a == 0; ox++)
                            if (Ink(gx + ox, gy + oy)) c = outline;
                    }

                    // texture rows start at the bottom
                    px[(GlyphH - 1 - cy) * GlyphW * 10 + g * GlyphW + cx] = c;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            _glyphs = new Sprite[10];
            for (var g = 0; g < 10; g++)
            {
                _glyphs[g] = Sprite.Create(tex, new Rect(g * GlyphW, 0, GlyphW, GlyphH), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                _glyphs[g].hideFlags = HideFlags.DontSave;
            }

            return _glyphs;
        }
    }
}
