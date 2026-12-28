using UnityEngine;

namespace Project.Clash
{
    public class TorchLightFlicker : MonoBehaviour
    {
        [SerializeField] private Light torchLight;
        [SerializeField] private float baseIntensity = 450f;
        [SerializeField] private float flickerAmplitude = 120f;
        [SerializeField] private float flickerSpeed = 10f;

        private float _seed;

        private void Awake()
        {
            if (torchLight == null) torchLight = GetComponent<Light>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            if (torchLight == null) return;
            float n = Mathf.PerlinNoise(Time.time * flickerSpeed, _seed);
            torchLight.intensity = Mathf.Max(80f, baseIntensity + (n - 0.5f) * 2f * flickerAmplitude);
        }
    }

    public class BannerFlutter : MonoBehaviour
    {
        [SerializeField] private float flutterSpeed = 4.2f;
        [SerializeField] private float flutterAngle = 10f;

        private Quaternion _baseLocalRot;
        private float _phase;

        private void Awake()
        {
            _baseLocalRot = transform.localRotation;
            _phase = Random.Range(0f, 6.28f);
        }

        private void Update()
        {
            float sway = Mathf.Sin(Time.time * flutterSpeed + _phase) * flutterAngle;
            float tilt = Mathf.Cos(Time.time * (flutterSpeed * 0.65f) + _phase) * (flutterAngle * 0.45f);
            transform.localRotation = _baseLocalRot * Quaternion.Euler(tilt, sway, 0f);
        }
    }
}
