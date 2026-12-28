using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float walkSpeed = 3.2f;
        [SerializeField] private float sprintSpeed = 5.4f;
        [SerializeField] private float rotationSmoothTime = 0.12f;

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.5f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float coyoteTime = 0.12f;
        [SerializeField] private float jumpBufferTime = 0.12f;

        [Header("References")]
        [SerializeField] private Transform cameraTransform;

        private CharacterController _controller;
        private float _rotationVelocity;
        private float _verticalVelocity;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private int _inputReenabledFrame = -1;
        private bool _inputEnabled = true;
        private float _desyncDriftIntensity;
        private Vector3 _knockbackVelocity;

        public bool IsInputEnabled => _inputEnabled;

        public void SetInputEnabled(bool enabled)
        {
            if (enabled && !_inputEnabled)
            {
                _inputReenabledFrame = Time.frameCount;
            }
            _inputEnabled = enabled;
            _jumpBufferTimer = 0f;
        }

        public void SetDesyncDrift(float intensity)
        {
            _desyncDriftIntensity = Mathf.Clamp01(intensity);
        }

        public void ApplyKnockback(Vector3 impulse)
        {
            _knockbackVelocity += new Vector3(impulse.x, 0f, impulse.z);
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void Update()
        {
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            Vector2 moveInput = _inputEnabled ? ReadMoveInput() : Vector2.zero;
            bool isSprinting = _inputEnabled && ReadSprintInput();

            Vector3 horizontalMove = Vector3.zero;
            if (moveInput.sqrMagnitude >= 0.001f)
            {
                Vector3 inputDir = new Vector3(moveInput.x, 0f, moveInput.y).normalized;
                float cameraYaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;
                float targetAngle = Mathf.Atan2(inputDir.x, inputDir.z) * Mathf.Rad2Deg + cameraYaw;

                float smoothedAngle = Mathf.SmoothDampAngle(
                    transform.eulerAngles.y,
                    targetAngle,
                    ref _rotationVelocity,
                    rotationSmoothTime
                );
                transform.rotation = Quaternion.Euler(0f, smoothedAngle, 0f);

                Vector3 moveDir = Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;
                float speed = isSprinting ? sprintSpeed : walkSpeed;
                horizontalMove = moveDir.normalized * speed;

                if (_desyncDriftIntensity > 0.001f)
                {
                    float sway = (Mathf.PerlinNoise(Time.time * 2.8f, 13.7f) - 0.5f) * 2f;
                    horizontalMove += transform.right * (sway * _desyncDriftIntensity * 2.2f);
                }
            }

            if (_knockbackVelocity.sqrMagnitude > 0.001f)
            {
                horizontalMove += _knockbackVelocity;
                _knockbackVelocity = Vector3.Lerp(_knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-8f * Time.deltaTime));
            }

            if (_controller.isGrounded)
            {
                _coyoteTimer = coyoteTime;
                if (_verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }
            }
            else
            {
                _coyoteTimer -= Time.deltaTime;
            }

            bool canReadJump = _inputEnabled && Time.frameCount > _inputReenabledFrame;
            if (canReadJump && ReadJumpInput())
            {
                _jumpBufferTimer = jumpBufferTime;
            }
            else
            {
                _jumpBufferTimer -= Time.deltaTime;
            }

            if (_inputEnabled && _jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
            }

            _verticalVelocity += gravity * Time.deltaTime;

            Vector3 velocity = horizontalMove + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
        }

        private Vector2 ReadMoveInput()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return Vector2.zero;

            float x = 0f;
            float y = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            return new Vector2(x, y);
#else
            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
        }

        private bool ReadSprintInput()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            return kb != null && kb.leftShiftKey.isPressed;
#else
            return Input.GetKey(KeyCode.LeftShift);
#endif
        }

        private bool ReadJumpInput()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            return kb != null && kb.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }
    }
}
