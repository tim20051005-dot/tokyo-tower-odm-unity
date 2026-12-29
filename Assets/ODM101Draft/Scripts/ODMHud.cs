using UnityEngine;
using UnityEngine.UI;

namespace ODM101Draft
{
    public class ODMHud : MonoBehaviour
    {
        [Header("Target Systems")]
        public ODMController controller;
        public PlayerHealth playerHealth;
        public DraftGameManager gameManager;
        public TokyoWeatherService weatherService;
        public LightingMoodController lightingController;

        [Header("Crosshair UI")]
        public Image[] crosshairParts;
        public RectTransform crosshairRoot;
        public Color readyColor = new Color(0.05f, 0.95f, 1f, 0.95f);
        public Color outOfRangeColor = new Color(1f, 1f, 1f, 0.45f);
        public float readyScale = 0.88f;
        public float idleScale = 1.05f;
        public float crosshairLerpSpeed = 12f;

        [Header("Gas & Speed UI")]
        public Image gasFillImage;
        public Text gasPercentText;
        public Text speedText;
        public Color gasNormalColor = new Color(0.1f, 0.88f, 0.95f, 0.95f);
        public Color gasLowColor = new Color(1f, 0.35f, 0.2f, 0.95f);

        [Header("Player HP Bar UI")]
        public Image playerHpFillImage;
        public Text playerHpText;
        public Color hpHighColor = new Color(0.22f, 0.88f, 0.42f, 0.96f);
        public Color hpMidColor = new Color(0.98f, 0.78f, 0.16f, 0.96f);
        public Color hpLowColor = new Color(0.96f, 0.22f, 0.18f, 0.96f);

        [Header("Tokyo Tower Durability Bar UI")]
        public Image towerHpFillImage;
        public Text towerHpLabelText;
        public Text towerHpValueText;
        public Color towerNormalColor = new Color(0.98f, 0.38f, 0.24f, 0.95f);
        public Color towerLowColor = new Color(1.0f, 0.14f, 0.14f, 0.98f);

        [Header("Danger Dodge Warning UI")]
        public GameObject dangerWarningRoot;
        public Text dangerWarningText;

        [Header("Controls & Sensitivity Toast UI")]
        public Text controlsHintText;
        public CanvasGroup sensitivityToastGroup;
        public Text sensitivityToastText;
        public float sensitivityToastDuration = 1.8f;

        [Header("Weather Panel UI (Open-Meteo)")]
        public Text weatherHeaderText;
        public Text weatherModeText;
        public Text weatherDetailsText;

        private float _displayedSpeed;
        private float _sensToastTimer;
        private float _hpHealFlashTimer;
        private int _lastDisplayedTotalGiants = -1;

        private void Awake()
        {
            ApplyRuntimeFont();
            if (sensitivityToastGroup != null) sensitivityToastGroup.alpha = 0f;
            if (dangerWarningRoot != null) dangerWarningRoot.SetActive(false);
        }

        private void Start()
        {
            if (controller == null) controller = FindFirstObjectByType<ODMController>();
            if (playerHealth == null && controller != null) playerHealth = controller.GetComponent<PlayerHealth>();
            if (gameManager == null) gameManager = FindFirstObjectByType<DraftGameManager>();
            if (weatherService == null) weatherService = FindFirstObjectByType<TokyoWeatherService>();
            if (lightingController == null) lightingController = FindFirstObjectByType<LightingMoodController>();

            if (controller != null)
            {
                controller.OnSensitivityChanged += HandleSensitivityChanged;
            }
            if (playerHealth != null)
            {
                playerHealth.OnHealed += HandlePlayerHealed;
            }
            if (lightingController != null)
            {
                lightingController.OnLightingModeChanged += HandleLightingModeChanged;
            }
            if (weatherService != null)
            {
                weatherService.OnWeatherModeChanged += HandleWeatherModeChanged;
            }

            UpdateControlsHintText();
        }

        private void OnDestroy()
        {
            if (controller != null)
            {
                controller.OnSensitivityChanged -= HandleSensitivityChanged;
            }
            if (playerHealth != null)
            {
                playerHealth.OnHealed -= HandlePlayerHealed;
            }
            if (lightingController != null)
            {
                lightingController.OnLightingModeChanged -= HandleLightingModeChanged;
            }
            if (weatherService != null)
            {
                weatherService.OnWeatherModeChanged -= HandleWeatherModeChanged;
            }
        }

        private void HandlePlayerHealed(float amount)
        {
            _hpHealFlashTimer = 1.15f;
        }

        private void HandleLightingModeChanged(string moodLabel)
        {
            if (sensitivityToastText != null) sensitivityToastText.text = $"光影：{moodLabel}";
            _sensToastTimer = sensitivityToastDuration;
            if (sensitivityToastGroup != null) sensitivityToastGroup.alpha = 1f;
        }

        private void HandleWeatherModeChanged(string weatherLabel)
        {
            if (sensitivityToastText != null) sensitivityToastText.text = $"天氣：{weatherLabel}";
            _sensToastTimer = sensitivityToastDuration;
            if (sensitivityToastGroup != null) sensitivityToastGroup.alpha = 1f;
        }

        public void ClearTransientFeedback()
        {
            _hpHealFlashTimer = 0f;
            if (dangerWarningRoot != null) dangerWarningRoot.SetActive(false);
        }

        private void Update()
        {
            if (controller != null)
            {
                UpdateCrosshair();
                UpdateGasAndSpeed();
                UpdateSensitivityToast();
            }

            UpdatePlayerHealthBar();
            UpdateTowerHealthBar();
            UpdateDangerWarning();
            UpdateControlsHintText();
            UpdateWeatherPanel();
        }

        private void UpdateControlsHintText()
        {
            if (controlsHintText == null) return;

            int totalGiants = 8;
            if (gameManager != null)
            {
                totalGiants = gameManager.TotalWaveGiants > 0
                    ? gameManager.TotalWaveGiants
                    : Mathf.Max(1, gameManager.totalGiantCount);
            }

            if (totalGiants == _lastDisplayedTotalGiants) return;
            _lastDisplayedTotalGiants = totalGiants;

            controlsHintText.text =
                "【立體機動操作提示】\n" +
                "滑鼠：視角  |  WASD：移動\n" +
                "按住右鍵：雙鋼索  |  Q / E：左 / 右鋼索\n" +
                "左鍵：雙刀揮砍 / 鎖定後頸必殺斬\n" +
                "Space：噴氣加速  |  [ / ]：調整靈敏度\n" +
                $"R：重置 {totalGiants} 隻巨人  |  T：天氣  |  ESC：游標";
        }

        private void HandleSensitivityChanged(float multiplier)
        {
            if (sensitivityToastText != null) sensitivityToastText.text = $"靈敏度：{multiplier:0.0}x";
            _sensToastTimer = sensitivityToastDuration;
            if (sensitivityToastGroup != null) sensitivityToastGroup.alpha = 1f;
        }

        private void ApplyRuntimeFont()
        {
            Font osFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft JhengHei", "Noto Sans TC", "PingFang TC", "Segoe UI", "Arial" },
                22
            );
            if (osFont == null) return;

            if (gasPercentText != null) gasPercentText.font = osFont;
            if (speedText != null) speedText.font = osFont;
            if (controlsHintText != null) controlsHintText.font = osFont;
            if (sensitivityToastText != null) sensitivityToastText.font = osFont;
            if (playerHpText != null) playerHpText.font = osFont;
            if (towerHpLabelText != null) towerHpLabelText.font = osFont;
            if (towerHpValueText != null) towerHpValueText.font = osFont;
            if (dangerWarningText != null) dangerWarningText.font = osFont;
            if (weatherHeaderText != null) weatherHeaderText.font = osFont;
            if (weatherModeText != null) weatherModeText.font = osFont;
            if (weatherDetailsText != null) weatherDetailsText.font = osFont;
        }

        private void UpdateCrosshair()
        {
            bool canGrapple = controller.HasGrappleTarget;
            Color targetColor = canGrapple ? readyColor : outOfRangeColor;

            if (crosshairParts != null)
            {
                for (int i = 0; i < crosshairParts.Length; i++)
                {
                    if (crosshairParts[i] != null)
                    {
                        crosshairParts[i].color = Color.Lerp(crosshairParts[i].color, targetColor, Time.unscaledDeltaTime * crosshairLerpSpeed);
                    }
                }
            }

            if (crosshairRoot != null)
            {
                float targetScale = canGrapple ? readyScale : idleScale;
                crosshairRoot.localScale = Vector3.Lerp(crosshairRoot.localScale, Vector3.one * targetScale, Time.unscaledDeltaTime * crosshairLerpSpeed);
            }
        }

        private void UpdateGasAndSpeed()
        {
            float gasNorm = controller.GasNormalized;

            if (gasFillImage != null)
            {
                gasFillImage.fillAmount = gasNorm;
                gasFillImage.color = gasNorm < 0.25f ? gasLowColor : gasNormalColor;
            }

            if (gasPercentText != null)
            {
                gasPercentText.text = $"GAS  {Mathf.RoundToInt(gasNorm * 100f)}%";
            }

            if (speedText != null)
            {
                _displayedSpeed = Mathf.Lerp(_displayedSpeed, controller.CurrentSpeedKmh, Time.unscaledDeltaTime * 10f);
                speedText.text = $"{Mathf.RoundToInt(_displayedSpeed)} km/h";
            }
        }

        private void UpdatePlayerHealthBar()
        {
            if (playerHealth == null) return;

            float norm = playerHealth.HealthNormalized;
            if (_hpHealFlashTimer > 0f)
            {
                _hpHealFlashTimer = Mathf.Max(0f, _hpHealFlashTimer - Time.unscaledDeltaTime);
            }

            if (playerHpFillImage != null)
            {
                playerHpFillImage.fillAmount = norm;
                Color baseCol;
                if (norm > 0.55f)
                {
                    baseCol = hpHighColor;
                }
                else if (norm > 0.25f)
                {
                    baseCol = Color.Lerp(hpMidColor, hpHighColor, (norm - 0.25f) / 0.30f);
                }
                else
                {
                    baseCol = Color.Lerp(hpLowColor, hpMidColor, norm / 0.25f);
                }

                // Brief bright green heal glow flash on kill (+30 HP)
                if (_hpHealFlashTimer > 0f)
                {
                    float flash = Mathf.Clamp01(_hpHealFlashTimer / 0.7f);
                    baseCol = Color.Lerp(baseCol, new Color(0.55f, 1.0f, 0.72f, 1f), flash * 0.85f);
                }
                playerHpFillImage.color = baseCol;
            }

            if (playerHpText != null)
            {
                string godTag = playerHealth.IsGodMode ? "  <color=#FFE066>[無敵模式]</color>" : "";
                string healTag = _hpHealFlashTimer > 0.05f ? "  <color=#5CFFB0><b>+30 HP</b></color>" : "";
                playerHpText.supportRichText = true;
                playerHpText.text = $"HP  {Mathf.CeilToInt(playerHealth.CurrentHP)} / {Mathf.RoundToInt(playerHealth.MaxHP)}{healTag}{godTag}";
            }
        }

        private void UpdateTowerHealthBar()
        {
            if (gameManager == null) return;

            float norm = gameManager.TowerHPNormalized;
            if (towerHpFillImage != null)
            {
                towerHpFillImage.fillAmount = norm;
                towerHpFillImage.color = norm < 0.30f ? towerLowColor : towerNormalColor;
            }

            if (towerHpValueText != null)
            {
                towerHpValueText.text = $"{Mathf.CeilToInt(gameManager.CurrentTowerHP)} / {Mathf.RoundToInt(gameManager.MaxTowerHP)}";
            }
        }

        private void UpdateDangerWarning()
        {
            if (dangerWarningRoot == null) return;

            bool matchActive = gameManager == null || gameManager.IsMatchActive;
            bool showWarn = matchActive && GiantEnemy.HasActivePlayerThreatWarning;

            if (dangerWarningRoot.activeSelf != showWarn)
            {
                dangerWarningRoot.SetActive(showWarn);
            }

            if (showWarn && dangerWarningText != null)
            {
                bool steamWarn = GiantEnemy.HasActiveSteamBlastWarning;
                dangerWarningText.text = steamWarn ? "⚠ 高溫蒸氣爆發！閃避！" : "⚠ 閃避！";
                float blink = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 14f));
                Color c = steamWarn ? new Color(1f, 0.52f, 0.14f, blink) : new Color(1f, 0.18f, 0.14f, blink);
                dangerWarningText.color = c;
            }
        }

        private void UpdateSensitivityToast()
        {
            if (sensitivityToastGroup == null) return;

            if (_sensToastTimer > 0f)
            {
                _sensToastTimer -= Time.unscaledDeltaTime;
                sensitivityToastGroup.alpha = Mathf.Clamp01(_sensToastTimer / 0.45f);
            }
            else if (sensitivityToastGroup.alpha > 0f)
            {
                sensitivityToastGroup.alpha = 0f;
            }
        }

        private void UpdateWeatherPanel()
        {
            if (weatherService == null) return;

            if (weatherHeaderText != null)
            {
                weatherHeaderText.text = "Open-Meteo 東京鐵塔即時氣象";
            }

            if (weatherModeText != null)
            {
                string modeLabel = weatherService.GetModeDisplayLabel();
                weatherModeText.text = $"模式：{modeLabel}  ｜  [T] 切換天氣";
                weatherModeText.color = weatherService.GetModeAccentColor();
            }

            if (weatherDetailsText != null)
            {
                string dirStr = TokyoWeatherService.GetCompassDirection(weatherService.WindDirectionDeg);
                weatherDetailsText.text =
                    $"氣溫：{weatherService.TemperatureC:0.1} °C  ｜  降雨：{weatherService.RainMm:0.1} mm\n" +
                    $"風速：{weatherService.WindSpeedMs:0.1} m/s  ｜  風向：{dirStr}";
            }
        }
    }
}
