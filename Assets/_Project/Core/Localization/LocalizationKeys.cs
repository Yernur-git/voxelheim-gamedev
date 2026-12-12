using System;

namespace Voxelheim.Core
{
    /// <summary>The four systems, for ownership rules that more than one system must follow.</summary>
    public enum SystemOwner
    {
        Unknown = 0,
        UiServices,
        WorldQuests,
        EnemyProgression,
        PlayerCombat,
    }

    /// <summary>
    /// Localization key format and ownership. Each system ships its own table in
    /// <c>Assets/_Project/&lt;Area&gt;/Resources/Localization/&lt;area&gt;.json</c>; UI &amp; Services' localization
    /// service loads all of them. A key lives in exactly one table, the one of its owner:
    /// <list type="bullet">
    /// <item><c>race.*</c> → Progression area (Enemy &amp; Progression)</item>
    /// <item><c>faction.*</c> → World area (World &amp; Quests)</item>
    /// <item><c>quest.*</c>, <c>npc.*</c>, <c>floor.*</c>, <c>spawn.*</c>, <c>checkpoint.*</c>, <c>ui.world.*</c> → World &amp; Quests</item>
    /// <item><c>enemy.*</c>, <c>ui.progression.*</c>, <c>ui.enemy.*</c> → Enemy &amp; Progression</item>
    /// <item><c>spell.*</c>, <c>ui.player.*</c>, <c>ui.combat.*</c>, <c>ui.mobile_controls.*</c> → Player &amp; Combat</item>
    /// <item><c>item.*</c> and every other <c>ui.*</c> → UI &amp; Services</item>
    /// </list>
    /// Content names use <c>&lt;stableId&gt;.name</c> and <c>&lt;stableId&gt;.desc</c>.
    /// </summary>
    public static class LocalizationKeys
    {
        public const string NameSuffix = ".name";
        public const string DescriptionSuffix = ".desc";

        /// <summary>"race.human" → "race.human.name".</summary>
        public static string NameOf(string stableId) => stableId + NameSuffix;

        /// <summary>"race.human" → "race.human.desc".</summary>
        public static string DescriptionOf(string stableId) => stableId + DescriptionSuffix;

        /// <summary>Which system owns (writes and translates) this key. <see cref="SystemOwner.Unknown"/> for an unknown prefix.</summary>
        public static SystemOwner OwnerOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return SystemOwner.Unknown;

            if (Starts(key, "ui."))
            {
                if (Starts(key, "ui.world.")) return SystemOwner.WorldQuests;
                if (Starts(key, "ui.progression.") || Starts(key, "ui.enemy.")) return SystemOwner.EnemyProgression;
                if (Starts(key, "ui.player.") || Starts(key, "ui.combat.") || Starts(key, "ui.mobile_controls.")) return SystemOwner.PlayerCombat;
                return SystemOwner.UiServices;
            }

            switch (StableId.CategoryOf(key))
            {
                case StableId.Race:
                case StableId.Enemy:
                    return SystemOwner.EnemyProgression;
                case StableId.Faction:
                case StableId.Quest:
                case StableId.Npc:
                case StableId.Floor:
                case StableId.Spawn:
                case StableId.Checkpoint:
                    return SystemOwner.WorldQuests;
                case StableId.Spell:
                    return SystemOwner.PlayerCombat;
                case StableId.Item:
                    return SystemOwner.UiServices;
                default:
                    return SystemOwner.Unknown;
            }
        }

        /// <summary>Owner of a folder directly under <c>Assets/_Project</c> ("UI", "World", "Progression"...).</summary>
        public static SystemOwner OwnerOfArea(string areaFolder)
        {
            switch (areaFolder)
            {
                case "UI":
                case "Items":
                case "Persistence":
                case "Services":
                case "Audio":
                    return SystemOwner.UiServices;
                case "World":
                case "Quests":
                case "Dungeons":
                    return SystemOwner.WorldQuests;
                case "Enemies":
                case "Progression":
                    return SystemOwner.EnemyProgression;
                case "Player":
                case "Combat":
                    return SystemOwner.PlayerCombat;
                default:
                    return SystemOwner.Unknown;
            }
        }

        /// <summary>
        /// True when <paramref name="key"/> may be defined in a table inside <paramref name="areaFolder"/>.
        /// Race keys must be in Progression and faction keys in World; other keys may be in any area of their owner.
        /// </summary>
        public static bool IsAllowedInArea(string key, string areaFolder)
        {
            var owner = OwnerOf(key);
            if (owner == SystemOwner.Unknown || owner != OwnerOfArea(areaFolder)) return false;

            var category = StableId.CategoryOf(key);
            if (category == StableId.Race) return areaFolder == "Progression";
            if (category == StableId.Faction) return areaFolder == "World";
            return true;
        }

        private static bool Starts(string key, string prefix) => key.StartsWith(prefix, StringComparison.Ordinal);
    }
}
