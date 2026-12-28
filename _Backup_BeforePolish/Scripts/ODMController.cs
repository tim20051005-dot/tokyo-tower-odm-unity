using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ODM101Draft
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public class ODMController : MonoBehaviour
    {
        public static ODMController Instance { get; private set; }

        [Header("External Environment (API Hook)")]
        [Tooltip("External wind acceleration/force applied to the player (reserved for CWA weather wind API).")]
        public Vector3 ExternalWindForce = Vector3.zero;

        [Header("References")]
        public Transform cameraShakePivot;
        public Camera playerCamera;
        public Transform leftCableOrigin;
        public Transform rightCableOrigin;
        public LineRenderer leftCableLine;
        public LineRenderer rightCableLine;
        public Transform dualBladesRig;
        public ProceduralAudio proceduralAudio;

        [Header("Look & Sensitivity")]
        [Tooltip("Scale applied to New Input System Mouse.current.delta to prevent oversensitivity.")]
        public float newInputDeltaScale = 0.08f;
        [Tooltip("Base mouse sensitivity (~36% of initial Phase 1 feel for stable high-speed aiming).")]
        public float mouseSensitivity = 0.72f;
        public float legacyMouseSensitivity = 0.80f;
        public float minSensitivityMultiplier = 0.25f;
        public float maxSensitivityMultiplier = 3.0f;
        public float sensitivityStep = 0.1f;
        public float minPitch = -85f;
        public float maxPitch = 85f;

        [Header("Ground & Air Movement")]
        public float groundMoveSpeed = 12f;
        public float groundAcceleration = 55f;
        public float airControlAcceleration = 18f;
        public float jumpImpulse = 9.5f;
        public float groundCheckDistance = 1.15f;

        [Header("Grapple (Arcade ODM)")]
        public string grappleableTag = "Grappleable";
        public float maxGrappleRange = 180f;
        public float aimAssistRadius = 4f;
        public float singleGrapplePullAccel = 44f;
        public float dualGrapplePullAccel = 62f;
        public float grappleUpwardLift = 13.5f;
        public float grappleVelocityAlignment = 1.8f;
        public float maxGrappleSpeed = 58f;
        public float maxBoostSpeed = 82f;
        public float cableDetachMultiplier = 1.35f;
        public float dualAnchorSpread = 0.85f;

        [Header("Gas Jet Boost")]
        public float maxGas = 100f;
        public float gasConsumeRate = 24f;
        public float gasRegenDelay = 0.5f;
        public float gasRegenRate = 48f;
        public float boostAcceleration = 40f;
        public float boostUpwardAssist = 6.5f;
        public float normalFov = 65f;
        public float boostFov = 85f;
        public float fovLerpSpeed = 8f;

        [Header("Physical Camera Shake & Impact")]
        public float footstepShakeMaxRange = 120f;
        public float boostShakePosAmount = 0.022f;
        public float boostShakeRollAmount = 0.42f;
        public float boostShakeFrequency = 42f;
        public float fovPunchRecoverySpeed = 11f;

        [Header("First-Person Blade Sway")]
        public float bladeIdleAmplitude = 0.008f;
        public float bladeIdleFrequency = 2.2f;
        public float bladeSpeedSwayAmount = 0.025f;
        public float bladeSwaySmooth = 10f;

        // Public read-only telemetry for HUD
        public float CurrentGas { get; private set; }
        public float MaxGas => maxGas;
        public float GasNormalized => maxGas > 0f ? Mathf.Clamp01(CurrentGas / maxGas) : 0f;
        public float CurrentSpeedKmh => _rb != null ? _rb.linearVelocity.magnitude * 3.6f : 0f;
        public bool HasGrappleTarget { get; private set; }
        public bool IsLeftGrappling => _leftCable.active;
        public bool IsRightGrappling => _rightCable.active;
        public bool IsBoosting { get; private set; }
        public bool IsCursorLocked => _cursorLocked;
        public bool JustRelockedThisFrame { get; private set; }
        public bool IsGameplayFrozen { get; private set; }
        public bool CursorLockAllowed { get; private set; } = true;
        public float SensitivityMultiplier { get; private set; } = 1.0f;

        public event Action<float> OnSensitivityChanged;

        private struct CableState
        {
            public bool active;
            public Transform targetTransform;
            public Vector3 localAnchor;
            public Vector3 worldAnchorFallback;

            public Vector3 GetWorldAnchor()
            {
                if (targetTransform != null)
                {
                    return targetTransform.TransformPoint(localAnchor);
                }
                return worldAnchorFallback;
            }
        }

        private struct ShakeImpulse
        {
            public float posAmplitude;
            public float rotAmplitude;
            public float rollAmplitude;
            public float frequency;
            public float duration;
            public float remaining;
            public float seed;
            public Vector3 directionalKick;
        }

        private Rigidbody _rb;
        private CapsuleCollider _capsule;

        private float _yaw;
        private float _pitch;
        private bool _cursorLocked;
        private bool _isGrounded;

        private Vector2 _moveInput;
        private bool _wantLeftCable;
        private bool _wantRightCable;
        private bool _wantBoost;
        private bool _jumpPressedThisFrame;

        private CableState _leftCable;
        private CableState _rightCable;
        private float _gasRegenTimer;

        private RaycastHit _currentAimHit;
        private bool _hasCurrentAimHit;

        private Vector3 _bladesBaseLocalPos;
        private Quaternion _bladesBaseLocalRot;
        private bool _bladesBaseCaptured;
        private Vector2 _lastLookDelta;
        private float _swayPhase;

        private Vector3 _shakePivotBaseLocalPos;
        private bool _shakePivotBaseCaptured;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private float _spawnPitch;
        private readonly ShakeImpulse[] _shakes = new ShakeImpulse[8];
        private int _nextShakeSlot;
        private float _fovPunchOffset;
        private float _currentBaseFov;

        private readonly RaycastHit[] _sphereHits = new RaycastHit[32];

        private void Awake()
        {
            Instance = this;

            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();

            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }
            if (proceduralAudio == null)
            {
                proceduralAudio = GetComponent<ProceduralAudio>();
            }
            if (cameraShakePivot == null && playerCamera != null)
            {
                if (playerCamera.transform.parent != null && playerCamera.transform.parent != transform)
                {
                    cameraShakePivot = playerCamera.transform.parent;
                }
                else
                {
                    cameraShakePivot = playerCamera.transform;
                }
            }

            if (cameraShakePivot != null)
            {
                _shakePivotBaseLocalPos = cameraShakePivot.localPosition;
                _shakePivotBaseCaptured = true;
            }

            CurrentGas = maxGas;
            _currentBaseFov = normalFov;
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            _yaw = transform.eulerAngles.y;

            if (playerCamera != null)
            {
                float camPitch = playerCamera.transform.localEulerAngles.x;
                if (camPitch > 180f) camPitch -= 360f;
                _pitch = Mathf.Clamp(camPitch, minPitch, maxPitch);
                _spawnPitch = _pitch;
                playerCamera.fieldOfView = normalFov;
            }

            if (dualBladesRig != null)
            {
                _bladesBaseLocalPos = dualBladesRig.localPosition;
                _bladesBaseLocalRot = dualBladesRig.localRotation;
                _bladesBaseCaptured = true;
            }

            SetCableVisual(leftCableLine, false, Vector3.zero, Vector3.zero);
            SetCableVisual(rightCableLine, false, Vector3.zero, Vector3.zero);
        }

        private void Start()
        {
            if (DraftGameManager.Instance != null && DraftGameManager.Instance.CurrentState == DraftGameManager.MatchState.ReadyToStart)
            {
                SetCursorLockAllowed(false);
            }
            else
            {
                LockCursor(true);
            }
        }

        private void OnDisable()
        {
            LockCursor(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            JustRelockedThisFrame = false;
            HandleCursorToggle();
            HandleSensitivityKeys();
            ReadInputs();
            UpdateLook();
            UpdateAimDetection();
            UpdateGrappleState();
            UpdateGasAndFov();
            UpdateBladeSway();
        }

        private void FixedUpdate()
        {
            if (IsGameplayFrozen) return;

            CheckGrounded();

            // External wind force from TokyoWeatherService (full strength mid-air, gentle on rooftop so player doesn't slide off before jumping)
            if (ExternalWindForce.sqrMagnitude > 0.0001f)
            {
                float windGroundScale = _isGrounded ? 0.12f : 1.0f;
                _rb.AddForce(ExternalWindForce * windGroundScale, ForceMode.Acceleration);
            }

            ApplyMovementAndJump();
            ApplyGrapplePhysics();
            ApplyBoostPhysics();
            ClampVelocity();
        }

        private void LateUpdate()
        {
            // Apply physical camera shake in LateUpdate on dedicated CameraShakePivot
            // so mouse look rotation NEVER overwrites shake!
            UpdatePhysicalCameraShake();
            UpdateCableLines();
        }

        // =========================================================================
        // PUBLIC SHAKE & IMPACT API (4 DISTINCT FEEDBACK CONTEXTS)
        // =========================================================================

        public void TriggerFootstepShake(Vector3 footWorldPos, float titanScaleFactor = 1f)
        {
            float dist = Vector3.Distance(transform.position, footWorldPos);
            if (dist > footstepShakeMaxRange) return;

            float norm = 1f - Mathf.Clamp01(dist / footstepShakeMaxRange);
            float falloff = Mathf.Pow(norm, 1.55f);
            float weight = falloff * Mathf.Clamp(titanScaleFactor, 0.7f, 2.8f);
            if (weight < 0.03f) return;

            AddShakeImpulse(
                posAmp: 0.16f * weight,
                rotAmp: 1.45f * weight,
                rollAmp: 1.95f * weight,
                freq: 11.5f,
                duration: Mathf.Lerp(0.28f, 0.52f, Mathf.Clamp01(weight)),
                directionalKick: Vector3.down * (0.12f * weight)
            );
        }

        public void TriggerGrappleLatchShake(bool isLeft)
        {
            Vector3 tugDir = new Vector3(isLeft ? -0.05f : 0.05f, 0.03f, 0.09f);
            AddShakeImpulse(
                posAmp: 0.085f,
                rotAmp: 1.15f,
                rollAmp: 1.45f,
                freq: 28f,
                duration: 0.15f,
                directionalKick: tugDir
            );
        }

        public void TriggerKillImpactShake(Vector3 worldDashDirection, float fovPunchDegrees = -11f)
        {
            Vector3 localKick = transform.InverseTransformDirection(worldDashDirection.normalized) * 0.24f;
            AddShakeImpulse(
                posAmp: 0.34f,
                rotAmp: 3.6f,
                rollAmp: 5.2f,
                freq: 24f,
                duration: 0.36f,
                directionalKick: localKick
            );

            _fovPunchOffset = fovPunchDegrees;
        }

        public void TriggerDamageShake(Vector3 awayDir, float intensityScale = 1f)
        {
            Vector3 localKick = transform.InverseTransformDirection(awayDir.normalized) * (0.28f * intensityScale);
            AddShakeImpulse(
                posAmp: 0.36f * intensityScale,
                rotAmp: 4.2f * intensityScale,
                rollAmp: 6.4f * intensityScale,
                freq: 26f,
                duration: 0.42f,
                directionalKick: localKick
            );
        }

        public void TriggerTowerImpactShake(float intensityScale = 1f)
        {
            AddShakeImpulse(
                posAmp: 0.14f * intensityScale,
                rotAmp: 1.3f * intensityScale,
                rollAmp: 1.8f * intensityScale,
                freq: 10.5f,
                duration: 0.38f,
                directionalKick: Vector3.down * (0.08f * intensityScale)
            );
        }

        public void ApplyKnockback(Vector3 velocity)
        {
            if (_rb == null || IsGameplayFrozen) return;
            _rb.linearVelocity = velocity;
        }

        public void SetCursorLockAllowed(bool allowed)
        {
            CursorLockAllowed = allowed;
            if (!allowed)
            {
                LockCursor(false);
            }
        }

        public void ForceLockCursor(bool locked)
        {
            if (locked)
            {
                CursorLockAllowed = true;
                LockCursor(true);
                JustRelockedThisFrame = true;
            }
            else
            {
                LockCursor(false);
            }
        }

        public void SetGameplayFrozen(bool frozen)
        {
            IsGameplayFrozen = frozen;
            if (_rb != null)
            {
                if (frozen)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                    _rb.isKinematic = true;
                }
                else
                {
                    _rb.isKinematic = false;
                }
            }

            if (frozen)
            {
                ReleaseAllCables();
                IsBoosting = false;
                proceduralAudio?.SetGasJetActive(false);
            }
        }

        public void ResetToSpawn()
        {
            ReleaseAllCables();
            IsBoosting = false;
            CurrentGas = maxGas;
            _gasRegenTimer = 0f;
            _fovPunchOffset = 0f;
            _currentBaseFov = normalFov;
            proceduralAudio?.SetGasJetActive(false);

            for (int i = 0; i < _shakes.Length; i++) _shakes[i].remaining = 0f;

            transform.position = _spawnPosition;
            transform.rotation = _spawnRotation;
            _yaw = _spawnRotation.eulerAngles.y;
            _pitch = _spawnPitch;

            if (playerCamera != null)
            {
                playerCamera.transform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
                playerCamera.fieldOfView = normalFov;
            }

            if (_rb != null)
            {
                if (!_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
            }
        }

        public void AddCameraShake(float intensity, float duration)
        {
            AddShakeImpulse(
                posAmp: intensity * 0.65f,
                rotAmp: intensity * 6.5f,
                rollAmp: intensity * 8.5f,
                freq: 22f,
                duration: duration,
                directionalKick: Vector3.zero
            );
        }

        public void ReleaseAllCables()
        {
            _leftCable.active = false;
            _rightCable.active = false;
        }

        private void AddShakeImpulse(float posAmp, float rotAmp, float rollAmp, float freq, float duration, Vector3 directionalKick)
        {
            _shakes[_nextShakeSlot] = new ShakeImpulse
            {
                posAmplitude = posAmp,
                rotAmplitude = rotAmp,
                rollAmplitude = rollAmp,
                frequency = freq,
                duration = Mathf.Max(0.05f, duration),
                remaining = Mathf.Max(0.05f, duration),
                seed = UnityEngine.Random.Range(0f, 999f),
                directionalKick = directionalKick
            };
            _nextShakeSlot = (_nextShakeSlot + 1) % _shakes.Length;
        }

        private void UpdatePhysicalCameraShake()
        {
            if (cameraShakePivot == null || !_shakePivotBaseCaptured) return;

            float dt = Time.unscaledDeltaTime;
            float t = Time.unscaledTime;

            Vector3 totalPos = Vector3.zero;
            Vector3 totalRot = Vector3.zero;

            // 1. Active impulse shakes (Footsteps, Grapple Latch, Nape Kill)
            for (int i = 0; i < _shakes.Length; i++)
            {
                if (_shakes[i].remaining <= 0f) continue;

                _shakes[i].remaining = Mathf.Max(0f, _shakes[i].remaining - dt);
                float ratio = _shakes[i].remaining / _shakes[i].duration;
                float decay = ratio * ratio; // Smooth quadratic decay

                float s = _shakes[i].seed;
                float f = _shakes[i].frequency;

                float nx = (Mathf.PerlinNoise(s, t * f) - 0.5f) * 2f;
                float ny = (Mathf.PerlinNoise(s + 31.7f, t * f) - 0.5f) * 2f;
                float nz = (Mathf.PerlinNoise(s + 73.1f, t * f) - 0.5f) * 2f;
                float nr = (Mathf.PerlinNoise(s + 119.3f, t * f) - 0.5f) * 2f;

                totalPos += new Vector3(nx, ny, nz * 0.5f) * (_shakes[i].posAmplitude * decay);
                totalPos += _shakes[i].directionalKick * (decay * decay);

                totalRot.x += ny * _shakes[i].rotAmplitude * decay;
                totalRot.y += nx * _shakes[i].rotAmplitude * 0.75f * decay;
                totalRot.z += nr * _shakes[i].rollAmplitude * decay;
            }

            // 2. Continuous subtle high-frequency airframe vibration while Gas Jet Boosting
            if (IsBoosting)
            {
                float bx = (Mathf.PerlinNoise(411.3f, t * boostShakeFrequency) - 0.5f) * 2f;
                float by = (Mathf.PerlinNoise(523.7f, t * boostShakeFrequency) - 0.5f) * 2f;
                float br = (Mathf.PerlinNoise(647.1f, t * boostShakeFrequency) - 0.5f) * 2f;

                totalPos += new Vector3(bx, by, 0f) * boostShakePosAmount;
                totalRot.x += by * (boostShakeRollAmount * 0.7f);
                totalRot.z += br * boostShakeRollAmount;
            }

            // Clamp extremes so camera never clips awkwardly
            totalPos = Vector3.ClampMagnitude(totalPos, 0.55f);
            totalRot.x = Mathf.Clamp(totalRot.x, -7.5f, 7.5f);
            totalRot.y = Mathf.Clamp(totalRot.y, -6.5f, 6.5f);
            totalRot.z = Mathf.Clamp(totalRot.z, -8.5f, 8.5f);

            cameraShakePivot.localPosition = _shakePivotBaseLocalPos + totalPos;
            if (cameraShakePivot != playerCamera.transform)
            {
                cameraShakePivot.localRotation = Quaternion.Euler(totalRot);
            }
            else if (playerCamera != null)
            {
                // Fallback if no separate pivot exists: compose on top of pitch in LateUpdate
                playerCamera.transform.localRotation = Quaternion.Euler(_pitch + totalRot.x, totalRot.y, totalRot.z);
            }
        }

        // =========================================================================
        // INPUTS, SENSITIVITY & MOVEMENT
        // =========================================================================

        private void HandleCursorToggle()
        {
            bool escPressed = false;
            bool leftClickPressed = false;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                escPressed = Keyboard.current.escapeKey.wasPressedThisFrame;
            }
            if (Mouse.current != null)
            {
                leftClickPressed = Mouse.current.leftButton.wasPressedThisFrame;
            }
#else
            escPressed = Input.GetKeyDown(KeyCode.Escape);
            leftClickPressed = Input.GetMouseButtonDown(0);
#endif

            if (escPressed)
            {
                LockCursor(false);
            }
            else if (CursorLockAllowed && !_cursorLocked && leftClickPressed)
            {
                LockCursor(true);
                JustRelockedThisFrame = true;
            }
        }

        private void HandleSensitivityKeys()
        {
            bool dec = false;
            bool inc = false;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                dec = Keyboard.current.leftBracketKey.wasPressedThisFrame;
                inc = Keyboard.current.rightBracketKey.wasPressedThisFrame;
            }
#else
            dec = Input.GetKeyDown(KeyCode.LeftBracket);
            inc = Input.GetKeyDown(KeyCode.RightBracket);
#endif

            if (dec || inc)
            {
                float delta = (inc ? sensitivityStep : 0f) - (dec ? sensitivityStep : 0f);
                float next = Mathf.Clamp(Mathf.Round((SensitivityMultiplier + delta) * 100f) / 100f,
                    minSensitivityMultiplier, maxSensitivityMultiplier);
                if (!Mathf.Approximately(next, SensitivityMultiplier))
                {
                    SensitivityMultiplier = next;
                }
                OnSensitivityChanged?.Invoke(SensitivityMultiplier);
            }
        }

        private void LockCursor(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void ReadInputs()
        {
            _moveInput = Vector2.zero;
            _lastLookDelta = Vector2.zero;
            bool rmb = false;
            bool qHeld = false;
            bool eHeld = false;
            bool spaceHeld = false;
            bool spaceDown = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                _moveInput = new Vector2(x, y);
                if (_moveInput.sqrMagnitude > 1f) _moveInput.Normalize();

                qHeld = kb.qKey.isPressed;
                eHeld = kb.eKey.isPressed;
                spaceHeld = kb.spaceKey.isPressed;
                spaceDown = kb.spaceKey.wasPressedThisFrame;
            }

            if (mouse != null)
            {
                if (_cursorLocked)
                {
                    // Apply calibrated newInputDeltaScale (0.08f) + base sensitivity + live multiplier
                    _lastLookDelta = mouse.delta.ReadValue() * (newInputDeltaScale * mouseSensitivity * SensitivityMultiplier);
                }
                rmb = mouse.rightButton.isPressed;
            }
#else
            _moveInput = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (_moveInput.sqrMagnitude > 1f) _moveInput.Normalize();

            if (_cursorLocked)
            {
                float scale = legacyMouseSensitivity * SensitivityMultiplier;
                _lastLookDelta = new Vector2(
                    Input.GetAxis("Mouse X") * scale,
                    Input.GetAxis("Mouse Y") * scale
                );
            }

            rmb = Input.GetMouseButton(1);
            qHeld = Input.GetKey(KeyCode.Q);
            eHeld = Input.GetKey(KeyCode.E);
            spaceHeld = Input.GetKey(KeyCode.Space);
            spaceDown = Input.GetKeyDown(KeyCode.Space);
#endif

            _wantLeftCable = !IsGameplayFrozen && _cursorLocked && (rmb || qHeld);
            _wantRightCable = !IsGameplayFrozen && _cursorLocked && (rmb || eHeld);
            _wantBoost = !IsGameplayFrozen && _cursorLocked && spaceHeld;
            if (!IsGameplayFrozen && _cursorLocked && spaceDown)
            {
                _jumpPressedThisFrame = true;
            }
        }

        private void UpdateLook()
        {
            if (!_cursorLocked || playerCamera == null) return;

            _yaw += _lastLookDelta.x;
            _pitch = Mathf.Clamp(_pitch - _lastLookDelta.y, minPitch, maxPitch);

            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            playerCamera.transform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void UpdateAimDetection()
        {
            _hasCurrentAimHit = TryFindGrappleTarget(out _currentAimHit);
            HasGrappleTarget = _hasCurrentAimHit;
        }

        private bool TryFindGrappleTarget(out RaycastHit bestHit)
        {
            bestHit = default;
            if (playerCamera == null) return false;

            Transform camT = playerCamera.transform;
            Vector3 origin = camT.position;
            Vector3 dir = camT.forward;

            if (Physics.Raycast(origin, dir, out RaycastHit directHit, maxGrappleRange, ~0, QueryTriggerInteraction.Ignore))
            {
                if (IsGrappleableCollider(directHit.collider))
                {
                    bestHit = directHit;
                    return true;
                }
            }

            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                aimAssistRadius,
                dir,
                _sphereHits,
                maxGrappleRange,
                ~0,
                QueryTriggerInteraction.Ignore
            );

            float bestScore = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _sphereHits[i];
                if (h.collider == null || h.distance <= 3.5f) continue;
                if (!IsGrappleableCollider(h.collider)) continue;

                Vector3 toPoint = h.point - origin;
                float dist = toPoint.magnitude;
                if (dist < 4.0f || dist > maxGrappleRange) continue;

                float angle = Vector3.Angle(dir, toPoint);
                float score = angle * 4f + dist * 0.15f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestHit = h;
                    found = true;
                }
            }

            return found;
        }

        private bool IsGrappleableCollider(Collider col)
        {
            if (col == null || col.isTrigger) return false;
            if (col.transform == transform || col.transform.IsChildOf(transform)) return false;
            if (col.CompareTag("WeakPoint")) return false;
            if (col.gameObject.name == "SafetyGround_Collider" || col.gameObject.name == "OSM_CityGround") return false;

            // Allow Grappleable-tagged targets (Giants, custom props) AND any real-world Cesium3DTileset MeshColliders
            if (col.CompareTag(grappleableTag)) return true;
            if (col.transform.parent != null && col.transform.parent.CompareTag(grappleableTag)) return true;
            return true;
        }

        private void UpdateGrappleState()
        {
            float maxDetachDist = maxGrappleRange * cableDetachMultiplier;

            if (_wantLeftCable)
            {
                if (!_leftCable.active && _hasCurrentAimHit)
                {
                    AttachCable(ref _leftCable, _currentAimHit, _wantRightCable ? -dualAnchorSpread : 0f, true);
                }
            }
            else if (_leftCable.active)
            {
                _leftCable.active = false;
            }

            if (_wantRightCable)
            {
                if (!_rightCable.active && _hasCurrentAimHit)
                {
                    AttachCable(ref _rightCable, _currentAimHit, _wantLeftCable ? dualAnchorSpread : 0f, false);
                }
            }
            else if (_rightCable.active)
            {
                _rightCable.active = false;
            }

            if (_leftCable.active && Vector3.Distance(transform.position, _leftCable.GetWorldAnchor()) > maxDetachDist)
            {
                _leftCable.active = false;
            }
            if (_rightCable.active && Vector3.Distance(transform.position, _rightCable.GetWorldAnchor()) > maxDetachDist)
            {
                _rightCable.active = false;
            }
        }

        private void AttachCable(ref CableState cable, RaycastHit hit, float lateralSpread, bool isLeft)
        {
            Vector3 anchorPoint = hit.point;
            if (Mathf.Abs(lateralSpread) > 0.01f && playerCamera != null && hit.collider != null)
            {
                Vector3 candidate = hit.point + playerCamera.transform.right * lateralSpread;
                anchorPoint = hit.collider.ClosestPoint(candidate);
            }

            cable.active = true;
            cable.targetTransform = hit.collider != null ? hit.collider.transform : null;
            cable.worldAnchorFallback = anchorPoint;
            cable.localAnchor = cable.targetTransform != null
                ? cable.targetTransform.InverseTransformPoint(anchorPoint)
                : anchorPoint;

            proceduralAudio?.PlayGrapple();
            TriggerGrappleLatchShake(isLeft);
        }

        private void UpdateGasAndFov()
        {
            bool boostingNow = _wantBoost && CurrentGas > 0.5f;
            IsBoosting = boostingNow;
            proceduralAudio?.SetGasJetActive(boostingNow);

            if (boostingNow)
            {
                CurrentGas = Mathf.Max(0f, CurrentGas - gasConsumeRate * Time.deltaTime);
                _gasRegenTimer = gasRegenDelay;
            }
            else
            {
                if (_gasRegenTimer > 0f)
                {
                    _gasRegenTimer -= Time.deltaTime;
                }
                else if (CurrentGas < maxGas)
                {
                    CurrentGas = Mathf.Min(maxGas, CurrentGas + gasRegenRate * Time.deltaTime);
                }
            }

            if (playerCamera != null)
            {
                float targetBaseFov = boostingNow ? boostFov : normalFov;
                _currentBaseFov = Mathf.Lerp(_currentBaseFov, targetBaseFov, Time.unscaledDeltaTime * fovLerpSpeed);
                _fovPunchOffset = Mathf.Lerp(_fovPunchOffset, 0f, Time.unscaledDeltaTime * fovPunchRecoverySpeed);
                playerCamera.fieldOfView = Mathf.Clamp(_currentBaseFov + _fovPunchOffset, 45f, 105f);
            }
        }

        private void CheckGrounded()
        {
            Vector3 origin = transform.position;
            float radius = _capsule != null ? _capsule.radius * 0.85f : 0.35f;
            _isGrounded = Physics.SphereCast(origin, radius, Vector3.down, out _, groundCheckDistance - radius + 0.1f, ~0, QueryTriggerInteraction.Ignore);
        }

        private void ApplyMovementAndJump()
        {
            Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            Vector3 flatRight = new Vector3(transform.right.x, 0f, transform.right.z).normalized;
            Vector3 moveDir = flatForward * _moveInput.y + flatRight * _moveInput.x;

            if (_isGrounded && !_leftCable.active && !_rightCable.active)
            {
                Vector3 vel = _rb.linearVelocity;
                Vector3 targetHoriz = moveDir * groundMoveSpeed;
                Vector3 currentHoriz = new Vector3(vel.x, 0f, vel.z);
                Vector3 delta = targetHoriz - currentHoriz;
                Vector3 accel = Vector3.ClampMagnitude(delta / Time.fixedDeltaTime, groundAcceleration);
                _rb.AddForce(accel, ForceMode.Acceleration);
            }
            else if (moveDir.sqrMagnitude > 0.01f)
            {
                _rb.AddForce(moveDir * airControlAcceleration, ForceMode.Acceleration);
            }

            if (_jumpPressedThisFrame)
            {
                _jumpPressedThisFrame = false;
                if (_isGrounded)
                {
                    Vector3 v = _rb.linearVelocity;
                    if (v.y < 0f) v.y = 0f;
                    _rb.linearVelocity = v;
                    _rb.AddForce(Vector3.up * jumpImpulse, ForceMode.VelocityChange);
                }
            }
        }

        private void ApplyGrapplePhysics()
        {
            if (!_leftCable.active && !_rightCable.active) return;

            Vector3 anchor;
            float pullAccel;

            if (_leftCable.active && _rightCable.active)
            {
                anchor = (_leftCable.GetWorldAnchor() + _rightCable.GetWorldAnchor()) * 0.5f;
                pullAccel = dualGrapplePullAccel;
            }
            else if (_leftCable.active)
            {
                anchor = _leftCable.GetWorldAnchor();
                pullAccel = singleGrapplePullAccel;
            }
            else
            {
                anchor = _rightCable.GetWorldAnchor();
                pullAccel = singleGrapplePullAccel;
            }

            Vector3 toAnchor = anchor - transform.position;
            float dist = toAnchor.magnitude;
            if (dist < 0.5f) return;

            Vector3 pullDir = toAnchor / dist;
            Vector3 force = pullDir * pullAccel + Vector3.up * grappleUpwardLift;

            Vector3 currentVel = _rb.linearVelocity;
            float speed = currentVel.magnitude;
            if (speed > 2f)
            {
                Vector3 desiredDir = playerCamera != null
                    ? (pullDir * 0.72f + playerCamera.transform.forward * 0.28f).normalized
                    : pullDir;
                Vector3 desiredVel = desiredDir * speed;
                force += (desiredVel - currentVel) * grappleVelocityAlignment;
            }

            if (currentVel.y < -8f)
            {
                force += Vector3.up * (-currentVel.y * 1.2f);
            }

            _rb.AddForce(force, ForceMode.Acceleration);
        }

        private void ApplyBoostPhysics()
        {
            if (!IsBoosting || playerCamera == null) return;

            Vector3 boostDir = playerCamera.transform.forward;
            Vector3 boostForce = boostDir * boostAcceleration + Vector3.up * boostUpwardAssist;
            _rb.AddForce(boostForce, ForceMode.Acceleration);
        }

        private void ClampVelocity()
        {
            float maxAllowed = IsBoosting ? maxBoostSpeed : maxGrappleSpeed;
            Vector3 vel = _rb.linearVelocity;
            if (vel.magnitude > maxAllowed)
            {
                _rb.linearVelocity = vel.normalized * maxAllowed;
            }
        }

        private void UpdateCableLines()
        {
            Vector3 leftOrigin = leftCableOrigin != null
                ? leftCableOrigin.position
                : (playerCamera != null ? playerCamera.transform.TransformPoint(new Vector3(-0.36f, -0.26f, 0.5f)) : transform.position);

            Vector3 rightOrigin = rightCableOrigin != null
                ? rightCableOrigin.position
                : (playerCamera != null ? playerCamera.transform.TransformPoint(new Vector3(0.36f, -0.26f, 0.5f)) : transform.position);

            SetCableVisual(leftCableLine, _leftCable.active, leftOrigin, _leftCable.GetWorldAnchor());
            SetCableVisual(rightCableLine, _rightCable.active, rightOrigin, _rightCable.GetWorldAnchor());
        }

        private void SetCableVisual(LineRenderer lr, bool active, Vector3 start, Vector3 end)
        {
            if (lr == null) return;
            if (lr.enabled != active) lr.enabled = active;
            if (!active) return;

            if (lr.positionCount != 2) lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
        }

        private void UpdateBladeSway()
        {
            if (dualBladesRig == null || !_bladesBaseCaptured) return;

            float speedFactor = Mathf.Clamp01(_rb.linearVelocity.magnitude / 45f);
            float freq = bladeIdleFrequency + speedFactor * 6.5f;
            _swayPhase += Time.deltaTime * freq;

            float amp = bladeIdleAmplitude + speedFactor * bladeSpeedSwayAmount;
            float swayX = Mathf.Cos(_swayPhase * 0.5f) * amp;
            float swayY = Mathf.Sin(_swayPhase) * amp * 0.7f;
            float boostPullback = IsBoosting ? -0.055f : 0f;

            float lookLagX = Mathf.Clamp(-_lastLookDelta.x * 0.008f, -0.03f, 0.03f);
            float lookLagY = Mathf.Clamp(-_lastLookDelta.y * 0.008f, -0.025f, 0.025f);

            Vector3 targetPos = _bladesBaseLocalPos + new Vector3(swayX + lookLagX, swayY + lookLagY, boostPullback);

            float rollZ = Mathf.Clamp(-_moveInput.x * 3.5f - _lastLookDelta.x * 0.9f, -8f, 8f);
            float pitchX = speedFactor * 5f + (IsBoosting ? 4f : 0f);
            Quaternion targetRot = _bladesBaseLocalRot * Quaternion.Euler(pitchX, 0f, rollZ);

            dualBladesRig.localPosition = Vector3.Lerp(dualBladesRig.localPosition, targetPos, Time.deltaTime * bladeSwaySmooth);
            dualBladesRig.localRotation = Quaternion.Slerp(dualBladesRig.localRotation, targetRot, Time.deltaTime * bladeSwaySmooth);
        }
    }
}
