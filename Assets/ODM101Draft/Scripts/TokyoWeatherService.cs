using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ODM101Draft
{
    public class TokyoWeatherService : MonoBehaviour
    {
        public static TokyoWeatherService Instance { get; private set; }

        public enum WeatherMode
        {
            Live = 0,
            Clear = 1,
            OvercastDrizzle = 2,
            Storm = 3,
            DuskFog = 4,
            AutoCycle = 5
        }

        private struct WeatherProfile
        {
            public string label;
            public float temperatureC;
            public float windSpeedMs;
            public float windDirectionDeg;
            public float rainMm;
            public int weatherCode;

            // Fog
            public float fogMeanFreePath;
            public Color fogTint;
            public float fogMaxHeight;

            // HDRP Lighting & Sky
            public LightingMoodController.WeatherAtmosphereTarget atmosphere;
        }

        [Header("Open-Meteo API Settings (Tokyo Tower)")]
        public string apiUrl =
            "https://api.open-meteo.com/v1/forecast?latitude=35.658581&longitude=139.745433&current=temperature_2m,precipitation,rain,weather_code,wind_speed_10m,wind_direction_10m&wind_speed_unit=ms";
        public float refreshIntervalSeconds = 300f;
        public int requestTimeoutSeconds = 8;

        [Header("Target Systems")]
        public ODMController odmController;
        public ProceduralAudio proceduralAudio;
        public LightingMoodController lightingController;
        public ParticleSystem weatherRainPS;

        [Header("Wind Physics Tuning")]
        [Tooltip("Linear wind acceleration factor (m/s^2 per m/s wind).")]
        public float windLinearFactor = 0.85f;
        [Tooltip("Quadratic gust factor so 18.5 m/s storm creates strong crosswind drift.")]
        public float windQuadraticFactor = 0.016f;

        [Header("Smooth Weather Transition")]
        public float weatherLerpSpeed = 1.6f;
        public float fogLerpSpeed = 1.8f;

        [Header("Auto Dynamic Cycle Settings")]
        [Tooltip("Seconds spent in each weather stage during AutoCycle mode.")]
        public float autoCycleStageDuration = 18f;
        [Tooltip("Smooth crossfade seconds at the end of each AutoCycle stage.")]
        public float autoCycleBlendDuration = 6f;

        [Header("HDRP Runtime Fog Settings (Does NOT mutate saved profile)")]
        public float clearFogMeanFreePath = 3000f;
        public float drizzleFogMeanFreePath = 540f;
        public float stormFogMeanFreePath = 185f;
        public float duskFogMeanFreePath = 165f;

        // Public Telemetry for HUD & StartScreen
        public WeatherMode CurrentMode { get; private set; } = WeatherMode.Live;
        public bool IsFetching { get; private set; }
        public bool HasLiveData { get; private set; }
        public string ConnectionStatusText { get; private set; } = "即時氣象連線中...";
        public string ActiveDynamicStageLabel { get; private set; } = "晴朗";

        public float TemperatureC { get; private set; } = 18.5f;
        public float WindSpeedMs { get; private set; } = 3.2f;
        public float WindDirectionDeg { get; private set; } = 45f;
        public float RainMm { get; private set; } = 0f;
        public int WeatherCode { get; private set; } = 1;
        public Vector3 CurrentWindForce { get; private set; } = Vector3.zero;

        public event Action<string> OnWeatherModeChanged;

        // Cached live values from API (or graceful offline fallback)
        private float _liveTempC = 18.5f;
        private float _liveWindSpeedMs = 3.2f;
        private float _liveWindDirDeg = 45f;
        private float _liveRainMm = 0f;
        private int _liveWeatherCode = 1;

        // Runtime-only HDRP Volume for Fog (cleanly destroyed on exit; never modifies SkyandFogSettingsProfile.asset)
        private GameObject _runtimeFogVolumeGo;
        private VolumeProfile _runtimeFogProfile;
        private Fog _runtimeFog;
        private float _currentFogMfp;
        private float _currentFogMaxHeight = 320f;
        private Color _currentFogTint = new Color(0.92f, 0.89f, 0.86f, 1f);

        private float _currentRainEmissionRate;
        private float _autoCycleTimer;
        private float _lightningTimer = 4f;
        private float _lightningFlash;

        private Coroutine _pollCoroutine;

        private static readonly WeatherMode[] AutoCycleSequence =
        {
            WeatherMode.Clear,
            WeatherMode.OvercastDrizzle,
            WeatherMode.Storm,
            WeatherMode.DuskFog
        };

        [Serializable]
        private class OpenMeteoResponse
        {
            public CurrentBlock current;
        }

        [Serializable]
        private class CurrentBlock
        {
            public float temperature_2m;
            public float precipitation;
            public float rain;
            public int weather_code;
            public float wind_speed_10m;
            public float wind_direction_10m;
        }

        private void Awake()
        {
            Instance = this;
            _currentFogMfp = clearFogMeanFreePath;
        }

        private void Start()
        {
            if (odmController == null) odmController = FindFirstObjectByType<ODMController>();
            if (proceduralAudio == null) proceduralAudio = FindFirstObjectByType<ProceduralAudio>();
            if (lightingController == null) lightingController = FindFirstObjectByType<LightingMoodController>();

            CreateRuntimeFogVolume();
            ApplyWeatherFrame(1f);

            _pollCoroutine = StartCoroutine(WeatherPollingLoop());
        }

        private void OnDestroy()
        {
            if (_pollCoroutine != null) StopCoroutine(_pollCoroutine);
            if (_runtimeFogProfile != null) Destroy(_runtimeFogProfile);
            if (_runtimeFogVolumeGo != null) Destroy(_runtimeFogVolumeGo);
            if (lightingController != null) lightingController.ClearWeatherAtmosphere();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            HandleModeToggleInput();

            if (CurrentMode == WeatherMode.AutoCycle)
            {
                _autoCycleTimer += Time.unscaledDeltaTime;
            }

            ApplyWeatherFrame(Time.unscaledDeltaTime);
        }

        private void HandleModeToggleInput()
        {
            bool tPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                tPressed = Keyboard.current.tKey.wasPressedThisFrame;
            }
#else
            tPressed = Input.GetKeyDown(KeyCode.T);
#endif

            if (tPressed)
            {
                CycleWeatherMode();
            }
        }

        public void CycleWeatherMode()
        {
            int count = Enum.GetValues(typeof(WeatherMode)).Length;
            CurrentMode = (WeatherMode)(((int)CurrentMode + 1) % count);
            if (CurrentMode == WeatherMode.AutoCycle)
            {
                _autoCycleTimer = 0f;
            }
            OnWeatherModeChanged?.Invoke(GetModeDisplayLabel());
        }

        public void SetWeatherMode(WeatherMode mode)
        {
            CurrentMode = mode;
            if (CurrentMode == WeatherMode.AutoCycle)
            {
                _autoCycleTimer = 0f;
            }
            OnWeatherModeChanged?.Invoke(GetModeDisplayLabel());
        }

        private IEnumerator WeatherPollingLoop()
        {
            while (true)
            {
                yield return FetchOpenMeteoOnce();
                yield return new WaitForSecondsRealtime(Mathf.Max(30f, refreshIntervalSeconds));
            }
        }

        private IEnumerator FetchOpenMeteoOnce()
        {
            IsFetching = true;
            if (!HasLiveData)
            {
                ConnectionStatusText = "即時氣象連線中...";
            }

            using (UnityWebRequest req = UnityWebRequest.Get(apiUrl))
            {
                req.timeout = Mathf.Max(3, requestTimeoutSeconds);
                yield return req.SendWebRequest();

                IsFetching = false;

                if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                {
                    try
                    {
                        OpenMeteoResponse parsed = JsonUtility.FromJson<OpenMeteoResponse>(req.downloadHandler.text);
                        if (parsed != null && parsed.current != null)
                        {
                            _liveTempC = parsed.current.temperature_2m;
                            _liveWindSpeedMs = Mathf.Max(0f, parsed.current.wind_speed_10m);
                            _liveWindDirDeg = parsed.current.wind_direction_10m;
                            _liveRainMm = Mathf.Max(parsed.current.rain, parsed.current.precipitation);
                            _liveWeatherCode = parsed.current.weather_code;
                            HasLiveData = true;
                            ConnectionStatusText = $"即時氣象已連線（{_liveTempC:0.0}°C ｜ {GetCompassDirection(_liveWindDirDeg)} {_liveWindSpeedMs:0.1} m/s）";
                            yield break;
                        }
                    }
                    catch
                    {
                        // Graceful fallback without throwing console errors
                    }
                }

                if (!HasLiveData)
                {
                    ConnectionStatusText = "離線預設微風（按 T 可切換多段天氣）";
                }
            }
        }

        private void ApplyWeatherFrame(float dt)
        {
            WeatherProfile target = ResolveTargetProfile();

            // Subtle ambient lightning shimmer during Storm conditions
            bool stormActive = target.rainMm >= 8f || target.weatherCode >= 90;
            UpdateStormLightning(dt, stormActive);
            target.atmosphere.lightningFlashBoost = _lightningFlash;

            float telemetryBlend = dt >= 0.99f ? 1f : (1f - Mathf.Exp(-Mathf.Max(0.25f, weatherLerpSpeed) * dt));
            float fogBlend = dt >= 0.99f ? 1f : (1f - Mathf.Exp(-Mathf.Max(0.25f, fogLerpSpeed) * dt));

            // Smoothly interpolate all weather telemetry so HUD & wind physics glide organically
            TemperatureC = Mathf.Lerp(TemperatureC, target.temperatureC, telemetryBlend);
            WindSpeedMs = Mathf.Lerp(WindSpeedMs, target.windSpeedMs, telemetryBlend);
            WindDirectionDeg = Mathf.LerpAngle(WindDirectionDeg, target.windDirectionDeg, telemetryBlend);
            if (WindDirectionDeg < 0f) WindDirectionDeg += 360f;
            RainMm = Mathf.Lerp(RainMm, target.rainMm, telemetryBlend);
            WeatherCode = target.weatherCode;

            // Convert meteorological wind direction (0=from North/+Z, 90=from East/+X) into horizontal push vector
            float rad = WindDirectionDeg * Mathf.Deg2Rad;
            Vector3 fromDir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Vector3 pushDir = -fromDir;

            float accelMag = WindSpeedMs * windLinearFactor + (WindSpeedMs * WindSpeedMs) * windQuadraticFactor;
            CurrentWindForce = pushDir * accelMag;

            UpdateRuntimeFog(target, fogBlend);
            UpdateRainParticles(dt);
            UpdateWindPhysicsAndAudio();

            if (lightingController != null)
            {
                lightingController.SetWeatherAtmosphere(target.atmosphere);
            }
        }

        private void UpdateStormLightning(float dt, bool stormActive)
        {
            if (!stormActive)
            {
                _lightningFlash = Mathf.MoveTowards(_lightningFlash, 0f, dt * 6f);
                return;
            }

            if (_lightningFlash > 0f)
            {
                _lightningFlash = Mathf.MoveTowards(_lightningFlash, 0f, dt * 4.5f);
            }

            _lightningTimer -= dt;
            if (_lightningTimer <= 0f)
            {
                _lightningFlash = UnityEngine.Random.Range(0.45f, 0.85f);
                _lightningTimer = UnityEngine.Random.Range(5.5f, 12.5f);
            }
        }

        private WeatherProfile ResolveTargetProfile()
        {
            switch (CurrentMode)
            {
                case WeatherMode.Live:
                    return BuildLiveProfile();

                case WeatherMode.Clear:
                    ActiveDynamicStageLabel = "晴朗";
                    return BuildPresetProfile(WeatherMode.Clear);

                case WeatherMode.OvercastDrizzle:
                    ActiveDynamicStageLabel = "陰天微雨";
                    return BuildPresetProfile(WeatherMode.OvercastDrizzle);

                case WeatherMode.Storm:
                    ActiveDynamicStageLabel = "暴風雨";
                    return BuildPresetProfile(WeatherMode.Storm);

                case WeatherMode.DuskFog:
                    ActiveDynamicStageLabel = "黃昏濃霧";
                    return BuildPresetProfile(WeatherMode.DuskFog);

                case WeatherMode.AutoCycle:
                    return BuildAutoCycleProfile();

                default:
                    return BuildPresetProfile(WeatherMode.Clear);
            }
        }

        private WeatherProfile BuildLiveProfile()
        {
            bool liveStorm = _liveRainMm >= 8f || _liveWeatherCode >= 80;
            bool liveRain = _liveRainMm > 0.05f || IsRainWeatherCode(_liveWeatherCode);
            bool liveFog = _liveWeatherCode == 45 || _liveWeatherCode == 48;
            bool liveCloudy = _liveWeatherCode >= 2 && _liveWeatherCode <= 3;

            WeatherProfile baseVisual;
            if (liveStorm)
            {
                baseVisual = BuildPresetProfile(WeatherMode.Storm);
                ActiveDynamicStageLabel = "即時暴雨";
            }
            else if (liveRain)
            {
                float rainT = Mathf.Clamp01(_liveRainMm / 8f);
                baseVisual = BlendProfiles(
                    BuildPresetProfile(WeatherMode.OvercastDrizzle),
                    BuildPresetProfile(WeatherMode.Storm),
                    rainT * 0.65f
                );
                ActiveDynamicStageLabel = "即時降雨";
            }
            else if (liveFog)
            {
                baseVisual = BuildPresetProfile(WeatherMode.OvercastDrizzle);
                baseVisual.fogMeanFreePath = 220f;
                ActiveDynamicStageLabel = "即時濃霧";
            }
            else if (liveCloudy)
            {
                baseVisual = BlendProfiles(
                    BuildPresetProfile(WeatherMode.Clear),
                    BuildPresetProfile(WeatherMode.OvercastDrizzle),
                    0.45f
                );
                baseVisual.rainMm = 0f;
                ActiveDynamicStageLabel = "即時多雲";
            }
            else
            {
                baseVisual = BuildPresetProfile(WeatherMode.Clear);
                ActiveDynamicStageLabel = "即時晴朗";
            }

            baseVisual.temperatureC = _liveTempC;
            baseVisual.windSpeedMs = _liveWindSpeedMs;
            baseVisual.windDirectionDeg = _liveWindDirDeg;
            baseVisual.rainMm = _liveRainMm;
            baseVisual.weatherCode = _liveWeatherCode;
            return baseVisual;
        }

        private WeatherProfile BuildAutoCycleProfile()
        {
            float stageDur = Mathf.Max(6f, autoCycleStageDuration);
            float blendDur = Mathf.Clamp(autoCycleBlendDuration, 1f, stageDur * 0.8f);
            int stageCount = AutoCycleSequence.Length;
            float cycleTotal = stageDur * stageCount;

            float wrapped = _autoCycleTimer % cycleTotal;
            int idxA = Mathf.FloorToInt(wrapped / stageDur) % stageCount;
            int idxB = (idxA + 1) % stageCount;
            float localT = wrapped - idxA * stageDur;

            WeatherProfile profA = BuildPresetProfile(AutoCycleSequence[idxA]);
            WeatherProfile profB = BuildPresetProfile(AutoCycleSequence[idxB]);

            float blendStart = stageDur - blendDur;
            if (localT <= blendStart)
            {
                ActiveDynamicStageLabel = profA.label;
                return profA;
            }

            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((localT - blendStart) / blendDur));
            ActiveDynamicStageLabel = k < 0.5f ? profA.label : profB.label;
            return BlendProfiles(profA, profB, k);
        }

        private WeatherProfile BuildPresetProfile(WeatherMode preset)
        {
            switch (preset)
            {
                case WeatherMode.OvercastDrizzle:
                    return new WeatherProfile
                    {
                        label = "陰天微雨",
                        temperatureC = 17.8f,
                        windSpeedMs = 6.2f,
                        windDirectionDeg = 95f,
                        rainMm = 2.8f,
                        weatherCode = 61,
                        fogMeanFreePath = drizzleFogMeanFreePath,
                        fogTint = new Color(0.68f, 0.74f, 0.82f, 1f),
                        fogMaxHeight = 390f,
                        atmosphere = new LightingMoodController.WeatherAtmosphereTarget
                        {
                            overrideSunRotation = true,
                            sunRotationEuler = new Vector3(38f, 42f, 0f),
                            sunIntensityMultiplier = 0.56f,
                            sunColorTint = new Color(0.84f, 0.90f, 0.98f, 1f),
                            overrideSunTemperature = true,
                            sunTemperature = 6800f,
                            exposureOffset = -0.35f,
                            horizonTint = new Color(0.66f, 0.73f, 0.82f, 1f),
                            zenithTint = new Color(0.46f, 0.54f, 0.66f, 1f),
                            groundTint = new Color(0.22f, 0.25f, 0.30f, 1f),
                            fogTint = new Color(0.68f, 0.74f, 0.82f, 1f),
                            skyBlendWeight = 0.85f,
                            enableTowerLights = false,
                            lightningFlashBoost = 0f
                        }
                    };

                case WeatherMode.Storm:
                    return new WeatherProfile
                    {
                        label = "暴風雨",
                        temperatureC = 15.2f,
                        windSpeedMs = 18.5f,
                        windDirectionDeg = 75f,
                        rainMm = 14.5f,
                        weatherCode = 95,
                        fogMeanFreePath = stormFogMeanFreePath,
                        fogTint = new Color(0.46f, 0.53f, 0.64f, 1f),
                        fogMaxHeight = 480f,
                        atmosphere = new LightingMoodController.WeatherAtmosphereTarget
                        {
                            overrideSunRotation = true,
                            sunRotationEuler = new Vector3(44f, 48f, 0f),
                            sunIntensityMultiplier = 0.28f,
                            sunColorTint = new Color(0.70f, 0.80f, 0.96f, 1f),
                            overrideSunTemperature = true,
                            sunTemperature = 8400f,
                            exposureOffset = -0.88f,
                            horizonTint = new Color(0.36f, 0.43f, 0.54f, 1f),
                            zenithTint = new Color(0.18f, 0.24f, 0.36f, 1f),
                            groundTint = new Color(0.14f, 0.17f, 0.22f, 1f),
                            fogTint = new Color(0.46f, 0.53f, 0.64f, 1f),
                            skyBlendWeight = 0.96f,
                            enableTowerLights = true,
                            lightningFlashBoost = 0f
                        }
                    };

                case WeatherMode.DuskFog:
                    return new WeatherProfile
                    {
                        label = "黃昏濃霧",
                        temperatureC = 16.4f,
                        windSpeedMs = 4.5f,
                        windDirectionDeg = 245f,
                        rainMm = 0.0f,
                        weatherCode = 45,
                        fogMeanFreePath = duskFogMeanFreePath,
                        fogTint = new Color(0.98f, 0.64f, 0.40f, 1f),
                        fogMaxHeight = 360f,
                        atmosphere = new LightingMoodController.WeatherAtmosphereTarget
                        {
                            overrideSunRotation = true,
                            sunRotationEuler = new Vector3(11.5f, 52f, 0f),
                            sunIntensityMultiplier = 0.78f,
                            sunColorTint = new Color(1.0f, 0.72f, 0.44f, 1f),
                            overrideSunTemperature = true,
                            sunTemperature = 3000f,
                            exposureOffset = -0.42f,
                            horizonTint = new Color(1.0f, 0.56f, 0.30f, 1f),
                            zenithTint = new Color(0.48f, 0.38f, 0.58f, 1f),
                            groundTint = new Color(0.30f, 0.20f, 0.16f, 1f),
                            fogTint = new Color(0.98f, 0.64f, 0.40f, 1f),
                            skyBlendWeight = 0.95f,
                            enableTowerLights = true,
                            lightningFlashBoost = 0f
                        }
                    };

                default: // Clear
                    return new WeatherProfile
                    {
                        label = "晴朗",
                        temperatureC = 22.5f,
                        windSpeedMs = 2.4f,
                        windDirectionDeg = 135f,
                        rainMm = 0.0f,
                        weatherCode = 0,
                        fogMeanFreePath = clearFogMeanFreePath,
                        fogTint = new Color(0.94f, 0.92f, 0.89f, 1f),
                        fogMaxHeight = 290f,
                        atmosphere = new LightingMoodController.WeatherAtmosphereTarget
                        {
                            overrideSunRotation = true,
                            sunRotationEuler = new Vector3(30f, 38f, 0f),
                            sunIntensityMultiplier = 1.06f,
                            sunColorTint = new Color(1.0f, 0.99f, 0.96f, 1f),
                            overrideSunTemperature = true,
                            sunTemperature = 5200f,
                            exposureOffset = 0.08f,
                            horizonTint = new Color(0.94f, 0.97f, 1.0f, 1f),
                            zenithTint = new Color(0.76f, 0.88f, 1.0f, 1f),
                            groundTint = new Color(0.22f, 0.23f, 0.25f, 1f),
                            fogTint = new Color(0.94f, 0.92f, 0.89f, 1f),
                            skyBlendWeight = 0.35f,
                            enableTowerLights = false,
                            lightningFlashBoost = 0f
                        }
                    };
            }
        }

        private static WeatherProfile BlendProfiles(WeatherProfile a, WeatherProfile b, float t)
        {
            t = Mathf.Clamp01(t);
            Quaternion rotA = Quaternion.Euler(a.atmosphere.sunRotationEuler);
            Quaternion rotB = Quaternion.Euler(b.atmosphere.sunRotationEuler);

            return new WeatherProfile
            {
                label = t < 0.5f ? a.label : b.label,
                temperatureC = Mathf.Lerp(a.temperatureC, b.temperatureC, t),
                windSpeedMs = Mathf.Lerp(a.windSpeedMs, b.windSpeedMs, t),
                windDirectionDeg = Mathf.LerpAngle(a.windDirectionDeg, b.windDirectionDeg, t),
                rainMm = Mathf.Lerp(a.rainMm, b.rainMm, t),
                weatherCode = t < 0.5f ? a.weatherCode : b.weatherCode,
                fogMeanFreePath = Mathf.Lerp(a.fogMeanFreePath, b.fogMeanFreePath, t),
                fogTint = Color.Lerp(a.fogTint, b.fogTint, t),
                fogMaxHeight = Mathf.Lerp(a.fogMaxHeight, b.fogMaxHeight, t),
                atmosphere = new LightingMoodController.WeatherAtmosphereTarget
                {
                    overrideSunRotation = a.atmosphere.overrideSunRotation || b.atmosphere.overrideSunRotation,
                    sunRotationEuler = Quaternion.Slerp(rotA, rotB, t).eulerAngles,
                    sunIntensityMultiplier = Mathf.Lerp(a.atmosphere.sunIntensityMultiplier, b.atmosphere.sunIntensityMultiplier, t),
                    sunColorTint = Color.Lerp(a.atmosphere.sunColorTint, b.atmosphere.sunColorTint, t),
                    overrideSunTemperature = a.atmosphere.overrideSunTemperature || b.atmosphere.overrideSunTemperature,
                    sunTemperature = Mathf.Lerp(a.atmosphere.sunTemperature, b.atmosphere.sunTemperature, t),
                    exposureOffset = Mathf.Lerp(a.atmosphere.exposureOffset, b.atmosphere.exposureOffset, t),
                    horizonTint = Color.Lerp(a.atmosphere.horizonTint, b.atmosphere.horizonTint, t),
                    zenithTint = Color.Lerp(a.atmosphere.zenithTint, b.atmosphere.zenithTint, t),
                    groundTint = Color.Lerp(a.atmosphere.groundTint, b.atmosphere.groundTint, t),
                    fogTint = Color.Lerp(a.atmosphere.fogTint, b.atmosphere.fogTint, t),
                    skyBlendWeight = Mathf.Lerp(a.atmosphere.skyBlendWeight, b.atmosphere.skyBlendWeight, t),
                    enableTowerLights = (t < 0.5f) ? a.atmosphere.enableTowerLights : b.atmosphere.enableTowerLights,
                    lightningFlashBoost = 0f
                }
            };
        }

        private void UpdateWindPhysicsAndAudio()
        {
            if (odmController != null)
            {
                odmController.ExternalWindForce = CurrentWindForce;
            }

            if (proceduralAudio != null)
            {
                proceduralAudio.SetAmbientWindSpeed(WindSpeedMs);
            }
        }

        private void CreateRuntimeFogVolume()
        {
            _runtimeFogVolumeGo = new GameObject("WeatherFog_RuntimeVolume");
            _runtimeFogVolumeGo.transform.SetParent(transform, false);

            Volume vol = _runtimeFogVolumeGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f; // Higher than default Sky and Fog Volume (0) without mutating asset on disk

            _runtimeFogProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _runtimeFogProfile.name = "RuntimeWeatherFogProfile";
            _runtimeFog = _runtimeFogProfile.Add<Fog>(true);
            _runtimeFog.active = true;
            _runtimeFog.enabled.overrideState = true;
            _runtimeFog.enabled.value = true;
            _runtimeFog.colorMode.overrideState = true;
            _runtimeFog.colorMode.value = FogColorMode.SkyColor;
            _runtimeFog.meanFreePath.overrideState = true;
            _runtimeFog.meanFreePath.value = clearFogMeanFreePath;
            _runtimeFog.baseHeight.overrideState = true;
            _runtimeFog.baseHeight.value = -40f;
            _runtimeFog.maximumHeight.overrideState = true;
            _runtimeFog.maximumHeight.value = 340f;
            _runtimeFog.tint.overrideState = true;
            _runtimeFog.tint.value = _currentFogTint;

            vol.sharedProfile = _runtimeFogProfile;
        }

        private void UpdateRuntimeFog(WeatherProfile target, float blend)
        {
            if (_runtimeFog == null) return;

            _currentFogMfp = Mathf.Lerp(_currentFogMfp, target.fogMeanFreePath, blend);
            _currentFogTint = Color.Lerp(_currentFogTint, target.fogTint, blend);
            _currentFogMaxHeight = Mathf.Lerp(_currentFogMaxHeight, target.fogMaxHeight, blend);

            _runtimeFog.meanFreePath.value = _currentFogMfp;
            _runtimeFog.tint.value = _currentFogTint;
            _runtimeFog.maximumHeight.value = _currentFogMaxHeight;
        }

        private void UpdateRainParticles(float dt)
        {
            if (weatherRainPS == null) return;

            float rainIntensity = Mathf.Clamp01(RainMm / 14.5f);
            float targetRate = RainMm > 0.08f
                ? Mathf.Lerp(55f, 420f, Mathf.Pow(rainIntensity, 0.78f))
                : 0f;

            float rateBlend = dt >= 0.99f ? 1f : (1f - Mathf.Exp(-3.2f * dt));
            _currentRainEmissionRate = Mathf.Lerp(_currentRainEmissionRate, targetRate, rateBlend);

            var main = weatherRainPS.main;
            var emission = weatherRainPS.emission;

            if (_currentRainEmissionRate < 2f && targetRate <= 0.01f)
            {
                _currentRainEmissionRate = 0f;
                emission.rateOverTime = 0f;
                if (weatherRainPS.isEmitting)
                {
                    weatherRainPS.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                return;
            }

            main.maxParticles = Mathf.Max(280, Mathf.RoundToInt(Mathf.Lerp(260f, 700f, rainIntensity)));
            main.startColor = new Color(
                Mathf.Lerp(0.76f, 0.68f, rainIntensity),
                Mathf.Lerp(0.84f, 0.78f, rainIntensity),
                Mathf.Lerp(0.95f, 0.92f, rainIntensity),
                Mathf.Lerp(0.26f, 0.58f, rainIntensity)
            );
            emission.rateOverTime = _currentRainEmissionRate;

            // Tilt rainfall with real horizontal wind direction so storm rain slashes diagonally
            var vel = weatherRainPS.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            float windFactor = Mathf.Lerp(0.55f, 0.95f, rainIntensity);
            vel.x = new ParticleSystem.MinMaxCurve(CurrentWindForce.x * windFactor);
            vel.y = new ParticleSystem.MinMaxCurve(Mathf.Lerp(-26f, -52f, rainIntensity));
            vel.z = new ParticleSystem.MinMaxCurve(CurrentWindForce.z * windFactor);

            if (!weatherRainPS.isPlaying)
            {
                weatherRainPS.Play();
            }
        }

        public static bool IsRainWeatherCode(int code)
        {
            // WMO Weather interpretation codes: 51-67 drizzle/rain, 80-82 rain showers, 95-99 thunderstorm
            return (code >= 51 && code <= 67) || (code >= 80 && code <= 82) || (code >= 95 && code <= 99);
        }

        public string GetModeDisplayLabel()
        {
            switch (CurrentMode)
            {
                case WeatherMode.Live:
                    return HasLiveData ? "LIVE 即時" : "LIVE 預設";
                case WeatherMode.Clear:
                    return "晴朗";
                case WeatherMode.OvercastDrizzle:
                    return "陰天微雨";
                case WeatherMode.Storm:
                    return "暴風雨";
                case WeatherMode.DuskFog:
                    return "黃昏濃霧";
                case WeatherMode.AutoCycle:
                    return $"自動循環（{ActiveDynamicStageLabel}）";
                default:
                    return "LIVE 即時";
            }
        }

        public Color GetModeAccentColor()
        {
            switch (CurrentMode)
            {
                case WeatherMode.Clear:
                    return new Color(0.45f, 0.96f, 0.72f, 1f);
                case WeatherMode.OvercastDrizzle:
                    return new Color(0.68f, 0.86f, 1.0f, 1f);
                case WeatherMode.Storm:
                    return new Color(1.0f, 0.52f, 0.24f, 1f);
                case WeatherMode.DuskFog:
                    return new Color(1.0f, 0.74f, 0.36f, 1f);
                case WeatherMode.AutoCycle:
                    return new Color(0.76f, 0.68f, 1.0f, 1f);
                default:
                    return new Color(0.32f, 0.90f, 1.0f, 1f);
            }
        }

        public static string GetCompassDirection(float degrees)
        {
            float d = ((degrees % 360f) + 360f) % 360f;
            if (d < 22.5f || d >= 337.5f) return "北風 N";
            if (d < 67.5f) return "東北風 NE";
            if (d < 112.5f) return "東風 E";
            if (d < 157.5f) return "東南風 SE";
            if (d < 202.5f) return "南風 S";
            if (d < 247.5f) return "西南風 SW";
            if (d < 292.5f) return "西風 W";
            return "西北風 NW";
        }
    }
}
