// Voxelheim — repeatable project setup (editor only, no gameplay code).
// Menu: Voxelheim/Setup/...   Batch: -executeMethod Voxelheim.EditorTools.VoxelheimProjectSetup.RunAll
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Voxelheim.EditorTools
{
    public static class VoxelheimProjectSetup
    {
        public const string CompanyName = "Dazulet";
        public const string ProductName = "Voxelheim";
        public const string ApplicationId = "com.dazulet.voxelheim";
        public const string Version = "0.1.0";

        const string TemplateActionsPath = "Assets/InputSystem_Actions.inputactions";
        const string ActionsPath = "Assets/_Project/Input/VoxelheimControls.inputactions";
        const string VoxelModelPath = "Assets/_Project/Art/Models/Voxel/VoxelTree.fbx";
        const string TestScenePath = "Assets/_Project/Scenes/TestScene.unity";

        static void Report(string message) => Debug.Log("VOXELHEIM_REPORT " + message);

        [MenuItem("Voxelheim/Setup/Run All")]
        public static void RunAll()
        {
            ApplyPlayerSettings();
            ConfigureInput();
            ConfigureVoxelModelImport();
            CreateTestScene();
            AssetDatabase.SaveAssets();
            Report("SETUP_DONE");
        }

        [MenuItem("Voxelheim/Setup/Player Settings (Android ARM64, IL2CPP, Landscape)")]
        public static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.Android.bundleVersionCode = 1;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ApplicationId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, ApplicationId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, ApplicationId);

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            // Landscape only: auto-rotate between the two landscape orientations.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            Report($"PLAYER company={PlayerSettings.companyName} product={PlayerSettings.productName} " +
                   $"id={PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)} version={PlayerSettings.bundleVersion} " +
                   $"backend={PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)} arch={PlayerSettings.Android.targetArchitectures} " +
                   $"orientation={PlayerSettings.defaultInterfaceOrientation} minSdk={PlayerSettings.Android.minSdkVersion} " +
                   $"targetSdk={PlayerSettings.Android.targetSdkVersion}");
        }

        [MenuItem("Voxelheim/Setup/Input System Actions")]
        public static void ConfigureInput()
        {
            EnsureFolder("Assets/_Project/Input");
            if (!File.Exists(ActionsPath) && File.Exists(TemplateActionsPath))
            {
                // MoveAsset keeps the GUID, so the project-wide actions reference stays valid.
                var error = AssetDatabase.MoveAsset(TemplateActionsPath, ActionsPath);
                if (!string.IsNullOrEmpty(error)) Debug.LogError("Move input actions failed: " + error);
            }

            var importer = AssetImporter.GetAtPath(ActionsPath);
            if (importer == null) { Debug.LogError("Input actions asset not found at " + ActionsPath); return; }

            // Generate a typed C# wrapper (Voxelheim.Input.VoxelheimControls) for programmers.
            var so = new SerializedObject(importer);
            so.FindProperty("m_GenerateWrapperCode").boolValue = true;
            so.FindProperty("m_WrapperCodePath").stringValue = "Assets/_Project/Input/VoxelheimControls.cs";
            so.FindProperty("m_WrapperClassName").stringValue = "VoxelheimControls";
            so.FindProperty("m_WrapperCodeNamespace").stringValue = "Voxelheim.Input";
            so.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();

            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(ActionsPath);
            var projectWide = UnityEngine.InputSystem.InputSystem.actions;
            Report($"INPUT asset={ActionsPath} maps={string.Join(",", asset.actionMaps.Select(m => m.name))} " +
                   $"schemes={string.Join(",", asset.controlSchemes.Select(s => s.name))} " +
                   $"projectWide={(projectWide != null ? AssetDatabase.GetAssetPath(projectWide) : "none")}");
        }

        [MenuItem("Voxelheim/Setup/Voxel Model Import Settings")]
        public static void ConfigureVoxelModelImport()
        {
            var importer = AssetImporter.GetAtPath(VoxelModelPath) as ModelImporter;
            if (importer == null) { Debug.LogError("FBX not found at " + VoxelModelPath); return; }

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.addCollider = true; // simple MeshCollider for the test scene
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();

            var root = AssetDatabase.LoadAssetAtPath<GameObject>(VoxelModelPath);
            var mesh = AssetDatabase.LoadAllAssetsAtPath(VoxelModelPath).OfType<Mesh>().FirstOrDefault();
            var materials = AssetDatabase.LoadAllAssetsAtPath(VoxelModelPath).OfType<Material>().ToArray();
            var renderer = root != null ? root.GetComponentInChildren<MeshRenderer>() : null;
            Report($"FBX path={VoxelModelPath} root={(root ? root.name : "null")} " +
                   $"rootRot={(root ? root.transform.localEulerAngles.ToString() : "-")} rootScale={(root ? root.transform.localScale.ToString() : "-")} " +
                   $"mesh={(mesh ? mesh.name : "null")} verts={(mesh ? mesh.vertexCount : 0)} " +
                   $"tris={(mesh ? mesh.triangles.Length / 3 : 0)} submeshes={(mesh ? mesh.subMeshCount : 0)} " +
                   $"bounds={(mesh ? mesh.bounds.size.ToString() : "-")} center={(mesh ? mesh.bounds.center.ToString() : "-")} " +
                   $"materials={string.Join(",", materials.Select(m => m.name + "[" + m.shader.name + " " + ColorOf(m) + "]"))} " +
                   $"rendererMats={(renderer ? renderer.sharedMaterials.Length : 0)}");
        }

        static string ColorOf(Material m)
        {
            if (m.HasProperty("_BaseColor")) return "#" + ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor"));
            if (m.HasProperty("_Color")) return "#" + ColorUtility.ToHtmlStringRGB(m.GetColor("_Color"));
            return "?";
        }

        [MenuItem("Voxelheim/Setup/Create Test Scene")]
        public static void CreateTestScene()
        {
            EnsureFolder("Assets/_Project/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Light
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // Camera
            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.fieldOfView = 60f;
            cameraGo.AddComponent<AudioListener>();
            cameraGo.transform.position = new Vector3(9f, 6f, -9f);
            cameraGo.transform.LookAt(new Vector3(0f, 3.5f, 0f));

            // Ground (Unity plane is 10x10 m at scale 1)
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(3f, 1f, 3f);
            var groundMat = new Material(GraphicsSettings.currentRenderPipeline != null
                ? GraphicsSettings.currentRenderPipeline.defaultMaterial.shader
                : Shader.Find("Standard")) { name = "M_TestGround" };
            if (groundMat.HasProperty("_BaseColor")) groundMat.SetColor("_BaseColor", new Color(0.35f, 0.55f, 0.25f));
            EnsureFolder("Assets/_Project/Art/Materials");
            AssetDatabase.CreateAsset(groundMat, "Assets/_Project/Art/Materials/M_TestGround.mat");
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMat;

            // Voxel model from Blender
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(VoxelModelPath);
            if (model != null)
            {
                var tree = (GameObject)PrefabUtility.InstantiatePrefab(model);
                tree.transform.position = Vector3.zero;
            }
            else Debug.LogError("Voxel model missing: " + VoxelModelPath);

            // UI input: EventSystem + on-screen controls (Input System package components, no game code).
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<InputSystemUIInputModule>();

            var canvasGo = new GameObject("TouchControls");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            var stick = CreateUiImage("MoveStick", canvasGo.transform, knob, new Vector2(0f, 0f), new Vector2(260f, 260f), new Vector2(180f, 180f));
            var onScreenStick = stick.AddComponent<OnScreenStick>();
            onScreenStick.controlPath = "<Gamepad>/leftStick";
            onScreenStick.movementRange = 90f;

            var jump = CreateUiImage("JumpButton", canvasGo.transform, knob, new Vector2(1f, 0f), new Vector2(-240f, 240f), new Vector2(150f, 150f));
            jump.AddComponent<OnScreenButton>().controlPath = "<Gamepad>/buttonSouth";

            EditorSceneManager.SaveScene(scene, TestScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(TestScenePath, true) };
            Report($"SCENE path={TestScenePath} objects={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} " +
                   $"buildScenes={string.Join(",", EditorBuildSettings.scenes.Select(s => s.path))}");
        }

        static GameObject CreateUiImage(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = new Color(1f, 1f, 1f, 0.35f);
            return go;
        }

        static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            var current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
