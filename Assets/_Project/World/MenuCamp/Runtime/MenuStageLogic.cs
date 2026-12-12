using System;
using System.Collections.Generic;

namespace Voxelheim.World.MenuCamp
{
    public enum MenuShot
    {
        Title,
        RaceSelect,
    }

    /// <summary>
    /// The menu stage's state rules without Unity objects (EditMode-tested). Every call is safe to repeat and
    /// safe while a transition plays: camera shot changes are interruptible, the start transition is not
    /// (shot and focus requests are ignored until it ends), and every <see cref="BeginStart"/> callback runs
    /// exactly once when it ends.
    /// </summary>
    public sealed class MenuStageLogic
    {
        private readonly List<Action> startCallbacks = new List<Action>();

        public MenuShot Shot { get; private set; } = MenuShot.Title;

        /// <summary>Race ID of the hero that stands, or null when all sit.</summary>
        public string FocusedRace { get; private set; }

        /// <summary>True from <see cref="BeginStart"/> until <see cref="CompleteStart"/>.</summary>
        public bool StartPlaying { get; private set; }

        /// <summary>True after the start transition ended, until the next <see cref="ShowTitle"/>.</summary>
        public bool Started { get; private set; }

        /// <summary>Raised when the shot or the focus changed (not for repeated calls).</summary>
        public event Action Changed;

        /// <summary>Wide title shot, all seated. Also resets a finished start transition (back in the menu).</summary>
        public bool ShowTitle()
        {
            if (StartPlaying) return false;
            var changed = Shot != MenuShot.Title || FocusedRace != null || Started;
            Shot = MenuShot.Title;
            FocusedRace = null;
            Started = false;
            if (changed) Changed?.Invoke();
            return changed;
        }

        public bool ShowRaceSelect()
        {
            if (StartPlaying) return false;
            var changed = Shot != MenuShot.RaceSelect || Started;
            Shot = MenuShot.RaceSelect;
            Started = false;
            if (changed) Changed?.Invoke();
            return changed;
        }

        /// <summary>Null: all sit. Unknown IDs are ignored (false).</summary>
        public bool FocusRace(string raceId)
        {
            if (StartPlaying) return false;
            if (raceId != null && !MenuCampLayout.IsKnownRace(raceId)) return false;
            if (FocusedRace == raceId) return false;
            FocusedRace = raceId;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Starts the start transition (true). While it already plays the callback is queued (false); after it
        /// ended (and before the next ShowTitle/ShowRaceSelect) the callback runs at once (false).
        /// </summary>
        public bool BeginStart(Action done)
        {
            if (Started && !StartPlaying)
            {
                done?.Invoke();
                return false;
            }

            if (done != null) startCallbacks.Add(done);
            if (StartPlaying) return false;
            StartPlaying = true;
            return true;
        }

        /// <summary>Ends the start transition and runs every queued callback once (exceptions are logged by the caller).</summary>
        public void CompleteStart(Action<Exception> onError = null)
        {
            if (!StartPlaying) return;
            StartPlaying = false;
            Started = true;
            var callbacks = startCallbacks.ToArray();
            startCallbacks.Clear();
            foreach (var cb in callbacks)
            {
                try
                {
                    cb();
                }
                catch (Exception e)
                {
                    onError?.Invoke(e);
                }
            }
        }
    }
}
