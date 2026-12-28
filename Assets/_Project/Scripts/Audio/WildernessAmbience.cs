using System.Collections;
using UnityEngine;

namespace Project.Audio
{
    public class WildernessAmbience : MonoBehaviour
    {
        [Header("Wind Loop")]
        [SerializeField] private float windVolume = 0.22f;

        [Header("Distant Metallic / Radio Drone")]
        [SerializeField] private float droneVolume = 0.16f;
        [SerializeField] private float minDroneInterval = 9.0f;
        [SerializeField] private float maxDroneInterval = 18.0f;

        private AudioSource _windSource;
        private AudioSource _droneSource;
        private AudioClip _windClip;
        private AudioClip _droneClip;

        private void Awake()
        {
            _windClip = CreateProceduralWindClip();
            _droneClip = CreateProceduralDroneClip();

            _windSource = gameObject.AddComponent<AudioSource>();
            _windSource.clip = _windClip;
            _windSource.loop = true;
            _windSource.spatialBlend = 0f;
            _windSource.volume = windVolume;
            _windSource.playOnAwake = false;

            _droneSource = gameObject.AddComponent<AudioSource>();
            _droneSource.loop = false;
            _droneSource.spatialBlend = 0f;
            _droneSource.volume = droneVolume;
            _droneSource.playOnAwake = false;
        }

        private void Start()
        {
            if (_windSource != null && _windClip != null)
            {
                _windSource.Play();
            }
            StartCoroutine(DistantDroneRoutine());
        }

        private IEnumerator DistantDroneRoutine()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(minDroneInterval, maxDroneInterval));
                if (_droneSource != null && _droneClip != null)
                {
                    _droneSource.panStereo = Random.Range(-0.75f, 0.75f);
                    _droneSource.pitch = Random.Range(0.78f, 1.15f);
                    _droneSource.PlayOneShot(_droneClip, droneVolume * Random.Range(0.7f, 1.0f));
                }
            }
        }

        private AudioClip CreateProceduralWindClip()
        {
            int sampleRate = 22050;
            float duration = 8.0f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];

            // Filtered pink-ish noise with slow gust LFO
            float b0 = 0f, b1 = 0f, b2 = 0f;
            float lp = 0f;
            System.Random rng = new System.Random(707);

            for (int i = 0; i < count; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                b0 = 0.997f * b0 + white * 0.029f;
                b1 = 0.985f * b1 + white * 0.032f;
                b2 = 0.950f * b2 + white * 0.048f;
                float pink = (b0 + b1 + b2 + white * 0.015f) * 2.2f;

                // One-pole low-pass for deep howling wind
                float t = (float)i / sampleRate;
                float gust = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * (t / duration) * 2f);
                float cutoff = Mathf.Lerp(0.03f, 0.11f, gust);
                lp += cutoff * (pink - lp);

                data[i] = Mathf.Clamp(lp * gust * 1.4f, -0.95f, 0.95f);
            }

            // Smooth crossfade last 0.4s into first 0.4s for seamless looping
            int fadeSamples = Mathf.Min(count / 8, (int)(sampleRate * 0.4f));
            for (int i = 0; i < fadeSamples; i++)
            {
                float k = (float)i / fadeSamples;
                int tailIdx = count - fadeSamples + i;
                data[i] = Mathf.Lerp(data[tailIdx], data[i], k);
            }

            AudioClip clip = AudioClip.Create("ProceduralWildernessWind", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateProceduralDroneClip()
        {
            int sampleRate = 22050;
            float duration = 3.6f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float norm = (float)i / count;
                float env = Mathf.Sin(norm * Mathf.PI);
                env *= env;

                // Eerie low metallic drone + subtle dissonant radio harmonic
                float low1 = Mathf.Sin(2f * Mathf.PI * 58f * t);
                float low2 = Mathf.Sin(2f * Mathf.PI * 61.5f * t) * 0.7f;
                float metallic = Mathf.Sin(2f * Mathf.PI * 233f * t + Mathf.Sin(t * 3.2f) * 1.5f) * 0.22f;
                float radio = Mathf.Sin(2f * Mathf.PI * 740f * t) * 0.06f * (0.5f + 0.5f * Mathf.Sin(t * 14f));

                data[i] = (low1 + low2 + metallic + radio) * 0.35f * env;
            }

            AudioClip clip = AudioClip.Create("ProceduralDistantDrone", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
