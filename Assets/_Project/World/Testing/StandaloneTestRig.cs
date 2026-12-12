using UnityEngine;
using UnityEngine.SceneManagement;
using Voxelheim.Core;
using Voxelheim.Dungeons;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Lets a dungeon floor scene be played on its own: when it is the only loaded scene, the (inactive) test
    /// content — stub encounters, capsule player, camera, light — is enabled and the floor is started.
    /// When the floor is loaded additively from the overworld, this rig deletes itself before anything inside it wakes up.
    /// </summary>
    public sealed class StandaloneTestRig : MonoBehaviour
    {
        [SerializeField] private GameObject content;
        [SerializeField] private DungeonFloor floor;
        [SerializeField] private InterfaceRef<IEnemyEncounters> encounters;
        [SerializeField] private InterfaceRef<IPlayerCharacter> player;

        private bool _standalone;

        // Standalone only (no WorldState, no save): a local encounter sequence so every Begin gets new IDs.
        private int _nextRun = EncounterIds.FirstSequence;

        private void Awake()
        {
            _standalone = SceneManager.sceneCount == 1;
            if (!_standalone)
            {
                Destroy(gameObject);
                return;
            }

            if (content != null) content.SetActive(true);
        }

        private void Start()
        {
            if (!_standalone || floor == null) return;
            floor.Cleared += id => Debug.Log($"[StandaloneTestRig] {id} cleared (standalone: no world state).");
            floor.ExitRequested += () => Debug.Log("[StandaloneTestRig] exit stairs reached (returns to the overworld when loaded from Overworld_Village).");
            floor.NextFloorRequested += id => Debug.Log($"[StandaloneTestRig] next floor {id} requested (planned).");
            floor.Begin(encounters.Value, player.Value, false, () => _nextRun++);
            var pose = floor.EntryPose;
            player.Value?.Teleport(pose.position, pose.rotation);
        }
    }
}
