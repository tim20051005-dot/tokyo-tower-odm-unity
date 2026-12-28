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
            DemoTyphoon = 1,
            DemoClearBreeze = 2
        }

        [Header("Open-Meteo API Settings (Tokyo Tower)")]
        public string apiUrl =
            "https://api.open-meteo.com/v1/forecast?latitude=35.658581&longitude=139.745433&current=temperature_2m,precipitation,rain,weather_code,wind_speed_10m,wind_direction_10m&wind_speed_unit=ms";
        public float refreshIntervalSeconds = 300f;
        public int requestTimeoutSeconds = 8;

        [Header("Target Systems")]
        public ODMController odmController;
        public ProceduralAudio proceduralAudio;
        public ParticleSystem weatherRainPS;

        [Header("Wind Physics Tuning")]
        [Tooltip("Linear wind acceleration factor (m/s^2 per m/s wind).")]
        public float windLinearFactor = 0.85f;
        [Tooltip("Quadratic gust factor so 18.5 m/s typhoon creates strong crosswind drift.")]
        public float windQuadraticFactor = 0.016f;

        [Header("HDRP Runtime Fog Settings (Does NOT mutate saved profile)")]
        public float clearFogMeanFreePath = 2800f;
        public float rainFogMeanFreePath = 460f;
        public float typhoonFogMeanFreePath = 185f;
        public float fogLerpSpeed = 1.8f;

        // Public Telemetry for HUD & StartScreen
        public WeatherMode CurrentMode { get; private set; } = WeatherMode.Live;
        public bool IsFetching { get; private set; }
        public bool HasLiveData { get; private set; }
        public string ConnectionStatusText { get; private set; } = "即時氣象連線中...";

        public float TemperatureC { get; private set; } = 18.5f;
        public float WindSpeedMs { get; private set; } = 3.2f;
        public float WindDirectionDeg { get; private set; } = 45f;
        public float RainMm { get; private set; } = 0f;
        public int WeatherCode { get; private set; } = 1;
        public Vector3 CurrentWindForce { get; private set; } = Vector3.zero;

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
        private Color _currentFogTint = new Color(0.92f, 0.89f, 0.86f, 1f);

        private Coroutine _pollCoroutine;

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

            CreateRuntimeFogVolume();
            ApplyEffectiveWeatherValues();

            _pollCoroutine = StartCoroutine(WeatherPollingLoop());
        }

        private void OnDestroy()
        {
            if (_pollCoroutine != null) StopCoroutine(_pollCoroutine);
            if (_runtimeFogProfile != null) Destroy(_runtimeFogProfile);
            if (_runtimeFogVolumeGo != null) Destroy(_runtimeFogVolumeGo);
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            HandleModeToggleInput();
            ApplyEffectiveWeatherValues();
            UpdateRuntimeFog();
            UpdateRainParticles();
            UpdateWindPhysicsAndAudio();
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
                CurrentMode = (WeatherMode)(((int)CurrentMode + 1) % 3);
            }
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
                    ConnectionStatusText = "離線預設微風（按 T 可切換 Demo 天氣）";
                }
            }
        }

        private void ApplyEffectiveWeatherValues()
        {
            switch (CurrentMode)
            {
                case WeatherMode.Live:
                    TemperatureC = _liveTempC;
                    WindSpeedMs = _liveWindSpeedMs;
                    WindDirectionDeg = _liveWindDirDeg;
                    RainMm = _liveRainMm;
                    WeatherCode = _liveWeatherCode;
                    break;

                case WeatherMode.DemoTyphoon:
                    TemperatureC = 16.5f;
                    WindSpeedMs = 18.5f;
                    WindDirectionDeg = 75f; // Strong ENE crosswind pushing player west-southwest across Tokyo Tower approach
                    RainMm = 12.0f;
                    WeatherCode = 95;
                    break;

                case WeatherMode.DemoClearBreeze:
                    TemperatureC = 21.0f;
                    WindSpeedMs = 2.0f;
                    WindDirectionDeg = 135f; // Gentle SE breeze
                    RainMm = 0.0f;
                    WeatherCode = 0;
                    break;
            }

            // Convert meteorological wind direction (0=from North/+Z, 90=from East/+X) into horizontal push vector
            float rad = WindDirectionDeg * Mathf.Deg2Rad;
            Vector3 fromDir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Vector3 pushDir = -fromDir;

            float accelMag = WindSpeedMs * windLinearFactor + (WindSpeedMs * WindSpeedMs) * windQuadraticFactor;
            CurrentWindForce = pushDir * accelMag;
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

        private void UpdateRuntimeFog()
        {
            if (_runtimeFog == null) return;

            bool isStorm = CurrentMode == WeatherMode.DemoTyphoon || RainMm >= 8f || WeatherCode >= 80;
            bool isRainy = RainMm > 0.05f || IsRainWeatherCode(WeatherCode);

            float targetMfp;
            Color targetTint;
            float targetMaxHeight;

            if (isStorm)
            {
                targetMfp = typhoonFogMeanFreePath;
                targetTint = new Color(0.56f, 0.62f, 0.72f, 1f);
                targetMaxHeight = 460f;
            }
            else if (isRainy)
            {
                float rainT = Mathf.Clamp01(RainMm / 8f);
                targetMfp = Mathf.Lerp(rainFogMeanFreePath, typhoonFogMeanFreePath + 80f, rainT);
                targetTint = new Color(0.70f, 0.75f, 0.82f, 1f);
                targetMaxHeight = 380f;
            }
            else
            {
                targetMfp = clearFogMeanFreePath;
                targetTint = new Color(0.94f, 0.90f, 0.87f, 1f);
                targetMaxHeight = 300f;
            }

            float dt = Time.unscaledDeltaTime * fogLerpSpeed;
            _currentFogMfp = Mathf.Lerp(_currentFogMfp, targetMfp, dt);
            _currentFogTint = Color.Lerp(_currentFogTint, targetTint, dt);

            _runtimeFog.meanFreePath.value = _currentFogMfp;
            _runtimeFog.tint.value = _currentFogTint;
            _runtimeFog.maximumHeight.value = Mathf.Lerp(_runtimeFog.maximumHeight.value, targetMaxHeight, dt);
        }

        private void UpdateRainParticles()
        {
            if (weatherRainPS == null) return;

            bool shouldRain = RainMm > 0.05f || IsRainWeatherCode(WeatherCode);
            var emission = weatherRainPS.emission;

            if (!shouldRain)
            {
                emission.rateOverTime = 0f;
                if (weatherRainPS.isEmitting)
                {
                    weatherRainPS.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                return;
            }

            float intensity = Mathf.Clamp01(Mathf.Max(RainMm, 1.2f) / 12f);
            float rate = Mathf.Lerp(75f, 260f, intensity);
            emission.rateOverTime = rate;

            // Tilt rainfall with real horizontal wind direction so typhoon rain slashes diagonally!
            var vel = weatherRainPS.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            float windFactor = 0.85f;
            vel.x = new ParticleSystem.MinMaxCurve(CurrentWindForce.x * windFactor);
            vel.y = new ParticleSystem.MinMaxCurve(-34f - intensity * 14f);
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
                case WeatherMode.DemoTyphoon:
                    return "DEMO 颱風暴雨";
                case WeatherMode.DemoClearBreeze:
                    return "DEMO 晴朗微風";
                default:
                    return "LIVE";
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
