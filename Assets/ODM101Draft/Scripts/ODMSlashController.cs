using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ODM101Draft
{
    public class ODMSlashController : MonoBehaviour
    {
        [Header("Core References")]
        public ODMController odmController;
        public Camera playerCamera;
        public ProceduralAudio proceduralAudio;
        public Transform leftBladeTransform;
        public Transform rightBladeTransform;
        public TrailRenderer leftBladeTrail;
        public TrailRenderer rightBladeTrail;

        [Header("Lock-On Settings")]
        public float lockOnMaxRange = 45f;
        public float lockOnViewportMargin = 0.04f;
        public float dashSpeed = 132f;
        public float maxDashDuration = 0.24f;
        public float postKillExitSpeed = 40f;
        public float slashCooldown = 0.34f;

        [Header("Hitstop, Camera Impact & Vignette Flash")]
        public float hitstopDuration = 0.045f;
        public float hitstopTimeScale = 0.05f;
        public float killFovPunchDegrees = -12f;
        public Image impactFlashOverlay;
        public Color impactFlashColor = new Color(0.92f, 0.16f, 0.12f, 0.72f);
        public float impactFlashDuration = 0.30f;

        [Header("VFX Materials (HDRP/Unlit)")]
        public Material slashArcMaterial;
        public Material killParticleMaterial;

        [Header("Lock-On HUD References")]
        public RectTransform lockOnRoot;
        public RectTransform lockOnDiamond;
        public Text lockOnDistanceText;
        public float diamondSpinSpeed = 140f;

        public GiantEnemy LockedGiant { get; private set; }
        public float LockedDistance { get; private set; }

        private Rigidbody _rb;
        private Vector3 _leftBladeRestPos;
        private Quaternion _leftBladeRestRot;
        private Vector3 _rightBladeRestPos;
        private Quaternion _rightBladeRestRot;
        private bool _bladeRestCaptured;

        private float _cooldownTimer;
        private bool _isDashing;
        private bool _isSwinging;
        private float _baseFixedDeltaTime;
        private Coroutine _hitstopCoroutine;
        private Coroutine _flashCoroutine;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _baseFixedDeltaTime = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;

            if (odmController == null) odmController = GetComponent<ODMController>();
            if (proceduralAudio == null) proceduralAudio = GetComponent<ProceduralAudio>();
            if (playerCamera == null && odmController != null) playerCamera = odmController.playerCamera;
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();

            CaptureBladeRestPose();
            ApplyLockOnFont();
            SetBladeTrailsEmitting(false, true);

            if (lockOnRoot != null)
            {
                lockOnRoot.gameObject.SetActive(false);
            }
            if (impactFlashOverlay != null)
            {
                Color c = impactFlashColor;
                c.a = 0f;
                impactFlashOverlay.color = c;
                impactFlashOverlay.gameObject.SetActive(false);
            }
        }

        private void OnDisable()
        {
            RestoreTimeScale();
        }

        private void OnDestroy()
        {
            RestoreTimeScale();
        }

        private void CaptureBladeRestPose()
        {
            if (leftBladeTransform != null && rightBladeTransform != null)
            {
                _leftBladeRestPos = leftBladeTransform.localPosition;
                _leftBladeRestRot = leftBladeTransform.localRotation;
                _rightBladeRestPos = rightBladeTransform.localPosition;
                _rightBladeRestRot = rightBladeTransform.localRotation;
                _bladeRestCaptured = true;
            }
        }

        private void ApplyLockOnFont()
        {
            if (lockOnDistanceText == null) return;
            Font osFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft JhengHei", "Noto Sans TC", "PingFang TC", "Segoe UI", "Arial" },
                20
            );
            if (osFont != null) lockOnDistanceText.font = osFont;
        }

        private void Update()
        {
            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= Time.unscaledDeltaTime;
            }

            UpdateNapeLockOn();
            UpdateLockOnHud();
            HandleSlashInput();
        }

        private void UpdateNapeLockOn()
        {
            LockedGiant = null;
            LockedDistance = 0f;

            if (playerCamera == null || _isDashing) return;

            Transform camT = playerCamera.transform;
            Vector3 camPos = camT.position;
            float bestScore = float.MaxValue;

            for (int i = 0; i < GiantEnemy.ActiveGiants.Count; i++)
            {
                GiantEnemy giant = GiantEnemy.ActiveGiants[i];
                if (giant == null || !giant.IsAlive || giant.napeWeakPoint == null) continue;
                if (!giant.napeWeakPoint.gameObject.activeInHierarchy) continue;

                // Slightly extended lock-on range for the 105m Colossal Titan so its towering nape feels responsive
                float effectiveRange = giant.isColossal ? lockOnMaxRange + 15f : lockOnMaxRange;

                Vector3 napePos = giant.napeWeakPoint.position;
                float dist = Vector3.Distance(camPos, napePos);
                if (dist > effectiveRange) continue;

                Vector3 vp = playerCamera.WorldToViewportPoint(napePos);
                if (vp.z <= 0.5f) continue;
                if (vp.x < lockOnViewportMargin || vp.x > 1f - lockOnViewportMargin ||
                    vp.y < lockOnViewportMargin || vp.y > 1f - lockOnViewportMargin)
                {
                    continue;
                }

                Vector2 fromCenter = new Vector2(vp.x - 0.5f, vp.y - 0.5f);
                float score = fromCenter.magnitude * 60f + dist * 0.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    LockedGiant = giant;
                    LockedDistance = dist;
                }
            }
        }

        private void UpdateLockOnHud()
        {
            if (lockOnRoot == null) return;

            bool hasTarget = LockedGiant != null && LockedGiant.IsAlive && LockedGiant.napeWeakPoint != null && playerCamera != null;
            if (lockOnRoot.gameObject.activeSelf != hasTarget)
            {
                lockOnRoot.gameObject.SetActive(hasTarget);
            }
            if (!hasTarget) return;

            Vector3 screenPos = playerCamera.WorldToScreenPoint(LockedGiant.napeWeakPoint.position);
            lockOnRoot.position = screenPos;

            if (lockOnDiamond != null)
            {
                lockOnDiamond.Rotate(0f, 0f, -diamondSpinSpeed * Time.unscaledDeltaTime);
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * 10f) * 0.08f;
                lockOnDiamond.localScale = Vector3.one * pulse;
            }

            if (lockOnDistanceText != null)
            {
                lockOnDistanceText.text = $"{LockedDistance:0.0} m";
            }
        }

        private void HandleSlashInput()
        {
            if (odmController != null && (odmController.IsGameplayFrozen || !odmController.IsCursorLocked || odmController.JustRelockedThisFrame))
            {
                return;
            }
            if (DraftGameManager.Instance != null && !DraftGameManager.Instance.IsMatchActive)
            {
                return;
            }

            bool leftClickPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                leftClickPressed = Mouse.current.leftButton.wasPressedThisFrame;
            }
#else
            leftClickPressed = Input.GetMouseButtonDown(0);
#endif

            if (!leftClickPressed || _cooldownTimer > 0f || _isDashing) return;

            _cooldownTimer = slashCooldown;

            if (LockedGiant != null && LockedGiant.IsAlive && LockedGiant.napeWeakPoint != null)
            {
                StartCoroutine(NapeDashKillRoutine(LockedGiant));
            }
            else
            {
                TriggerNormalSlash();
            }
        }

        private void TriggerNormalSlash()
        {
            if (!_isSwinging)
            {
                StartCoroutine(BladeCrossSlashAnimation(0.24f, 1.0f));
            }
            SpawnFirstPersonSlashArcs(false);
            proceduralAudio?.PlaySlashNormal();

            // Check close-range blade contact against a Titan body for visceral flesh-slice audio feedback
            if (playerCamera != null)
            {
                Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
                if (Physics.SphereCast(ray, 1.35f, out RaycastHit hit, 7.5f, ~0, QueryTriggerInteraction.Collide))
                {
                    GiantEnemy hitGiant = hit.collider != null ? hit.collider.GetComponentInParent<GiantEnemy>() : null;
                    if (hitGiant != null && hitGiant.IsAlive)
                    {
                        proceduralAudio?.PlayFleshSlice();
                    }
                }
            }
        }

        private IEnumerator NapeDashKillRoutine(GiantEnemy target)
        {
            _isDashing = true;
            if (lockOnRoot != null) lockOnRoot.gameObject.SetActive(false);

            Transform nape = target.napeWeakPoint;
            Vector3 targetPos = nape != null ? nape.position : target.transform.position + Vector3.up * 45f;

            StartCoroutine(BladeCrossSlashAnimation(0.30f, 1.25f));
            proceduralAudio?.PlaySlashNormal();
            odmController?.ReleaseAllCables();

            float elapsed = 0f;
            Vector3 dashDir = (targetPos - transform.position).normalized;
            float arrivalDist = target.isColossal ? 5.5f : 3.6f;

            while (elapsed < maxDashDuration && target != null && target.IsAlive && nape != null)
            {
                targetPos = nape.position;
                Vector3 toNape = targetPos - transform.position;
                float dist = toNape.magnitude;
                if (dist <= arrivalDist)
                {
                    break;
                }

                dashDir = toNape / dist;
                if (_rb != null)
                {
                    _rb.linearVelocity = dashDir * dashSpeed;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            // Execute Nape Kill Finisher!
            if (target != null && target.IsAlive)
            {
                Vector3 impactPos = nape != null ? nape.position : targetPos;
                Quaternion impactRot = playerCamera != null ? playerCamera.transform.rotation : transform.rotation;

                SpawnFirstPersonSlashArcs(true);
                SpawnNapeKillXBurst(impactPos, impactRot, target.isColossal ? 1.65f : 1.0f);
                proceduralAudio?.PlayTitanKillCombo();

                // Strong directional jolt + FOV impact punch + edge Impact Flash!
                odmController?.TriggerKillImpactShake(dashDir, killFovPunchDegrees);
                TriggerImpactFlash();
                target.Kill();

                if (_rb != null)
                {
                    Vector3 exitDir = (dashDir + Vector3.up * 0.28f).normalized;
                    _rb.linearVelocity = exitDir * postKillExitSpeed;
                }

                TriggerHitstop();
            }

            _isDashing = false;
        }

        public void ResetSlashState()
        {
            StopAllCoroutines();
            RestoreTimeScale();
            _hitstopCoroutine = null;
            _flashCoroutine = null;
            _isDashing = false;
            _isSwinging = false;
            _cooldownTimer = 0f;
            LockedGiant = null;

            if (lockOnRoot != null) lockOnRoot.gameObject.SetActive(false);

            if (impactFlashOverlay != null)
            {
                Color c = impactFlashColor;
                c.a = 0f;
                impactFlashOverlay.color = c;
                impactFlashOverlay.gameObject.SetActive(false);
            }

            if (_bladeRestCaptured && leftBladeTransform != null && rightBladeTransform != null)
            {
                leftBladeTransform.localPosition = _leftBladeRestPos;
                leftBladeTransform.localRotation = _leftBladeRestRot;
                rightBladeTransform.localPosition = _rightBladeRestPos;
                rightBladeTransform.localRotation = _rightBladeRestRot;
            }
            SetBladeTrailsEmitting(false, true);
        }

        private void SetBladeTrailsEmitting(bool emitting, bool clearNow = false)
        {
            if (leftBladeTrail != null)
            {
                if (clearNow) leftBladeTrail.Clear();
                leftBladeTrail.emitting = emitting;
            }
            if (rightBladeTrail != null)
            {
                if (clearNow) rightBladeTrail.Clear();
                rightBladeTrail.emitting = emitting;
            }
        }

        private void TriggerImpactFlash()
        {
            if (impactFlashOverlay == null) return;
            if (_flashCoroutine != null) StopCoroutine(_flashCoroutine);
            _flashCoroutine = StartCoroutine(ImpactFlashRoutine());
        }

        private IEnumerator ImpactFlashRoutine()
        {
            impactFlashOverlay.gameObject.SetActive(true);
            impactFlashOverlay.color = impactFlashColor;

            // Brief peak hold (0.05s unscaled) then crisp exponential fade out
            yield return new WaitForSecondsRealtime(0.05f);

            float t = 0f;
            float fadeDur = Mathf.Max(0.08f, impactFlashDuration - 0.05f);
            while (t < fadeDur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / fadeDur);
                Color c = impactFlashColor;
                c.a = impactFlashColor.a * (1f - k) * (1f - k);
                impactFlashOverlay.color = c;
                yield return null;
            }

            Color done = impactFlashColor;
            done.a = 0f;
            impactFlashOverlay.color = done;
            impactFlashOverlay.gameObject.SetActive(false);
            _flashCoroutine = null;
        }

        private void TriggerHitstop()
        {
            if (_hitstopCoroutine != null)
            {
                StopCoroutine(_hitstopCoroutine);
                RestoreTimeScale();
            }
            _hitstopCoroutine = StartCoroutine(HitstopRoutine());
        }

        private IEnumerator HitstopRoutine()
        {
            try
            {
                Time.timeScale = hitstopTimeScale;
                Time.fixedDeltaTime = _baseFixedDeltaTime * hitstopTimeScale;
                yield return new WaitForSecondsRealtime(hitstopDuration);
            }
            finally
            {
                RestoreTimeScale();
                _hitstopCoroutine = null;
            }
        }

        private void RestoreTimeScale()
        {
            Time.timeScale = 1f;
            if (_baseFixedDeltaTime > 0f)
            {
                Time.fixedDeltaTime = _baseFixedDeltaTime;
            }
        }

        private IEnumerator BladeCrossSlashAnimation(float duration, float intensity)
        {
            if (!_bladeRestCaptured || leftBladeTransform == null || rightBladeTransform == null)
            {
                yield break;
            }

            _isSwinging = true;

            Vector3 leftWindPos = _leftBladeRestPos + new Vector3(-0.18f, 0.14f, -0.08f) * intensity;
            Quaternion leftWindRot = _leftBladeRestRot * Quaternion.Euler(-28f, -35f, 38f);
            Vector3 rightWindPos = _rightBladeRestPos + new Vector3(0.18f, 0.14f, -0.08f) * intensity;
            Quaternion rightWindRot = _rightBladeRestRot * Quaternion.Euler(-28f, 35f, -38f);

            Vector3 leftCrossPos = _leftBladeRestPos + new Vector3(0.46f, -0.06f, 0.18f) * intensity;
            Quaternion leftCrossRot = _leftBladeRestRot * Quaternion.Euler(42f, 72f, -52f);
            Vector3 rightCrossPos = _rightBladeRestPos + new Vector3(-0.46f, -0.06f, 0.18f) * intensity;
            Quaternion rightCrossRot = _rightBladeRestRot * Quaternion.Euler(42f, -72f, 52f);

            float windTime = duration * 0.22f;
            float slashTime = duration * 0.28f;
            float recoverTime = duration * 0.50f;

            float t = 0f;
            while (t < windTime)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / windTime);
                leftBladeTransform.localPosition = Vector3.Lerp(_leftBladeRestPos, leftWindPos, k);
                leftBladeTransform.localRotation = Quaternion.Slerp(_leftBladeRestRot, leftWindRot, k);
                rightBladeTransform.localPosition = Vector3.Lerp(_rightBladeRestPos, rightWindPos, k);
                rightBladeTransform.localRotation = Quaternion.Slerp(_rightBladeRestRot, rightWindRot, k);
                yield return null;
            }

            t = 0f;
            SetBladeTrailsEmitting(true, true);
            while (t < slashTime)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / slashTime));
                leftBladeTransform.localPosition = Vector3.Lerp(leftWindPos, leftCrossPos, k);
                leftBladeTransform.localRotation = Quaternion.Slerp(leftWindRot, leftCrossRot, k);
                rightBladeTransform.localPosition = Vector3.Lerp(rightWindPos, rightCrossPos, k);
                rightBladeTransform.localRotation = Quaternion.Slerp(rightWindRot, rightCrossRot, k);
                yield return null;
            }

            SetBladeTrailsEmitting(false, false);

            t = 0f;
            while (t < recoverTime)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / recoverTime));
                leftBladeTransform.localPosition = Vector3.Lerp(leftCrossPos, _leftBladeRestPos, k);
                leftBladeTransform.localRotation = Quaternion.Slerp(leftCrossRot, _leftBladeRestRot, k);
                rightBladeTransform.localPosition = Vector3.Lerp(rightCrossPos, _rightBladeRestPos, k);
                rightBladeTransform.localRotation = Quaternion.Slerp(rightCrossRot, _rightBladeRestRot, k);
                yield return null;
            }

            leftBladeTransform.localPosition = _leftBladeRestPos;
            leftBladeTransform.localRotation = _leftBladeRestRot;
            rightBladeTransform.localPosition = _rightBladeRestPos;
            rightBladeTransform.localRotation = _rightBladeRestRot;
            _isSwinging = false;
        }

        private void SpawnFirstPersonSlashArcs(bool isFinisher)
        {
            if (playerCamera == null) return;

            GameObject arcRoot = new GameObject("SlashArc_VFX");
            arcRoot.transform.SetParent(playerCamera.transform, false);
            arcRoot.transform.localPosition = new Vector3(0f, -0.05f, 1.05f);
            arcRoot.transform.localRotation = Quaternion.identity;

            float length = isFinisher ? 2.0f : 1.35f;
            float thickness = isFinisher ? 0.16f : 0.085f;
            CreateSlashRibbon(arcRoot.transform, "Arc_L", 40f, length, thickness);
            CreateSlashRibbon(arcRoot.transform, "Arc_R", -40f, length, thickness);

            StartCoroutine(AnimateAndDestroySlashArc(arcRoot, isFinisher ? 0.25f : 0.17f));
        }

        private void CreateSlashRibbon(Transform parent, string name, float rollZ, float length, float thickness)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.localRotation = Quaternion.Euler(0f, 0f, rollZ);
            quad.transform.localScale = new Vector3(length, thickness, 1f);

            Collider col = quad.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer rend = quad.GetComponent<Renderer>();
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            if (slashArcMaterial != null)
            {
                rend.sharedMaterial = slashArcMaterial;
            }
        }

        private IEnumerator AnimateAndDestroySlashArc(GameObject arcRoot, float life)
        {
            float t = 0f;
            Vector3 startPos = arcRoot.transform.localPosition;
            while (t < life && arcRoot != null)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / life);
                float stretchX = Mathf.Lerp(0.45f, 1.45f, k);
                float thinY = Mathf.Lerp(1.2f, 0.05f, k);
                arcRoot.transform.localScale = new Vector3(stretchX, thinY, 1f);
                arcRoot.transform.localPosition = startPos + Vector3.forward * (k * 0.45f);
                yield return null;
            }
            if (arcRoot != null) Destroy(arcRoot);
        }

        private void SpawnNapeKillXBurst(Vector3 worldPos, Quaternion orientation, float scaleMultiplier)
        {
            GameObject fxRoot = new GameObject("NapeKill_XSlash_VFX");
            fxRoot.transform.position = worldPos;
            fxRoot.transform.rotation = orientation;

            CreateXSlashArm(fxRoot.transform, "X_Arm_Cyan", 42f, new Color(0.25f, 0.98f, 1.0f, 1f), new Color(1f, 1f, 1f, 1f), scaleMultiplier);
            CreateXSlashArm(fxRoot.transform, "X_Arm_Gold", -42f, new Color(1.0f, 0.92f, 0.55f, 1f), new Color(1f, 1f, 1f, 1f), scaleMultiplier);
            CreateImpactSparks(fxRoot.transform, scaleMultiplier);

            Destroy(fxRoot, 1.3f);
        }

        private void CreateXSlashArm(Transform parent, string name, float angleZ, Color primary, Color core, float scaleMul)
        {
            GameObject arm = new GameObject(name);
            arm.transform.SetParent(parent, false);
            arm.transform.localRotation = Quaternion.Euler(0f, 0f, angleZ);

            ParticleSystem ps = arm.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.38f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(20f * scaleMul, 50f * scaleMul);
            main.startSize = new ParticleSystem.MinMaxCurve(1.6f * scaleMul, 3.2f * scaleMul);
            main.startColor = new ParticleSystem.MinMaxGradient(primary, core);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 90;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 48) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(12f * scaleMul, 0.35f, 0.35f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-24f * scaleMul, 24f * scaleMul);
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1.25f),
                new Keyframe(0.4f, 0.85f),
                new Keyframe(1f, 0f)
            ));

            var renderer = arm.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 3.5f;
            renderer.velocityScale = 0.08f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (killParticleMaterial != null)
            {
                renderer.sharedMaterial = killParticleMaterial;
            }

            ps.Play();
        }

        private void CreateImpactSparks(Transform parent, float scaleMul)
        {
            GameObject sparks = new GameObject("X_Core_Sparks");
            sparks.transform.SetParent(parent, false);

            ParticleSystem ps = sparks.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.45f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(16f * scaleMul, 42f * scaleMul);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f * scaleMul, 1.3f * scaleMul);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.4f, 0.98f, 1.0f, 1f),
                new Color(1.0f, 0.94f, 0.65f, 1f)
            );
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 65) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.8f * scaleMul;

            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2.2f;
            renderer.velocityScale = 0.06f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (killParticleMaterial != null)
            {
                renderer.sharedMaterial = killParticleMaterial;
            }

            ps.Play();
        }
    }
}
