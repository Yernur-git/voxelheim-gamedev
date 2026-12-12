using UnityEngine;
using UnityEngine.InputSystem;

namespace Voxelheim.World.Testing
{
    /// <summary>Simple third-person follow camera for World test scenes; Player/Look orbits horizontally.</summary>
    public sealed class StubFollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float distance = 8f;
        [SerializeField] private float height = 5f;
        [SerializeField] private float yaw;
        [SerializeField] private float lookSensitivity = 0.15f;
        [SerializeField] private float smooth = 10f;

        private InputAction _look;

        private void Awake()
        {
            _look = InputSystem.actions != null ? InputSystem.actions.FindAction("Player/Look") : null;
            if (_look != null && !_look.enabled) _look.Enable();
        }

        private void LateUpdate()
        {
            if (target == null) return;
            if (_look != null) yaw += _look.ReadValue<Vector2>().x * lookSensitivity;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var desired = target.position + rot * new Vector3(0f, height, -distance);
            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-smooth * Time.deltaTime));
            transform.LookAt(target.position + Vector3.up * 1.2f);
        }
    }
}
