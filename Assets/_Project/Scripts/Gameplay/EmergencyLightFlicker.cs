using UnityEngine;

namespace Project.Gameplay
{
    public class EmergencyLightFlicker : MonoBehaviour
    {
        [SerializeField] private Light targetLight;
        [SerializeField] private float baseIntensity = 180f;
        [SerializeField] private float flickerAmount = 75f;
        [SerializeField] private float flickerSpeed = 9.0f;

        private float _seed;

        private void Awake()
        {
            if (targetLight == null) targetLight = GetComponent<Light>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            if (targetLight == null) return;
            float n = Mathf.PerlinNoise(Time.time * flickerSpeed, _seed);
            float dip = (n < 0.22f) ? 0.15f : 1f;
            targetLight.intensity = Mathf.Max(15f, (baseIntensity + (n - 0.5f) * 2f * flickerAmount) * dip);
        }
    }
}
