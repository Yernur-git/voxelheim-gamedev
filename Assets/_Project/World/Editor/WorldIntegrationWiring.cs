using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Voxelheim.World.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.World.EditorTools
{
    /// <summary>
    /// Stage-2 integration wiring: adds/wires only NON-visual components and references in the existing scenes
    /// (no geometry, materials, lighting or layout is touched) plus the shared Noto Sans font on World's labels:
    /// <list type="bullet">
    /// <item>Overworld_Village: InteractionFocus on WorldProgress; StubVendorScreen next to the other stubs and the
    /// blacksmith's vendorScreen; EnemySpawnZone.world; labelFont on WorldProgress and StubEnemyEncounters; the font
    /// of the NPC name labels baked in the scene.</item>
    /// <item>Ruins_Floor1: labelFont of the standalone StubEnemyEncounters (no interactables, so no InteractionFocus).</item>
    /// </list>
    /// Idempotent. Batch: -executeMethod Voxelheim.World.EditorTools.WorldIntegrationWiring.ApplyToScenes
    /// (WorldBuild calls the same methods when it builds the scenes from scratch).
    /// </summary>
    public static class WorldIntegrationWiring
    {
        public const string LabelFontPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Regular.ttf";

        public static Font LabelFont()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(LabelFontPath);
            if (font == null) Debug.LogError("WorldIntegrationWiring: shared font not found at " + LabelFontPath);
            return font;
        }

        [MenuItem("Voxelheim/World/Apply Stage-2 Wiring To Scenes (non-visual)")]
        public static void ApplyToScenes()
        {
            var overworld = EditorSceneManager.OpenScene(WorldBuild.OverworldScene, OpenSceneMode.Single);
            var changes = WireOverworld(overworld);
            Save(overworld, changes);

            var floor = EditorSceneManager.OpenScene(WorldBuild.FloorScene, OpenSceneMode.Single);
            changes = WireFloor(floor);
            Save(floor, changes);
            WorldBuild.Report("STAGE2_WIRING_DONE");
        }

        private static void Save(Scene scene, List<string> changes)
        {
            foreach (var c in changes) WorldBuild.Report($"WIRING {scene.path}: {c}");
            if (changes.Count == 0)
            {
                WorldBuild.Report($"WIRING {scene.path}: already wired, not saved");
                return;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) Debug.LogError("WorldIntegrationWiring: could not save " + scene.path);
            else WorldBuild.Report($"WIRING {scene.path}: saved ({changes.Count} changes)");
        }

        public static List<string> WireOverworld(Scene scene)
        {
            var changes = new List<string>();
            var font = LabelFont();
            var world = Find<WorldProgress>(scene).Single();

            SetRef(world, "labelFont", font, changes);

            var focus = world.GetComponent<InteractionFocus>();
            if (focus == null)
            {
                focus = world.gameObject.AddComponent<InteractionFocus>();
                changes.Add($"added InteractionFocus to '{world.name}'");
            }

            SetRef(focus, "world", world, changes);

            var stubRoot = Find<StubInventory>(scene).Single().transform.parent;
            var vendor = Find<StubVendorScreen>(scene).FirstOrDefault();
            if (vendor == null)
            {
                var go = new GameObject("StubVendorScreen");
                go.transform.SetParent(stubRoot, false);
                vendor = go.AddComponent<StubVendorScreen>();
                changes.Add($"added GameObject 'StubVendorScreen' (StubVendorScreen) under '{stubRoot.name}'");
            }

            foreach (var npc in Find<NpcInteractable>(scene).Where(n => n.NpcId == WorldIds.Blacksmith))
                SetRef(npc, "vendorScreen.target", vendor, changes);

            foreach (var zone in Find<EnemySpawnZone>(scene)) SetRef(zone, "world", world, changes);
            foreach (var enc in Find<StubEnemyEncounters>(scene)) SetRef(enc, "labelFont", font, changes);
            SetLabelFonts(scene, font, changes);
            return changes;
        }

        public static List<string> WireFloor(Scene scene)
        {
            var changes = new List<string>();
            var font = LabelFont();
            foreach (var enc in Find<StubEnemyEncounters>(scene)) SetRef(enc, "labelFont", font, changes);
            SetLabelFonts(scene, font, changes);
            return changes;
        }

        // World labels baked into the scene (NPC names): same size, style and colour, only the font changes.
        private static void SetLabelFonts(Scene scene, Font font, List<string> changes)
        {
            if (font == null) return;
            foreach (var label in Find<WorldLabel>(scene))
            {
                foreach (var text in label.GetComponentsInChildren<Text>(true))
                {
                    if (text.font == font) continue;
                    var old = text.font != null ? text.font.name : "none";
                    var so = new SerializedObject(text);
                    so.FindProperty("m_FontData.m_Font").objectReferenceValue = font;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changes.Add($"{Path(text.transform)}: Text font {old} -> {font.name}");
                }
            }
        }

        private static void SetRef(Object target, string property, Object value, List<string> changes)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogError($"WorldIntegrationWiring: {target.GetType().Name}.{property} not found");
                return;
            }

            if (p.objectReferenceValue == value) return;
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            var owner = target is Component c ? Path(c.transform) : target.name;
            changes.Add($"{owner}: {target.GetType().Name}.{property} = {(value != null ? value.name : "null")}");
        }

        private static IEnumerable<T> Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));

        private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    }
}
