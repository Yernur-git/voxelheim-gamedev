using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>Static voxel NPC "animation": a slow breathing bob of the body and turning towards a nearby player.</summary>
    public sealed class NpcIdle : MonoBehaviour
    {
        [SerializeField] private Transform body;
        [SerializeField] private InterfaceRef<IPlayerCharacter> player;
        [SerializeField] private float bobHeight = 0.04f;
        [SerializeField] private float bobSpeed = 2.2f;
        [SerializeField] private float lookRadius = 6f;
        [SerializeField] private float turnDegreesPerSecond = 160f;

        private Vector3 _bodyBase;
        private Quaternion _restRotation;
        private float _phase;
        private IPlayerCharacter _player;

        private void Awake()
        {
            if (body == null && transform.childCount > 0) body = transform.GetChild(0);
            if (body != null) _bodyBase = body.localPosition;
            _restRotation = transform.rotation;
            _phase = transform.position.x * 1.7f + transform.position.z;
            _player = player.Value;
        }

        private void Update()
        {
            if (body != null)
            {
                var s = Mathf.Sin(Time.time * bobSpeed + _phase) * 0.5f + 0.5f;
                body.localPosition = _bodyBase + new Vector3(0f, s * bobHeight, 0f);
            }

            var target = _restRotation;
            var root = _player?.Root;
            if (root != null)
            {
                var d = root.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude < lookRadius * lookRadius && d.sqrMagnitude > 0.01f) target = Quaternion.LookRotation(d);
            }

            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnDegreesPerSecond * Time.deltaTime);
        }
    }
}
