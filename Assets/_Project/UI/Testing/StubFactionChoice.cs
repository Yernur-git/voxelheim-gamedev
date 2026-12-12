using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>
    /// Test stand-in for World &amp; Quests' <see cref="IFactionChoice"/>: two factions, one choice per game.
    /// The display texts come from World's table (<c>faction.*</c>); this stub only builds the keys.
    /// </summary>
    public sealed class StubFactionChoice : MonoBehaviour, IFactionChoice
    {
        private static readonly FactionInfo[] FactionList =
        {
            FactionInfo.FromId("faction.iron_order"),
            FactionInfo.FromId("faction.wildborn"),
        };

        [SerializeField, Tooltip("Optional: mirrors the chosen faction into the stub world progress (HUD, saves).")]
        private StubWorldProgress world;

        [SerializeField] private bool awaitingChoice;
        [SerializeField] private string factionId;

        public string FactionId => string.IsNullOrEmpty(factionId) ? null : factionId;
        public bool IsAwaitingFactionChoice => awaitingChoice && FactionId == null;
        public IReadOnlyList<FactionInfo> Factions => FactionList;

        /// <summary>Every call of <see cref="TryChooseFaction"/>, accepted or not (for tests).</summary>
        public int ChooseCalls { get; private set; }

        public event Action<string> FactionChanged;
        public event Action FactionChoiceRequested;

        public bool TryChooseFaction(string id)
        {
            ChooseCalls++;
            if (!IsAwaitingFactionChoice || Array.FindIndex(FactionList, f => f.FactionId == id) < 0) return false;
            factionId = id;
            awaitingChoice = false;
            if (world != null) world.SetFaction(id);
            FactionChanged?.Invoke(id);
            return true;
        }

        /// <summary>What the elder does in the real game: offers the choice and asks the UI to show it.</summary>
        [ContextMenu("Offer faction choice")]
        public void OfferChoice()
        {
            if (FactionId != null) return;
            awaitingChoice = true;
            FactionChoiceRequested?.Invoke();
        }

        /// <summary>For tests: raises the request without making the choice available.</summary>
        public void RaiseRequestOnly() => FactionChoiceRequested?.Invoke();

        public void ResetForTests()
        {
            factionId = null;
            awaitingChoice = false;
            ChooseCalls = 0;
        }
    }
}
