using UnityEditor;

namespace Voxelheim.World.EditorTools
{
    /// <summary>Import settings for World/Dungeons voxel FBX files (static meshes, metres, no animation, no colliders).</summary>
    public sealed class WorldModelPostprocessor : AssetPostprocessor
    {
        public static bool IsOurs(string path) =>
            path.StartsWith("Assets/_Project/World/", System.StringComparison.Ordinal) ||
            path.StartsWith("Assets/_Project/Dungeons/", System.StringComparison.Ordinal);

        private void OnPreprocessModel()
        {
            if (!IsOurs(assetPath) || !(assetImporter is ModelImporter importer)) return;
            Apply(importer, assetPath);
        }

        public static void Apply(ModelImporter importer, string path)
        {
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            // The terrain collider mesh is used by a MeshCollider and by NavMesh baking.
            importer.isReadable = path.EndsWith("world_terrain.fbx", System.StringComparison.Ordinal);
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }
    }
}
