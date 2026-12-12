using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Voxelheim.Core;
using Voxelheim.Persistence;

namespace Voxelheim.Game.EditModeTests
{
    /// <summary>
    /// Phase B integration fix (UI &amp; Services): New Game starts the chosen race right after the
    /// CharacterAndProgression reset and before the player's reset, so the player revives with the race's maximum
    /// HP/MP (a new orc used to start at 100/130 HP).
    /// </summary>
    public class NewGameRaceOrderTests
    {
        private sealed class Recorder : ISaveParticipant
        {
            private readonly List<string> _log;
            private readonly string _name;

            public Recorder(List<string> log, string name, SaveLoadPhase phase)
            {
                _log = log;
                _name = name;
                Phase = phase;
            }

            public SaveLoadPhase Phase { get; }
            public void ResetForNewGame() => _log.Add(_name);
            public void WriteTo(SaveData data) { }
            public void ReadFrom(SaveData data) { }
        }

        private static SaveCoordinator Create(List<string> log, params (string, SaveLoadPhase)[] participants)
        {
            var list = new List<ISaveParticipant>();
            foreach (var (name, phase) in participants) list.Add(new Recorder(log, name, phase));
            return new SaveCoordinator(new PhysicalFileSystem(), Path.GetTempPath(), list, "unused_new_game_order_test.json")
            {
                AfterReset = () => log.Add("after-reset"),
            };
        }

        [Test]
        public void The_callback_runs_after_the_character_phase_and_before_the_player()
        {
            var log = new List<string>();
            var coordinator = Create(log, ("player", SaveLoadPhase.PlayerState), ("progression", SaveLoadPhase.CharacterAndProgression),
                ("inventory", SaveLoadPhase.InventoryAndEquipment), ("encounters", SaveLoadPhase.CharacterAndProgression));
            coordinator.ResetForNewGame(() => log.Add("race"));
            CollectionAssert.AreEqual(new[] { "progression", "encounters", "race", "inventory", "player", "after-reset" }, log);
        }

        [Test]
        public void The_callback_runs_once_even_without_later_phases_and_the_old_overload_is_unchanged()
        {
            var log = new List<string>();
            Create(log, ("progression", SaveLoadPhase.CharacterAndProgression)).ResetForNewGame(() => log.Add("race"));
            CollectionAssert.AreEqual(new[] { "progression", "race", "after-reset" }, log);

            log.Clear();
            Create(log, ("progression", SaveLoadPhase.CharacterAndProgression), ("player", SaveLoadPhase.PlayerState)).ResetForNewGame();
            CollectionAssert.AreEqual(new[] { "progression", "player", "after-reset" }, log);
        }
    }
}
