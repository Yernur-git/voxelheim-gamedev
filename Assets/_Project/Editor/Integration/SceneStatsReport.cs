using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Voxelheim.Integration.EditorTools
{
    /// <summary>
    /// Optimisation audit: renderers, triangles, shadow casters, materials, lights, LODs and static flags of the release
    /// scenes, grouped by mesh. Writes Logs/profile/scene-stats.md. Menu Voxelheim/Integration/Scene Stats Report or
    /// -executeMethod Voxelheim.Integration.EditorTools.SceneStatsReport.RunBatch.
    /// </summary>
    public static class SceneStatsReport
    {
        private static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/Game.unity",
            "Assets/_Project/Dungeons/Scenes/Ruins_Floor1.unity",
            "Assets/_Project/Dungeons/Scenes/Ruins_Floor2.unity",
            "Assets/_Project/Dungeons/Scenes/Ruins_Floor3.unity",
            "Assets/_Project/Scenes/MenuCamp.unity",
        };

        [MenuItem("Voxelheim/Integration/Scene Stats Report")]
        public static void Run() => Write(Build());

        public static void RunBatch()
        {
            Write(Build());
            EditorApplication.Exit(0);
        }

        private static string Build()
        {
            var md = new StringBuilder();
            md.AppendLine("# Scene statistics (optimisation audit)");
            md.AppendLine();
            foreach (var path in Scenes)
            {
                if (!File.Exists(path)) continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var renderers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToList();
                var active = renderers.Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
                long Tris(Renderer r)
                {
                    Mesh m = null;
                    if (r is MeshRenderer) m = (r.TryGetComponent<MeshFilter>(out var mf1) ? mf1.sharedMesh : null);
                    else if (r is SkinnedMeshRenderer s) m = s.sharedMesh;
                    if (m == null) return 0;
                    long t = 0;
                    for (var i = 0; i < m.subMeshCount; i++) t += m.GetIndexCount(i) / 3;
                    return t;
                }

                var lods = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LODGroup>(true)).Count();
                var lights = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)).ToList();
                var materials = active.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
                var shaders = materials.Select(m => m.shader.name).Distinct().ToList();
                var casters = active.Where(r => r.shadowCastingMode != ShadowCastingMode.Off).ToList();
                var staticCount = active.Count(r => GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic));
                var instancing = materials.Count(m => m.enableInstancing);
                md.AppendLine($"## {Path.GetFileNameWithoutExtension(path)}");
                md.AppendLine();
                md.AppendLine($"- renderers: {active.Count} active ({renderers.Count} total), triangles {active.Sum(Tris):N0}; shadow casters {casters.Count} ({casters.Sum(Tris):N0} tris)");
                md.AppendLine($"- materials {materials.Count} ({instancing} with GPU instancing), shaders: {string.Join(", ", shaders)}");
                md.AppendLine($"- batching-static renderers {staticCount}; LOD groups {lods}");
                md.AppendLine($"- lights: {string.Join(", ", lights.Select(l => $"{l.name} {l.type} {l.lightmapBakeType} shadows={l.shadows}"))}");
                md.AppendLine();
                md.AppendLine("| Mesh | Renderers | Tris each | Tris total | Shadow casting |");
                md.AppendLine("|---|---|---|---|---|");
                foreach (var g in active.GroupBy(r => (r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent<MeshFilter>(out var mfx) ? mfx.sharedMesh : null))?.name ?? r.GetType().Name)
                             .Select(g => (name: g.Key, count: g.Count(), each: Tris(g.First()), total: g.Sum(Tris), shadow: g.Count(r => r.shadowCastingMode != ShadowCastingMode.Off)))
                             .OrderByDescending(x => x.total).Take(25))
                    md.AppendLine($"| {g.name} | {g.count} | {g.each:N0} | {g.total:N0} | {g.shadow} |");
                md.AppendLine();
            }

            return md.ToString();
        }

        private static void Write(string md)
        {
            Directory.CreateDirectory("Logs/profile");
            File.WriteAllText("Logs/profile/scene-stats.md", md);
            Debug.Log(md);
        }
    }
}
