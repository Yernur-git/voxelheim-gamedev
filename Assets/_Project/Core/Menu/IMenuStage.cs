using System;

namespace Voxelheim.Core
{
    /// <summary>
    /// The animated 3D camp behind the main menu and the race selection (one scene). The UI drives it; it raises
    /// <see cref="RaceClicked"/> when the player taps a hero. All calls are safe to repeat and to call mid-transition.
    /// </summary>
    public interface IMenuStage
    {
        /// <summary>Wide shot with a slow cinematic camera; all three heroes sit at the fire.</summary>
        void ShowTitle();

        /// <summary>The camera moves in to the fire for the race selection.</summary>
        void ShowRaceSelect();

        /// <summary>The hero of <paramref name="raceId"/> stands up and faces the camera; the others sit. Null: all sit.</summary>
        void FocusRace(string raceId);

        /// <summary>Plays the transition into the world, then calls <paramref name="done"/> (also when skipped).</summary>
        void PlayStartTransition(Action done);

        bool IsTransitioning { get; }

        /// <summary>The player tapped or clicked a hero model (race ID).</summary>
        event Action<string> RaceClicked;
    }

    /// <summary>The menu stage of the loaded menu scene, or null when none is loaded (tests, the game world).</summary>
    public static class MenuStage
    {
        public static IMenuStage Current { get; private set; }

        public static event Action CurrentChanged;

        public static void Register(IMenuStage stage)
        {
            Current = stage;
            CurrentChanged?.Invoke();
        }

        public static void Unregister(IMenuStage stage)
        {
            if (Current != stage) return;
            Current = null;
            CurrentChanged?.Invoke();
        }
    }
}
