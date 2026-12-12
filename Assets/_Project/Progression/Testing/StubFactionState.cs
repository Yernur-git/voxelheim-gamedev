using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression.Testing
{
    /// <summary>
    /// Test-scene stand-in for World &amp; Quests' faction choice (<see cref="IFactionState"/>).
    /// Change the field in the inspector during Play mode, or call <see cref="SetFaction"/>.
    /// </summary>
    public sealed class StubFactionState : MonoBehaviour, IFactionState
    {
        [SerializeField, Tooltip("Empty = no faction chosen yet; faction.iron_order or faction.wildborn.")]
        private string factionId;

        private string _raised;

        public string FactionId => string.IsNullOrEmpty(factionId) ? null : factionId;
        public event Action<string> FactionChanged;

        public void SetFaction(string newFactionId)
        {
            factionId = newFactionId;
            RaiseIfChanged();
        }

        private void OnEnable() => _raised = FactionId;

        private void OnValidate()
        {
            if (Application.isPlaying) RaiseIfChanged();
        }

        private void RaiseIfChanged()
        {
            if (string.Equals(_raised, FactionId, StringComparison.Ordinal)) return;
            _raised = FactionId;
            FactionChanged?.Invoke(FactionId);
        }
    }
}
