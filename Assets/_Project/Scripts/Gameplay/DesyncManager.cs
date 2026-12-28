using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using Project.Player;
using Project.Narrative;

namespace Project.Gameplay
{
    public class DesyncManager : MonoBehaviour
    {
        public static DesyncManager Instance { get; private set; }

        [Header("Desync Rates")]
        [SerializeField] private float proximityThreatRange = 6.0f;
        [SerializeField] private float proximityRisePerSec = 14.0f;
        [SerializeField] private float stareThreatRange = 16.0f;
        [SerializeField] private float stareRisePerSec = 10.0f;
        [SerializeField] private float calmDecayPerSec = 5.5f;

        public float DesyncValue { get; private set; }
        public bool IsGameOver { get; private set; }

        private ThirdPersonController _playerController;
        private ThirdPersonCamera _playerCamera;
        private PlayerKickController _kickController;
        private readonly List<StalkerCloneAI> _stalkers = new List<StalkerCloneAI>();

        // HDRP Post-Processing Overrides
        private ChromaticAberration _chromaticAberration;
        private Vignette _vignette;
        private float _baseChromaticIntensity = 0.05f;
        private float _baseVignetteIntensity = 0.35f;

        // HUD References
        private Canvas _hudCanvas;
        private Image _desyncFillBar;
        private Text _desyncValueText;
        private Text _recorderCountText;
        private Image _radarFillBar;
        private Text _radarDistText;
        private Text _statusControlsText;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            BuildGameplayHUD();
        }

        private void Start()
        {
            _playerController = FindFirstObjectByType<ThirdPersonController>();
            _playerCamera = FindFirstObjectByType<ThirdPersonCamera>();
            _kickController = FindFirstObjectByType<PlayerKickController>();
            _stalkers.Clear();
            _stalkers.AddRange(FindObjectsByType<StalkerCloneAI>(FindObjectsSortMode.None));
            BindPostProcessing();
        }

        private void BindPostProcessing()
        {
            Volume vol = FindFirstObjectByType<Volume>();
            if (vol == null || vol.profile == null) return;

            if (vol.profile.TryGet(out _chromaticAberration))
            {
                _baseChromaticIntensity = _chromaticAberration.intensity.value;
            }
            if (vol.profile.TryGet(out _vignette))
            {
                _baseVignetteIntensity = _vignette.intensity.value;
            }
        }

        private void Update()
        {
            if (IsGameOver) return;

            bool paused = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;
            if (!paused)
            {
                UpdateDesyncLogic();
                ApplyHighDesyncEffects();
            }
            else
            {
                if (_playerCamera != null) _playerCamera.SetContinuousShake(0f);
                if (_playerController != null) _playerController.SetDesyncDrift(0f);
            }

            UpdateHUD();
        }

        public void AddDesync(float amount)
        {
            if (IsGameOver) return;
            DesyncValue = Mathf.Clamp(DesyncValue + amount, 0f, 100f);
            if (DesyncValue >= 100f)
            {
                TriggerGameOver();
            }
        }

        private void UpdateDesyncLogic()
        {
            if (_playerController == null) return;

            Vector3 playerPos = _playerController.transform.position;
            Transform camTr = _playerCamera != null ? _playerCamera.transform : null;

            bool nearThreat = false;
            bool staringAtThreat = false;

            for (int i = 0; i < _stalkers.Count; i++)
            {
                StalkerCloneAI stalker = _stalkers[i];
                if (stalker == null || !stalker.IsActiveThreat) continue;

                Vector3 stalkerPos = stalker.transform.position + Vector3.up * 0.4f;
                float dist = Vector3.Distance(playerPos, stalker.transform.position);

                if (dist <= proximityThreatRange)
                {
                    nearThreat = true;
                }

                if (camTr != null && dist <= stareThreatRange)
                {
                    Vector3 toStalker = (stalkerPos - camTr.position).normalized;
                    if (Vector3.Dot(camTr.forward, toStalker) >= 0.90f)
                    {
                        staringAtThreat = true;
                    }
                }
            }

            float delta = 0f;
            if (nearThreat) delta += proximityRisePerSec;
            if (staringAtThreat) delta += stareRisePerSec;

            if (!nearThreat && !staringAtThreat)
            {
                delta = -calmDecayPerSec;
            }

            DesyncValue = Mathf.Clamp(DesyncValue + delta * Time.deltaTime, 0f, 100f);

            if (DesyncValue >= 100f)
            {
                TriggerGameOver();
            }
        }

        private void ApplyHighDesyncEffects()
        {
            if (DesyncValue > 50f)
            {
                float severity = Mathf.InverseLerp(50f, 100f, DesyncValue);
                if (_playerCamera != null) _playerCamera.SetContinuousShake(severity * 0.30f);
                if (_playerController != null) _playerController.SetDesyncDrift(severity * 0.55f);

                if (_chromaticAberration != null)
                {
                    _chromaticAberration.intensity.value = Mathf.Lerp(_baseChromaticIntensity, 0.85f, severity);
                }
                if (_vignette != null)
                {
                    _vignette.intensity.value = Mathf.Lerp(_baseVignetteIntensity, 0.62f, severity);
                }
            }
            else
            {
                if (_playerCamera != null) _playerCamera.SetContinuousShake(0f);
                if (_playerController != null) _playerController.SetDesyncDrift(0f);

                if (_chromaticAberration != null)
                {
                    _chromaticAberration.intensity.value = Mathf.Lerp(_chromaticAberration.intensity.value, _baseChromaticIntensity, 5f * Time.deltaTime);
                }
                if (_vignette != null)
                {
                    _vignette.intensity.value = Mathf.Lerp(_vignette.intensity.value, _baseVignetteIntensity, 5f * Time.deltaTime);
                }
            }
        }

        private void TriggerGameOver()
        {
            if (IsGameOver) return;
            IsGameOver = true;

            if (_playerCamera != null) _playerCamera.SetContinuousShake(0f);
            if (_playerController != null) _playerController.SetDesyncDrift(0f);
            if (_hudCanvas != null) _hudCanvas.gameObject.SetActive(false);

            if (DialogueManager.Instance != null)
            {
                DialogueManager.Instance.FadeToBlackAndShowEnding("載體完全失步——已啟動下一次同步", 1.8f);
            }
        }

        private void UpdateHUD()
        {
            if (_desyncFillBar != null)
            {
                float norm = DesyncValue / 100f;
                _desyncFillBar.fillAmount = norm;
                if (DesyncValue >= 75f)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 12f);
                    _desyncFillBar.color = new Color(0.95f * pulse, 0.14f, 0.14f, 1f);
                }
                else if (DesyncValue >= 50f)
                {
                    _desyncFillBar.color = new Color(0.92f, 0.52f, 0.16f, 1f);
                }
                else
                {
                    _desyncFillBar.color = new Color(0.38f, 0.72f, 0.85f, 1f);
                }
            }

            if (_desyncValueText != null)
            {
                string warn = DesyncValue > 50f ? " [警告：失步加劇]" : "";
                _desyncValueText.text = $"失步值 DESYNC：{Mathf.RoundToInt(DesyncValue)}%{warn}";
            }

            FlashlightAndRadar fr = FlashlightAndRadar.Instance;
            if (fr != null)
            {
                if (_recorderCountText != null)
                {
                    _recorderCountText.text = fr.AllRecordersCollected
                        ? "已回收紀錄器：3 / 3（前往紅光訊號塔）"
                        : $"已回收紀錄器：{fr.CollectedCount} / {fr.TotalRecorders}";
                }

                if (_radarFillBar != null)
                {
                    _radarFillBar.fillAmount = fr.RadarSignalStrength;
                }

                if (_radarDistText != null)
                {
                    _radarDistText.text = fr.NearestRecorderDistance >= 0f
                        ? $"訊號雷達：最近目標 {fr.NearestRecorderDistance:F1} m"
                        : "訊號雷達：全部紀錄器已回收";
                }

                if (_statusControlsText != null)
                {
                    string flashStr = fr.IsFlashlightOn ? "開啟" : "關閉";
                    string kickStr = (_kickController == null || _kickController.IsReady)
                        ? "就緒"
                        : $"冷卻 {_kickController.CooldownRemaining:F1}s";
                    _statusControlsText.text = $"[T] 手電筒：{flashStr}   |   [F] 踹飛：{kickStr}";
                }
            }
        }

        private void BuildGameplayHUD()
        {
            Font font = null;
            try
            {
                font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft JhengHei", "Microsoft YaHei", "PingFang TC", "Noto Sans CJK TC", "Arial" },
                    22
                );
            }
            catch
            {
                font = null;
            }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject canvasObj = new GameObject("Canvas_GameplayHUD");
            _hudCanvas = canvasObj.AddComponent<Canvas>();
            _hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _hudCanvas.sortingOrder = 50;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Top-Left: Desync Bar Panel
            GameObject desyncPanel = CreatePanel("DesyncPanel", canvasObj.transform, new Color(0.04f, 0.05f, 0.07f, 0.74f));
            RectTransform dpRect = desyncPanel.GetComponent<RectTransform>();
            dpRect.anchorMin = new Vector2(0.02f, 0.89f);
            dpRect.anchorMax = new Vector2(0.28f, 0.97f);
            dpRect.offsetMin = Vector2.zero;
            dpRect.offsetMax = Vector2.zero;

            _desyncValueText = CreateText("DesyncLabel", desyncPanel.transform, font, 22, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            RectTransform dlRect = _desyncValueText.GetComponent<RectTransform>();
            dlRect.anchorMin = new Vector2(0.04f, 0.48f);
            dlRect.anchorMax = new Vector2(0.96f, 0.94f);
            dlRect.offsetMin = Vector2.zero;
            dlRect.offsetMax = Vector2.zero;

            GameObject barBg = CreatePanel("BarBG", desyncPanel.transform, new Color(0.14f, 0.16f, 0.20f, 0.9f));
            RectTransform bgRect = barBg.GetComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(0.04f, 0.16f);
            bgRect.anchorMax = new Vector2(0.96f, 0.42f);
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            GameObject barFill = CreatePanel("BarFill", barBg.transform, new Color(0.38f, 0.72f, 0.85f, 1f));
            RectTransform fillRect = barFill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            _desyncFillBar = barFill.GetComponent<Image>();
            _desyncFillBar.type = Image.Type.Filled;
            _desyncFillBar.fillMethod = Image.FillMethod.Horizontal;
            _desyncFillBar.fillAmount = 0f;

            // Top-Right: Recorders + Radar + Controls Panel
            GameObject radarPanel = CreatePanel("RadarPanel", canvasObj.transform, new Color(0.04f, 0.05f, 0.07f, 0.74f));
            RectTransform rpRect = radarPanel.GetComponent<RectTransform>();
            rpRect.anchorMin = new Vector2(0.70f, 0.83f);
            rpRect.anchorMax = new Vector2(0.98f, 0.97f);
            rpRect.offsetMin = Vector2.zero;
            rpRect.offsetMax = Vector2.zero;

            _recorderCountText = CreateText("RecorderCount", radarPanel.transform, font, 23, FontStyle.Bold, new Color(0.68f, 0.88f, 1f, 1f), TextAnchor.MiddleRight);
            RectTransform rcRect = _recorderCountText.GetComponent<RectTransform>();
            rcRect.anchorMin = new Vector2(0.04f, 0.68f);
            rcRect.anchorMax = new Vector2(0.96f, 0.95f);
            rcRect.offsetMin = Vector2.zero;
            rcRect.offsetMax = Vector2.zero;

            _radarDistText = CreateText("RadarDist", radarPanel.transform, font, 20, FontStyle.Normal, new Color(0.85f, 0.90f, 0.95f, 1f), TextAnchor.MiddleRight);
            RectTransform rdRect = _radarDistText.GetComponent<RectTransform>();
            rdRect.anchorMin = new Vector2(0.04f, 0.44f);
            rdRect.anchorMax = new Vector2(0.96f, 0.68f);
            rdRect.offsetMin = Vector2.zero;
            rdRect.offsetMax = Vector2.zero;

            GameObject radarBarBg = CreatePanel("RadarBarBG", radarPanel.transform, new Color(0.14f, 0.16f, 0.20f, 0.9f));
            RectTransform rbgRect = radarBarBg.GetComponent<RectTransform>();
            rbgRect.anchorMin = new Vector2(0.06f, 0.28f);
            rbgRect.anchorMax = new Vector2(0.96f, 0.41f);
            rbgRect.offsetMin = Vector2.zero;
            rbgRect.offsetMax = Vector2.zero;

            GameObject radarBarFill = CreatePanel("RadarBarFill", radarBarBg.transform, new Color(0.25f, 0.78f, 1.0f, 1f));
            RectTransform rbfRect = radarBarFill.GetComponent<RectTransform>();
            rbfRect.anchorMin = Vector2.zero;
            rbfRect.anchorMax = Vector2.one;
            rbfRect.offsetMin = Vector2.zero;
            rbfRect.offsetMax = Vector2.zero;
            _radarFillBar = radarBarFill.GetComponent<Image>();
            _radarFillBar.type = Image.Type.Filled;
            _radarFillBar.fillMethod = Image.FillMethod.Horizontal;
            _radarFillBar.fillAmount = 0f;

            _statusControlsText = CreateText("StatusControls", radarPanel.transform, font, 18, FontStyle.Normal, new Color(0.75f, 0.78f, 0.84f, 0.95f), TextAnchor.MiddleRight);
            RectTransform scRect = _statusControlsText.GetComponent<RectTransform>();
            scRect.anchorMin = new Vector2(0.04f, 0.04f);
            scRect.anchorMax = new Vector2(0.96f, 0.26f);
            scRect.offsetMin = Vector2.zero;
            scRect.offsetMax = Vector2.zero;
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<Image>().color = color;
            return obj;
        }

        private Text CreateText(string name, Transform parent, Font font, int fontSize, FontStyle style, Color color, TextAnchor alignment)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            Text txt = obj.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }
    }
}
