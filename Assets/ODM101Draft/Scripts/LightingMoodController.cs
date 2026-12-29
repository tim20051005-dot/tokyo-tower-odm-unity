using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ODM101Draft
{
    /// <summary>
    /// Smooth HDRP lighting mood & weather atmosphere controller.
    /// Supports manual [N] lighting mood switching (Daytime / Sunset / BlueNight) AND smooth
    /// weather-driven atmosphere overrides from TokyoWeatherService.
    /// Clones the Sky and Fog VolumeProfile at runtime so project assets on disk are never modified.
    /// </summary>
    public class LightingMoodController : MonoBehaviour
    {
        public static LightingMoodController Instance { get; private set; }

        public enum LightingMood
        {
            Daytime = 0,
            Sunset = 1,
            BlueNight = 2
        }

        [Serializable]
        public struct WeatherAtmosphereTarget
        {
            public bool overrideSunRotation;
            public Vector3 sunRotationEuler;
            public float sunIntensityMultiplier;
            public Color sunColorTint;
            public bool overrideSunTemperature;
            public float sunTemperature;
            public float exposureOffset;
            public Color horizonTint;
            public Color zenithTint;
            public Color groundTint;
            public Color fogTint;
            [Range(0f, 1f)] public float skyBlendWeight;
            public bool enableTowerLights;
            public float lightningFlashBoost;

            public static WeatherAtmosphereTarget Neutral => new WeatherAtmosphereTarget
            {
                overrideSunRotation = false,
                sunRotationEuler = new Vector3(30f, 38f, 0f),
                sunIntensityMultiplier = 1f,
                sunColorTint = Color.white,
                overrideSunTemperature = false,
                sunTemperature = 5200f,
                exposureOffset = 0f,
                horizonTint = Color.white,
                zenithTint = Color.white,
                groundTint = new Color(0.18f, 0.18f, 0.18f, 1f),
                fogTint = Color.white,
                skyBlendWeight = 0f,
                enableTowerLights = false,
                lightningFlashBoost = 0f
            };
        }

        [Header("Scene References")]
        public Light sunLight;
        public Volume skyAndFogVolume;
        public Light tokyoTowerSpotlight;
        public Light tokyoTowerWarmGlowLight;

        [Header("Smooth Transition")]
        public float lightingTransitionSpeed = 2.2f;

        public LightingMood CurrentMood { get; private set; } = LightingMood.Daytime;
        public event Action<string> OnLightingModeChanged;

        // Captured original Daytime defaults
        private Quaternion _origSunRot = Quaternion.Euler(30f, 38f, 0f);
        private Color _origSunColor = Color.white;
        private bool _origSunUseTemp = true;
        private float _origSunTemp = 5000f;
        private float _origSunIntensity = 46000f;
        private bool _origSunCaptured;

        private VolumeProfile _originalSharedProfile;
        private VolumeProfile _runtimeProfile;
        private Exposure _runtimeExposure;
        private Fog _runtimeFog;
        private PhysicallyBasedSky _runtimeSky;

        private float _origFixedExposure = 10.6f;
        private Color _origFogTint = Color.white;
        private Color _origHorizonTint = Color.white;
        private Color _origZenithTint = Color.white;
        private Color _origGroundTint = new Color(0.15f, 0.15f, 0.15f, 1f);

        // Current smoothly interpolated state
        private Quaternion _curSunRot;
        private Color _curSunColor;
        private float _curSunTemp;
        private float _curSunIntensity;
        private float _curExposure;
        private Color _curFogTint;
        private Color _curHorizonTint;
        private Color _curZenithTint;
        private Color _curGroundTint;

        private bool _hasWeatherAtmosphere;
        private WeatherAtmosphereTarget _weatherTarget = WeatherAtmosphereTarget.Neutral;
        private bool _initialized;

        private void Awake()
        {
            Instance = this;
            ResolveReferences();
            CaptureOriginalDaytimeState();
            EnsureRuntimeProfile();
            InitializeCurrentValues();
            SetNightTowerLights(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (skyAndFogVolume != null && _originalSharedProfile != null)
            {
                skyAndFogVolume.sharedProfile = _originalSharedProfile;
            }
            if (_runtimeProfile != null)
            {
                Destroy(_runtimeProfile);
                _runtimeProfile = null;
            }
        }

        private void Update()
        {
            bool nPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                nPressed = Keyboard.current.nKey.wasPressedThisFrame;
            }
#else
            nPressed = Input.GetKeyDown(KeyCode.N);
#endif
            if (nPressed)
            {
                CycleMood();
            }

            UpdateSmoothLightingTransition(Time.unscaledDeltaTime);
        }

        public void CycleMood()
        {
            int next = ((int)CurrentMood + 1) % 3;
            ApplyMood((LightingMood)next);
        }

        public void ApplyMood(LightingMood mood)
        {
            CurrentMood = mood;
            EnsureRuntimeProfile();
            OnLightingModeChanged?.Invoke(GetMoodDisplayLabel(mood));
        }

        public void SetWeatherAtmosphere(WeatherAtmosphereTarget target)
        {
            _hasWeatherAtmosphere = true;
            _weatherTarget = target;
            EnsureRuntimeProfile();
        }

        public void ClearWeatherAtmosphere()
        {
            _hasWeatherAtmosphere = false;
            _weatherTarget = WeatherAtmosphereTarget.Neutral;
        }

        public static string GetMoodDisplayLabel(LightingMood mood)
        {
            switch (mood)
            {
                case LightingMood.Sunset: return "黃昏夕陽";
                case LightingMood.BlueNight: return "微亮藍調夜";
                default: return "白天（預設）";
            }
        }

        private void ResolveReferences()
        {
            if (sunLight == null)
            {
                GameObject sunGo = GameObject.Find("Sun");
                if (sunGo != null) sunLight = sunGo.GetComponent<Light>();
            }
            if (skyAndFogVolume == null)
            {
                GameObject volGo = GameObject.Find("Sky and Fog Volume");
                if (volGo != null) skyAndFogVolume = volGo.GetComponent<Volume>();
            }
            if (tokyoTowerSpotlight == null)
            {
                GameObject spotGo = GameObject.Find("TokyoTower_NightSpotlight");
                if (spotGo != null) tokyoTowerSpotlight = spotGo.GetComponent<Light>();
            }
            if (tokyoTowerWarmGlowLight == null)
            {
                GameObject glowGo = GameObject.Find("TokyoTower_NightGlowLight");
                if (glowGo != null) tokyoTowerWarmGlowLight = glowGo.GetComponent<Light>();
            }
        }

        private void CaptureOriginalDaytimeState()
        {
            if (sunLight != null)
            {
                _origSunRot = sunLight.transform.rotation;
                _origSunColor = sunLight.color;
                _origSunUseTemp = sunLight.useColorTemperature;
                _origSunTemp = sunLight.colorTemperature;
                _origSunIntensity = sunLight.intensity;
                _origSunCaptured = true;
            }

            if (skyAndFogVolume != null && skyAndFogVolume.sharedProfile != null)
            {
                _originalSharedProfile = skyAndFogVolume.sharedProfile;
                if (_originalSharedProfile.TryGet<Exposure>(out var exp))
                {
                    _origFixedExposure = exp.fixedExposure.value;
                }
                if (_originalSharedProfile.TryGet<Fog>(out var fog))
                {
                    _origFogTint = fog.tint.value;
                }
                if (_originalSharedProfile.TryGet<PhysicallyBasedSky>(out var sky))
                {
                    _origHorizonTint = sky.horizonTint.value;
                    _origZenithTint = sky.zenithTint.value;
                    _origGroundTint = sky.groundTint.value;
                }
            }
        }

        private void EnsureRuntimeProfile()
        {
            if (_runtimeProfile != null || skyAndFogVolume == null || _originalSharedProfile == null) return;
            _runtimeProfile = Instantiate(_originalSharedProfile);
            _runtimeProfile.name = "RuntimeLightingMoodProfile";
            skyAndFogVolume.sharedProfile = _runtimeProfile;

            _runtimeProfile.TryGet(out _runtimeExposure);
            _runtimeProfile.TryGet(out _runtimeFog);
            _runtimeProfile.TryGet(out _runtimeSky);
        }

        private void InitializeCurrentValues()
        {
            _curSunRot = _origSunRot;
            _curSunColor = _origSunColor;
            _curSunTemp = _origSunTemp;
            _curSunIntensity = _origSunIntensity;
            _curExposure = _origFixedExposure;
            _curFogTint = _origFogTint;
            _curHorizonTint = _origHorizonTint;
            _curZenithTint = _origZenithTint;
            _curGroundTint = _origGroundTint;
            _initialized = true;
        }

        private void GetBaseMoodTargets(
            out Quaternion sunRot,
            out Color sunColor,
            out float sunTemp,
            out float sunIntensity,
            out float exposure,
            out Color fogTint,
            out Color horizonTint,
            out Color zenithTint,
            out Color groundTint,
            out bool towerLights)
        {
            switch (CurrentMood)
            {
                case LightingMood.Sunset:
                    sunRot = Quaternion.Euler(11.5f, 52f, 0f);
                    sunColor = new Color(1.0f, 0.74f, 0.48f, 1f);
                    sunTemp = 3100f;
                    sunIntensity = 38000f;
                    exposure = _origFixedExposure - 0.35f;
                    fogTint = new Color(1.0f, 0.66f, 0.42f, 1f);
                    horizonTint = new Color(1.0f, 0.56f, 0.30f, 1f);
                    zenithTint = new Color(0.55f, 0.44f, 0.62f, 1f);
                    groundTint = new Color(0.32f, 0.22f, 0.16f, 1f);
                    towerLights = true;
                    break;

                case LightingMood.BlueNight:
                    sunRot = Quaternion.Euler(26f, 44f, 0f);
                    sunColor = new Color(0.62f, 0.78f, 1.0f, 1f);
                    sunTemp = 9500f;
                    sunIntensity = 13500f;
                    exposure = _origFixedExposure - 2.05f;
                    fogTint = new Color(0.28f, 0.42f, 0.72f, 1f);
                    horizonTint = new Color(0.24f, 0.38f, 0.72f, 1f);
                    zenithTint = new Color(0.08f, 0.15f, 0.36f, 1f);
                    groundTint = new Color(0.10f, 0.15f, 0.28f, 1f);
                    towerLights = true;
                    break;

                default:
                    sunRot = _origSunRot;
                    sunColor = _origSunColor;
                    sunTemp = _origSunTemp;
                    sunIntensity = _origSunIntensity;
                    exposure = _origFixedExposure;
                    fogTint = _origFogTint;
                    horizonTint = _origHorizonTint;
                    zenithTint = _origZenithTint;
                    groundTint = _origGroundTint;
                    towerLights = false;
                    break;
            }
        }

        private void UpdateSmoothLightingTransition(float dt)
        {
            if (!_initialized) InitializeCurrentValues();

            GetBaseMoodTargets(
                out Quaternion targetSunRot,
                out Color targetSunColor,
                out float targetSunTemp,
                out float targetSunIntensity,
                out float targetExposure,
                out Color targetFogTint,
                out Color targetHorizon,
                out Color targetZenith,
                out Color targetGround,
                out bool targetTowerLights
            );

            float lightningBoost = 0f;

            if (_hasWeatherAtmosphere)
            {
                // In Daytime base mood, weather can freely steer sun angle (e.g., DuskFog golden low sun)
                if (_weatherTarget.overrideSunRotation && CurrentMood == LightingMood.Daytime)
                {
                    targetSunRot = Quaternion.Euler(_weatherTarget.sunRotationEuler);
                }

                targetSunIntensity *= Mathf.Clamp(_weatherTarget.sunIntensityMultiplier, 0.12f, 1.6f);
                targetSunColor *= _weatherTarget.sunColorTint;

                if (_weatherTarget.overrideSunTemperature && CurrentMood == LightingMood.Daytime)
                {
                    targetSunTemp = _weatherTarget.sunTemperature;
                }

                targetExposure += _weatherTarget.exposureOffset;

                float skyW = Mathf.Clamp01(_weatherTarget.skyBlendWeight);
                if (CurrentMood == LightingMood.BlueNight)
                {
                    // Preserve night darkness when player manually selected BlueNight
                    skyW *= 0.35f;
                }

                targetHorizon = Color.Lerp(targetHorizon, _weatherTarget.horizonTint, skyW);
                targetZenith = Color.Lerp(targetZenith, _weatherTarget.zenithTint, skyW);
                targetGround = Color.Lerp(targetGround, _weatherTarget.groundTint, skyW);
                targetFogTint = Color.Lerp(targetFogTint, _weatherTarget.fogTint, skyW);
                targetTowerLights = targetTowerLights || _weatherTarget.enableTowerLights;
                lightningBoost = Mathf.Max(0f, _weatherTarget.lightningFlashBoost);
            }

            float blend = 1f - Mathf.Exp(-Mathf.Max(0.25f, lightingTransitionSpeed) * Mathf.Max(0f, dt));

            _curSunRot = Quaternion.Slerp(_curSunRot, targetSunRot, blend);
            _curSunColor = Color.Lerp(_curSunColor, targetSunColor, blend);
            _curSunTemp = Mathf.Lerp(_curSunTemp, targetSunTemp, blend);
            _curSunIntensity = Mathf.Lerp(_curSunIntensity, targetSunIntensity, blend);
            _curExposure = Mathf.Lerp(_curExposure, targetExposure, blend);
            _curFogTint = Color.Lerp(_curFogTint, targetFogTint, blend);
            _curHorizonTint = Color.Lerp(_curHorizonTint, targetHorizon, blend);
            _curZenithTint = Color.Lerp(_curZenithTint, targetZenith, blend);
            _curGroundTint = Color.Lerp(_curGroundTint, targetGround, blend);

            if (sunLight != null && _origSunCaptured)
            {
                sunLight.transform.rotation = _curSunRot;
                sunLight.useColorTemperature = _origSunUseTemp || _hasWeatherAtmosphere || CurrentMood != LightingMood.Daytime;
                sunLight.colorTemperature = Mathf.Clamp(_curSunTemp, 1800f, 14000f);
                sunLight.color = Color.Lerp(_curSunColor, new Color(0.86f, 0.92f, 1f, 1f), Mathf.Clamp01(lightningBoost * 0.55f));
                sunLight.intensity = Mathf.Max(500f, _curSunIntensity + lightningBoost * 32000f);
            }

            if (_runtimeExposure != null)
            {
                _runtimeExposure.fixedExposure.overrideState = true;
                _runtimeExposure.fixedExposure.value = _curExposure - lightningBoost * 0.45f;
            }

            if (_runtimeFog != null)
            {
                _runtimeFog.tint.overrideState = true;
                _runtimeFog.tint.value = _curFogTint;
            }

            if (_runtimeSky != null)
            {
                _runtimeSky.horizonTint.overrideState = true;
                _runtimeSky.horizonTint.value = Color.Lerp(_curHorizonTint, new Color(0.84f, 0.90f, 1f, 1f), Mathf.Clamp01(lightningBoost * 0.45f));
                _runtimeSky.zenithTint.overrideState = true;
                _runtimeSky.zenithTint.value = Color.Lerp(_curZenithTint, new Color(0.60f, 0.70f, 0.88f, 1f), Mathf.Clamp01(lightningBoost * 0.35f));
                _runtimeSky.groundTint.overrideState = true;
                _runtimeSky.groundTint.value = _curGroundTint;
            }

            SetNightTowerLights(targetTowerLights);
        }

        private void SetNightTowerLights(bool enabled)
        {
            if (tokyoTowerSpotlight != null && tokyoTowerSpotlight.gameObject.activeSelf != enabled)
            {
                tokyoTowerSpotlight.gameObject.SetActive(enabled);
            }
            if (tokyoTowerWarmGlowLight != null && tokyoTowerWarmGlowLight.gameObject.activeSelf != enabled)
            {
                tokyoTowerWarmGlowLight.gameObject.SetActive(enabled);
            }
        }
    }
}
