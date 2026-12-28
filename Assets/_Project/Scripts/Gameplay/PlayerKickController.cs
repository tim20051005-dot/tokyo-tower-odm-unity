using System.Collections;
using UnityEngine;
using Project.Player;
using Project.Ragdoll;
using Project.Narrative;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Gameplay
{
    public class PlayerKickController : MonoBehaviour
    {
        [Header("Kick Parameters")]
        [SerializeField] private float kickRange = 2.8f;
        [SerializeField] private float kickHalfAngle = 55f;
        [SerializeField] private float kickCooldown = 1.2f;
        [SerializeField] private float launchForwardSpeed = 13.5f;
        [SerializeField] private float launchUpwardSpeed = 5.8f;
        [SerializeField] private float launchTorque = 16.0f;

        [Header("Hit Feel")]
        [SerializeField] private float hitStopDuration = 0.055f;
        [SerializeField] private float hitShakeIntensity = 0.35f;
        [SerializeField] private float hitShakeDuration = 0.24f;

        private ThirdPersonCamera _playerCamera;
        private AudioSource _sfxSource;
        private AudioClip _kickThudClip;
        private float _nextKickTime;
        private bool _isInHitStop;

        public float CooldownRemaining => Mathf.Max(0f, _nextKickTime - Time.time);
        public bool IsReady => Time.time >= _nextKickTime;

        private void Awake()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;
            CreateProceduralThudClip();
        }

        private void Start()
        {
            _playerCamera = FindFirstObjectByType<ThirdPersonCamera>();
        }

        private void Update()
        {
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return;
            if (!IsReady) return;

            if (WasKickPressed())
            {
                PerformKick();
            }
        }

        private void PerformKick()
        {
            _nextKickTime = Time.time + kickCooldown;

            Vector3 origin = transform.position + Vector3.up * 0.9f;
            Vector3 forward = transform.forward;
            if (_playerCamera != null)
            {
                Vector3 camFwd = _playerCamera.transform.forward;
                camFwd.y = 0f;
                if (camFwd.sqrMagnitude > 0.01f)
                {
                    forward = camFwd.normalized;
                    transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                }
            }

            TwitchRagdollController[] allRagdolls = FindObjectsByType<TwitchRagdollController>(FindObjectsSortMode.None);
            bool hitAny = false;

            for (int i = 0; i < allRagdolls.Length; i++)
            {
                TwitchRagdollController ragdoll = allRagdolls[i];
                if (ragdoll == null) continue;

                // Evaluate torso or root position
                Transform evalTarget = (ragdoll.ragdollBodies != null && ragdoll.ragdollBodies.Count > 0 && ragdoll.ragdollBodies[0] != null)
                    ? ragdoll.ragdollBodies[0].transform
                    : ragdoll.transform;

                Vector3 toTarget = evalTarget.position - origin;
                Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
                float dist = flatToTarget.magnitude;

                if (dist > kickRange) continue;

                float angle = dist > 0.05f ? Vector3.Angle(forward, flatToTarget / dist) : 0f;
                if (angle > kickHalfAngle && dist > 1.0f) continue;

                hitAny = true;
                LaunchRagdoll(ragdoll, forward);
            }

            if (hitAny)
            {
                if (_kickThudClip != null)
                {
                    _sfxSource.PlayOneShot(_kickThudClip, 0.7f);
                }
                if (_playerCamera != null)
                {
                    _playerCamera.TriggerImpactShake(hitShakeIntensity, hitShakeDuration);
                }
                if (!_isInHitStop)
                {
                    StartCoroutine(HitStopRoutine());
                }
            }
            else if (_playerCamera != null)
            {
                // Subtle whiff feedback
                _playerCamera.TriggerImpactShake(0.08f, 0.10f);
            }
        }

        private void LaunchRagdoll(TwitchRagdollController ragdoll, Vector3 kickForward)
        {
            ragdoll.SetState(RagdollState.Stage2_FullCollapse);

            Vector3 impulseVel = kickForward.normalized * launchForwardSpeed + Vector3.up * launchUpwardSpeed;
            if (ragdoll.ragdollBodies == null) return;

            for (int i = 0; i < ragdoll.ragdollBodies.Count; i++)
            {
                Rigidbody rb = ragdoll.ragdollBodies[i];
                if (rb == null || rb.isKinematic) continue;

                float weight = (i == 0) ? 1.0f : 0.72f;
                rb.AddForce(impulseVel * weight, ForceMode.VelocityChange);

                if (i == 0)
                {
                    rb.AddTorque(Random.onUnitSphere * launchTorque, ForceMode.VelocityChange);
                }
            }
        }

        private IEnumerator HitStopRoutine()
        {
            _isInHitStop = true;
            float prevScale = Time.timeScale;
            Time.timeScale = 0.08f;
            yield return new WaitForSecondsRealtime(hitStopDuration);
            Time.timeScale = prevScale > 0f ? prevScale : 1f;
            _isInHitStop = false;
        }

        private void CreateProceduralThudClip()
        {
            int sampleRate = 44100;
            float duration = 0.14f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float norm = (float)i / count;
                float freq = Mathf.Lerp(150f, 42f, norm);
                float env = Mathf.Pow(1f - norm, 2.2f);
                float noise = (Random.value * 2f - 1f) * 0.25f * Mathf.Pow(1f - norm, 4f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.8f + noise) * env;
            }

            _kickThudClip = AudioClip.Create("ProceduralKickThud", count, 1, sampleRate, false);
            _kickThudClip.SetData(data, 0);
        }

        private bool WasKickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.F);
#endif
        }
    }
}
