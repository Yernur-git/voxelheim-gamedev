using Voxelheim.Core;

namespace Voxelheim.Persistence
{
    /// <summary>
    /// Rules for the player's saved position that no single participant can apply on its own, because they need both
    /// World (<see cref="IWorldProgress"/>) and Player (<see cref="IPlayerCharacter"/>). Used by the save coordinator.
    /// <list type="bullet">
    /// <item>A position inside a dungeon floor cannot be restored: the floor is a transient additive scene (its content
    /// sits at a far offset, x = 200 m) that is not loaded after a load. A position of a dead player is not worth
    /// restoring either. In both cases the saved <c>hasPosition</c> is cleared after every participant wrote.</item>
    /// <item>After a load without a usable position (no position, or a dead player in the file) and after a new game, the
    /// living player is teleported to <see cref="IWorldProgress.TryGetRespawnPoint"/> (the village start, or the ruins
    /// entrance checkpoint once it was reached). A player that is still dead is left to the death coordinator, which
    /// calls Respawn (the only path that revives).</item>
    /// </list>
    /// </summary>
    public static class SavedPlayerPlacement
    {
        /// <summary>Called after every participant wrote its section. True when the position was dropped.</summary>
        public static bool BeforeWrite(SaveData data, IWorldProgress world, IPlayerCharacter player)
        {
            if (data?.player == null) return false;
            var insideFloor = world != null && !string.IsNullOrEmpty(world.CurrentFloorId);
            var dead = player != null && !player.Vitals.IsAlive;
            if (!insideFloor && !dead) return false;
            data.player.hasPosition = false;
            return true;
        }

        /// <summary>True when a loaded save has no position the player may be put back at.</summary>
        public static bool NeedsRespawnPoint(SaveData data)
        {
            var p = data?.player;
            return p == null || !p.hasPosition || !(p.health > 0f);
        }

        /// <summary>Called after every participant read the save. True when the player was moved to the respawn point.</summary>
        public static bool AfterRead(SaveData data, IWorldProgress world, IPlayerCharacter player)
        {
            return NeedsRespawnPoint(data) && PlaceAtRespawnPoint(world, player);
        }

        /// <summary>Teleports the living player to the respawn point (Teleport is ignored while dead).</summary>
        public static bool PlaceAtRespawnPoint(IWorldProgress world, IPlayerCharacter player)
        {
            if (world == null || player == null || !player.Vitals.IsAlive) return false;
            if (!world.TryGetRespawnPoint(out var position, out var rotation)) return false;
            player.Teleport(position, rotation);
            return true;
        }
    }
}
