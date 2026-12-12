using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Player.Testing;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Stage-2 integration wiring of the EXISTING Player assets, without rebuilding any art:
    /// mobile control labels get Noto Sans (same size and colour) and their <c>ui.mobile_controls.*</c> keys,
    /// the Interact button gets <see cref="InteractButtonVisibility"/>, and the PlayerTest scene gets a
    /// <see cref="StubInteractionFocus"/>. Idempotent. <see cref="PlayerContentBuilder"/> uses the same helpers.
    /// Batch: -executeMethod Voxelheim.Player.EditorTools.PlayerIntegrationSetup.ApplyAndCapture
    /// </summary>
    public static class PlayerIntegrationSetup
    {
        public const string FontBoldPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Bold.ttf";
        public const string InteractButtonName = "InteractButton";
        public const string ServicesName = "TestServices (stubs)";

        /// <summary>Button object name → localization key (Player/Resources/Localization/player.json).</summary>
        public static readonly (string Button, string Key)[] LabelKeys =
        {
            // Final polish: the on-screen controls carry pixel icons, no permanent text. Only the contextual Interact
            // button (shown while something is in reach) keeps a small localized caption.
            (InteractButtonName, "ui.mobile_controls.interact"),
        };

        private static void Log(string message) => Debug.Log("PLAYER_REPORT " + message);

        /// <summary>Noto Sans Bold (the labels were bold before); LegacyRuntime only if the shared font is missing.</summary>
        public static Font LabelFont()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontBoldPath);
            return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        [MenuItem("Voxelheim/Player/Apply Integration Setup (no art rebuild)")]
        public static void Apply()
        {
            PatchMobileControlsPrefab();
            PatchTestScene();
            Log("INTEGRATION_SETUP_DONE");
        }

        public static void ApplyAndCapture()
        {
            Apply();
            PlayerScreenshots.CaptureTestSceneLocalized(PlayerLocalizationTable.Kazakh, "player-testscene-kk.png");
            Log("INTEGRATION_CAPTURE_DONE");
        }

        public static void PatchMobileControlsPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerContentBuilder.MobilePrefabPath);
            try
            {
                ConfigureMobileControls(root);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerContentBuilder.MobilePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public static void PatchTestScene()
        {
            var scene = EditorSceneManager.OpenScene(PlayerContentBuilder.ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var services = roots.FirstOrDefault(g => g.name == ServicesName);
            if (services == null) throw new InvalidOperationException(ServicesName + " not found in " + PlayerContentBuilder.ScenePath);
            var visibility = roots.Select(g => g.GetComponentInChildren<InteractButtonVisibility>(true)).FirstOrDefault(c => c != null);
            if (visibility == null) throw new InvalidOperationException("InteractButtonVisibility not found (patch the prefab first)");
            WireTestScene(services, visibility, services.GetComponent<PlayerTestDebugKeys>());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Log($"SCENE_PATCHED {PlayerContentBuilder.ScenePath} focus={services.GetComponent<StubInteractionFocus>() != null}");
        }

        /// <summary>
        /// Labels: Noto Sans Bold at the same size and colour (best fit only shrinks a translation that does not
        /// fit), keys for <see cref="MobileControlLabels"/>; Interact button: <see cref="InteractButtonVisibility"/>.
        /// </summary>
        public static void ConfigureMobileControls(GameObject root)
        {
            var font = LabelFont();
            var labels = root.GetComponent<MobileControlLabels>();
            if (labels == null) labels = root.AddComponent<MobileControlLabels>();

            var so = new SerializedObject(labels);
            var array = so.FindProperty("labels");
            array.arraySize = LabelKeys.Length;
            GameObject interactButton = null;
            for (var i = 0; i < LabelKeys.Length; i++)
            {
                var (buttonName, key) = LabelKeys[i];
                var button = PlayerContentBuilder.FindDeep(root.transform, buttonName);
                if (button == null) throw new InvalidOperationException(buttonName + " not found in mobile controls");
                if (buttonName == InteractButtonName) interactButton = button.gameObject;
                var label = button.Find("Label");
                var text = label != null ? label.GetComponent<Text>() : null;
                if (text == null) throw new InvalidOperationException(buttonName + "/Label has no Text");

                var size = text.fontSize;
                var color = text.color;
                text.font = font;
                text.fontStyle = FontStyle.Normal; // the font file itself is bold; no synthetic bold on top
                text.fontSize = size;
                text.color = color;
                text.resizeTextForBestFit = true;
                text.resizeTextMaxSize = size;
                text.resizeTextMinSize = Mathf.Max(10, Mathf.RoundToInt(size * 0.6f));
                EditorUtility.SetDirty(text);

                var element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("text").objectReferenceValue = text;
                element.FindPropertyRelative("key").stringValue = key;
                element.FindPropertyRelative("fallback").stringValue = PlayerLocalizationTable.Get(key, PlayerLocalizationTable.English, text.text);
                Log($"MOBILE_LABEL {buttonName} key={key} font={font.name} size={size} color={color}");
            }

            so.ApplyModifiedPropertiesWithoutUndo();

            var visibility = root.GetComponent<InteractButtonVisibility>();
            if (visibility == null) visibility = root.AddComponent<InteractButtonVisibility>();
            var vso = new SerializedObject(visibility);
            vso.FindProperty("button").objectReferenceValue = interactButton;
            vso.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>PlayerTest scene: a stub interaction focus on the stub services, wired to the Interact button and F7.</summary>
        public static void WireTestScene(GameObject services, InteractButtonVisibility visibility, PlayerTestDebugKeys debugKeys)
        {
            var focus = services.GetComponent<StubInteractionFocus>();
            if (focus == null) focus = services.AddComponent<StubInteractionFocus>();

            var vso = new SerializedObject(visibility);
            vso.FindProperty("focus.target").objectReferenceValue = focus;
            vso.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.IsPartOfPrefabInstance(visibility)) PrefabUtility.RecordPrefabInstancePropertyModifications(visibility);

            if (debugKeys == null) return;
            var dso = new SerializedObject(debugKeys);
            dso.FindProperty("interactionFocus").objectReferenceValue = focus;
            dso.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
