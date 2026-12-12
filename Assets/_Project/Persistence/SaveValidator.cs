using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Persistence
{
    public enum SaveFileStatus
    {
        Valid = 0,
        Missing,
        Corrupt,
        UnsupportedVersion,
    }

    /// <summary>Parses, upgrades (<see cref="SaveData.TryUpgradeToCurrentVersion"/>) and validates a save file.</summary>
    public static class SaveValidator
    {
        /// <summary>
        /// Parses JSON text into <paramref name="data"/>, upgraded to <see cref="SaveData.CurrentVersion"/>;
        /// any problem is described in <paramref name="reason"/>.
        /// </summary>
        public static SaveFileStatus TryParse(string json, out SaveData data, out string reason)
        {
            data = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                reason = "file is empty";
                return SaveFileStatus.Corrupt;
            }

            var trimmed = json.TrimStart();
            if (!trimmed.StartsWith("{", StringComparison.Ordinal) || json.IndexOf("\"version\"", StringComparison.Ordinal) < 0)
            {
                reason = "not a save JSON object (no version field)";
                return SaveFileStatus.Corrupt;
            }

            SaveData parsed;
            try
            {
                parsed = JsonUtility.FromJson<SaveData>(json);
            }
            catch (Exception e)
            {
                reason = "JSON parse error: " + e.Message;
                return SaveFileStatus.Corrupt;
            }

            if (parsed == null)
            {
                reason = "JSON parsed to null";
                return SaveFileStatus.Corrupt;
            }

            // Fill missing sections/lists and upgrade an older supported version (v1 -> v2) before any check or ReadFrom.
            // False = unknown version: the coordinator keeps the file and starts safely.
            if (!parsed.TryUpgradeToCurrentVersion())
            {
                reason = $"unsupported version {parsed.version} (supported 1..{SaveData.CurrentVersion})";
                return SaveFileStatus.UnsupportedVersion;
            }

            var status = Validate(parsed, out reason);
            if (status == SaveFileStatus.Valid) data = parsed;
            return status;
        }

        public static SaveFileStatus Validate(SaveData data, out string reason)
        {
            if (data == null)
            {
                reason = "no data";
                return SaveFileStatus.Corrupt;
            }

            if (!data.IsVersionSupported)
            {
                reason = $"unsupported version {data.version} (supported 1..{SaveData.CurrentVersion})";
                return SaveFileStatus.UnsupportedVersion;
            }

            if (string.IsNullOrEmpty(data.savedAtUtc))
            {
                reason = "missing savedAtUtc";
                return SaveFileStatus.Corrupt;
            }

            if (data.character == null || data.inventory == null || data.world == null || data.player == null)
            {
                reason = "a section is missing";
                return SaveFileStatus.Corrupt;
            }

            if (data.character.level < 1 || data.character.xp < 0)
            {
                reason = $"invalid level/xp {data.character.level}/{data.character.xp}";
                return SaveFileStatus.Corrupt;
            }

            if (data.inventory.gold < 0)
            {
                reason = "negative gold";
                return SaveFileStatus.Corrupt;
            }

            if (data.inventory.items != null)
            {
                foreach (var stack in data.inventory.items)
                {
                    if (stack == null || string.IsNullOrEmpty(stack.itemId) || stack.quantity <= 0)
                    {
                        reason = "invalid inventory stack";
                        return SaveFileStatus.Corrupt;
                    }
                }
            }

            if (!IsFiniteNonNegative(data.player.health) || !IsFiniteNonNegative(data.player.mana))
            {
                reason = "invalid player health/mana";
                return SaveFileStatus.Corrupt;
            }

            reason = null;
            return SaveFileStatus.Valid;
        }

        private static bool IsFiniteNonNegative(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        }
    }
}
