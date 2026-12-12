using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// The main menu's 3D stage (Core IMenuStage): an evening forest camp where the human, the elf and the orc
    /// sit around a campfire. Registered with <see cref="MenuStage"/> while shown. Loaded additively from
    /// Game.unity by <see cref="MenuCampLoader"/>, which lends it the game camera (<see cref="Activate"/>): the
    /// camera is moved to the camp and restored afterwards, so the game never has a second Camera or
    /// AudioListener. Without a loader (tests, opening the scene alone) it activates itself with its own
    /// standalone camera (an inactive object in the scene).
    /// Taps / clicks on a hero (camp camera raycast, not through UI controls) raise <see cref="RaceClicked"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuCampStage : MonoBehaviour, IMenuStage
    {
        [SerializeField] private Transform campRoot;
        [SerializeField] private MenuCampCameraRig cameraRig;
        [SerializeField, Tooltip("Inactive camera object (Camera, URP data, AudioListener) used only without a loader.")]
        private GameObject standaloneCamera;
        [SerializeField, Tooltip("Dusk main light of the camp (enabled only while shown; the game's sun is off then).")]
        private Light sun;
        [SerializeField, Tooltip("Objects enabled only while shown: post volume etc.")]
        private Behaviour[] enableWhileShown = new Behaviour[0];
        [SerializeField] private MenuHeroActor[] heroes = new MenuHeroActor[0];
        [SerializeField] private MenuCampDirector director;
        [SerializeField] private MenuCampAtmosphere atmosphere;
        [SerializeField] private Transform fire;
        [SerializeField] private Color warmGlow = new Color(1f, 0.86f, 0.62f, 1f);
        [SerializeField, Tooltip("Max pointer travel (pixels) for a press + release to count as a tap.")]
        private float tapSlop = 24f;

        private static readonly List<RaycastResult> UiHits = new List<RaycastResult>();
        private readonly MenuStageLogic logic = new MenuStageLogic();
        private readonly RaycastHit[] hits = new RaycastHit[8];
        private PointerEventData pointerData;
        private EventSystem pointerEventSystem;
        private MenuCampFade fade;
        private bool ownFade;
        private bool shown;
        private float startBegan;
        private bool pressing;
        private Vector2 pressPosition;
        private MenuHeroActor hovered;
        private Camera borrowed;
        private CameraState borrowedState;

        private struct CameraState
        {
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public float Fov, Near, Far;
            public CameraClearFlags Clear;
            public Color Background;

            public static CameraState Of(Camera c) => new CameraState
            {
                LocalPosition = c.transform.localPosition,
                LocalRotation = c.transform.localRotation,
                Fov = c.fieldOfView,
                Near = c.nearClipPlane,
                Far = c.farClipPlane,
                Clear = c.clearFlags,
                Background = c.backgroundColor,
            };

            public void Restore(Camera c)
            {
                c.transform.localPosition = LocalPosition;
                c.transform.localRotation = LocalRotation;
                c.fieldOfView = Fov;
                c.nearClipPlane = Near;
                c.farClipPlane = Far;
                c.clearFlags = Clear;
                c.backgroundColor = Background;
            }
        }

        public event Action<string> RaceClicked;

        /// <summary>The stage of the loaded camp scene (null when no camp is loaded).</summary>
        public static MenuCampStage Instance { get; private set; }

        public bool IsShown => shown;
        public bool IsTransitioning => logic.StartPlaying || (cameraRig != null && cameraRig.IsMoving);
        public MenuShot Shot => logic.Shot;
        public string FocusedRace => logic.FocusedRace;
        public bool StartPlaying => logic.StartPlaying;
        public MenuCampCameraRig CameraRig => cameraRig;
        public Camera Camera => cameraRig != null ? cameraRig.Camera : null;
        public IReadOnlyList<MenuHeroActor> Heroes => heroes;
        public MenuCampDirector Director => director;
        public MenuCampFade Fade => fade;
        public Transform CampRoot => campRoot;

        public void Configure(Transform root, MenuCampCameraRig rig, GameObject standaloneCameraObject, Light campSun, Behaviour[] whileShown,
                              MenuHeroActor[] actors, MenuCampDirector campDirector, MenuCampAtmosphere campAtmosphere, Transform fireTransform)
        {
            campRoot = root;
            cameraRig = rig;
            standaloneCamera = standaloneCameraObject;
            sun = campSun;
            enableWhileShown = whileShown;
            heroes = actors;
            director = campDirector;
            atmosphere = campAtmosphere;
            fire = fireTransform;
        }

        public MenuHeroActor HeroOf(string raceId)
        {
            foreach (var h in heroes)
            {
                if (h != null && h.RaceId == raceId) return h;
            }

            return null;
        }

        private void Awake()
        {
            Instance = this;
            logic.Changed += ApplyState;
            SetShownObjects(false);
        }

        private void Start()
        {
            if (!shown && !MenuCampLoader.HasActiveLoader) Activate(null, false, null);
        }

        private void OnDestroy()
        {
            if (shown) Deactivate();
            if (Instance == this) Instance = null;
            if (ownFade && fade != null) Destroy(fade.gameObject);
        }

        // ------------------------------------------------------------------ show / hide (MenuCampLoader)

        /// <summary>
        /// Shows the camp: drives <paramref name="gameCamera"/> (its pose and lens are restored by
        /// <see cref="Deactivate"/>; null: the standalone camera), turns the camp light and post on, registers
        /// with MenuStage and starts the menu mood. <paramref name="sharedFade"/>: the loader's overlay (survives
        /// the unload); null creates one.
        /// </summary>
        public void Activate(MenuCampFade sharedFade, bool raceSelect, Camera gameCamera)
        {
            if (shown) return;
            shown = true;
            Camera target;
            if (gameCamera != null)
            {
                borrowed = gameCamera;
                borrowedState = CameraState.Of(gameCamera);
                target = gameCamera;
            }
            else
            {
                if (standaloneCamera != null) standaloneCamera.SetActive(true);
                target = standaloneCamera != null ? standaloneCamera.GetComponent<Camera>() : null;
            }

            if (target != null)
            {
                target.clearFlags = CameraClearFlags.SolidColor;
                target.backgroundColor = new Color(0.16f, 0.11f, 0.24f);
                target.nearClipPlane = 0.1f;
                target.farClipPlane = 900f;
            }

            cameraRig?.Bind(target);
            if (sharedFade != null)
            {
                fade = sharedFade;
            }
            else if (fade == null)
            {
                fade = MenuCampFade.Create(transform);
                ownFade = true;
            }

            SetShownObjects(true);
            foreach (var h in heroes)
            {
                if (h != null) h.FacePoint = FacePoint();
            }

            if (raceSelect) logic.ShowRaceSelect();
            ApplyState();
            cameraRig?.SetShot(logic.Shot, Vector3.zero, false, true);
            MenuStage.Register(this);
            SoundCues.SetMood(MusicMoods.Menu);
            SoundCues.PlayAt(SoundCueIds.CampfireLoop, FirePosition);
        }

        /// <summary>Turns the camp's camera, light and post off and unregisters (before the unload).</summary>
        public void Deactivate()
        {
            if (!shown) return;
            shown = false;
            if (logic.StartPlaying) logic.CompleteStart(LogCallbackError);
            SetShownObjects(false);
            cameraRig?.Bind(null);
            if (borrowed != null) borrowedState.Restore(borrowed);
            borrowed = null;
            if (standaloneCamera != null) standaloneCamera.SetActive(false);
            MenuStage.Unregister(this);
            if (SoundCues.RequestedMood == MusicMoods.Menu) SoundCues.SetMood(null);
            SetHovered(null);
        }

        private void SetShownObjects(bool on)
        {
            if (cameraRig != null) cameraRig.enabled = on;
            if (sun != null) sun.enabled = on;
            if (enableWhileShown == null) return;
            foreach (var b in enableWhileShown)
            {
                if (b != null) b.enabled = on;
            }
        }

        public Vector3 FirePosition => fire != null ? fire.position : (campRoot != null ? campRoot.TransformPoint(MenuCampLayout.FirePosition) : MenuCampLayout.FirePosition);

        private Vector3 FacePoint()
        {
            var p = MenuCampLayout.RaceSelect.Position;
            return campRoot != null ? campRoot.TransformPoint(p) : p;
        }

        // ------------------------------------------------------------------ IMenuStage

        public void ShowTitle()
        {
            if (logic.Started && fade != null && !logic.StartPlaying)
            {
                fade.FadeOut(0.4f);
                cameraRig?.ResetPush();
            }

            logic.ShowTitle();
        }

        public void ShowRaceSelect()
        {
            if (logic.Started && fade != null && !logic.StartPlaying)
            {
                fade.FadeOut(0.4f);
                cameraRig?.ResetPush();
            }

            logic.ShowRaceSelect();
        }

        public void FocusRace(string raceId)
        {
            if (raceId != null && !MenuCampLayout.IsKnownRace(raceId)) Debug.LogWarning($"MenuCampStage: unknown race '{raceId}' (ignored)");
            logic.FocusRace(raceId);
        }

        /// <summary>~1.2 s push into the fire glow with a warm, then dark fade; then <paramref name="done"/>.</summary>
        public void PlayStartTransition(Action done)
        {
            if (!shown || !isActiveAndEnabled)
            {
                done?.Invoke();
                return;
            }

            if (!logic.BeginStart(done)) return;
            startBegan = Time.unscaledTime;
            cameraRig?.BeginPush(MenuCampLayout.StartTransitionSeconds);
            SetHovered(null);
        }

        private void ApplyState()
        {
            var focus = logic.FocusedRace;
            var focusPos = Vector3.zero;
            foreach (var h in heroes)
            {
                if (h == null) continue;
                var stand = focus != null && h.RaceId == focus;
                h.SetStanding(stand);
                if (stand) focusPos = MenuCampLayout.HeroPosition(h.Seat);
            }

            if (shown) cameraRig?.SetShot(logic.Shot, focusPos, focus != null && logic.Shot == MenuShot.RaceSelect, false);
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            if (!shown) return;
            if (logic.StartPlaying)
            {
                UpdateStart();
                return;
            }

            UpdatePointer();
        }

        private void UpdateStart()
        {
            var p = Mathf.Clamp01((Time.unscaledTime - startBegan) / MenuCampLayout.StartTransitionSeconds);
            if (fade != null)
            {
                Color c;
                // 0..0.6: the fire glow fills the screen (warm white); 0.6..1: it falls to black
                if (p < 0.6f)
                {
                    c = warmGlow;
                    c.a = Mathf.Pow(MenuCampCameraRig.Ease(p / 0.6f), 1.6f) * 0.92f;
                }
                else
                {
                    var k = MenuCampCameraRig.Ease((p - 0.6f) / 0.4f);
                    c = Color.Lerp(warmGlow, Color.black, Mathf.Sqrt(k));
                    c.a = Mathf.Lerp(0.92f, 1f, k);
                }

                fade.Set(c);
            }

            if (p >= 1f) logic.CompleteStart(LogCallbackError);
        }

        private static void LogCallbackError(Exception e) => Debug.LogException(e);

        // ------------------------------------------------------------------ taps and clicks

        private void UpdatePointer()
        {
            var mouse = Mouse.current;
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed || touch != null && touch.primaryTouch.press.wasReleasedThisFrame)
            {
                var pos = touch.primaryTouch.position.ReadValue();
                if (touch.primaryTouch.press.wasPressedThisFrame) Press(pos);
                if (touch.primaryTouch.press.wasReleasedThisFrame) Release(pos);
                return;
            }

            if (mouse == null) return;
            var mp = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) Press(mp);
            if (mouse.leftButton.wasReleasedThisFrame) Release(mp);
            SetHovered(OverUi(mp) ? null : HeroAt(mp));
        }

        private void Press(Vector2 pos)
        {
            pressing = !OverUi(pos);
            pressPosition = pos;
        }

        private void Release(Vector2 pos)
        {
            if (!pressing) return;
            pressing = false;
            if ((pos - pressPosition).sqrMagnitude > tapSlop * tapSlop) return;
            TryClickScreen(pos);
        }

        /// <summary>Raycasts from the camp camera at a screen point; raises RaceClicked for a hero hit (true).</summary>
        public bool TryClickScreen(Vector2 screenPosition)
        {
            if (!shown || logic.StartPlaying) return false;
            if (OverUi(screenPosition)) return false;
            var hero = HeroAt(screenPosition);
            if (hero == null) return false;
            RaceClicked?.Invoke(hero.RaceId);
            return true;
        }

        /// <summary>The hero under a screen point (camp camera, trigger capsules), or null.</summary>
        public MenuHeroActor HeroAt(Vector2 screenPosition)
        {
            var cam = Camera;
            if (cam == null || !cam.enabled) return null;
            var ray = cam.ScreenPointToRay(screenPosition);
            var n = Physics.RaycastNonAlloc(ray, hits, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            MenuHeroActor best = null;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < n; i++)
            {
                var actor = hits[i].collider != null ? hits[i].collider.GetComponent<MenuHeroActor>() : null;
                if (actor == null || hits[i].distance >= bestDistance) continue;
                best = actor;
                bestDistance = hits[i].distance;
            }

            return best;
        }

        /// <summary>
        /// True when a UI control (button, toggle, slider, scroll view...) or a visible panel smaller than most
        /// of the screen is under the point. Full-screen backgrounds and invisible raycast blockers do not stop
        /// taps on the heroes.
        /// </summary>
        private bool OverUi(Vector2 screenPosition)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            if (pointerData == null || pointerEventSystem != es)
            {
                pointerData = new PointerEventData(es);
                pointerEventSystem = es;
            }

            pointerData.position = screenPosition;
            UiHits.Clear();
            es.RaycastAll(pointerData, UiHits);
            var screenArea = Mathf.Max(1f, (float)Screen.width * Screen.height);
            foreach (var hit in UiHits)
            {
                var go = hit.gameObject;
                if (go == null) continue;
                if (go.GetComponentInParent<UnityEngine.UI.Selectable>() != null || go.GetComponentInParent<UnityEngine.UI.ScrollRect>() != null) return true;
                var graphic = go.GetComponent<UnityEngine.UI.Graphic>();
                if (graphic == null || graphic.color.a < 0.05f) continue;
                var rect = graphic.rectTransform.rect;
                var scale = graphic.canvas != null ? graphic.canvas.scaleFactor : 1f;
                if (rect.width * rect.height * scale * scale < screenArea * 0.6f) return true;
            }

            return false;
        }

        private void SetHovered(MenuHeroActor hero)
        {
            if (hovered == hero) return;
            if (hovered != null) hovered.Hovered = false;
            hovered = hero;
            if (hovered != null) hovered.Hovered = true;
        }
    }
}
