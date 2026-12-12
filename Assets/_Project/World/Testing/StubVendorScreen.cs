using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Test stand-in for UI &amp; Services' trade screen (<see cref="IVendorScreen"/>): no UI, only state and a log.
    /// Refuses an invalid NPC ID or a second open while open (like the real screen when another menu is open).
    /// Debug: <b>Esc</b> closes it.
    /// </summary>
    public sealed class StubVendorScreen : MonoBehaviour, IVendorScreen
    {
        [SerializeField, Tooltip("Debug: every TryOpenVendor answers false (UI busy).")]
        private bool simulateBusy;

        private string _openVendorId;

        /// <summary>Every TryOpenVendor call as "npcId -> opened/refused".</summary>
        public readonly List<string> CallLog = new List<string>();

        public bool SimulateBusy { get => simulateBusy; set => simulateBusy = value; }
        public string OpenVendorId => _openVendorId;
        public bool IsVendorOpen => _openVendorId != null;
        public event Action<string> VendorClosed;

        public bool TryOpenVendor(string vendorNpcId)
        {
            var ok = !simulateBusy && !IsVendorOpen && StableId.IsValid(vendorNpcId, StableId.Npc);
            CallLog.Add($"{vendorNpcId} -> {(ok ? "opened" : "refused")}");
            if (!ok) return false;
            _openVendorId = vendorNpcId;
            Debug.Log($"[StubVendor] trade screen opened for {vendorNpcId} (Esc closes).");
            return true;
        }

        public void Close()
        {
            if (!IsVendorOpen) return;
            var id = _openVendorId;
            _openVendorId = null;
            Debug.Log($"[StubVendor] trade screen closed ({id}).");
            VendorClosed?.Invoke(id);
        }

        private void Update()
        {
            if (IsVendorOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        }
    }
}
