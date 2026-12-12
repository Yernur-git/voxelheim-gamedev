namespace Voxelheim.World
{
    /// <summary>Canonical IDs used by World &amp; Quests (stage-1 brief, section 4). Constants only.</summary>
    public static class WorldIds
    {
        public const string MainQuest = "quest.main_village_threat";
        public const string RuinsQuest = "quest.main_ruins";
        public const string IronQuest = "quest.iron_oath";
        public const string WildQuest = "quest.wild_hunt";

        public const string IronOrder = "faction.iron_order";
        public const string Wildborn = "faction.wildborn";

        /// <summary>Factions offered by the elder, in dialogue order.</summary>
        public static readonly string[] Factions = { IronOrder, Wildborn };

        public const string Elder = "npc.elder";
        public const string Blacksmith = "npc.blacksmith";
        public const string Captain = "npc.captain";
        public const string Ranger = "npc.ranger";
        public const string Scout = "npc.scout";

        public const string Wood = "item.wood";
        public const string Stone = "item.stone";
        public const string IronOre = "item.iron_ore";

        public const string GoblinRaider = "enemy.goblin_raider";
        public const string SkeletonGuard = "enemy.skeleton_guard";
        public const string GoblinShaman = "enemy.goblin_shaman";
        public const string GoblinWarchief = "enemy.goblin_warchief";
        public const string RuinsGuardian = "enemy.ruins_guardian";

        public const string ManaPotion = "item.potion_mana";
        public const string KnightSword = "item.knight_sword";
        public const string HunterAxe = "item.hunter_axe";
        public const string RuneStaff = "item.rune_staff";

        public const string Floor1 = "floor.ruins_1";
        public const string Floor2 = "floor.ruins_2";
        public const string Floor3 = "floor.ruins_3";

        /// <summary>Floor order; clearing the last one completes the game.</summary>
        public static readonly string[] Floors = { Floor1, Floor2, Floor3 };

        public const string SpawnVillageStart = "spawn.village_start";
        public const string SpawnForestEdge = "spawn.forest_edge";
        public const string SpawnEastQuarry = "spawn.east_quarry";
        public const string SpawnRuinsEntrance = "spawn.ruins_entrance";
        public const string CheckpointRuinsEntrance = "checkpoint.ruins_entrance";

        public static bool IsFaction(string id) => id == IronOrder || id == Wildborn;

        /// <summary>The quest a faction gives after the choice (World starts it when the main quest completes).</summary>
        public static string FactionQuest(string factionId) =>
            factionId == IronOrder ? IronQuest : factionId == Wildborn ? WildQuest : null;

        /// <summary>The NPC who leads a faction (gives and takes its quest).</summary>
        public static string FactionLeader(string factionId) =>
            factionId == IronOrder ? Captain : factionId == Wildborn ? Ranger : null;

        /// <summary>
        /// One-time reward of the FIRST live clear of a floor (gold, item, quantity). Floor 3 has none: its reward is the
        /// ruins quest and the victory. Never granted on load.
        /// </summary>
        public static bool TryGetFloorReward(string floorId, out int gold, out string itemId, out int quantity)
        {
            switch (floorId)
            {
                case Floor1:
                    gold = 40; itemId = ManaPotion; quantity = 1;
                    return true;
                case Floor2:
                    gold = 80; itemId = RuneStaff; quantity = 1;
                    return true;
                default:
                    gold = 0; itemId = null; quantity = 0;
                    return false;
            }
        }

        public static int FloorIndex(string floorId)
        {
            for (var i = 0; i < Floors.Length; i++)
            {
                if (Floors[i] == floorId) return i;
            }

            return -1;
        }
    }
}
