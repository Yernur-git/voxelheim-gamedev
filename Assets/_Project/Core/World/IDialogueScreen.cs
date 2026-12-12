using System;
using System.Collections.Generic;

namespace Voxelheim.Core
{
    /// <summary>One line of an NPC conversation: who speaks and what (both localization keys).</summary>
    public readonly struct DialogueLine
    {
        /// <summary>Localization key of the speaker's name, e.g. <c>npc.elder.name</c>; empty = the player/narrator.</summary>
        public readonly string SpeakerKey;

        /// <summary>Localization key of the text, e.g. <c>npc.elder.dlg.intro_1</c>.</summary>
        public readonly string TextKey;

        public DialogueLine(string speakerKey, string textKey)
        {
            SpeakerKey = speakerKey;
            TextKey = textKey;
        }
    }

    /// <summary>A whole conversation the dialogue panel shows line by line.</summary>
    public sealed class DialogueInfo
    {
        public DialogueInfo(string npcId, IReadOnlyList<DialogueLine> lines)
        {
            NpcId = npcId;
            Lines = lines ?? Array.Empty<DialogueLine>();
        }

        /// <summary>The NPC that was talked to (npc.*), reported back in <see cref="IDialogueScreen.DialogueClosed"/>.</summary>
        public string NpcId { get; }

        public IReadOnlyList<DialogueLine> Lines { get; }
    }

    /// <summary>
    /// The NPC dialogue panel. Implemented by UI &amp; Services, used by World &amp; Quests (NPCs). World decides what is
    /// said (quest state) and does every gameplay effect itself; the panel only shows the lines (Next / Close) and
    /// reports when the player has read them. World opens follow-ups (faction choice, trade) after
    /// <see cref="DialogueClosed"/>, so two overlays never stack.
    /// </summary>
    public interface IDialogueScreen
    {
        bool IsDialogueOpen { get; }

        /// <summary>
        /// Shows the conversation from its first line. False (nothing shown) when another overlay is open, the game is
        /// not in the HUD state or the dialogue has no lines.
        /// </summary>
        bool TryOpenDialogue(DialogueInfo dialogue);

        /// <summary>Raised once with <see cref="DialogueInfo.NpcId"/> when the panel is closed (last line read or skipped).</summary>
        event Action<string> DialogueClosed;
    }
}
