using System;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>
    /// Something the player can use with the <c>Player/Interact</c> action: an NPC, a resource node, a dungeon
    /// entrance. Implemented by World &amp; Quests. Other systems only read it for display (prompt text, marker);
    /// the interaction itself is triggered by World when the Interact action fires.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Localization key of the prompt verb, e.g. "ui.world.prompt.talk".</summary>
        string PromptKey { get; }

        /// <summary>World position for a prompt marker above the object.</summary>
        Vector3 PromptPosition { get; }

        /// <summary>False while it cannot be used (depleted resource, locked entrance).</summary>
        bool CanInteract { get; }

        /// <summary>Performs the interaction. Does nothing when <see cref="CanInteract"/> is false.</summary>
        void Interact();
    }

    /// <summary>
    /// The interactable the player would use right now (the nearest usable one in range), or null.
    /// Implemented by World &amp; Quests. UI shows the prompt; Player &amp; Combat shows the mobile Interact
    /// button only while <see cref="Current"/> is not null.
    /// </summary>
    public interface IInteractionFocus
    {
        IInteractable Current { get; }

        /// <summary>Raised when <see cref="Current"/> changes (to another object or to null).</summary>
        event Action<IInteractable> CurrentChanged;
    }
}
