using System.Collections.Generic;
using UnityEngine;
using Project.Narrative;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Gameplay
{
    public class FlashlightAndRadar : MonoBehaviour
    {
        public static FlashlightAndRadar Instance { get; private set; }

        [Header("Flashlight")]
        public Light flashlightLight;
        [SerializeField] private bool startFlashlightOn = true;

        [Header("Data Recorders")]
        public List<DataRecorderItem> recorders = new List<DataRecorderItem>();

        [Header("Final Objective Beacon")]
        public Light beaconRedLight;
        public Renderer beaconBulbRenderer;

        [Header("Radar Settings")]
        [SerializeField] private float maxRadarRange = 38f;
        [SerializeField] private float minBeepInterval = 0.16f;
        [SerializeField] private float maxBeepInterval = 1.45f;
        [SerializeField] private float beepVolume = 0.28f;

        public bool IsFlashlightOn { get; private set; }
        public int CollectedCount { get; private set; }
        public int TotalRecorders => recorders.Count;
        public float NearestRecorderDistance { get; private set; } = -1f;
        public float RadarSignalStrength { get; private set; }
        public bool AllRecordersCollected => TotalRecorders > 0 && CollectedCount >= TotalRecorders;

        private AudioSource _radarAudioSource;
        private AudioClip _beepClip;
        private float _nextBeepTime;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            CreateProceduralBeepClip();
            _radarAudioSource = gameObject.AddComponent<AudioSource>();
            _radarAudioSource.playOnAwake = false;
            _radarAudioSource.spatialBlend = 0f;
            _radarAudioSource.volume = beepVolume;
        }

        private void Start()
        {
            if (recorders.Count == 0)
            {
                recorders.AddRange(FindObjectsByType<DataRecorderItem>(FindObjectsSortMode.None));
            }

            SetFlashlight(startFlashlightOn);
            SetBeaconActive(false);
        }

        private void Update()
        {
            bool inDialogue = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;

            if (!inDialogue && WasFlashlightTogglePressed())
            {
                SetFlashlight(!IsFlashlightOn);
            }

            UpdateRadar(inDialogue);
        }

        public void SetFlashlight(bool on)
        {
            IsFlashlightOn = on;
            if (flashlightLight != null)
            {
                flashlightLight.enabled = on;
            }
        }

        public bool IsPointInFlashlightBeam(Vector3 targetWorldPos, float maxDetectRange = 22f)
        {
            if (!IsFlashlightOn || flashlightLight == null) return false;

            Transform lightTr = flashlightLight.transform;
            Vector3 toTarget = targetWorldPos - lightTr.position;
            float dist = toTarget.magnitude;
            if (dist > maxDetectRange || dist < 0.1f) return false;

            float angle = Vector3.Angle(lightTr.forward, toTarget / dist);
            float halfCone = flashlightLight.spotAngle * 0.52f;
            return angle <= halfCone;
        }

        public void OnRecorderCollected(DataRecorderItem item)
        {
            CollectedCount = 0;
            for (int i = 0; i < recorders.Count; i++)
            {
                if (recorders[i] != null && recorders[i].IsCollected)
                {
                    CollectedCount++;
                }
            }

            Debug.Log($"[FlashlightAndRadar] Recorder collected: {CollectedCount} / {TotalRecorders}");

            if (AllRecordersCollected)
            {
                ActivateFinalBeaconObjective();
            }
        }

        private void ActivateFinalBeaconObjective()
        {
            SetBeaconActive(true);

            if (DialogueManager.Instance != null)
            {
                DialogueSequence seq = new DialogueSequence { pausePlayer = true };
                seq.lines.Add(new DialogueLine(
                    "無線電頻道 07",
                    "紀錄器回收完成。紅光訊號塔已重新啟動，前往與 3 號匯合。"
                ));
                DialogueManager.Instance.StartDialogue(seq);
            }
        }

        private void SetBeaconActive(bool active)
        {
            if (beaconRedLight != null)
            {
                beaconRedLight.enabled = active;
            }

            if (beaconBulbRenderer != null && beaconBulbRenderer.material != null)
            {
                if (active)
                {
                    beaconBulbRenderer.material.SetColor("_BaseColor", new Color(0.8f, 0.05f, 0.03f, 1f));
                    beaconBulbRenderer.material.SetColor("_EmissiveColor", new Color(1.0f, 0.08f, 0.05f) * 28f);
                }
                else
                {
                    beaconBulbRenderer.material.SetColor("_BaseColor", new Color(0.10f, 0.06f, 0.06f, 1f));
                    beaconBulbRenderer.material.SetColor("_EmissiveColor", Color.black);
                }
            }
        }

        private void UpdateRadar(bool inDialogue)
        {
            float closest = float.MaxValue;
            for (int i = 0; i < recorders.Count; i++)
            {
                DataRecorderItem rec = recorders[i];
                if (rec == null || rec.IsCollected) continue;
                float d = Vector3.Distance(transform.position, rec.transform.position);
                if (d < closest) closest = d;
            }

            if (closest == float.MaxValue)
            {
                NearestRecorderDistance = -1f;
                RadarSignalStrength = 0f;
                return;
            }

            NearestRecorderDistance = closest;
            float normalizedProximity = 1f - Mathf.Clamp01(closest / maxRadarRange);
            RadarSignalStrength = normalizedProximity;

            if (inDialogue || _beepClip == null) return;

            float interval = Mathf.Lerp(maxBeepInterval, minBeepInterval, normalizedProximity * normalizedProximity);
            if (Time.time >= _nextBeepTime)
            {
                _radarAudioSource.pitch = Mathf.Lerp(0.88f, 1.38f, normalizedProximity);
                _radarAudioSource.PlayOneShot(_beepClip, beepVolume * Mathf.Lerp(0.55f, 1.0f, normalizedProximity));
                _nextBeepTime = Time.time + interval;
            }
        }

        private void CreateProceduralBeepClip()
        {
            int sampleRate = 44100;
            float duration = 0.065f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];
            float frequency = 1480f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float env = 1f;
                float norm = (float)i / sampleCount;
                if (norm < 0.08f) env = norm / 0.08f;
                else if (norm > 0.65f) env = (1f - norm) / 0.35f;

                samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * t) * env * 0.5f;
            }

            _beepClip = AudioClip.Create("ProceduralRadarBeep", sampleCount, 1, sampleRate, false);
            _beepClip.SetData(samples, 0);
        }

        private bool WasFlashlightTogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.T);
#endif
        }
    }
}
