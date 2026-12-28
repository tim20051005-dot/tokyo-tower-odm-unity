using System.Collections;
using UnityEngine;

namespace Project.Clash
{
    public class ClashCameraShake : MonoBehaviour
    {
        public static ClashCameraShake Instance { get; private set; }

        private Vector3 _baseLocalPos;
        private float _shakeIntensity;
        private float _shakeTimer;
        private float _shakeDuration;
        private bool _isHitStopping;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            _baseLocalPos = transform.localPosition;
        }

        private void OnDisable()
        {
            Time.timeScale = 1f;
            transform.localPosition = _baseLocalPos;
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        private void LateUpdate()
        {
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.unscaledDeltaTime;
                float ratio = Mathf.Clamp01(_shakeTimer / Mathf.Max(0.01f, _shakeDuration));
                float amp = _shakeIntensity * ratio;

                float t = Time.unscaledTime * 42f;
                float x = (Mathf.PerlinNoise(t, 3.1f) - 0.5f) * 2f * amp;
                float y = (Mathf.PerlinNoise(7.4f, t) - 0.5f) * 2f * amp;

                transform.localPosition = _baseLocalPos + transform.right * x + transform.up * y;

                if (_shakeTimer <= 0f)
                {
                    _shakeIntensity = 0f;
                    transform.localPosition = _baseLocalPos;
                }
            }
        }

        public void Shake(float intensity, float duration)
        {
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
            _shakeDuration = Mathf.Max(_shakeTimer, duration);
            _shakeTimer = _shakeDuration;
        }

        public void TriggerHitStop(float duration = 0.05f)
        {
            if (_isHitStopping) return;
            StartCoroutine(HitStopRoutine(duration));
        }

        private IEnumerator HitStopRoutine(float duration)
        {
            _isHitStopping = true;
            Time.timeScale = 0.06f;
            yield return new WaitForSecondsRealtime(duration);
            Time.timeScale = 1f;
            _isHitStopping = false;
        }
    }
}
