using UnityEngine;
using UnityEngine.InputSystem;

namespace ImperialRome
{
    /// Simple third-person controller: WASD / left stick to move (camera relative),
    /// Shift / left trigger to run, Space / south button to jump. Drives Animator float "Speed".
    [RequireComponent(typeof(CharacterController))]
    public class ThirdPersonHero : MonoBehaviour
    {
        public Transform cameraTransform;
        public float walkSpeed = 1.6f;
        public float runSpeed = 4.5f;
        public float turnSpeed = 720f;
        public float acceleration = 10f;
        public float jumpHeight = 1.1f;
        public float gravity = -20f;

        CharacterController cc;
        Animator anim;
        float speed;
        float vy;
        static readonly int SpeedHash = Animator.StringToHash("Speed");

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            anim = GetComponentInChildren<Animator>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        }

        Vector2 ReadMove()
        {
            Vector2 v = Vector2.zero;
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y += 1;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1;
            }
            var g = Gamepad.current;
            if (g != null && g.leftStick.ReadValue().sqrMagnitude > 0.02f) v = g.leftStick.ReadValue();
            return Vector2.ClampMagnitude(v, 1f);
        }

        bool RunHeld()
        {
            var k = Keyboard.current;
            var g = Gamepad.current;
            return (k != null && k.leftShiftKey.isPressed) || (g != null && g.leftTrigger.isPressed);
        }

        bool JumpPressed()
        {
            var k = Keyboard.current;
            var g = Gamepad.current;
            return (k != null && k.spaceKey.wasPressedThisFrame) || (g != null && g.buttonSouth.wasPressedThisFrame);
        }

        void Update()
        {
            Vector2 input = ReadMove();
            Vector3 fwd = Vector3.forward, right = Vector3.right;
            if (cameraTransform != null)
            {
                fwd = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                right = Vector3.Cross(Vector3.up, fwd);
            }
            Vector3 dir = fwd * input.y + right * input.x;
            float target = input.magnitude * (RunHeld() ? runSpeed : walkSpeed);
            speed = Mathf.MoveTowards(speed, target, acceleration * Time.deltaTime);

            if (dir.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(dir.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
            }

            if (cc.isGrounded)
            {
                vy = -2f;
                if (JumpPressed()) vy = Mathf.Sqrt(-2f * gravity * jumpHeight);
            }
            vy += gravity * Time.deltaTime;

            Vector3 move = transform.forward * speed + Vector3.up * vy;
            cc.Move(move * Time.deltaTime);
            if (anim != null) anim.SetFloat(SpeedHash, speed, 0.1f, Time.deltaTime);
        }
    }
}
