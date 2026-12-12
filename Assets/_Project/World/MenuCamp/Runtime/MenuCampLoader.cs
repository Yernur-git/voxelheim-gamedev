using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// Game.unity side of the main menu camp (wired by GameSceneBuilder). Watches the menu screens: while the
    /// main menu or the race select (or the settings opened from the menu) is shown, MenuCamp.unity is loaded
    /// additively and shown: the game camera (with its listener) is lent to the camp stage, which moves it to
    /// the camp; the world's sun, the camera rig and player input are off. When the menu closes (Continue,
    /// New Game → Start) it waits for the start transition, gives the camera back, restores input, unloads the
    /// camp and fades the overlay out over the game. There is never a second Camera or AudioListener.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuCampLoader : MonoBehaviour
    {
        [SerializeField] private string sceneName = MenuCampLayout.SceneName;
        [Header("Menu screens (GameUIController's)")]
        [SerializeField] private GameObject mainMenu;
        [SerializeField] private GameObject raceSelect;
        [SerializeField] private GameObject settings;
        [SerializeField, Tooltip("While the HUD is visible the settings screen belongs to the game, not the menu.")]
        private GameObject hud;
        [Header("The game camera lent to the camp; behaviours switched off while the camp is shown")]
        [SerializeField] private Camera gameCamera;
        [SerializeField, Tooltip("Player input, the third person camera rig etc.")] private Behaviour[] disableWhileShown = new Behaviour[0];
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.7f;
        [SerializeField, Min(0f), Tooltip("Longest wait for a running start transition before the camp unloads anyway.")]
        private float maxTransitionWait = 3f;

        private static int activeLoaders;
        private MenuCampFade fade;
        private MenuCampStage stage;
        private bool loading;
        private bool unloading;
        private bool applied;
        private readonly System.Collections.Generic.List<Light> gameSuns = new System.Collections.Generic.List<Light>();
        private bool[] disabledWasEnabled = new bool[0];

        /// <summary>True while a loader is enabled (the camp stage then waits to be activated by it).</summary>
        public static bool HasActiveLoader => activeLoaders > 0;

        /// <summary>True while the camp should be shown (menu screens visible).</summary>
        public bool WantsCamp => IsOn(mainMenu) || IsOn(raceSelect) || (IsOn(settings) && !IsOn(hud));

        public bool CampShown => applied;
        public MenuCampStage Stage => stage;
        public MenuCampFade Fade => fade;

        public void Configure(GameObject mainMenuScreen, GameObject raceSelectScreen, GameObject settingsScreen, GameObject hudScreen, Camera camera,
                              Behaviour[] disable)
        {
            mainMenu = mainMenuScreen;
            raceSelect = raceSelectScreen;
            settings = settingsScreen;
            hud = hudScreen;
            gameCamera = camera;
            disableWhileShown = disable;
        }

        private static bool IsOn(GameObject go) => go != null && go.activeInHierarchy;

        private void OnEnable()
        {
            activeLoaders++;
            loading = false;
            unloading = false;
            if (fade == null) fade = MenuCampFade.Create(transform);
        }

        private void OnDisable()
        {
            activeLoaders--;
            // the game scene goes away (or the loader is switched off): never leave an orphan camp behind
            var orphan = MenuCampStage.Instance;
            if (orphan != null) orphan.Deactivate();
            if (applied) Restore();
            var camp = SceneManager.GetSceneByName(sceneName);
            if (camp.isLoaded && !unloading) SceneManager.UnloadSceneAsync(camp);
            stage = null;
        }

        private void Update()
        {
            if (loading || unloading) return;
            var want = WantsCamp;
            var loaded = SceneManager.GetSceneByName(sceneName).isLoaded;
            if (want && !loaded)
            {
                StartCoroutine(Load());
            }
            else if (want && loaded && !applied)
            {
                Show();
            }
            else if (!want && loaded)
            {
                StartCoroutine(Unload());
            }
        }

        private IEnumerator Load()
        {
            loading = true;
            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (op == null)
            {
                Debug.LogError($"MenuCampLoader: scene '{sceneName}' cannot be loaded (missing from Build Settings?)");
                enabled = false;
                loading = false;
                yield break;
            }

            while (!op.isDone) yield return null;
            loading = false;
            if (WantsCamp) Show();
        }

        private void Show()
        {
            stage = MenuCampStage.Instance;
            if (stage == null) return;
            Apply();
            stage.Activate(fade, IsOn(raceSelect), gameCamera);
        }

        private IEnumerator Unload()
        {
            unloading = true;
            stage = MenuCampStage.Instance;
            var waited = 0f;
            while (stage != null && stage.StartPlaying && waited < maxTransitionWait)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            if (stage != null) stage.Deactivate();
            if (applied) Restore();
            var op = SceneManager.UnloadSceneAsync(sceneName);
            if (op != null)
            {
                while (!op.isDone) yield return null;
            }

            stage = null;
            fade?.FadeOut(fadeOutSeconds);
            unloading = false;
        }

        /// <summary>The world's sun, the camera rig and player input off (remembering what was on).</summary>
        private void Apply()
        {
            if (applied) return;
            applied = true;

            // every enabled directional light of the game scene (RenderSettings.sun included): URP then uses the camp's
            gameSuns.Clear();
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional || !light.enabled || light.gameObject.scene != gameObject.scene) continue;
                light.enabled = false;
                gameSuns.Add(light);
            }

            disabledWasEnabled = new bool[disableWhileShown.Length];
            for (var i = 0; i < disableWhileShown.Length; i++)
            {
                var b = disableWhileShown[i];
                if (b == null) continue;
                disabledWasEnabled[i] = b.enabled;
                b.enabled = false;
            }
        }

        private void Restore()
        {
            if (!applied) return;
            applied = false;
            foreach (var light in gameSuns)
            {
                if (light != null) light.enabled = true;
            }

            gameSuns.Clear();
            for (var i = 0; i < disableWhileShown.Length && i < disabledWasEnabled.Length; i++)
            {
                if (disableWhileShown[i] != null) disableWhileShown[i].enabled = disabledWasEnabled[i];
            }
        }
    }
}
