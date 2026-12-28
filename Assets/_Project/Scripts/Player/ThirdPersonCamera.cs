using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Player
{
    public class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Target")]
        public Transform target;
        [SerializeField] private Vector3 pivotOffset = new Vector3(0f, 1.55f, 0f);

        [Header("Orbit Settings")]
        [SerializeField] private float distance = 3.8f;
        [SerializeField] private float mouseSensitivity = 0.18f;
        [SerializeField] private float minPitch = -25f;
        [SerializeField] private float maxPitch = 65f;
        [SerializeField] private float followSmoothSpeed = 18f;

        [Header("Collision")]
        [SerializeField] private float collisionRadius = 0.25f;
        [SerializeField] private float collisionBuffer = 0.1f;
        [SerializeField] private LayerMask collisionLayers = ~0;

        private float _yaw;
        private float _pitch = 14f;
        private bool _cursorLocked = true;
        private bool _inputEnabled = true;
        private float _continuousShakeIntensity;
        private float _impactShakeIntensity;
        private float _impactShakeTimer;
        private float _impactShakeDuration;
        private Transform _focusTarget;
        private float _focusDistance = 1.65f;
        private float _focusHeightOffset = 0.04f;

        public bool IsInputEnabled => _inputEnabled;

        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;
            SetCursorLock(enabled);
        }

        public void FocusOnTarget(Transform focusTarget, float focusDistance = 1.65f, float focusHeightOffset = 0.04f)
        {
            _focusTarget = focusTarget;
            _focusDistance = Mathf.Max(0.8f, focusDistance);
            _focusHeightOffset = focusHeightOffset;
        }

        public void ClearFocus()
        {
            _focusTarget = null;
        }

        public void SetContinuousShake(float intensity)
        {
            _continuousShakeIntensity = Mathf.Clamp01(intensity);
        }

        public void TriggerImpactShake(float intensity, float duration)
        {
            _impactShakeIntensity = Mathf.Max(_impactShakeIntensity, intensity);
            _impactShakeDuration = Mathf.Max(0.05f, duration);
            _impactShakeTimer = _impactShakeDuration;
        }

        private void Start()
        {
            if (target != null)
            {
                _yaw = target.eulerAngles.y;
            }
            SetCursorLock(true);
        }

        private void Update()
        {
            if (!_inputEnabled) return;

            HandleCursorToggle();
            if (!_cursorLocked) return;

            Vector2 lookDelta = ReadLookDelta();
            _yaw += lookDelta.x * mouseSensitivity;
            _pitch -= lookDelta.y * mouseSensitivity;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
        }

        private void LateUpdate()
        {
            if (_focusTarget != null)
            {
                Vector3 focusPoint = _focusTarget.position + Vector3.up * _focusHeightOffset;
                Vector3 viewDir = target != null
                    ? (target.position + Vector3.up * 1.4f) - focusPoint
                    : _focusTarget.forward;
                viewDir.y = 0f;
                viewDir = viewDir.sqrMagnitude > 0.01f ? viewDir.normalized : _focusTarget.forward;

                Vector3 desiredFocusPos = focusPoint + viewDir * _focusDistance + Vector3.up * 0.08f;
                Vector3 focusShakeOffset = ComputeShakeOffset();
                transform.position = Vector3.Lerp(transform.position, desiredFocusPos + focusShakeOffset, 1f - Mathf.Exp(-6.5f * Time.deltaTime));

                Quaternion targetRot = Quaternion.LookRotation((focusPoint - transform.position).normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-7.5f * Time.deltaTime));
                return;
            }

            if (target == null) return;

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = target.position + pivotOffset;
            Vector3 desiredDir = rotation * Vector3.back;
            float adjustedDistance = ResolveCameraCollision(pivot, desiredDir, distance);

            Vector3 desiredPos = pivot + desiredDir * adjustedDistance;
            Vector3 smoothedPos = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-followSmoothSpeed * Time.deltaTime));

            Vector3 shakeOffset = ComputeShakeOffset();
            transform.position = smoothedPos + shakeOffset;
            transform.LookAt(pivot + shakeOffset * 0.4f);
        }

        private Vector3 ComputeShakeOffset()
        {
            float totalIntensity = _continuousShakeIntensity * 0.14f;

            if (_impactShakeTimer > 0f)
            {
                _impactShakeTimer -= Time.unscaledDeltaTime;
                float ratio = Mathf.Clamp01(_impactShakeTimer / Mathf.Max(0.01f, _impactShakeDuration));
                totalIntensity += _impactShakeIntensity * ratio * 0.35f;
                if (_impactShakeTimer <= 0f)
                {
                    _impactShakeIntensity = 0f;
                }
            }

            if (totalIntensity <= 0.0001f) return Vector3.zero;

            float t = Time.unscaledTime * 38f;
            float x = (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f;
            float y = (Mathf.PerlinNoise(2.7f, t) - 0.5f) * 2f;
            return (transform.right * x + transform.up * y) * totalIntensity;
        }

        private float ResolveCameraCollision(Vector3 pivot, Vector3 direction, float maxDist)
        {
            RaycastHit[] hits = Physics.SphereCastAll(pivot, collisionRadius, direction, maxDist, collisionLayers, QueryTriggerInteraction.Ignore);
            float closest = maxDist;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                if (hitTransform == null) continue;
                if (target != null && (hitTransform == target || hitTransform.IsChildOf(target))) continue;

                float hitDist = Mathf.Max(0.4f, hits[i].distance - collisionBuffer);
                if (hitDist < closest)
                {
                    closest = hitDist;
                }
            }
            return closest;
        }

        private void HandleCursorToggle()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(false);
            }
            else if (!_cursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                SetCursorLock(true);
            }
#else
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                SetCursorLock(false);
            }
            else if (!_cursorLocked && Input.GetMouseButtonDown(0))
            {
                SetCursorLock(true);
            }
#endif
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private Vector2 ReadLookDelta()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            return mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
#else
            return new Vector2(Input.GetAxis("Mouse X") * 12f, Input.GetAxis("Mouse Y") * 12f);
#endif
        }
    }
}
