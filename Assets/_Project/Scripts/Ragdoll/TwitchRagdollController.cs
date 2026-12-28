using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Project.Ragdoll
{
    public enum RagdollState
    {
        Normal,
        Stage1_PartialTwitch,
        Stage2_FullCollapse
    }

    public class TwitchRagdollController : MonoBehaviour
    {
        [Header("State")]
        [SerializeField] private RagdollState currentState = RagdollState.Normal;
        public RagdollState CurrentState => currentState;

        [Header("Ragdoll References")]
        public List<Rigidbody> ragdollBodies = new List<Rigidbody>();
        public List<Transform> stage1TwitchNodes = new List<Transform>();

        [Header("Stage 1: Partial Twitch Settings")]
        [SerializeField] private float stage1MinInterval = 0.2f;
        [SerializeField] private float stage1MaxInterval = 1.0f;
        [SerializeField] private float stage1MinBurstDuration = 0.08f;
        [SerializeField] private float stage1MaxBurstDuration = 0.22f;
        [SerializeField] private float stage1MaxAngle = 22f;
        [SerializeField] private float stage1JitterFrequency = 45f;

        [Header("Stage 2: Full Collapse Settings")]
        [SerializeField] private float stage2MinInterval = 0.15f;
        [SerializeField] private float stage2MaxInterval = 0.5f;
        [SerializeField] private float stage2TorqueStrength = 12f;
        [SerializeField] private float stage2ImpulseStrength = 1.8f;

        private struct InitialPose
        {
            public Transform transform;
            public Vector3 localPosition;
            public Quaternion localRotation;
        }

        private class NodeTwitchState
        {
            public Transform node;
            public Quaternion baseLocalRotation;
            public float nextTriggerTime;
            public float burstEndTime;
            public Vector3 burstAxis;
            public float burstAmplitude;
            public float noiseSeed;
        }

        private readonly List<InitialPose> _initialPoses = new List<InitialPose>();
        private readonly List<NodeTwitchState> _twitchStates = new List<NodeTwitchState>();
        private Coroutine _stage2Coroutine;
        private bool _posesRecorded;

        private void Awake()
        {
            AutoCollectIfEmpty();
            RecordInitialPoses();
            ApplyState(currentState, true);
        }

        private void OnDisable()
        {
            StopStage2Coroutine();
        }

        private void AutoCollectIfEmpty()
        {
            if (ragdollBodies.Count == 0)
            {
                ragdollBodies.AddRange(GetComponentsInChildren<Rigidbody>(true));
            }
        }

        public void RecordInitialPoses()
        {
            _initialPoses.Clear();
            HashSet<Transform> seen = new HashSet<Transform>();

            for (int i = 0; i < ragdollBodies.Count; i++)
            {
                if (ragdollBodies[i] == null) continue;
                Transform t = ragdollBodies[i].transform;
                if (seen.Add(t))
                {
                    _initialPoses.Add(new InitialPose
                    {
                        transform = t,
                        localPosition = t.localPosition,
                        localRotation = t.localRotation
                    });
                }
            }

            _twitchStates.Clear();
            for (int i = 0; i < stage1TwitchNodes.Count; i++)
            {
                Transform node = stage1TwitchNodes[i];
                if (node == null) continue;
                _twitchStates.Add(new NodeTwitchState
                {
                    node = node,
                    baseLocalRotation = node.localRotation,
                    nextTriggerTime = Time.time + Random.Range(stage1MinInterval, stage1MaxInterval),
                    burstEndTime = 0f,
                    burstAxis = Vector3.up,
                    burstAmplitude = 0f,
                    noiseSeed = Random.Range(0f, 1000f)
                });
            }

            _posesRecorded = true;
        }

        public void SetState(RagdollState newState)
        {
            if (currentState == newState && _posesRecorded) return;
            ApplyState(newState, false);
        }

        public void ResetRagdoll()
        {
            ApplyState(RagdollState.Normal, true);
        }

        private void ApplyState(RagdollState newState, bool forceRestorePose)
        {
            if (!_posesRecorded)
            {
                RecordInitialPoses();
            }

            bool wasCollapsed = currentState == RagdollState.Stage2_FullCollapse;
            currentState = newState;
            StopStage2Coroutine();

            switch (newState)
            {
                case RagdollState.Normal:
                    SetKinematic(true);
                    RestoreInitialPoses();
                    break;

                case RagdollState.Stage1_PartialTwitch:
                    SetKinematic(true);
                    if (wasCollapsed || forceRestorePose)
                    {
                        RestoreInitialPoses();
                    }
                    ResetStage1Timers();
                    break;

                case RagdollState.Stage2_FullCollapse:
                    SetKinematic(false);
                    _stage2Coroutine = StartCoroutine(Stage2TwitchRoutine());
                    break;
            }
        }

        private void LateUpdate()
        {
            if (currentState != RagdollState.Stage1_PartialTwitch) return;

            float now = Time.time;
            for (int i = 0; i < _twitchStates.Count; i++)
            {
                NodeTwitchState state = _twitchStates[i];
                if (state.node == null) continue;

                if (now >= state.nextTriggerTime)
                {
                    float duration = Random.Range(stage1MinBurstDuration, stage1MaxBurstDuration);
                    state.burstEndTime = now + duration;
                    state.nextTriggerTime = state.burstEndTime + Random.Range(stage1MinInterval, stage1MaxInterval);
                    state.burstAxis = Random.onUnitSphere;
                    state.burstAmplitude = Random.Range(stage1MaxAngle * 0.45f, stage1MaxAngle);
                    state.noiseSeed = Random.Range(0f, 1000f);
                }

                if (now < state.burstEndTime)
                {
                    float hfWave = Mathf.Sin((now + state.noiseSeed) * stage1JitterFrequency * Mathf.PI * 2f);
                    float noise = (Mathf.PerlinNoise(now * stage1JitterFrequency, state.noiseSeed) - 0.5f) * 2f;
                    float angle = state.burstAmplitude * (0.65f * hfWave + 0.35f * noise);
                    Quaternion twitchOffset = Quaternion.AngleAxis(angle, state.burstAxis);
                    state.node.localRotation = state.baseLocalRotation * twitchOffset;
                }
                else
                {
                    state.node.localRotation = state.baseLocalRotation;
                }
            }
        }

        private IEnumerator Stage2TwitchRoutine()
        {
            while (currentState == RagdollState.Stage2_FullCollapse)
            {
                float wait = Random.Range(stage2MinInterval, stage2MaxInterval);
                yield return new WaitForSeconds(wait);

                if (ragdollBodies.Count == 0) continue;

                int pickCount = Random.Range(1, 3);
                for (int i = 0; i < pickCount; i++)
                {
                    Rigidbody rb = ragdollBodies[Random.Range(0, ragdollBodies.Count)];
                    if (rb == null || rb.isKinematic) continue;

                    Vector3 randomTorque = Random.onUnitSphere * Random.Range(stage2TorqueStrength * 0.5f, stage2TorqueStrength);
                    Vector3 randomForce = Random.onUnitSphere * Random.Range(stage2ImpulseStrength * 0.4f, stage2ImpulseStrength);

                    rb.AddTorque(randomTorque, ForceMode.Impulse);
                    rb.AddForce(randomForce, ForceMode.Impulse);
                }
            }
        }

        private void SetKinematic(bool kinematic)
        {
            for (int i = 0; i < ragdollBodies.Count; i++)
            {
                Rigidbody rb = ragdollBodies[i];
                if (rb == null) continue;

                if (kinematic && !rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = kinematic;
            }
        }

        private void RestoreInitialPoses()
        {
            for (int i = 0; i < _initialPoses.Count; i++)
            {
                InitialPose pose = _initialPoses[i];
                if (pose.transform == null) continue;
                pose.transform.localPosition = pose.localPosition;
                pose.transform.localRotation = pose.localRotation;
            }
        }

        private void ResetStage1Timers()
        {
            float now = Time.time;
            for (int i = 0; i < _twitchStates.Count; i++)
            {
                _twitchStates[i].burstEndTime = 0f;
                _twitchStates[i].nextTriggerTime = now + Random.Range(0.05f, stage1MaxInterval * 0.6f);
            }
        }

        private void StopStage2Coroutine()
        {
            if (_stage2Coroutine != null)
            {
                StopCoroutine(_stage2Coroutine);
                _stage2Coroutine = null;
            }
        }
    }
}
