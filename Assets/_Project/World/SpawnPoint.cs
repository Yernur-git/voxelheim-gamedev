using UnityEngine;

namespace Voxelheim.World
{
    /// <summary>Named pose in the world (spawn.* or checkpoint.*). Its transform is the pose.</summary>
    public sealed class SpawnPoint : MonoBehaviour
    {
        [SerializeField, Tooltip("spawn.village_start, spawn.ruins_entrance, checkpoint.ruins_entrance ...")]
        private string id;

        public string Id => id;
        public Pose Pose => new Pose(transform.position, transform.rotation);

        private void OnDrawGizmos()
        {
            Gizmos.color = id != null && id.StartsWith("checkpoint.") ? Color.yellow : Color.green;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.1f, 0.4f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.1f, transform.position + Vector3.up * 0.1f + transform.forward);
        }
    }
}
