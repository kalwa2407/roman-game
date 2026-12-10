using UnityEngine;
using UnityEngine.InputSystem;

namespace ImperialRome
{
    /// Orbit camera behind the hero. Mouse / right stick to look, scroll to zoom,
    /// Esc frees the cursor, left click captures it again. Pulls in when a wall is behind.
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 pivotOffset = new Vector3(0f, 1.6f, 0f);
        public float distance = 4.5f;
        public float minDistance = 1.5f, maxDistance = 12f;
        public float mouseSensitivity = 0.12f;
        public float stickSensitivity = 140f;
        public float minPitch = -35f, maxPitch = 70f;
        public LayerMask collisionMask = ~0;

        float yaw, pitch = 12f;
        float currentDistance;

        void Start()
        {
            if (target != null) yaw = target.eulerAngles.y;
            currentDistance = distance;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void LateUpdate()
        {
            if (target == null) return;
            var m = Mouse.current;
            var k = Keyboard.current;
            var g = Gamepad.current;
            if (k != null && k.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (m != null && m.leftButton.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

            if (m != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 d = m.delta.ReadValue();
                yaw += d.x * mouseSensitivity;
                pitch -= d.y * mouseSensitivity;
                distance = Mathf.Clamp(distance - m.scroll.ReadValue().y * 0.005f, minDistance, maxDistance);
            }
            if (g != null)
            {
                Vector2 r = g.rightStick.ReadValue();
                yaw += r.x * stickSensitivity * Time.deltaTime;
                pitch -= r.y * stickSensitivity * Time.deltaTime;
            }
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = target.position + pivotOffset;
            float want = distance;
            if (Physics.SphereCast(pivot, 0.25f, rot * Vector3.back, out RaycastHit hit, distance, collisionMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
                want = Mathf.Max(minDistance * 0.5f, hit.distance - 0.1f);
            currentDistance = Mathf.Lerp(currentDistance, want, want < currentDistance ? 1f : Time.deltaTime * 4f);
            transform.SetPositionAndRotation(pivot + rot * Vector3.back * currentDistance, rot);
        }
    }
}
