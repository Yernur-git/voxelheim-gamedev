using System;
using UnityEditor;

namespace Voxelheim.MenuCamp.EditorTools
{
    /// <summary>
    /// Import settings for the hero's menu camp clips (ArtDirection/Animation/Menu/AD_HeroMenuAnim.fbx, made by
    /// Tools/Blender/artdir_hero_menu_anim.py on the game's hero rig): same contract as the AD rig samples
    /// (Generic, avatar from the model, bones as transforms, no compression), clips renamed "HeroRig|Sit_Idle_A"
    /// -> "Sit_Idle_A", the idles looping. Only this folder is touched; the in-game hero is not affected.
    /// </summary>
    public sealed class MenuAnimPostprocessor : AssetPostprocessor
    {
        public const string Folder = "Assets/_Project/ArtDirection/Animation/Menu/";
        public static readonly string[] LoopingClips = { "Sit_Idle_A", "Sit_Idle_B", "Sit_Idle_C", "Stand_Idle" };

        public override uint GetVersion() => 1;

        private bool IsMenuAnim => assetPath.StartsWith(Folder, StringComparison.Ordinal) && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        private void OnPreprocessModel()
        {
            if (!IsMenuAnim) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = string.Empty;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.resampleCurves = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
        }

        private void OnPreprocessAnimation()
        {
            if (!IsMenuAnim) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var clip in clips)
            {
                var name = clip.takeName ?? clip.name;
                var bar = name.LastIndexOf('|');
                if (bar >= 0) name = name.Substring(bar + 1);
                clip.name = name;
                clip.loopTime = Array.IndexOf(LoopingClips, name) >= 0;
                clip.loopPose = false;
                clip.lockRootRotation = false;
                clip.lockRootHeightY = false;
                clip.lockRootPositionXZ = false;
            }

            importer.clipAnimations = clips;
        }
    }
}
