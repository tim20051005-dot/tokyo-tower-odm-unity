using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ODM101Draft
{
    public class GiantEnemy : MonoBehaviour
    {
        public enum GiantState
        {
            March,
            Windup,
            Attack,
            Recover,
            Dead
        }

        public enum TargetBehavior
        {
            AttackTower,
            HuntPlayer
        }

        public static readonly List<GiantEnemy> ActiveGiants = new List<GiantEnemy>();
        private static readonly HashSet<GiantEnemy> ThreatWarningGiants = new HashSet<GiantEnemy>();
        private static readonly HashSet<GiantEnemy> SteamBlastWarningGiants = new HashSet<GiantEnemy>();
        public static bool GlobalWarmupFrozen { get; private set; }

        // Global Attack Token: at most 1 giant may windup/attack the player at any time + 2.0s grace window
        private static GiantEnemy _activePlayerAttacker;
        private static float _globalAttackGraceUntil;
        public const float GlobalPlayerAttackGraceSeconds = 2.0f;

        // Global Ambient Vocal Limiter: at most 2 giants groaning simultaneously to avoid audio mud
        private static readonly List<GiantEnemy> ActiveAmbientVocalGiants = new List<GiantEnemy>();
        public const int MaxConcurrentAmbientGroans = 2;

        public static bool HasActivePlayerThreatWarning => ThreatWarningGiants.Count > 0;
        public static bool HasActiveSteamBlastWarning => SteamBlastWarningGiants.Count > 0;

        public static void SetGlobalWarmupFrozen(bool frozen)
        {
            GlobalWarmupFrozen = frozen;
            if (frozen)
            {
                ResetGlobalCombatTokens();
            }
        }

        public static void ResetGlobalCombatTokens()
        {
            _activePlayerAttacker = null;
            _globalAttackGraceUntil = 0f;
            ThreatWarningGiants.Clear();
            SteamBlastWarningGiants.Clear();
            ActiveAmbientVocalGiants.Clear();
        }

        private static void PruneFinishedAmbientVocals()
        {
            for (int i = ActiveAmbientVocalGiants.Count - 1; i >= 0; i--)
            {
                GiantEnemy g = ActiveAmbientVocalGiants[i];
                if (g == null || !g.IsAlive || g.vocalAudioSource == null || !g.vocalAudioSource.isPlaying)
                {
                    ActiveAmbientVocalGiants.RemoveAt(i);
                }
            }
        }

        private static bool TryAcquirePlayerAttackToken(GiantEnemy requester)
        {
            if (requester == null) return false;
            if (_activePlayerAttacker != null && _activePlayerAttacker != requester && _activePlayerAttacker.IsAlive)
            {
                return false;
            }
            if (Time.time < _globalAttackGraceUntil)
            {
                return false;
            }
            _activePlayerAttacker = requester;
            return true;
        }

        private static void ReleasePlayerAttackToken(GiantEnemy owner, bool applyGraceWindow)
        {
            if (_activePlayerAttacker == owner)
            {
                _activePlayerAttacker = null;
                if (applyGraceWindow)
                {
                    _globalAttackGraceUntil = Time.time + GlobalPlayerAttackGraceSeconds;
                }
            }
        }

        [Header("Variant & Scale")]
        public bool isColossal;
        public bool isAbnormal;
        public float basePrefabHeight = 45f;

        [Header("Target & Movement")]
        public TargetBehavior targetBehavior = TargetBehavior.AttackTower;
        public Transform targetLandmark;
        public float moveSpeed = 4.0f;
        public float stopDistanceFromTarget = 38f;
        public float huntStopDistance = 26f;
        public float huntAttackRange = 40f;
        public float turnSpeed = 1.6f;

        [Header("Combat State Machine (Rebalanced +15~20% Pressure)")]
        public float meleeAttackRange = 36f;
        public float meleeDamage = 18f;
        public float windupDuration = 1.20f;
        public float attackDuration = 0.35f;
        public float recoverDuration = 1.15f;
        public float attackCooldownMin = 3.8f;
        public float attackCooldownMax = 4.7f;

        [Header("Colossal Steam Blast")]
        public float steamWindupDuration = 1.85f;
        public float steamBlastRadius = 38f;
        public float steamBlastDamage = 18f;
        public float steamBlastKnockback = 30f;
        public float steamBlastCooldownMin = 8.5f;
        public float steamBlastCooldownMax = 10.5f;

        [Header("Tower Siege Attack")]
        public float towerAttackInterval = 2.55f;
        public float towerDamageRegular = 18f;
        public float towerDamageColossal = 47f;

        [Header("Heavy Stomp Gait Animation")]
        public float strideFrequency = 1.65f;
        public float bodySwayAngle = 5.4f;
        public float bodyBobAmplitude = 0.85f;
        public float limbSwingAngle = 28f;

        [Header("Player Gaze Tracking")]
        public float stareRange = 55f;
        public float headTrackSpeed = 2.6f;
        public float maxHeadYaw = 62f;
        public float maxHeadPitch = 45f;

        [Header("Body Part References")]
        public Transform visualRoot;
        public Transform headPivot;
        public Transform leftLegPivot;
        public Transform rightLegPivot;
        public Transform leftArmPivot;
        public Transform rightArmPivot;
        public Transform leftFootMarker;
        public Transform rightFootMarker;
        public Transform faceAnchor;
        public Transform napeWeakPoint;
        public Renderer scannedFaceRenderer;
        public Renderer[] eyeRenderers;
        public Renderer[] skinRenderers;
        public Renderer[] muscleRenderers;

        [Header("VFX & Materials (HDRP/Unlit)")]
        public ParticleSystem ambientBodySteam;
        public Material steamParticleMaterial;
        public Material footDustParticleMaterial;
        public Material colossalEyeMaterial;
        public float deathDuration = 1.5f;

        [Header("3D Spatial Titan Vocal Audio")]
        public AudioSource vocalAudioSource;
        public AudioClip groanLowClip;
        public AudioClip colossalRumbleClip;
        public AudioClip roarWindupClip;
        public float ambientGroanMinInterval = 6f;
        public float ambientGroanMaxInterval = 13f;
        [Range(0f, 1f)] public float ambientGroanVolume = 0.78f;
        [Range(0f, 1f)] public float windupRoarVolume = 0.96f;

        public bool IsAlive { get; private set; } = true;
        public GiantState CurrentState { get; private set; } = GiantState.March;
        public event Action<GiantEnemy> OnKilled;

        private enum PendingAttackKind
        {
            None,
            MeleePlayer,
            ColossalSteamBlast,
            TowerSmash
        }

        private float _gaitPhase;
        private int _lastStepHalfCycle = -1;
        private Vector3 _visualBaseLocalPos;
        private Quaternion _headBaseLocalRot;
        private bool _headBaseCaptured;
        private bool _isDying;
        private Transform _playerTransform;

        private float _stateTimer;
        private float _meleeCooldownTimer;
        private float _steamCooldownTimer;
        private float _towerAttackTimer;
        private bool _attackHitApplied;
        private bool _useRightArm;
        private PendingAttackKind _pendingAttack = PendingAttackKind.None;

        private float _groundSnapTimer;
        private float _targetGroundY;
        private bool _hasTargetGroundY;
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private MaterialPropertyBlock _eyeMpb;
        private MaterialPropertyBlock _faceMpb;
        private float _ambientGroanTimer;

        private void OnEnable()
        {
            if (!ActiveGiants.Contains(this))
            {
                ActiveGiants.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveGiants.Remove(this);
            ActiveAmbientVocalGiants.Remove(this);
            if (vocalAudioSource != null) vocalAudioSource.Stop();
            ClearThreatWarnings();
            ReleasePlayerAttackToken(this, false);
        }

        private void Awake()
        {
            if (visualRoot != null) _visualBaseLocalPos = visualRoot.localPosition;
            if (headPivot != null)
            {
                _headBaseLocalRot = headPivot.localRotation;
                _headBaseCaptured = true;
            }
            _gaitPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            _lastStepHalfCycle = Mathf.FloorToInt(_gaitPhase / Mathf.PI);
            _meleeCooldownTimer = UnityEngine.Random.Range(0.4f, 1.4f);
            _steamCooldownTimer = UnityEngine.Random.Range(3.5f, 6.0f);
            _towerAttackTimer = UnityEngine.Random.Range(0.5f, 1.5f);
            _ambientGroanTimer = UnityEngine.Random.Range(1.5f, ambientGroanMaxInterval);
            _eyeMpb = new MaterialPropertyBlock();
            _faceMpb = new MaterialPropertyBlock();
            if (scannedFaceRenderer == null && faceAnchor != null)
            {
                Transform scanned = faceAnchor.Find("ScannedFace_Model");
                if (scanned != null) scannedFaceRenderer = scanned.GetComponent<Renderer>();
            }
        }

        private void Start()
        {
            if (targetLandmark == null)
            {
                GameObject realTarget = GameObject.Find("Taipei101_RealTarget");
                if (realTarget != null) targetLandmark = realTarget.transform;
                else
                {
                    GameObject t101 = GameObject.Find("Taipei101_Placeholder");
                    if (t101 != null) targetLandmark = t101.transform;
                }
            }

            if (ODMController.Instance != null) _playerTransform = ODMController.Instance.transform;
            else
            {
                GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
                if (playerGo != null) _playerTransform = playerGo.transform;
            }

            if (targetBehavior == TargetBehavior.HuntPlayer && _playerTransform != null)
            {
                FaceWorldPointImmediate(_playerTransform.position);
            }

            _targetGroundY = transform.position.y;
            _groundSnapTimer = 0.2f;
            ConfigureVocalAudioSource();
            ConfigureAmbientSteam(false);
        }

        private void ConfigureVocalAudioSource()
        {
            if (vocalAudioSource == null)
            {
                Transform host = headPivot != null ? headPivot : transform;
                vocalAudioSource = host.GetComponent<AudioSource>();
                if (vocalAudioSource == null) vocalAudioSource = host.gameObject.AddComponent<AudioSource>();
            }

            vocalAudioSource.playOnAwake = false;
            vocalAudioSource.loop = false;
            vocalAudioSource.spatialBlend = 1.0f;
            vocalAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
            vocalAudioSource.dopplerLevel = 0f;
            vocalAudioSource.minDistance = isColossal ? 55f : 25f;
            vocalAudioSource.maxDistance = isColossal ? 320f : 190f;
        }

        private void UpdateAmbientGroanAudio()
        {
            if (!IsAlive || _isDying || vocalAudioSource == null) return;
            if (CurrentState == GiantState.Windup || CurrentState == GiantState.Attack) return;

            _ambientGroanTimer -= Time.unscaledDeltaTime;
            if (_ambientGroanTimer > 0f) return;

            _ambientGroanTimer = UnityEngine.Random.Range(ambientGroanMinInterval, ambientGroanMaxInterval);

            if (vocalAudioSource.isPlaying) return;

            PruneFinishedAmbientVocals();
            if (ActiveAmbientVocalGiants.Count >= MaxConcurrentAmbientGroans)
            {
                _ambientGroanTimer = UnityEngine.Random.Range(2.5f, 4.5f);
                return;
            }

            AudioClip clip = isColossal && colossalRumbleClip != null ? colossalRumbleClip : groanLowClip;
            if (clip == null) return;

            vocalAudioSource.clip = clip;
            vocalAudioSource.pitch = isColossal
                ? UnityEngine.Random.Range(0.78f, 0.92f)
                : UnityEngine.Random.Range(0.85f, 1.12f);
            float master = ProceduralAudio.Instance != null ? ProceduralAudio.Instance.masterVolume : 0.88f;
            vocalAudioSource.volume = Mathf.Clamp01(ambientGroanVolume * master * (isColossal ? 1.12f : 0.92f));
            vocalAudioSource.Play();

            if (!ActiveAmbientVocalGiants.Contains(this))
            {
                ActiveAmbientVocalGiants.Add(this);
            }
        }

        private void PlayWindupRoar3D(Vector3 fallbackPos)
        {
            if (vocalAudioSource != null && roarWindupClip != null)
            {
                ActiveAmbientVocalGiants.Remove(this);
                vocalAudioSource.Stop();
                vocalAudioSource.clip = roarWindupClip;
                vocalAudioSource.pitch = isColossal
                    ? UnityEngine.Random.Range(0.74f, 0.86f)
                    : UnityEngine.Random.Range(0.92f, 1.08f);
                float master = ProceduralAudio.Instance != null ? ProceduralAudio.Instance.masterVolume : 0.88f;
                vocalAudioSource.volume = Mathf.Clamp01(windupRoarVolume * master * (isColossal ? 1.15f : 1.0f));
                vocalAudioSource.Play();
            }
            else
            {
                ProceduralAudio.Instance?.PlayGiantRoarWarningAt(fallbackPos, isColossal);
            }
        }

        public void ConfigureVariant(
            float targetHeightMeters,
            bool colossal,
            Color skinColor,
            Color muscleColor,
            bool abnormal = false,
            float speedMultiplier = 1f)
        {
            isColossal = colossal;
            isAbnormal = !colossal && abnormal;

            float scaleFactor = targetHeightMeters / Mathf.Max(1f, basePrefabHeight);
            transform.localScale = Vector3.one * scaleFactor;

            float heightT = Mathf.InverseLerp(50f, 70f, targetHeightMeters);
            float baseStride = colossal ? 1.15f : Mathf.Lerp(2.05f, 1.62f, heightT);
            float baseMove = colossal ? 2.8f : Mathf.Lerp(4.45f, 3.55f, heightT);

            // Slight random speed variation (caller passes ~0.92..1.08), plus faster sprint for Abnormals
            float clampedSpeedMul = Mathf.Clamp(speedMultiplier, 0.80f, 1.40f);
            float abnormalSpeedBoost = isAbnormal ? 1.22f : 1.0f;

            strideFrequency = baseStride * (isAbnormal ? 1.24f : 1.0f) * Mathf.Lerp(0.95f, 1.06f, Mathf.InverseLerp(0.85f, 1.15f, clampedSpeedMul));
            moveSpeed = baseMove * clampedSpeedMul * abnormalSpeedBoost;
            turnSpeed = colossal ? 1.35f : (isAbnormal ? 2.35f : 1.65f);
            stopDistanceFromTarget = colossal ? 54f : (isAbnormal ? 34f : 38f);
            stareRange = colossal ? 82f : (isAbnormal ? 64f : 55f);

            // Slightly stronger combat tuning (+15%~20% pressure while staying fair and clearable)
            meleeAttackRange = colossal ? 58f : (targetBehavior == TargetBehavior.HuntPlayer ? huntAttackRange : 36f);
            meleeDamage = colossal ? 29f : (isAbnormal ? 19f : 18f);
            windupDuration = colossal ? 1.45f : (isAbnormal ? 1.12f : 1.20f);
            recoverDuration = isAbnormal ? 1.05f : 1.15f;
            attackCooldownMin = isAbnormal ? 3.5f : 3.8f;
            attackCooldownMax = isAbnormal ? 4.3f : 4.7f;
            steamWindupDuration = 1.85f;
            steamBlastRadius = 38f;
            steamBlastDamage = 18f;
            steamBlastKnockback = 30f;
            steamBlastCooldownMin = 8.5f;
            steamBlastCooldownMax = 10.5f;
            towerAttackInterval = colossal ? 2.65f : (isAbnormal ? 2.25f : 2.55f);
            towerDamageRegular = isAbnormal ? 20f : 18f;
            towerDamageColossal = 47f;

            // Give Abnormals a more energetic, unsettling stride posture
            bodySwayAngle = isAbnormal ? 7.6f : 5.4f;
            bodyBobAmplitude = isAbnormal ? 1.12f : 0.85f;
            limbSwingAngle = isAbnormal ? 36f : 28f;

            ApplyToneVariation(skinRenderers, skinColor);
            ApplyToneVariation(muscleRenderers, muscleColor);

            if (colossal && colossalEyeMaterial != null && eyeRenderers != null)
            {
                for (int i = 0; i < eyeRenderers.Length; i++)
                {
                    if (eyeRenderers[i] != null) eyeRenderers[i].sharedMaterial = colossalEyeMaterial;
                }
            }

            ConfigureVocalAudioSource();
            ConfigureAmbientSteam(false);
        }

        public void SnapFeetImmediate(float groundY)
        {
            Vector3 p = transform.position;
            p.y = groundY;
            transform.position = p;
            _targetGroundY = groundY;
            _hasTargetGroundY = true;
        }

        public void FaceWorldPointImmediate(Vector3 worldPos)
        {
            Vector3 dir = worldPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
        }

        private void ApplyToneVariation(Renderer[] rends, Color baseColor)
        {
            if (rends == null || rends.Length == 0) return;
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", baseColor);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }
        }

        private void SetEyeAlertBoost(bool alerted)
        {
            if (_eyeMpb == null) _eyeMpb = new MaterialPropertyBlock();
            if (_faceMpb == null) _faceMpb = new MaterialPropertyBlock();

            if (!alerted)
            {
                if (eyeRenderers != null)
                {
                    for (int i = 0; i < eyeRenderers.Length; i++)
                    {
                        if (eyeRenderers[i] != null) eyeRenderers[i].SetPropertyBlock(null);
                    }
                }
                if (scannedFaceRenderer != null)
                {
                    scannedFaceRenderer.SetPropertyBlock(null);
                }
                return;
            }

            if (eyeRenderers != null && eyeRenderers.Length > 0)
            {
                Color glow = isColossal
                    ? new Color(1.0f, 0.08f, 0.04f, 1f) * 32f
                    : new Color(1.0f, 0.28f, 0.05f, 1f) * 26f;

                _eyeMpb.SetColor("_UnlitColor", isColossal ? new Color(1f, 0.12f, 0.06f, 1f) : new Color(1f, 0.55f, 0.10f, 1f));
                _eyeMpb.SetColor("_EmissiveColor", glow);
                for (int i = 0; i < eyeRenderers.Length; i++)
                {
                    if (eyeRenderers[i] != null) eyeRenderers[i].SetPropertyBlock(_eyeMpb);
                }
            }

            if (scannedFaceRenderer != null)
            {
                Color faceTint = isColossal
                    ? new Color(1.0f, 0.34f, 0.24f, 1f)
                    : new Color(1.0f, 0.62f, 0.52f, 1f);
                Color faceEmissive = isColossal
                    ? new Color(1.0f, 0.14f, 0.05f, 1f) * 5.0f
                    : new Color(1.0f, 0.18f, 0.06f, 1f) * 3.0f;

                _faceMpb.SetColor("_BaseColor", faceTint);
                _faceMpb.SetColor("_EmissiveColor", faceEmissive);
                scannedFaceRenderer.SetPropertyBlock(_faceMpb);
            }
        }

        private void ConfigureAmbientSteam(bool chargingBlast)
        {
            if (ambientBodySteam == null) return;

            var main = ambientBodySteam.main;
            var emission = ambientBodySteam.emission;
            float scale = transform.localScale.y;

            main.maxParticles = chargingBlast ? 75 : 50;

            if (chargingBlast)
            {
                emission.rateOverTime = 52f;
                main.startSize = new ParticleSystem.MinMaxCurve(8.5f * scale, 16f * scale);
                main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 18f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.34f, 0.08f, 0.72f),
                    new Color(1.0f, 0.62f, 0.18f, 0.58f)
                );
            }
            else if (isColossal)
            {
                emission.rateOverTime = 26f;
                main.startSize = new ParticleSystem.MinMaxCurve(6.5f * scale, 12.5f * scale);
                main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.9f, 3.0f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.95f, 0.97f, 1.0f, 0.40f),
                    new Color(0.84f, 0.88f, 0.92f, 0.26f)
                );
            }
            else
            {
                emission.rateOverTime = 14f;
                main.startSize = new ParticleSystem.MinMaxCurve(3.6f * scale, 7.0f * scale);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.4f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.94f, 0.96f, 1.0f, 0.34f),
                    new Color(0.84f, 0.88f, 0.92f, 0.22f)
                );
            }

            if (!ambientBodySteam.isPlaying) ambientBodySteam.Play();
        }

        private void Update()
        {
            if (!IsAlive || _isDying) return;

            // Play atmospheric 3D Titan groans during ReadyToStart standby & March (capped at max 2 simultaneously)
            UpdateAmbientGroanAudio();

            if (GlobalWarmupFrozen) return;

            bool matchActive = DraftGameManager.Instance == null || DraftGameManager.Instance.IsMatchActive;

            if (_meleeCooldownTimer > 0f) _meleeCooldownTimer -= Time.deltaTime;
            if (_steamCooldownTimer > 0f) _steamCooldownTimer -= Time.deltaTime;
            if (_towerAttackTimer > 0f) _towerAttackTimer -= Time.deltaTime;

            if (!matchActive)
            {
                ClearThreatWarnings();
                ReleasePlayerAttackToken(this, false);
                SetEyeAlertBoost(false);
                if (CurrentState != GiantState.March)
                {
                    CurrentState = GiantState.March;
                    _pendingAttack = PendingAttackKind.None;
                    ConfigureAmbientSteam(false);
                }
                UpdateHeavyGaitAndFootsteps(false);
                return;
            }

            switch (CurrentState)
            {
                case GiantState.March:
                    UpdateMarchState();
                    break;
                case GiantState.Windup:
                    UpdateWindupState();
                    break;
                case GiantState.Attack:
                    UpdateAttackState();
                    break;
                case GiantState.Recover:
                    UpdateRecoverState();
                    break;
            }

            UpdatePlayerGazeTracking();
            UpdateRealGroundSnapping();
        }

        private void UpdateMarchState()
        {
            // HuntPlayer mode: always face and actively pursue the player head-on, attacking on sight (respecting global Attack Token)
            if (targetBehavior == TargetBehavior.HuntPlayer && !isColossal)
            {
                bool hunterMoving = false;
                if (_playerTransform != null)
                {
                    TurnTowardWorldPoint(_playerTransform.position, turnSpeed * 2.2f);

                    float range = Mathf.Max(huntAttackRange, meleeAttackRange);
                    if (_meleeCooldownTimer <= 0f && IsPlayerWithinDistance(range, true))
                    {
                        if (TryAcquirePlayerAttackToken(this))
                        {
                            StartWindup(PendingAttackKind.MeleePlayer, windupDuration);
                            return;
                        }
                    }

                    Vector3 toPlayer = _playerTransform.position - transform.position;
                    toPlayer.y = 0f;
                    if (toPlayer.magnitude > huntStopDistance)
                    {
                        transform.position += transform.forward * (moveSpeed * Time.deltaTime);
                        hunterMoving = true;
                    }
                }

                UpdateHeavyGaitAndFootsteps(hunterMoving);
                return;
            }

            // AttackTower mode:
            // 1. Check Colossal periodic high-temp steam blast (requires global player Attack Token)
            if (isColossal && _steamCooldownTimer <= 0f && IsPlayerWithinDistance(steamBlastRadius + 6f, false))
            {
                if (TryAcquirePlayerAttackToken(this))
                {
                    StartWindup(PendingAttackKind.ColossalSteamBlast, steamWindupDuration);
                    return;
                }
            }

            // 2. Check melee player engagement (requires global player Attack Token; excludes rear nape blind spot)
            // Abnormals focus aggressively on rushing Tokyo Tower, only swatting the player when very close.
            float effectivePlayerEngageRange = isAbnormal ? meleeAttackRange * 0.78f : meleeAttackRange;
            if (_meleeCooldownTimer <= 0f && IsPlayerWithinDistance(effectivePlayerEngageRange, true))
            {
                if (TryAcquirePlayerAttackToken(this))
                {
                    StartWindup(PendingAttackKind.MeleePlayer, windupDuration);
                    return;
                }
            }

            // 3. March toward Tokyo Tower (Taipei101_RealTarget) or smash it if in siege range (not gated by player token)
            bool moving = false;
            if (targetLandmark != null)
            {
                Vector3 toTarget = targetLandmark.position - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;

                if (dist > 0.1f)
                {
                    Quaternion desiredRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, Time.deltaTime * turnSpeed);
                }

                if (dist > stopDistanceFromTarget)
                {
                    // Abnormals surge slightly faster when closing in on Tokyo Tower
                    float rushMultiplier = isAbnormal ? Mathf.Lerp(1.12f, 1.0f, Mathf.Clamp01((dist - 55f) / 110f)) : 1.0f;
                    transform.position += transform.forward * (moveSpeed * rushMultiplier * Time.deltaTime);
                    moving = true;
                }
                else if (_towerAttackTimer <= 0f)
                {
                    StartWindup(PendingAttackKind.TowerSmash, isAbnormal ? 0.62f : 0.72f);
                    return;
                }
            }

            UpdateHeavyGaitAndFootsteps(moving);
        }

        private void StartWindup(PendingAttackKind kind, float duration)
        {
            CurrentState = GiantState.Windup;
            _pendingAttack = kind;
            _stateTimer = duration;
            _attackHitApplied = false;
            _useRightArm = UnityEngine.Random.value > 0.5f;

            Vector3 soundPos = headPivot != null ? headPivot.position : transform.position + Vector3.up * (40f * transform.localScale.y);

            if (kind == PendingAttackKind.MeleePlayer)
            {
                SetEyeAlertBoost(true);
                ThreatWarningGiants.Add(this);
                PlayWindupRoar3D(soundPos);
            }
            else if (kind == PendingAttackKind.ColossalSteamBlast)
            {
                SetEyeAlertBoost(true);
                ThreatWarningGiants.Add(this);
                SteamBlastWarningGiants.Add(this);
                ConfigureAmbientSteam(true);
                PlayWindupRoar3D(soundPos);
            }
        }

        private void UpdateWindupState()
        {
            _stateTimer -= Time.deltaTime;
            float total = _pendingAttack == PendingAttackKind.ColossalSteamBlast ? steamWindupDuration
                        : (_pendingAttack == PendingAttackKind.TowerSmash ? (isAbnormal ? 0.62f : 0.72f) : windupDuration);
            float k = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.05f, total));

            // Turn gradually toward target during windup
            if (_pendingAttack == PendingAttackKind.MeleePlayer && _playerTransform != null)
            {
                TurnTowardWorldPoint(_playerTransform.position, turnSpeed * 2.1f);
            }
            else if (_pendingAttack == PendingAttackKind.TowerSmash && targetLandmark != null)
            {
                TurnTowardWorldPoint(targetLandmark.position, turnSpeed * 1.8f);
            }

            // Telegraphed windup pose
            if (_pendingAttack == PendingAttackKind.ColossalSteamBlast)
            {
                // Hunch inward then flare shoulders wide while steaming bright orange-red
                if (visualRoot != null)
                    visualRoot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -12f, k), 0f, Mathf.Sin(Time.time * 28f) * 1.4f);
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -35f, k), 0f, Mathf.Lerp(8f, 42f, k));
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -35f, k), 0f, Mathf.Lerp(-8f, -42f, k));
            }
            else
            {
                // Lean torso back and raise striking arm high overhead!
                if (visualRoot != null)
                    visualRoot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -16f, k), _useRightArm ? 14f * k : -14f * k, 0f);

                Transform strikeArm = _useRightArm ? rightArmPivot : leftArmPivot;
                Transform offArm = _useRightArm ? leftArmPivot : rightArmPivot;
                float side = _useRightArm ? -1f : 1f;
                if (strikeArm != null) strikeArm.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -135f, k), 0f, side * Mathf.Lerp(8f, 34f, k));
                if (offArm != null) offArm.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -25f, k), 0f, -side * 16f);
            }

            if (_stateTimer <= 0f)
            {
                CurrentState = GiantState.Attack;
                _stateTimer = _pendingAttack == PendingAttackKind.ColossalSteamBlast ? 0.55f : attackDuration;
                _attackHitApplied = false;
            }
        }

        private void UpdateAttackState()
        {
            _stateTimer -= Time.deltaTime;
            float total = _pendingAttack == PendingAttackKind.ColossalSteamBlast ? 0.55f : attackDuration;
            float k = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.05f, total));

            if (_pendingAttack == PendingAttackKind.ColossalSteamBlast)
            {
                if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(Mathf.Lerp(-12f, 16f, k), 0f, 0f);
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(15f, 0f, 68f);
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(15f, 0f, -68f);

                if (!_attackHitApplied && k >= 0.15f)
                {
                    _attackHitApplied = true;
                    ExecuteColossalSteamBlast();
                }
            }
            else
            {
                // Violent downward/horizontal arm slam
                if (visualRoot != null)
                    visualRoot.localRotation = Quaternion.Euler(Mathf.Lerp(-16f, 22f, k), _useRightArm ? Mathf.Lerp(14f, -22f, k) : Mathf.Lerp(-14f, 22f, k), 0f);

                Transform strikeArm = _useRightArm ? rightArmPivot : leftArmPivot;
                float side = _useRightArm ? -1f : 1f;
                if (strikeArm != null)
                {
                    strikeArm.localRotation = Quaternion.Euler(Mathf.Lerp(-135f, 48f, k), side * Mathf.Lerp(0f, 45f, k), side * Mathf.Lerp(34f, -20f, k));
                }

                if (!_attackHitApplied && k >= 0.45f)
                {
                    _attackHitApplied = true;
                    if (_pendingAttack == PendingAttackKind.MeleePlayer) ExecuteMeleePlayerHitCheck();
                    else if (_pendingAttack == PendingAttackKind.TowerSmash) ExecuteTowerSmash();
                }
            }

            if (_stateTimer <= 0f)
            {
                ClearThreatWarnings();
                SetEyeAlertBoost(false);
                if (_pendingAttack == PendingAttackKind.ColossalSteamBlast)
                {
                    ConfigureAmbientSteam(false);
                    _steamCooldownTimer = UnityEngine.Random.Range(steamBlastCooldownMin, steamBlastCooldownMax);
                    ReleasePlayerAttackToken(this, true);
                }
                else if (_pendingAttack == PendingAttackKind.MeleePlayer)
                {
                    _meleeCooldownTimer = UnityEngine.Random.Range(attackCooldownMin, attackCooldownMax);
                    ReleasePlayerAttackToken(this, true);
                }
                else if (_pendingAttack == PendingAttackKind.TowerSmash)
                {
                    _towerAttackTimer = towerAttackInterval;
                }

                CurrentState = GiantState.Recover;
                _stateTimer = recoverDuration;
            }
        }

        private void UpdateRecoverState()
        {
            _stateTimer -= Time.deltaTime;
            float k = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.05f, recoverDuration));

            if (visualRoot != null) visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, Quaternion.identity, Time.deltaTime * 4f);
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Slerp(leftArmPivot.localRotation, Quaternion.Euler(0f, 0f, 8f), Time.deltaTime * 4f);
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Slerp(rightArmPivot.localRotation, Quaternion.Euler(0f, 0f, -8f), Time.deltaTime * 4f);

            if (_stateTimer <= 0f)
            {
                _pendingAttack = PendingAttackKind.None;
                CurrentState = GiantState.March;
            }
        }

        private void ExecuteMeleePlayerHitCheck()
        {
            Vector3 strikeOrigin = transform.position + Vector3.up * (28f * transform.localScale.y) + transform.forward * (8f * transform.localScale.z);
            ProceduralAudio.Instance?.PlayGiantFootstepAt(strikeOrigin, isColossal ? 1.4f : 0.9f);
            ODMController.Instance?.TriggerFootstepShake(strikeOrigin, isColossal ? 1.8f : 0.9f);

            if (_playerTransform == null || PlayerHealth.Instance == null) return;

            float hitRadius = meleeAttackRange + 3f;
            if (IsPlayerWithinDistance(hitRadius, true))
            {
                float kb = isColossal ? 26f : 20f;
                PlayerHealth.Instance.TakeDamage(meleeDamage, transform.position + Vector3.up * (25f * transform.localScale.y), kb);
            }
        }

        private void ExecuteColossalSteamBlast()
        {
            Vector3 blastCenter = transform.position + Vector3.up * (28f * transform.localScale.y);
            ProceduralAudio.Instance?.PlayColossalSteamBlastAt(blastCenter);
            ODMController.Instance?.TriggerFootstepShake(blastCenter, 2.6f);
            SpawnColossalBlastShockwaveVfx(blastCenter);

            if (_playerTransform != null && PlayerHealth.Instance != null)
            {
                float dist = Vector3.Distance(_playerTransform.position, blastCenter);
                float horizontalDist = Vector3.Distance(
                    new Vector3(_playerTransform.position.x, 0f, _playerTransform.position.z),
                    new Vector3(transform.position.x, 0f, transform.position.z));

                if (dist <= steamBlastRadius + 8f || horizontalDist <= steamBlastRadius)
                {
                    PlayerHealth.Instance.TakeDamage(steamBlastDamage, blastCenter, steamBlastKnockback);
                }
            }
        }

        private void ExecuteTowerSmash()
        {
            float dmg = isColossal ? towerDamageColossal : towerDamageRegular;
            Vector3 impactPos = targetLandmark != null ? targetLandmark.position : transform.position + transform.forward * 20f;

            ProceduralAudio.Instance?.PlayGiantFootstepAt(impactPos, isColossal ? 1.6f : 1.05f);
            ODMController.Instance?.TriggerTowerImpactShake(isColossal ? 1.45f : 0.85f);
            SpawnFootstepDust(new Vector3(impactPos.x, transform.position.y + 1f, impactPos.z), isColossal ? 2.1f : 1.2f);

            DraftGameManager.Instance?.DamageTower(dmg);
        }

        private bool IsPlayerWithinDistance(float maxRange, bool excludeRearNapeBlindSpot)
        {
            if (_playerTransform == null) return false;
            if (PlayerHealth.Instance != null && !PlayerHealth.Instance.IsAlive) return false;

            Vector3 torsoCenter = transform.position + Vector3.up * (26f * transform.localScale.y);
            float dist3D = Vector3.Distance(_playerTransform.position, torsoCenter);
            float distHoriz = Vector3.Distance(
                new Vector3(_playerTransform.position.x, 0f, _playerTransform.position.z),
                new Vector3(transform.position.x, 0f, transform.position.z));

            if (dist3D > maxRange && distHoriz > maxRange) return false;

            if (excludeRearNapeBlindSpot)
            {
                Vector3 toPlayerFlat = _playerTransform.position - transform.position;
                toPlayerFlat.y = 0f;
                if (toPlayerFlat.sqrMagnitude > 0.1f)
                {
                    float dot = Vector3.Dot(transform.forward, toPlayerFlat.normalized);
                    // Rear 75-degree cone behind the nape is safe blind spot!
                    if (dot < -0.25f) return false;
                }
            }

            return true;
        }

        private void TurnTowardWorldPoint(Vector3 worldPos, float speed)
        {
            Vector3 dir = worldPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.05f)
            {
                Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * speed);
            }
        }

        private void ClearThreatWarnings()
        {
            ThreatWarningGiants.Remove(this);
            SteamBlastWarningGiants.Remove(this);
        }

        private void UpdateHeavyGaitAndFootsteps(bool moving)
        {
            float speedScale = moving ? 1f : 0.18f;
            _gaitPhase += Time.deltaTime * strideFrequency * (moving ? 1f : 0.5f);

            float sin = Mathf.Sin(_gaitPhase);
            float stompLift = Mathf.Pow(Mathf.Abs(sin), 0.72f);

            if (visualRoot != null)
            {
                float swayZ = sin * bodySwayAngle * speedScale;
                float bobY = stompLift * bodyBobAmplitude * speedScale;
                float forwardLean = moving ? (isColossal ? 4.5f : (isAbnormal ? 11.5f : 5.5f)) : 0f;
                float abnormalYaw = (moving && isAbnormal) ? Mathf.Sin(_gaitPhase * 0.5f) * 6.5f : 0f;
                visualRoot.localPosition = _visualBaseLocalPos + new Vector3(0f, bobY, 0f);
                visualRoot.localRotation = Quaternion.Euler(forwardLean, abnormalYaw, swayZ);
            }

            float legAngle = sin * limbSwingAngle * speedScale;
            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(legAngle, 0f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(-legAngle, 0f, 0f);

            float armAngle = -sin * (limbSwingAngle * 0.75f) * speedScale;
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(armAngle, 0f, 8f);
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(-armAngle, 0f, -8f);

            if (moving)
            {
                int currentHalfCycle = Mathf.FloorToInt(_gaitPhase / Mathf.PI);
                if (currentHalfCycle != _lastStepHalfCycle)
                {
                    _lastStepHalfCycle = currentHalfCycle;
                    bool isLeftFoot = (currentHalfCycle % 2) == 0;
                    TriggerFootstepImpact(isLeftFoot);
                }
            }
        }

        private void TriggerFootstepImpact(bool isLeftFoot)
        {
            Transform footRef = isLeftFoot ? leftFootMarker : rightFootMarker;
            Vector3 footWorld = footRef != null
                ? new Vector3(footRef.position.x, transform.position.y + 0.35f, footRef.position.z)
                : transform.position + transform.right * (isLeftFoot ? -3.2f : 3.2f) * transform.localScale.x + Vector3.up * 0.35f;

            float scaleWeight = isColossal ? 2.35f : Mathf.Lerp(0.95f, 1.35f, Mathf.InverseLerp(1.1f, 1.55f, transform.localScale.y));

            SpawnFootstepDust(footWorld, scaleWeight);
            ProceduralAudio.Instance?.PlayGiantFootstepAt(footWorld, isColossal ? 1.55f : 1.0f);
            ODMController.Instance?.TriggerFootstepShake(footWorld, scaleWeight);
        }

        private void UpdatePlayerGazeTracking()
        {
            if (headPivot == null || !_headBaseCaptured) return;
            if (_playerTransform == null && ODMController.Instance != null) _playerTransform = ODMController.Instance.transform;

            Quaternion targetLocalRot = _headBaseLocalRot;
            if (_playerTransform != null)
            {
                Vector3 headWorld = headPivot.position;
                Vector3 toPlayer = _playerTransform.position - headWorld;
                float dist = toPlayer.magnitude;

                if (dist > 1f && dist <= stareRange)
                {
                    Vector3 flatToPlayer = new Vector3(toPlayer.x, 0f, toPlayer.z).normalized;
                    if (Vector3.Dot(transform.forward, flatToPlayer) > -0.15f)
                    {
                        Transform parentT = headPivot.parent != null ? headPivot.parent : transform;
                        Vector3 localDir = parentT.InverseTransformDirection(toPlayer.normalized);
                        float yaw = Mathf.Clamp(Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg, -maxHeadYaw, maxHeadYaw);
                        float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localDir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg, -maxHeadPitch, maxHeadPitch);
                        targetLocalRot = _headBaseLocalRot * Quaternion.Euler(pitch, yaw, 0f);
                    }
                }
            }

            headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, targetLocalRot, Time.deltaTime * headTrackSpeed);
        }

        private void UpdateRealGroundSnapping()
        {
            _groundSnapTimer -= Time.deltaTime;
            if (_groundSnapTimer <= 0f)
            {
                _groundSnapTimer = 0.4f;
                Vector3 rayOrigin = new Vector3(transform.position.x, Mathf.Max(transform.position.y + 35f, 60f), transform.position.z);
                int count = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, _groundHits, 140f, ~0, QueryTriggerInteraction.Ignore);

                float bestGroundY = float.MaxValue;
                bool found = false;

                for (int i = 0; i < count; i++)
                {
                    Collider c = _groundHits[i].collider;
                    if (c == null) continue;
                    if (c.transform.IsChildOf(transform)) continue;
                    if (c.gameObject.name == "OSM_CityGround")
                    {
                        bestGroundY = _groundHits[i].point.y;
                        found = true;
                        break;
                    }
                    if (c.gameObject.name == "SafetyGround_Collider") continue;
                    if (c.CompareTag("Player") || c.CompareTag("WeakPoint")) continue;
                    if (c.GetComponentInParent<GiantEnemy>() != null) continue;

                    float hy = _groundHits[i].point.y;
                    if (hy >= -18f && hy <= 24f && hy < bestGroundY)
                    {
                        bestGroundY = hy;
                        found = true;
                    }
                }

                if (found)
                {
                    _targetGroundY = bestGroundY;
                    _hasTargetGroundY = true;
                }
            }

            if (_hasTargetGroundY)
            {
                Vector3 pos = transform.position;
                pos.y = Mathf.Lerp(pos.y, _targetGroundY, Time.deltaTime * 4.0f);
                transform.position = pos;
            }
        }

        public void Kill()
        {
            if (!IsAlive || _isDying || GlobalWarmupFrozen) return;
            IsAlive = false;
            _isDying = true;
            CurrentState = GiantState.Dead;
            _pendingAttack = PendingAttackKind.None;

            // Immediately stop 3D vocal audio, cancel threat warnings, release attack token (+2s grace), and reset eye glow
            ActiveAmbientVocalGiants.Remove(this);
            if (vocalAudioSource != null) vocalAudioSource.Stop();
            ClearThreatWarnings();
            ReleasePlayerAttackToken(this, true);
            SetEyeAlertBoost(false);

            if (napeWeakPoint != null) napeWeakPoint.gameObject.SetActive(false);
            if (ambientBodySteam != null) ambientBodySteam.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            Collider[] cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;

            SpawnDeathSteamBurst();
            OnKilled?.Invoke(this);
            StartCoroutine(FallAndDissolveRoutine());
        }

        private void SpawnColossalBlastShockwaveVfx(Vector3 worldPos)
        {
            GameObject fxGo = new GameObject("ColossalSteamBlast_VFX");
            fxGo.transform.position = worldPos;

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.8f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(26f, 52f);
            main.startSize = new ParticleSystem.MinMaxCurve(18f, 34f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.48f, 0.16f, 0.82f),
                new Color(1.0f, 0.92f, 0.82f, 0.72f)
            );
            main.gravityModifier = -0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.maxParticles = 90;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 80) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 12f;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.55f, 0.22f), 0f), new GradientColorKey(new Color(0.95f, 0.96f, 0.98f), 0.45f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = new ParticleSystem.MinMaxGradient(g);

            var rend = fxGo.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            if (steamParticleMaterial != null) rend.sharedMaterial = steamParticleMaterial;

            ps.Play();
            Destroy(fxGo, 2.6f);
        }

        private void SpawnFootstepDust(Vector3 worldPos, float scaleWeight)
        {
            GameObject fxGo = new GameObject("FootstepDust_VFX");
            fxGo.transform.position = worldPos;

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            int burstCount = isColossal ? 36 : 18;
            float sizeScale = Mathf.Clamp(scaleWeight, 0.9f, 2.4f);

            var main = ps.main;
            main.duration = 0.4f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f * sizeScale, 12f * sizeScale);
            main.startSize = new ParticleSystem.MinMaxCurve(4.5f * sizeScale, 9.0f * sizeScale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.62f, 0.58f, 0.52f, 0.56f),
                new Color(0.45f, 0.43f, 0.40f, 0.40f)
            );
            main.gravityModifier = -0.08f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.maxParticles = burstCount + 8;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 78f;
            shape.radius = 2.6f * sizeScale;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.4f, 1.15f), new Keyframe(1f, 1.75f)));

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.65f, 0.60f, 0.55f), 0f), new GradientColorKey(new Color(0.45f, 0.44f, 0.42f), 1f) },
                new[] { new GradientAlphaKey(0.62f, 0f), new GradientAlphaKey(0.32f, 0.55f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = new ParticleSystem.MinMaxGradient(g);

            var rend = fxGo.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            Material mat = footDustParticleMaterial != null ? footDustParticleMaterial : steamParticleMaterial;
            if (mat != null) rend.sharedMaterial = mat;

            ps.Play();
            Destroy(fxGo, 2.4f);
        }

        private void SpawnDeathSteamBurst()
        {
            float scale = transform.localScale.y;
            Vector3 napePos = napeWeakPoint != null ? napeWeakPoint.position : transform.position + Vector3.up * (39f * scale);
            Vector3 torsoPos = transform.position + Vector3.up * (26f * scale);

            CreateSteamEmitter(napePos, isColossal ? 80 : 55, 5.5f * scale, 16f * scale, 2.2f);
            CreateSteamEmitter(torsoPos, isColossal ? 90 : 65, 9.0f * scale, 14f * scale, 2.5f);
        }

        private void CreateSteamEmitter(Vector3 worldPos, int burstCount, float shapeRadius, float startSize, float lifetime)
        {
            GameObject fxGo = new GameObject("GiantSteam_VFX");
            fxGo.transform.position = worldPos;

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 19f);
            main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.65f, startSize * 1.25f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.96f, 0.98f, 1.0f, 0.80f),
                new Color(0.84f, 0.88f, 0.92f, 0.60f)
            );
            main.gravityModifier = -0.38f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.maxParticles = burstCount + 12;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = shapeRadius;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.35f, 1.15f), new Keyframe(1f, 1.95f)));

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.9f, 0.93f, 0.96f), 1f) },
                new[] { new GradientAlphaKey(0.80f, 0f), new GradientAlphaKey(0.50f, 0.45f), new GradientAlphaKey(0f, 1f) }
            );
            colorOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = fxGo.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (steamParticleMaterial != null) renderer.sharedMaterial = steamParticleMaterial;

            ps.Play();
            Destroy(fxGo, lifetime + 1.2f);
        }

        private IEnumerator FallAndDissolveRoutine()
        {
            Quaternion startRot = transform.rotation;
            Quaternion fallRot = startRot * Quaternion.Euler(-86f, 0f, UnityEngine.Random.Range(-10f, 10f));
            Vector3 startScale = transform.localScale;
            Vector3 startPos = transform.position;

            float elapsed = 0f;
            while (elapsed < deathDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / deathDuration);
                float fallEase = t * t;
                transform.rotation = Quaternion.Slerp(startRot, fallRot, Mathf.Clamp01(fallEase * 1.35f));

                if (t > 0.45f)
                {
                    float dissolveT = (t - 0.45f) / 0.55f;
                    float scaleFactor = Mathf.Lerp(1f, 0.04f, dissolveT * dissolveT);
                    transform.localScale = startScale * scaleFactor;
                    transform.position = startPos + Vector3.down * (dissolveT * 4.5f);
                }

                yield return null;
            }

            Destroy(gameObject);
        }
    }
}
