using System;

namespace Voxelheim.Core
{
    /// <summary>
    /// Stable string IDs shared by data assets, saves and events.
    /// Format: "&lt;category&gt;.&lt;name&gt;" in lowercase ASCII, digits and '_' (e.g. "race.human",
    /// "item.iron_sword", "floor.ruins_1", "spell.fireball"). Extra dot-separated segments are allowed ("quest.main.find_ruins").
    /// IDs never change once content ships, because saves store them. Never use scene instance IDs.
    /// </summary>
    public static class StableId
    {
        public const int MaxLength = 64;

        public const string Race = "race";
        public const string Faction = "faction";
        public const string Item = "item";
        public const string Enemy = "enemy";
        public const string Quest = "quest";
        public const string Floor = "floor";
        public const string Spawn = "spawn";
        public const string Checkpoint = "checkpoint";
        public const string Npc = "npc";
        public const string Spell = "spell";

        public static bool IsValid(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxLength) return false;
            if (id[0] < 'a' || id[0] > 'z') return false;

            var hasDot = false;
            for (var i = 0; i < id.Length; i++)
            {
                var c = id[i];
                if (c == '.')
                {
                    // No leading, trailing or doubled dots.
                    if (i == id.Length - 1 || id[i - 1] == '.') return false;
                    hasDot = true;
                    continue;
                }

                var allowed = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!allowed) return false;
            }

            return hasDot;
        }

        public static bool IsValid(string id, string category)
        {
            return IsValid(id)
                   && !string.IsNullOrEmpty(category)
                   && id.Length > category.Length + 1
                   && id[category.Length] == '.'
                   && id.StartsWith(category, StringComparison.Ordinal);
        }

        /// <summary>Returns the category part ("race" for "race.human"), or null for an invalid ID.</summary>
        public static string CategoryOf(string id)
        {
            return IsValid(id) ? id.Substring(0, id.IndexOf('.')) : null;
        }
    }
}
