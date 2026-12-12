using System;
using System.Collections.Generic;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>
    /// NPC conversations (Docs/STORY_AND_CONTENT.md). Every NPC line key returned by <see cref="WorldState.TalkTo"/> is
    /// also a conversation: either one line (the key itself) or several lines <c>&lt;lineKey&gt;.1 … .N</c> listed here
    /// with who says each line (N = the NPC, P = the player). Texts are in World's table (world.json). Plain C#.
    /// </summary>
    public static class WorldDialogues
    {
        /// <summary>Speaker key of the player's own lines.</summary>
        public const string PlayerSpeakerKey = "ui.world.dialogue.you";

        private static readonly Dictionary<string, string> Patterns = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "npc.elder.line.quest_start", "NNPN" },
            { "npc.elder.line.choose_faction", "NNNN" },
            { "npc.elder.line.victory", "NPN" },
            { "npc.captain.line.quest_start", "NNPN" },
            { "npc.captain.line.reward", "NN" },
            { "npc.ranger.line.quest_start", "NNPN" },
            { "npc.ranger.line.reward", "NN" },
            { "npc.scout.line.quest_start", "NNNPN" },
            { "npc.scout.line.victory", "NP" },
        };

        /// <summary>All conversation line keys (for the localization test).</summary>
        public static IEnumerable<string> AllTextKeys()
        {
            foreach (var pair in Patterns)
            {
                for (var i = 1; i <= pair.Value.Length; i++) yield return pair.Key + "." + i;
            }
        }

        public static int LineCount(string lineKey) =>
            lineKey != null && Patterns.TryGetValue(lineKey, out var pattern) ? pattern.Length : 1;

        /// <summary>The conversation for an NPC line (never empty: an unknown key is one NPC line with that key).</summary>
        public static DialogueInfo Build(string npcId, string lineKey)
        {
            var npcName = LocalizationKeys.NameOf(npcId);
            if (lineKey == null || !Patterns.TryGetValue(lineKey, out var pattern))
                return new DialogueInfo(npcId, new[] { new DialogueLine(npcName, lineKey ?? string.Empty) });

            var lines = new DialogueLine[pattern.Length];
            for (var i = 0; i < pattern.Length; i++)
                lines[i] = new DialogueLine(pattern[i] == 'P' ? PlayerSpeakerKey : npcName, lineKey + "." + (i + 1));
            return new DialogueInfo(npcId, lines);
        }
    }
}
