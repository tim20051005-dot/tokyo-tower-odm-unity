using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ODM101Draft
{
    public class PlayerHealth : MonoBehaviour
    {
        public static PlayerHealth Instance { get; private set; }

        [Header("Health & Invulnerability")]
        public float maxHP = 150f;
        public float invulnerabilityDuration = 2.0f;
        public float killHealAmount = 30f;

        [Header("Damage Feedback")]
        public Image damageFlashOverlay;
        public Color damageFlashColor = new Color(0.95f, 0.08f, 0.08f, 0.72f);
        public float damageFlashDuration = 0.40f;
        public float defaultKnockbackSpeed = 20f;
        public float knockbackUpwardBoost = 8f;

        public float CurrentHP { get; private set; }
        public float MaxHP => maxHP;
        public float HealthNormalized => maxHP > 0f ? Mathf.Clamp01(CurrentHP / maxHP) : 0f;
        public bool IsAlive => CurrentHP > 0f;
        public bool IsInvulnerable => _invulnTimer > 0f;
        public bool IsGodMode { get; private set; }

        public event Action<float, float> OnHealthChanged;
        public event Action<float> OnHealed;
        public event Action OnPlayerDied;

        private ODMController _odmController;
        private ProceduralAudio _audio;
        private float _invulnTimer;
        private Coroutine _flashCoroutine;

        private void Awake()
        {
            Instance = this;
            _odmController = GetComponent<ODMController>();
            _audio = GetComponent<ProceduralAudio>();
            CurrentHP = maxHP;
            IsGodMode = false;

            ClearDamageFlashImmediate();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (_invulnTimer > 0f)
            {
                _invulnTimer -= Time.unscaledDeltaTime;
            }

            HandleGodModeToggle();
        }

        private void HandleGodModeToggle()
        {
            bool gPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                gPressed = Keyboard.current.gKey.wasPressedThisFrame;
            }
#else
            gPressed = Input.GetKeyDown(KeyCode.G);
#endif
            if (gPressed)
            {
                IsGodMode = !IsGodMode;
            }
        }

        public bool TakeDamage(float amount, Vector3 sourceWorldPos, float knockbackSpeed = -1f)
        {
            if (amount <= 0f || !IsAlive || _invulnTimer > 0f || IsGodMode) return false;

            if (DraftGameManager.Instance != null && !DraftGameManager.Instance.IsMatchActive)
            {
                return false;
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - amount);
            _invulnTimer = invulnerabilityDuration;

            TriggerDamageFlash();

            Vector3 away = transform.position - sourceWorldPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f) away = -transform.forward;
            away.Normalize();

            float kb = knockbackSpeed > 0f ? knockbackSpeed : defaultKnockbackSpeed;
            Vector3 knockVelocity = away * kb + Vector3.up * knockbackUpwardBoost;

            if (_odmController != null)
            {
                _odmController.ReleaseAllCables();
                _odmController.ApplyKnockback(knockVelocity);
                _odmController.TriggerDamageShake(away, Mathf.Clamp(amount / 25f, 0.7f, 1.3f));
            }

            if (_audio != null) _audio.PlayPlayerHit();
            else ProceduralAudio.Instance?.PlayPlayerHit();

            OnHealthChanged?.Invoke(CurrentHP, maxHP);

            if (CurrentHP <= 0f)
            {
                OnPlayerDied?.Invoke();
            }

            return true;
        }

        public void Heal(float amount)
        {
            if (amount <= 0f || !IsAlive) return;
            float before = CurrentHP;
            CurrentHP = Mathf.Min(maxHP, CurrentHP + amount);
            float actualHealed = CurrentHP - before;

            OnHealthChanged?.Invoke(CurrentHP, maxHP);
            OnHealed?.Invoke(actualHealed > 0f ? actualHealed : amount);
        }

        public void ResetHealth()
        {
            CurrentHP = maxHP;
            _invulnTimer = 0f;
            ClearDamageFlashImmediate();
            OnHealthChanged?.Invoke(CurrentHP, maxHP);
        }

        public void ClearDamageFlashImmediate()
        {
            if (_flashCoroutine != null)
            {
                StopCoroutine(_flashCoroutine);
                _flashCoroutine = null;
            }

            if (damageFlashOverlay != null)
            {
                Color c = damageFlashColor;
                c.a = 0f;
                damageFlashOverlay.color = c;
                damageFlashOverlay.gameObject.SetActive(false);
            }
        }

        private void TriggerDamageFlash()
        {
            if (damageFlashOverlay == null) return;
            if (_flashCoroutine != null) StopCoroutine(_flashCoroutine);
            _flashCoroutine = StartCoroutine(DamageFlashRoutine());
        }

        private IEnumerator DamageFlashRoutine()
        {
            damageFlashOverlay.gameObject.SetActive(true);
            damageFlashOverlay.color = damageFlashColor;

            yield return new WaitForSecondsRealtime(0.06f);

            float t = 0f;
            float fadeDur = Mathf.Max(0.1f, damageFlashDuration - 0.06f);
            while (t < fadeDur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / fadeDur);
                Color c = damageFlashColor;
                c.a = damageFlashColor.a * (1f - k) * (1f - k);
                damageFlashOverlay.color = c;
                yield return null;
            }

            ClearDamageFlashImmediate();
        }
    }
}
