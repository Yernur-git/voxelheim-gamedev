// Voxelheim — command-line / menu builds (editor only).
// Batch: Unity.exe -batchmode -quit -projectPath . -buildTarget Android
//        -executeMethod Voxelheim.EditorTools.VoxelheimBuild.BuildAndroidTestApk -logFile Logs/build-android.log
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Voxelheim.EditorTools
{
    public static class VoxelheimBuild
    {
        public const string AndroidTestApkPath = "Builds/Android/Voxelheim-test.apk";

        [MenuItem("Voxelheim/Build/Android Test APK")]
        public static void BuildAndroidTestApk()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("No scenes enabled in Build Settings.");

            EditorUserBuildSettings.buildAppBundle = false;          // APK, not AAB
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            Directory.CreateDirectory(Path.GetDirectoryName(AndroidTestApkPath));

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = AndroidTestApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None, // unsigned by a release key -> Unity signs with the debug key
            };

            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"VOXELHEIM_REPORT BUILD result={s.result} output={s.outputPath} sizeBytes={s.totalSize} " +
                      $"time={s.totalTime} errors={s.totalErrors} warnings={s.totalWarnings} " +
                      $"scenes={string.Join(",", scenes)}");
            foreach (var step in report.steps)
                foreach (var msg in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception))
                    Debug.Log($"VOXELHEIM_REPORT BUILD_ERROR [{step.name}] {msg.content}");

            if (Application.isBatchMode)
                EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        // ------------------------------------------------------------------ signed release (APK + AAB)

        public const string ReleaseDir = "Builds/Android/release";

        /// <summary>
        /// Release APK and AAB signed with the owner's upload key. The key never enters the project: the keystore path,
        /// alias and passwords come from environment variables of this process only (set by
        /// Tools/Build/Build-AndroidRelease.ps1, which asks for the passwords) and the Player Settings are restored
        /// afterwards, so nothing about the key is written to ProjectSettings.asset.
        /// Env: VOXELHEIM_KEYSTORE, VOXELHEIM_KEYSTORE_PASS, VOXELHEIM_KEY_ALIAS, VOXELHEIM_KEY_PASS.
        /// </summary>
        public static void BuildAndroidReleaseBatch()
        {
            var ok = false;
            try
            {
                ok = BuildAndroidRelease();
            }
            catch (Exception e)
            {
                Debug.LogError("VOXELHEIM_REPORT RELEASE failed: " + e.Message);
            }

            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool BuildAndroidRelease()
        {
            string Env(string name)
            {
                var v = Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrEmpty(v)) throw new InvalidOperationException(name + " is not set (run Tools/Build/Build-AndroidRelease.ps1)");
                return v;
            }

            var keystore = Env("VOXELHEIM_KEYSTORE");
            if (!File.Exists(keystore)) throw new FileNotFoundException("Keystore not found", keystore);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("No scenes enabled in Build Settings.");

            var saved = (PlayerSettings.Android.useCustomKeystore, PlayerSettings.Android.keystoreName, PlayerSettings.Android.keyaliasName,
                EditorUserBuildSettings.buildAppBundle, EditorUserBuildSettings.exportAsGoogleAndroidProject);
            var all = true;
            try
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = Env("VOXELHEIM_KEYSTORE_PASS");
                PlayerSettings.Android.keyaliasName = Env("VOXELHEIM_KEY_ALIAS");
                PlayerSettings.Android.keyaliasPass = Env("VOXELHEIM_KEY_PASS");
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                Directory.CreateDirectory(ReleaseDir);
                var name = $"Voxelheim-{PlayerSettings.bundleVersion}-{PlayerSettings.Android.bundleVersionCode}-release";
                foreach (var aab in new[] { false, true })
                {
                    EditorUserBuildSettings.buildAppBundle = aab;
                    var path = Path.Combine(ReleaseDir, name + (aab ? ".aab" : ".apk"));
                    var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = scenes, locationPathName = path, target = BuildTarget.Android,
                        targetGroup = BuildTargetGroup.Android, options = BuildOptions.None,
                    });
                    var s = report.summary;
                    Debug.Log($"VOXELHEIM_REPORT RELEASE {(aab ? "AAB" : "APK")} result={s.result} output={s.outputPath} sizeBytes={s.totalSize}");
                    foreach (var step in report.steps)
                        foreach (var msg in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception))
                            Debug.Log($"VOXELHEIM_REPORT RELEASE_ERROR [{step.name}] {msg.content}");
                    all &= s.result == BuildResult.Succeeded;
                }
            }
            finally
            {
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.useCustomKeystore = saved.Item1;
                PlayerSettings.Android.keystoreName = saved.Item2;
                // The setter stores an empty name as "{inproject}: "; write the original value back verbatim so the
                // keystore path never shows up in ProjectSettings.asset.
                var playerSettings = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
                playerSettings.FindProperty("AndroidKeystoreName").stringValue = saved.Item2 ?? string.Empty;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();
                PlayerSettings.Android.keyaliasName = saved.Item3;
                EditorUserBuildSettings.buildAppBundle = saved.Item4;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = saved.Item5;
            }

            return all;
        }
    }
}
