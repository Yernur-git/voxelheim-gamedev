using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.Player.Testing
{
    /// <summary>
    /// PlayerTest scene helper (keyboard only): F1/F2/F3 race human/elf/orc, F4 next weapon,
    /// F5 take 25 damage from an enemy source, F6 respawn at the start point, F7 toggle the stub interaction
    /// focus (shows/hides the mobile Interact button).
    /// </summary>
    public sealed class PlayerTestDebugKeys : MonoBehaviour
    {
        [SerializeField] private StubProgression progression;
        [SerializeField] private StubInventory inventory;
        [SerializeField] private PlayerVitals player;
        [SerializeField] private Vector3 respawnPosition;
        [SerializeField] private StubInteractionFocus interactionFocus;

        private void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (progression != null)
            {
                if (k.f1Key.wasPressedThisFrame) progression.TryStartNewCharacter("race.human");
                if (k.f2Key.wasPressedThisFrame) progression.TryStartNewCharacter("race.elf");
                if (k.f3Key.wasPressedThisFrame) progression.TryStartNewCharacter("race.orc");
            }

            if (inventory != null && k.f4Key.wasPressedThisFrame) inventory.CycleWeapon();
            if (interactionFocus != null && k.f7Key.wasPressedThisFrame) interactionFocus.Toggle();
            if (player == null) return;
            if (k.f5Key.wasPressedThisFrame) player.ApplyDamage(new DamageRequest(25f, DamageType.Physical, CombatTeam.Enemy, gameObject));
            if (k.f6Key.wasPressedThisFrame) player.Respawn(respawnPosition, Quaternion.identity);
        }
    }
}
