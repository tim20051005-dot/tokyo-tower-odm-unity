using UnityEngine;
using Project.Player;
using Project.Ragdoll;
using Project.Narrative;

namespace Project.Gameplay
{
    [RequireComponent(typeof(TwitchRagdollController))]
    public class StalkerCloneAI : MonoBehaviour
    {
        [Header("Detection")]
        [SerializeField] private float proximityDetectRange = 8.0f;
        [SerializeField] private float flashlightDetectRange = 22.0f;

        [Header("Chase & Attack")]
        [SerializeField] private float chaseSpeed = 4.6f;
        [SerializeField] private float turnSpeed = 9.0f;
        [SerializeField] private float attackRange = 1.3f;
        [SerializeField] private float attackCooldown = 2.0f;
        [SerializeField] private float attackDesyncPenalty = 30f;
        [SerializeField] private float knockbackForce = 9.0f;

        [Header("Visual Creepy Tilt")]
        [SerializeField] private float chaseHeadTiltAngle = 32f;

        private TwitchRagdollController _ragdoll;
        private ThirdPersonController _playerController;
        private ThirdPersonCamera _playerCamera;
        private Transform _headNode;

        private bool _isChasing;
        private float _nextAttackTime;

        public bool IsActiveThreat => _ragdoll != null && _ragdoll.CurrentState != RagdollState.Stage2_FullCollapse;
        public bool IsChasing => _isChasing && IsActiveThreat;

        private void Awake()
        {
            _ragdoll = GetComponent<TwitchRagdollController>();
            Transform torso = transform.Find("Torso");
            if (torso != null)
            {
                _headNode = torso.Find("Head");
            }
        }

        private void Start()
        {
            _playerController = FindFirstObjectByType<ThirdPersonController>();
            _playerCamera = FindFirstObjectByType<ThirdPersonCamera>();

            if (_ragdoll != null)
            {
                _ragdoll.SetState(RagdollState.Stage1_PartialTwitch);
            }
        }

        private void Update()
        {
            if (!IsActiveThreat)
            {
                _isChasing = false;
                return;
            }

            if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            {
                return;
            }

            if (_playerController == null)
            {
                _playerController = FindFirstObjectByType<ThirdPersonController>();
                if (_playerController == null) return;
            }

            Vector3 playerPos = _playerController.transform.position;
            Vector3 toPlayer = playerPos - transform.position;
            toPlayer.y = 0f;
            float flatDist = toPlayer.magnitude;

            if (!_isChasing)
            {
                bool nearPlayer = flatDist <= proximityDetectRange;
                bool litByFlashlight = FlashlightAndRadar.Instance != null &&
                                       FlashlightAndRadar.Instance.IsPointInFlashlightBeam(transform.position + Vector3.up * 0.45f, flashlightDetectRange);

                if (nearPlayer || litByFlashlight)
                {
                    _isChasing = true;
                }
                return;
            }

            // Chase toward player
            if (flatDist > 0.05f)
            {
                Vector3 dir = toPlayer / flatDist;
                Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);

                if (flatDist > attackRange * 0.8f)
                {
                    Vector3 nextPos = transform.position + dir * (chaseSpeed * Time.deltaTime);
                    if (Physics.Raycast(nextPos + Vector3.up * 3.0f, Vector3.down, out RaycastHit groundHit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (!groundHit.transform.IsChildOf(transform))
                        {
                            nextPos.y = groundHit.point.y + 1.0f;
                        }
                    }
                    transform.position = nextPos;
                }
            }

            // Contact penalty
            if (flatDist <= attackRange && Time.time >= _nextAttackTime)
            {
                _nextAttackTime = Time.time + attackCooldown;

                if (DesyncManager.Instance != null)
                {
                    DesyncManager.Instance.AddDesync(attackDesyncPenalty);
                }

                if (_playerCamera == null) _playerCamera = FindFirstObjectByType<ThirdPersonCamera>();
                if (_playerCamera != null)
                {
                    _playerCamera.TriggerImpactShake(0.75f, 0.45f);
                }

                Vector3 pushDir = flatDist > 0.01f ? (toPlayer / flatDist) : transform.forward;
                _playerController.ApplyKnockback(pushDir * knockbackForce);
            }
        }

        private void LateUpdate()
        {
            if (!_isChasing || !IsActiveThreat || _headNode == null) return;

            // Tilt head unnaturally while rushing the player
            _headNode.localRotation = _headNode.localRotation * Quaternion.Euler(12f, 0f, chaseHeadTiltAngle);
        }
    }
}
