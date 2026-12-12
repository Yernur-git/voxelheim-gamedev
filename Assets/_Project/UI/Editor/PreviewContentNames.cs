using System.IO;
using UnityEngine;
using Voxelheim.Services;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Editor previews only: race and faction texts for the UITest screenshots when the owners' tables
    /// (Progression's progression.json, World's world.json) are not in this project. Copied from those tables on
    /// 2026-12-08 to check that their texts fit; added in memory and only for keys that are missing, so the real
    /// tables always win. Not under Resources, so the game and the table rules never see it.
    /// </summary>
    public static class PreviewContentNames
    {
        public const string Path = "Assets/_Project/UI/Editor/PreviewContentNames.json";

        /// <summary>Returns the number of keys added.</summary>
        public static int AddMissing(LocalizationService service)
        {
            var full = System.IO.Path.GetFullPath(Path);
            if (service == null || !File.Exists(full)) return 0;
            var table = JsonUtility.FromJson<LocalizationTable>(File.ReadAllText(full));
            if (table?.entries == null) return 0;
            table.entries.RemoveAll(e => e == null || service.HasKey(e.key));
            return table.entries.Count == 0 ? 0 : service.AddTableJson(JsonUtility.ToJson(table), "PreviewContentNames");
        }
    }
}
