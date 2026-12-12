// Voxelheim — one-time project setup for the official Google Mobile Ads Unity plugin (Packages/manifest.json:
// com.google.ads.mobile 11.7.0 from Google's GitHub release + com.unity.external-dependency-manager).
// Batch: Unity.exe -batchmode -quit -projectPath . -buildTarget Android
//        -executeMethod Voxelheim.EditorTools.AdMobProjectSetup.ApplyBatch -logFile Logs/admob-setup.log
// Idempotent: safe to run again. Uses Google's TEST app ID only; real IDs must never be committed.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Voxelheim.EditorTools
{
    public static class AdMobProjectSetup
    {
        public const string TestAndroidAppId = "ca-app-pub-3940256099942544~3347511713";
        public const string Define = "VOXELHEIM_ADMOB";
        private const string PluginsAndroid = "Assets/Plugins/Android";

        // Custom Gradle templates: EDM writes the Android dependencies of the plugin (play-services-ads …) into
        // mainTemplate.gradle and the Maven repositories into settingsTemplate.gradle, so Gradle downloads them at
        // build time instead of copying AARs into Assets.
        private static readonly string[] Templates = { "mainTemplate.gradle", "gradleTemplate.properties", "settingsTemplate.gradle" };

        [MenuItem("Voxelheim/Build/Apply AdMob Setup (test IDs)")]
        public static void Apply()
        {
            SetAppId();
            AddDefine();
            CopyTemplates();
            Resolve();
            AssetDatabase.SaveAssets();
            Debug.Log("ADMOB_SETUP_DONE");
        }

        public static void ApplyBatch()
        {
            try
            {
                Apply();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("ADMOB_SETUP_FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        private static void SetAppId()
        {
            var type = FindType("GoogleMobileAds.Editor.GoogleMobileAdsSettings")
                       ?? throw new InvalidOperationException("Google Mobile Ads plugin is not installed (see Packages/manifest.json).");
            var load = type.GetMethod("LoadInstance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            var settings = (ScriptableObject)load.Invoke(null, null);
            var so = new SerializedObject(settings);
            so.FindProperty("adMobAndroidAppId").stringValue = TestAndroidAppId;
            so.FindProperty("adMobIOSAppId").stringValue = string.Empty;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            Debug.Log($"ADMOB_SETUP android app id = {TestAndroidAppId} ({AssetDatabase.GetAssetPath(settings)})");
        }

        private static void AddDefine()
        {
            var target = NamedBuildTarget.Android;
            var defines = PlayerSettings.GetScriptingDefineSymbols(target).Split(';').Where(d => d.Length > 0).ToList();
            if (!defines.Contains(Define)) defines.Add(Define);
            PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
            Debug.Log("ADMOB_SETUP android defines = " + PlayerSettings.GetScriptingDefineSymbols(target));
        }

        private static void CopyTemplates()
        {
            var source = Path.Combine(BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None),
                "Tools", "GradleTemplates");
            Directory.CreateDirectory(PluginsAndroid);
            foreach (var name in Templates)
            {
                var target = Path.Combine(PluginsAndroid, name);
                if (File.Exists(target)) continue;
                File.Copy(Path.Combine(source, name), target);
                Debug.Log("ADMOB_SETUP template " + target);
            }
            AssetDatabase.Refresh();
        }

        private static void Resolve()
        {
            var resolver = FindType("GooglePlayServices.PlayServicesResolver");
            var resolveSync = resolver?.GetMethod("ResolveSync", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(bool) }, null);
            if (resolveSync == null) throw new InvalidOperationException("External Dependency Manager not found.");
            var ok = resolveSync.Invoke(null, new object[] { true });
            Debug.Log("ADMOB_SETUP android resolve = " + ok);
        }

        // Reflection by name: the plugin's settings class is internal and EDM is optional at compile time.
        private static Type FindType(string fullName) =>
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);
    }
}
