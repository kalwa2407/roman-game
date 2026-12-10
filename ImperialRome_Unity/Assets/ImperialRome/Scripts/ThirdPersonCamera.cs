using UnityEngine;
using UnityEngine.InputSystem;

namespace ImperialRome
{
    /// Over-the-shoulder action camera (God-of-War style framing): close behind the hero, offset to the
    /// right shoulder so the hero sits left of centre. Mouse / right stick to look, scroll to zoom,
    /// right mouse / left shoulder swaps shoulder, Esc frees the cursor, left click captures it again.
    /// Pulls in smoothly when a wall is behind the hero.
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        [Header("Framing")]
        public float pivotHeight = 1.55f;
        public float shoulderOffset = 0.6f;
        public float distance = 2.6f;
        public float minDistance = 1.2f, maxDistance = 6f;
        public float fieldOfView = 50f;
        [Header("Look")]
        public float mouseSensitivity = 0.10f;
        public float stickSensitivity = 140f;
        public float minPitch = -40f, maxPitch = 60f;
        public float followSmoothing = 12f;
        [Header("Collision")]
        public LayerMask collisionMask = ~0;
        public float collisionRadius = 0.2f;

        float yaw, pitch = 8f;
        float currentDistance, side = 1f, currentSide = 1f;
        Vector3 smoothPivot;
        Camera cam;

        void Start()
        {
            cam = GetComponent<Camera>();
            if (cam != null) cam.fieldOfView = fieldOfView;
            if (target != null)
            {
                yaw = target.eulerAngles.y;
                smoothPivot = target.position + Vector3.up * pivotHeight;
            }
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
            if ((m != null && m.rightButton.wasPressedThisFrame) || (g != null && g.leftShoulder.wasPressedThisFrame)) side = -side;

            if (m != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 d = m.delta.ReadValue();
                yaw += d.x * mouseSensitivity;
                pitch -= d.y * mouseSensitivity;
                distance = Mathf.Clamp(distance - m.scroll.ReadValue().y * 0.003f, minDistance, maxDistance);
            }
            if (g != null)
            {
                Vector2 r = g.rightStick.ReadValue();
                yaw += r.x * stickSensitivity * Time.deltaTime;
                pitch -= r.y * stickSensitivity * Time.deltaTime;
            }
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            currentSide = Mathf.Lerp(currentSide, side, Time.deltaTime * 8f);

            Vector3 pivotTarget = target.position + Vector3.up * pivotHeight;
            smoothPivot = Vector3.Lerp(smoothPivot, pivotTarget, 1f - Mathf.Exp(-followSmoothing * Time.deltaTime));
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 shoulder = smoothPivot + rot * Vector3.right * (shoulderOffset * currentSide);

            // keep the shoulder point itself out of walls
            Vector3 toShoulder = shoulder - smoothPivot;
            if (Physics.SphereCast(smoothPivot, collisionRadius, toShoulder.normalized, out RaycastHit sh, toShoulder.magnitude, collisionMask, QueryTriggerInteraction.Ignore)
                && !sh.transform.IsChildOf(target))
                shoulder = smoothPivot + toShoulder.normalized * Mathf.Max(0f, sh.distance - 0.05f);

            float want = distance;
            if (Physics.SphereCast(shoulder, collisionRadius, rot * Vector3.back, out RaycastHit hit, distance, collisionMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
                want = Mathf.Max(0.4f, hit.distance - 0.05f);
            currentDistance = want < currentDistance ? want : Mathf.Lerp(currentDistance, want, Time.deltaTime * 4f);
            transform.SetPositionAndRotation(shoulder + rot * Vector3.back * currentDistance, rot);
        }
    }
}
