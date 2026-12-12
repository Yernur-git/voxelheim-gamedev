using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Persistence
{
    public enum SaveLoadOutcome
    {
        /// <summary>The save file was loaded.</summary>
        Loaded = 0,

        /// <summary>The main file was missing or invalid, the ".bak" copy was loaded instead.</summary>
        LoadedFromBackup,

        /// <summary>No save file: a new game was started.</summary>
        NewGameNoSave,

        /// <summary>The file was corrupt: it was kept as ".corrupt-&lt;timestamp&gt;" and a new game was started.</summary>
        NewGameCorruptSave,

        /// <summary>The file has an unknown version: it was kept and a new game was started.</summary>
        NewGameUnsupportedVersion,

        /// <summary>A participant threw while reading: every participant was reset to a new game.</summary>
        NewGameParticipantError,
    }

    public readonly struct SaveLoadResult
    {
        public readonly SaveLoadOutcome Outcome;

        /// <summary>Where the broken file was moved, or null.</summary>
        public readonly string QuarantinedPath;

        public readonly string Reason;

        public SaveLoadResult(SaveLoadOutcome outcome, string quarantinedPath, string reason)
        {
            Outcome = outcome;
            QuarantinedPath = quarantinedPath;
            Reason = reason;
        }

        public bool IsNewGame => Outcome != SaveLoadOutcome.Loaded && Outcome != SaveLoadOutcome.LoadedFromBackup;
    }

    /// <summary>
    /// Plain C# save coordinator. Collects participants, writes one versioned <see cref="SaveData"/>
    /// JSON (temp file then replace) and loads it in <see cref="SaveLoadPhase"/> order.
    /// </summary>
    public sealed class SaveCoordinator
    {
        public const string DefaultFileName = "voxelheim_save.json";
        public const string CorruptInfix = ".corrupt-";

        private readonly IFileSystem _fs;
        private readonly Func<DateTime> _utcNow;
        private readonly List<ISaveParticipant> _participants;

        public SaveCoordinator(IFileSystem fileSystem, string directory, IEnumerable<ISaveParticipant> participants,
            string fileName = DefaultFileName, Func<DateTime> utcNow = null)
        {
            _fs = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("Empty save directory.", nameof(directory));
            SavePath = Path.Combine(directory, string.IsNullOrEmpty(fileName) ? DefaultFileName : fileName);
            _utcNow = utcNow ?? (() => DateTime.UtcNow);

            // Stable sort: participants of the same phase keep their registration order.
            _participants = (participants ?? Enumerable.Empty<ISaveParticipant>())
                .Where(p => p != null)
                .Distinct()
                .OrderBy(p => (int)p.Phase)
                .ToList();
        }

        public string SavePath { get; }
        public string BackupPath => SavePath + SafeFileWriter.BackupSuffix;

        /// <summary>Participants in load order.</summary>
        public IReadOnlyList<ISaveParticipant> Participants => _participants;

        /// <summary>True when Continue can load something (main file or its backup is valid).</summary>
        public bool HasValidSave()
        {
            return ReadFile(SavePath, out _, out _) == SaveFileStatus.Valid ||
                   ReadFile(BackupPath, out _, out _) == SaveFileStatus.Valid;
        }

        /// <summary>True when a save or its backup exists on disk, valid or not (what "Delete save" would remove).</summary>
        public bool HasAnySaveFile()
        {
            try
            {
                return File.Exists(SavePath) || File.Exists(BackupPath);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Called with the collected data after every participant wrote and before the file is written: a rule that
        /// needs more than one section (e.g. <see cref="SavedPlayerPlacement.BeforeWrite"/>). An exception fails the save.
        /// </summary>
        public Action<SaveData> BeforeWrite { get; set; }

        /// <summary>Called after every participant read a valid save (e.g. <see cref="SavedPlayerPlacement.AfterRead"/>).</summary>
        public Action<SaveData> AfterRead { get; set; }

        /// <summary>Called after every participant was reset for a new game (also the new-game fallbacks of Load).</summary>
        public Action AfterReset { get; set; }

        /// <summary>Resets every participant for a new game (phase order). Does not touch the file.</summary>
        public void ResetForNewGame() => ResetForNewGame(null);

        /// <summary>
        /// Same as <see cref="ResetForNewGame()"/>, and calls <paramref name="afterCharacterPhase"/> once, right after the
        /// <see cref="SaveLoadPhase.CharacterAndProgression"/> participants were reset and before the later phases: the
        /// race chosen there is in place before inventory, world and player state are reset (the player starts with the
        /// race's full HP/MP).
        /// </summary>
        public void ResetForNewGame(Action afterCharacterPhase)
        {
            var called = afterCharacterPhase == null;
            foreach (var participant in _participants)
            {
                if (!called && participant.Phase > SaveLoadPhase.CharacterAndProgression)
                {
                    called = true;
                    afterCharacterPhase();
                }

                participant.ResetForNewGame();
            }

            if (!called) afterCharacterPhase();
            RunHook(AfterReset, "after reset");
        }

        private static void RunHook(Action hook, string what)
        {
            if (hook == null) return;
            try
            {
                hook();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SaveCoordinator: the {what} step failed: {e.GetType().Name}: {e.Message}");
            }
        }

        /// <summary>Collects all sections and writes the file safely. Returns false (and logs) on failure.</summary>
        public bool Save()
        {
            var data = new SaveData
            {
                version = SaveData.CurrentVersion,
                savedAtUtc = _utcNow().ToString("o", CultureInfo.InvariantCulture),
            };

            try
            {
                foreach (var participant in _participants) participant.WriteTo(data);
                BeforeWrite?.Invoke(data);
                SafeFileWriter.Write(_fs, SavePath, JsonUtility.ToJson(data, true));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SaveCoordinator: save failed ({SavePath}): {e.GetType().Name}: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Deletes the save file and its backup (Settings → Save → Delete save, only after the player confirmed it in a
        /// dialog). Quarantined ".corrupt-" copies are kept. Returns false (and logs) when a file could not be deleted;
        /// never throws. Afterwards <see cref="HasValidSave"/> is false.
        /// </summary>
        public bool DeleteSave()
        {
            var ok = true;
            foreach (var path in new[] { SavePath, BackupPath, SavePath + SafeFileWriter.TempSuffix })
            {
                try
                {
                    if (_fs.FileExists(path)) _fs.DeleteFile(path);
                }
                catch (Exception e)
                {
                    ok = false;
                    Debug.LogWarning($"SaveCoordinator: could not delete '{path}': {e.GetType().Name}: {e.Message}");
                }
            }

            return ok;
        }

        /// <summary>
        /// Loads the save. Missing → new game. Corrupt or unsupported → the file is kept as
        /// ".corrupt-&lt;timestamp&gt;", the ".bak" copy is tried, otherwise a new game starts.
        /// </summary>
        public SaveLoadResult Load()
        {
            var status = ReadFile(SavePath, out var data, out var reason);
            if (status == SaveFileStatus.Valid) return Apply(data, SaveLoadOutcome.Loaded, null, null);

            string quarantined = null;
            if (status != SaveFileStatus.Missing)
            {
                quarantined = Quarantine(SavePath);
                Debug.LogWarning($"SaveCoordinator: save file is {status} ({reason}). " +
                                 $"Kept as '{quarantined ?? SavePath}'. Falling back safely.");
            }

            if (ReadFile(BackupPath, out var backup, out _) == SaveFileStatus.Valid)
            {
                Debug.LogWarning($"SaveCoordinator: loading backup '{BackupPath}'.");
                return Apply(backup, SaveLoadOutcome.LoadedFromBackup, quarantined, reason);
            }

            ResetForNewGame();
            var outcome = status == SaveFileStatus.Missing ? SaveLoadOutcome.NewGameNoSave
                : status == SaveFileStatus.UnsupportedVersion ? SaveLoadOutcome.NewGameUnsupportedVersion
                : SaveLoadOutcome.NewGameCorruptSave;
            return new SaveLoadResult(outcome, quarantined, reason);
        }

        private SaveLoadResult Apply(SaveData data, SaveLoadOutcome outcome, string quarantined, string reason)
        {
            try
            {
                foreach (var participant in _participants) participant.ReadFrom(data);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SaveCoordinator: a participant failed to read the save ({e.GetType().Name}: {e.Message}). Starting a new game.");
                ResetForNewGame();
                return new SaveLoadResult(SaveLoadOutcome.NewGameParticipantError, quarantined, e.Message);
            }

            var afterRead = AfterRead;
            if (afterRead != null) RunHook(() => afterRead(data), "after read");
            return new SaveLoadResult(outcome, quarantined, reason);
        }

        private SaveFileStatus ReadFile(string path, out SaveData data, out string reason)
        {
            data = null;
            if (!_fs.FileExists(path))
            {
                reason = "file not found";
                return SaveFileStatus.Missing;
            }

            string json;
            try
            {
                json = _fs.ReadAllText(path);
            }
            catch (Exception e)
            {
                reason = "read error: " + e.Message;
                return SaveFileStatus.Corrupt;
            }

            return SaveValidator.TryParse(json, out data, out reason);
        }

        /// <summary>Moves a broken file aside so it is never overwritten. Returns the new path or null.</summary>
        private string Quarantine(string path)
        {
            var stamp = _utcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var target = path + CorruptInfix + stamp;
            for (var n = 2; _fs.FileExists(target) && n < 100; n++) target = path + CorruptInfix + stamp + "-" + n;

            try
            {
                _fs.MoveFile(path, target);
                return target;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SaveCoordinator: could not move broken save aside: {e.Message}");
                return null;
            }
        }
    }
}
