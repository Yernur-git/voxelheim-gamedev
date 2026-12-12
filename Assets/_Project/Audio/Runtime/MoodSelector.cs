using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Audio
{
    /// <summary>What the music director knows about the game right now (sampled a few times per second).</summary>
    public struct MoodInputs
    {
        /// <summary><see cref="SoundCues.RequestedMood"/>: an explicit override (menu, victory...) or null.</summary>
        public string Override;

        /// <summary>The 3D menu camp is loaded (<see cref="MenuStage.Current"/> is set).</summary>
        public bool MenuStageActive;

        /// <summary>A dungeon floor is active (<see cref="IWorldProgress.CurrentFloorId"/> or a loaded floor scene).</summary>
        public bool InDungeon;

        /// <summary>A living boss is engaged or was hit recently (<see cref="BossTargets.Find"/>).</summary>
        public bool BossEngaged;

        /// <summary>The player stands inside the village area (with hysteresis, see <see cref="AreaHysteresis"/>).</summary>
        public bool InVillage;
    }

    /// <summary>Where the player is, for the ambience layer.</summary>
    public static class AmbienceKeys
    {
        public const string Menu = "amb.menu";
        public const string Village = "amb.village";
        public const string Overworld = "amb.overworld";
        public const string Dungeon = "amb.dungeon";
    }

    /// <summary>
    /// Plain C# mood choice. Priority: victory fanfare (requested by <see cref="MusicMoods.Victory"/> or
    /// <see cref="TriggerVictory"/>, until <see cref="VictoryFinished"/>) → any other explicit override → menu camp →
    /// boss (held a few seconds after the fight calms down so the music does not flap) → dungeon → village → overworld.
    /// </summary>
    public sealed class MoodSelector
    {
        private string _lastOverride;
        private float _bossUntil = float.NegativeInfinity;

        /// <summary>Seconds the boss music keeps playing after the boss is no longer reported engaged.</summary>
        public float BossHoldSeconds { get; set; } = 5f;

        /// <summary>True from a victory request until the fanfare has finished.</summary>
        public bool VictoryPending { get; private set; }

        public string Current { get; private set; }

        /// <summary>The game was completed: play the fanfare once (even without an explicit override).</summary>
        public void TriggerVictory() => VictoryPending = true;

        /// <summary>The fanfare ended: fall back to the next mood (an override still set to Victory is then ignored).</summary>
        public void VictoryFinished() => VictoryPending = false;

        public string Select(in MoodInputs inputs, float now)
        {
            var o = inputs.Override;
            if (o != _lastOverride)
            {
                if (o == MusicMoods.Victory) VictoryPending = true;
                _lastOverride = o;
            }

            if (inputs.BossEngaged) _bossUntil = now + BossHoldSeconds;

            string mood;
            if (VictoryPending) mood = MusicMoods.Victory;
            else if (IsLooping(o)) mood = o;
            else if (inputs.MenuStageActive) mood = MusicMoods.Menu;
            else if (now < _bossUntil) mood = MusicMoods.Boss;
            else if (inputs.InDungeon) mood = MusicMoods.Dungeon;
            else if (inputs.InVillage) mood = MusicMoods.Village;
            else mood = MusicMoods.Overworld;
            Current = mood;
            return mood;
        }

        /// <summary>Ambience follows the place, not the music: the boss fight keeps the dungeon/overworld ambience.</summary>
        public static string AmbienceFor(string mood, in MoodInputs inputs)
        {
            if (mood == MusicMoods.Menu) return AmbienceKeys.Menu;
            if (inputs.InDungeon) return AmbienceKeys.Dungeon;
            if (mood == MusicMoods.Village || (mood != MusicMoods.Overworld && inputs.InVillage)) return AmbienceKeys.Village;
            return AmbienceKeys.Overworld;
        }

        /// <summary>Forget the boss hold and the victory state (new game, load).</summary>
        public void Reset()
        {
            _bossUntil = float.NegativeInfinity;
            VictoryPending = false;
            _lastOverride = null;
            Current = null;
        }

        private static bool IsLooping(string mood) =>
            mood == MusicMoods.Menu || mood == MusicMoods.Village || mood == MusicMoods.Overworld ||
            mood == MusicMoods.Dungeon || mood == MusicMoods.Boss;
    }

    /// <summary>
    /// Inside/outside test of an XZ rectangle with a margin: enter when inside the rectangle, leave only when outside
    /// the rectangle grown by <see cref="Margin"/> (no flapping at the border).
    /// </summary>
    public sealed class AreaHysteresis
    {
        public Rect Area;
        public float Margin;
        public bool Inside { get; private set; }

        public AreaHysteresis(Rect area, float margin)
        {
            Area = area;
            Margin = margin;
        }

        public bool Update(Vector3 position)
        {
            var p = new Vector2(position.x, position.z);
            if (Inside)
            {
                var grown = new Rect(Area.xMin - Margin, Area.yMin - Margin, Area.width + 2 * Margin, Area.height + 2 * Margin);
                if (!grown.Contains(p)) Inside = false;
            }
            else if (Area.Contains(p))
            {
                Inside = true;
            }

            return Inside;
        }

        public void Reset() => Inside = false;
    }
}
