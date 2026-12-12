using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// Full-screen colour fade over everything (own overlay canvas, created at runtime, no raycasts). The start
    /// transition fades to a warm glow and then to black; after the camp is unloaded the loader fades it out
    /// over the game. Lives on the loader in Game.unity so it survives the camp scene's unload.
    /// </summary>
    public sealed class MenuCampFade : MonoBehaviour
    {
        public const int SortingOrder = 900;

        private Image image;
        private Canvas canvas;
        private float fadeOutSpeed;

        public float Alpha => image != null ? image.color.a : 0f;
        public Color Colour => image != null ? image.color : Color.clear;

        public static MenuCampFade Create(Transform parent)
        {
            var go = new GameObject("MenuCampFade", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.AddComponent<MenuCampFade>();
        }

        private void Awake() => Ensure();

        private void Ensure()
        {
            if (image != null) return;
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            canvas.overrideSorting = true;
            var child = new GameObject("Fill", typeof(RectTransform));
            child.transform.SetParent(transform, false);
            var rt = (RectTransform)child.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            image = child.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = Color.clear;
            canvas.enabled = false;
        }

        /// <summary>Show a colour at once (alpha in the colour); cancels a running fade out.</summary>
        public void Set(Color colour)
        {
            Ensure();
            fadeOutSpeed = 0f;
            image.color = colour;
            canvas.enabled = colour.a > 0.001f;
        }

        /// <summary>Fade the current colour out over <paramref name="seconds"/> (unscaled time).</summary>
        public void FadeOut(float seconds)
        {
            Ensure();
            if (image.color.a <= 0.001f)
            {
                Set(Color.clear);
                return;
            }

            fadeOutSpeed = image.color.a / Mathf.Max(0.01f, seconds);
        }

        private void Update()
        {
            if (fadeOutSpeed <= 0f || image == null) return;
            var c = image.color;
            c.a = Mathf.MoveTowards(c.a, 0f, fadeOutSpeed * Time.unscaledDeltaTime);
            image.color = c;
            if (c.a <= 0.001f)
            {
                fadeOutSpeed = 0f;
                canvas.enabled = false;
            }
        }
    }
}
