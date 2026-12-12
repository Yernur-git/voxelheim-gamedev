using System;
using UnityEditor;
using UnityEngine;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Graphics tiers of the settings screen: quality levels named exactly "Low", "Medium", "High", each with its own URP
    /// asset copied from the existing ones (Mobile_RPAsset → Low/Medium, PC_RPAsset → High; the originals and their GUIDs
    /// are not touched, the copies keep the original renderers). Android and other mobile platforms default to Medium,
    /// PC/standalone and consoles to High. Idempotent: re-running rewrites the same values.
    /// Batch: -executeMethod Voxelheim.UI.EditorTools.GraphicsTiersBuilder.ApplyBatch
    /// </summary>
    public static class GraphicsTiersBuilder
    {
        public const string MobileSource = "Assets/Settings/Mobile_RPAsset.asset";
        public const string PcSource = "Assets/Settings/PC_RPAsset.asset";
        public const string LowPath = "Assets/Settings/Low_RPAsset.asset";
        public const string MediumPath = "Assets/Settings/Medium_RPAsset.asset";
        public const string HighPath = "Assets/Settings/High_RPAsset.asset";
        public static readonly string[] LevelNames = { "Low", "Medium", "High" };

        private struct Tier
        {
            public string Name, Path, Source;
            public float RenderScale, ShadowDistance, LodBias;
            public bool Hdr, Shadows, SoftShadows;
            public int ShadowResolution, Cascades, LightsPerObject, AdditionalLightsMode, PixelLights;
        }

        // URP LightRenderingMode: 0 disabled, 1 per pixel, 2 per vertex. MSAA 1 = off.
        private static readonly Tier[] Tiers =
        {
            new Tier { Name = "Low", Path = LowPath, Source = MobileSource, RenderScale = 0.75f, Hdr = false, Shadows = false, ShadowDistance = 30f,
                ShadowResolution = 1024, Cascades = 1, SoftShadows = false, LightsPerObject = 2, AdditionalLightsMode = 2, LodBias = 0.6f, PixelLights = 1 },
            new Tier { Name = "Medium", Path = MediumPath, Source = MobileSource, RenderScale = 0.85f, Hdr = false, Shadows = true, ShadowDistance = 30f,
                ShadowResolution = 1024, Cascades = 1, SoftShadows = false, LightsPerObject = 4, AdditionalLightsMode = 2, LodBias = 0.8f, PixelLights = 2 },
            new Tier { Name = "High", Path = HighPath, Source = PcSource, RenderScale = 1f, Hdr = true, Shadows = true, ShadowDistance = 50f,
                ShadowResolution = 2048, Cascades = 2, SoftShadows = true, LightsPerObject = 4, AdditionalLightsMode = 1, LodBias = 1.5f, PixelLights = 2 },
        };

        [MenuItem("Voxelheim/UI/Polish/Graphics tiers (Low, Medium, High)")]
        public static void Apply()
        {
            var assets = new UnityEngine.Object[Tiers.Length];
            for (var i = 0; i < Tiers.Length; i++) assets[i] = BuildAsset(Tiers[i]);
            WriteQualityLevels(assets);
            AssetDatabase.SaveAssets();
            Debug.Log("[UI polish] GRAPHICS_TIERS " + string.Join(", ", QualitySettings.names));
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
                Debug.LogError("[UI polish] GRAPHICS_TIERS FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        private static UnityEngine.Object BuildAsset(Tier tier)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(tier.Path);
            if (asset == null)
            {
                if (!AssetDatabase.CopyAsset(tier.Source, tier.Path)) throw new InvalidOperationException($"Could not copy {tier.Source} to {tier.Path}");
                asset = AssetDatabase.LoadMainAssetAtPath(tier.Path);
            }

            var so = new SerializedObject(asset);
            Set(so, "m_RenderScale", tier.RenderScale);
            Set(so, "m_MSAA", 1);
            Set(so, "m_SupportsHDR", tier.Hdr);
            Set(so, "m_MainLightShadowsSupported", tier.Shadows);
            Set(so, "m_MainLightShadowmapResolution", tier.ShadowResolution);
            Set(so, "m_ShadowDistance", tier.ShadowDistance);
            Set(so, "m_ShadowCascadeCount", tier.Cascades);
            Set(so, "m_SoftShadowsSupported", tier.SoftShadows);
            Set(so, "m_AdditionalLightsPerObjectLimit", tier.LightsPerObject);
            Set(so, "m_AdditionalLightsRenderingMode", tier.AdditionalLightsMode);
            Set(so, "m_AdditionalLightShadowsSupported", false);
            // GPU Resident Drawer off on every tier. With it on (High, copied from PC_RPAsset) the editor crashed natively in
            // its ObjectDispatcher (WorldProcessor / FilterInstancesAndCollectScriptingObjectsJobData) when Game.unity was
            // loaded a second time in one session (GameLoopPlayTests, second race); with it off the same runs pass.
            Set(so, "m_GPUResidentDrawerMode", 0);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void WriteQualityLevels(UnityEngine.Object[] pipelines)
        {
            var quality = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var so = new SerializedObject(quality);
            var levels = so.FindProperty("m_QualitySettings");
            // The old levels were [0] "Mobile", [1] "PC": duplicating the first gives [Mobile, Mobile, PC] → Low, Medium, High.
            while (levels.arraySize < Tiers.Length) levels.InsertArrayElementAtIndex(0);
            while (levels.arraySize > Tiers.Length) levels.DeleteArrayElementAtIndex(levels.arraySize - 1);
            for (var i = 0; i < Tiers.Length; i++)
            {
                var t = Tiers[i];
                var level = levels.GetArrayElementAtIndex(i);
                level.FindPropertyRelative("name").stringValue = t.Name;
                level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipelines[i];
                level.FindPropertyRelative("lodBias").floatValue = t.LodBias;
                level.FindPropertyRelative("softParticles").boolValue = false;
                level.FindPropertyRelative("antiAliasing").intValue = 0;
                level.FindPropertyRelative("vSyncCount").intValue = 0;
                level.FindPropertyRelative("pixelLightCount").intValue = t.PixelLights;
                level.FindPropertyRelative("skinWeights").intValue = i == 2 ? 4 : 2;
                level.FindPropertyRelative("excludedTargetPlatforms").arraySize = 0;
            }

            so.FindProperty("m_CurrentQuality").intValue = 2;
            var defaults = so.FindProperty("m_PerPlatformDefaultQuality");
            for (var i = 0; i < defaults.arraySize; i++)
            {
                var entry = defaults.GetArrayElementAtIndex(i);
                // Platforms that defaulted to the old "Mobile" level get Medium, the rest (old "PC" level) High.
                entry.FindPropertyRelative("second").intValue = IsMobile(entry.FindPropertyRelative("first").stringValue) ? 1 : 2;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static bool IsMobile(string platform) =>
            platform == "Android" || platform == "AndroidXR" || platform == "iPhone" || platform == "tvOS" || platform == "WebGL" ||
            platform == "Lumin" || platform == "MetaQuest" || platform == "Stadia" || platform == "Server" || platform == "Windows Store Apps" ||
            platform == "XboxOne";

        private static void Set(SerializedObject so, string name, float value)
        {
            var p = so.FindProperty(name) ?? throw new InvalidOperationException("URP asset has no " + name);
            p.floatValue = value;
        }

        private static void Set(SerializedObject so, string name, int value)
        {
            var p = so.FindProperty(name) ?? throw new InvalidOperationException("URP asset has no " + name);
            p.intValue = value;
        }

        private static void Set(SerializedObject so, string name, bool value)
        {
            var p = so.FindProperty(name) ?? throw new InvalidOperationException("URP asset has no " + name);
            p.boolValue = value;
        }
    }
}
