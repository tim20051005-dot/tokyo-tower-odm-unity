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
    /// Safe HDRP lighting mood switcher bound to the N key.
    /// Defaults to the exact original clear Daytime scene (Mode 0).
    /// Clones the Sky and Fog VolumeProfile at runtime so project assets are never permanently modified.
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

        [Header("Scene References")]
        public Light sunLight;
        public Volume skyAndFogVolume;
        public Light tokyoTowerSpotlight;
        public Light tokyoTowerWarmGlowLight;

        public LightingMood CurrentMood { get; private set; } = LightingMood.Daytime;
        public event Action<string> OnLightingModeChanged;

        // Captured original Daytime defaults
        private Quaternion _origSunRot;
        private Color _origSunColor;
        private bool _origSunUseTemp;
        private float _origSunTemp;
        private float _origSunIntensity;
        private bool _origSunCaptured;

        private VolumeProfile _originalSharedProfile;
        private VolumeProfile _runtimeProfile;

        private float _origFixedExposure = 10.6f;
        private Color _origFogTint = Color.white;
        private bool _origFogTintOverride;
        private Color _origHorizonTint = Color.white;
        private bool _origHorizonTintOverride;
        private Color _origZenithTint = Color.white;
        private bool _origZenithTintOverride;
        private Color _origGroundTint = new Color(0.15f, 0.15f, 0.15f, 1f);
        private bool _origGroundTintOverride;

        private void Awake()
        {
            Instance = this;
            ResolveReferences();
            CaptureOriginalDaytimeState();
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

            switch (mood)
            {
                case LightingMood.Daytime:
                    ApplyDaytime();
                    break;
                case LightingMood.Sunset:
                    ApplySunset();
                    break;
                case LightingMood.BlueNight:
                    ApplyBlueNight();
                    break;
            }

            OnLightingModeChanged?.Invoke(GetMoodDisplayLabel(mood));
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
                    _origFogTintOverride = fog.tint.overrideState;
                }
                if (_originalSharedProfile.TryGet<PhysicallyBasedSky>(out var sky))
                {
                    _origHorizonTint = sky.horizonTint.value;
                    _origHorizonTintOverride = sky.horizonTint.overrideState;
                    _origZenithTint = sky.zenithTint.value;
                    _origZenithTintOverride = sky.zenithTint.overrideState;
                    _origGroundTint = sky.groundTint.value;
                    _origGroundTintOverride = sky.groundTint.overrideState;
                }
            }
        }

        private void EnsureRuntimeProfile()
        {
            if (_runtimeProfile != null || skyAndFogVolume == null || _originalSharedProfile == null) return;
            _runtimeProfile = Instantiate(_originalSharedProfile);
            skyAndFogVolume.sharedProfile = _runtimeProfile;
        }

        private void ApplyDaytime()
        {
            if (sunLight != null && _origSunCaptured)
            {
                sunLight.transform.rotation = _origSunRot;
                sunLight.color = _origSunColor;
                sunLight.useColorTemperature = _origSunUseTemp;
                sunLight.colorTemperature = _origSunTemp;
                sunLight.intensity = _origSunIntensity;
            }

            if (_runtimeProfile != null)
            {
                if (_runtimeProfile.TryGet<Exposure>(out var exp))
                {
                    exp.fixedExposure.overrideState = true;
                    exp.fixedExposure.value = _origFixedExposure;
                }
                if (_runtimeProfile.TryGet<Fog>(out var fog))
                {
                    fog.tint.overrideState = _origFogTintOverride;
                    fog.tint.value = _origFogTint;
                }
                if (_runtimeProfile.TryGet<PhysicallyBasedSky>(out var sky))
                {
                    sky.horizonTint.overrideState = _origHorizonTintOverride;
                    sky.horizonTint.value = _origHorizonTint;
                    sky.zenithTint.overrideState = _origZenithTintOverride;
                    sky.zenithTint.value = _origZenithTint;
                    sky.groundTint.overrideState = _origGroundTintOverride;
                    sky.groundTint.value = _origGroundTint;
                }
            }

            SetNightTowerLights(false);
        }

        private void ApplySunset()
        {
            if (sunLight != null)
            {
                // Low warm oblique sunset sun keeping both Tokyo Tower & front-facing 3D scanned faces well-lit!
                sunLight.transform.rotation = Quaternion.Euler(11.5f, 52f, 0f);
                sunLight.useColorTemperature = true;
                sunLight.colorTemperature = 3100f;
                sunLight.color = new Color(1.0f, 0.74f, 0.48f, 1f);
                sunLight.intensity = 38000f;
            }

            if (_runtimeProfile != null)
            {
                if (_runtimeProfile.TryGet<Exposure>(out var exp))
                {
                    exp.fixedExposure.overrideState = true;
                    exp.fixedExposure.value = _origFixedExposure - 0.35f;
                }
                if (_runtimeProfile.TryGet<Fog>(out var fog))
                {
                    fog.tint.overrideState = true;
                    fog.tint.value = new Color(1.0f, 0.66f, 0.42f, 1f);
                }
                if (_runtimeProfile.TryGet<PhysicallyBasedSky>(out var sky))
                {
                    sky.horizonTint.overrideState = true;
                    sky.horizonTint.value = new Color(1.0f, 0.56f, 0.30f, 1f);
                    sky.zenithTint.overrideState = true;
                    sky.zenithTint.value = new Color(0.55f, 0.44f, 0.62f, 1f);
                    sky.groundTint.overrideState = true;
                    sky.groundTint.value = new Color(0.32f, 0.22f, 0.16f, 1f);
                }
            }

            SetNightTowerLights(false);
        }

        private void ApplyBlueNight()
        {
            if (sunLight != null)
            {
                // Luminous cool-blue moonlight keeping faces, muscles & skyscrapers clearly visible (never pitch black!)
                sunLight.transform.rotation = Quaternion.Euler(26f, 44f, 0f);
                sunLight.useColorTemperature = true;
                sunLight.colorTemperature = 9500f;
                sunLight.color = new Color(0.62f, 0.78f, 1.0f, 1f);
                sunLight.intensity = 13500f;
            }

            if (_runtimeProfile != null)
            {
                if (_runtimeProfile.TryGet<Exposure>(out var exp))
                {
                    exp.fixedExposure.overrideState = true;
                    exp.fixedExposure.value = _origFixedExposure - 2.05f;
                }
                if (_runtimeProfile.TryGet<Fog>(out var fog))
                {
                    fog.tint.overrideState = true;
                    fog.tint.value = new Color(0.28f, 0.42f, 0.72f, 1f);
                }
                if (_runtimeProfile.TryGet<PhysicallyBasedSky>(out var sky))
                {
                    sky.horizonTint.overrideState = true;
                    sky.horizonTint.value = new Color(0.24f, 0.38f, 0.72f, 1f);
                    sky.zenithTint.overrideState = true;
                    sky.zenithTint.value = new Color(0.08f, 0.15f, 0.36f, 1f);
                    sky.groundTint.overrideState = true;
                    sky.groundTint.value = new Color(0.10f, 0.15f, 0.28f, 1f);
                }
            }

            SetNightTowerLights(true);
        }

        private void SetNightTowerLights(bool enabled)
        {
            if (tokyoTowerSpotlight != null) tokyoTowerSpotlight.gameObject.SetActive(enabled);
            if (tokyoTowerWarmGlowLight != null) tokyoTowerWarmGlowLight.gameObject.SetActive(enabled);
        }
    }
}
