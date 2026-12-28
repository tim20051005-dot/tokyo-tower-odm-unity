using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CesiumForUnity;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ODM101Draft
{
    public class DraftGameManager : MonoBehaviour
    {
        public static DraftGameManager Instance { get; private set; }

        public enum MatchState
        {
            ReadyToStart,
            Playing,
            Victory,
            DefeatPlayer,
            DefeatTower
        }

        [Header("Spawning (5 Regular 52-68m + 1 Colossal 105m = 6 Giants: 3 HuntPlayer + 3 AttackTower)")]
        public GameObject giantPrefab;
        public Material colossalFaceMaterial;
        public Transform enemiesParent;
        public Transform taipei101Target;

        public Vector3[] regularSpawnPositions =
        {
            new Vector3(-62f, 0f, -154f), // Giant_01 (HuntPlayer, ~98m front-left of Player)
            new Vector3( 64f, 0f, -150f), // Giant_02 (HuntPlayer, ~102m front-right of Player)
            new Vector3(-76f, 0f,  -82f), // Giant_03 (AttackTower, left flank)
            new Vector3( 78f, 0f,  -78f), // Giant_04 (AttackTower, right flank)
            new Vector3(  6f, 0f, -112f)  // Giant_05 (HuntPlayer, ~118m center-front of Player)
        };

        public GiantEnemy.TargetBehavior[] regularSpawnBehaviors =
        {
            GiantEnemy.TargetBehavior.HuntPlayer,
            GiantEnemy.TargetBehavior.HuntPlayer,
            GiantEnemy.TargetBehavior.AttackTower,
            GiantEnemy.TargetBehavior.AttackTower,
            GiantEnemy.TargetBehavior.HuntPlayer
        };

        public Vector3 colossalSpawnPosition = new Vector3(-12f, 0f, -46f);
        public float minRegularHeight = 52f;
        public float maxRegularHeight = 68f;
        public float colossalHeight = 105f;
        public float groundRaycastStartHeight = 260f;
        public float groundRaycastMaxDistance = 400f;

        [Header("Tokyo Tower Durability")]
        public float maxTowerHP = 1000f;

        [Header("Player & Cesium Tileset")]
        public ODMController playerController;
        public PlayerHealth playerHealth;
        public ODMSlashController slashController;
        public Cesium3DTileset activeTileset;

        [Header("Start Screen & 3-Page Story Briefing UI (ReadyToStart)")]
        public GameObject startScreenPanel;
        public Text startTitleText;
        public Text storyPageIndicatorText;
        public Text storyBodyText;
        public Text storyClickHintText;
        public Text startLoadStatusText;
        public Text startWeatherStatusText;
        public Button storyAdvanceClickArea;
        public Button startGameButton;
        public Text startButtonLabelText;
        public Image startButtonBackground;
        public Button skipStoryButton;
        public Text skipStoryButtonLabelText;
        public float typewriterCharsPerSecond = 40f;

        [Header("Score & Settlement HUD References")]
        public Text killsText;
        public Text remainingText;
        public GameObject areaClearBanner;
        public Text areaClearText;

        public MatchState CurrentState { get; private set; } = MatchState.ReadyToStart;
        public bool IsReadyToStart => CurrentState == MatchState.ReadyToStart;
        public bool IsMatchActive => CurrentState == MatchState.Playing;
        public bool IsMatchEnded => CurrentState == MatchState.Victory || CurrentState == MatchState.DefeatPlayer || CurrentState == MatchState.DefeatTower;

        public int KillCount { get; private set; }
        public int RemainingCount => _aliveGiants.Count;
        public int TotalWaveGiants { get; private set; } = 6;
        public float CurrentTowerHP { get; private set; }
        public float MaxTowerHP => maxTowerHP;
        public float TowerHPNormalized => maxTowerHP > 0f ? Mathf.Clamp01(CurrentTowerHP / maxTowerHP) : 0f;
        public float MatchElapsedSeconds { get; private set; }

        private readonly List<GiantEnemy> _aliveGiants = new List<GiantEnemy>();

        private static readonly string[] StoryPageTitles =
        {
            "【緊急警報｜東京港區】",
            "【即時氣象介入】",
            "【最終防衛指令】"
        };

        private static readonly string[] StoryPageBodies =
        {
            "「2026年，芝公園地底突發異常蒸氣反應。六隻未知來源的巨人突破封鎖線，其中一隻高達 105 公尺的超大型個體正朝東京鐵塔逼近。」",
            "「受東京當下真實氣流與天候影響，高空側風將直接干擾立體機動航線。請留意左側即時氣象數據，善用鋼索與噴氣修正飛行軌跡。」",
            "「你是最後一名駐守港區的立體機動隊員。鎖定巨人後頸弱點予以斬殺（擊殺可回復體力），在東京鐵塔倒塌前淨空全區！」"
        };

        private static readonly Color[] StoryTitleColors =
        {
            new Color(1.0f, 0.45f, 0.36f, 1f),
            new Color(0.40f, 0.90f, 1.0f, 1f),
            new Color(1.0f, 0.84f, 0.36f, 1f)
        };

        private int _storyPageIndex;
        private float _storyVisibleChars;
        private bool _storyTypingComplete;

        private void Awake()
        {
            Instance = this;
            CurrentTowerHP = maxTowerHP;
            CurrentState = MatchState.ReadyToStart;
            ApplyRuntimeFont();

            if (startGameButton != null)
            {
                startGameButton.onClick.RemoveListener(OnPrimaryStoryButtonClicked);
                startGameButton.onClick.AddListener(OnPrimaryStoryButtonClicked);
            }
            if (skipStoryButton != null)
            {
                skipStoryButton.onClick.RemoveListener(StartGame);
                skipStoryButton.onClick.AddListener(StartGame);
            }
            if (storyAdvanceClickArea != null)
            {
                storyAdvanceClickArea.onClick.RemoveListener(CompleteCurrentStoryTyping);
                storyAdvanceClickArea.onClick.AddListener(CompleteCurrentStoryTyping);
            }
        }

        private void OnDestroy()
        {
            GiantEnemy.SetGlobalWarmupFrozen(false);
            if (Instance == this) Instance = null;
            if (playerHealth != null) playerHealth.OnPlayerDied -= HandlePlayerDied;
            if (startGameButton != null) startGameButton.onClick.RemoveListener(OnPrimaryStoryButtonClicked);
            if (skipStoryButton != null) skipStoryButton.onClick.RemoveListener(StartGame);
            if (storyAdvanceClickArea != null) storyAdvanceClickArea.onClick.RemoveListener(CompleteCurrentStoryTyping);
        }

        private void Start()
        {
            if (taipei101Target == null)
            {
                GameObject realTarget = GameObject.Find("Taipei101_RealTarget");
                if (realTarget != null) taipei101Target = realTarget.transform;
                else
                {
                    GameObject t101 = GameObject.Find("Taipei101_Placeholder");
                    if (t101 != null) taipei101Target = t101.transform;
                }
            }

            if (playerController == null) playerController = FindFirstObjectByType<ODMController>();
            if (playerHealth == null && playerController != null) playerHealth = playerController.GetComponent<PlayerHealth>();
            if (slashController == null && playerController != null) slashController = playerController.GetComponent<ODMSlashController>();
            if (activeTileset == null) activeTileset = FindActiveTileset();

            if (playerHealth != null)
            {
                playerHealth.OnPlayerDied -= HandlePlayerDied;
                playerHealth.OnPlayerDied += HandlePlayerDied;
            }

            CurrentTowerHP = maxTowerHP;
            MatchElapsedSeconds = 0f;
            AdoptExistingOrSpawn();

            EnterReadyToStartState();
        }

        private void Update()
        {
            if (CurrentState == MatchState.ReadyToStart)
            {
                UpdateStartScreenLoadStatus();
                UpdateStoryTypewriter();
                return;
            }

            if (CurrentState == MatchState.Playing)
            {
                MatchElapsedSeconds += Time.deltaTime;
            }

            bool resetPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                resetPressed = Keyboard.current.rKey.wasPressedThisFrame;
            }
#else
            resetPressed = Input.GetKeyDown(KeyCode.R);
#endif

            if (resetPressed)
            {
                ResetMatch();
            }
        }

        private Cesium3DTileset FindActiveTileset()
        {
            Cesium3DTileset[] all = FindObjectsByType<Cesium3DTileset>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].isActiveAndEnabled) return all[i];
            }
            return null;
        }

        private void EnterReadyToStartState()
        {
            CurrentState = MatchState.ReadyToStart;

            // Freeze player & giants, unlock & display cursor so user can click "開始遊戲" anytime
            GiantEnemy.SetGlobalWarmupFrozen(true);
            if (playerController != null)
            {
                playerController.SetGameplayFrozen(true);
                playerController.SetCursorLockAllowed(false);
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (areaClearBanner != null) areaClearBanner.SetActive(false);
            if (startScreenPanel != null) startScreenPanel.SetActive(true);
            if (startGameButton != null) startGameButton.interactable = true;
            if (skipStoryButton != null) skipStoryButton.interactable = true;

            ShowStoryPage(0);
            UpdateStartScreenLoadStatus();
            UpdateScoreHud();
        }

        public void ShowStoryPage(int index)
        {
            _storyPageIndex = Mathf.Clamp(index, 0, StoryPageBodies.Length - 1);
            _storyVisibleChars = 0f;
            _storyTypingComplete = false;

            if (startTitleText != null)
            {
                startTitleText.text = StoryPageTitles[_storyPageIndex];
                startTitleText.color = StoryTitleColors[_storyPageIndex];
            }

            if (storyPageIndicatorText != null)
            {
                storyPageIndicatorText.text = $"{_storyPageIndex + 1} / {StoryPageBodies.Length}";
            }

            if (storyBodyText != null)
            {
                storyBodyText.text = "";
            }

            if (storyClickHintText != null)
            {
                storyClickHintText.text = "點擊畫面可立即顯示整段";
            }

            bool isLastPage = _storyPageIndex >= StoryPageBodies.Length - 1;
            if (startButtonLabelText != null)
            {
                startButtonLabelText.text = isLastPage ? "開始出擊" : "下一頁  ▶";
            }

            if (startButtonBackground != null)
            {
                startButtonBackground.color = isLastPage
                    ? new Color(0.86f, 0.22f, 0.16f, 0.96f)
                    : new Color(0.10f, 0.50f, 0.68f, 0.96f);
            }
        }

        private void UpdateStoryTypewriter()
        {
            if (_storyTypingComplete || storyBodyText == null) return;

            bool screenClicked = false;
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null) screenClicked = Mouse.current.leftButton.wasPressedThisFrame;
#else
            screenClicked = Input.GetMouseButtonDown(0);
#endif
            if (screenClicked && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                CompleteCurrentStoryTyping();
                return;
            }

            string fullText = StoryPageBodies[_storyPageIndex];
            _storyVisibleChars += Time.unscaledDeltaTime * Mathf.Max(10f, typewriterCharsPerSecond);
            int count = Mathf.Min(fullText.Length, Mathf.FloorToInt(_storyVisibleChars));
            storyBodyText.text = fullText.Substring(0, count);

            if (count >= fullText.Length)
            {
                _storyTypingComplete = true;
                if (storyClickHintText != null) storyClickHintText.text = "";
            }
        }

        public void CompleteCurrentStoryTyping()
        {
            if (CurrentState != MatchState.ReadyToStart) return;
            if (!_storyTypingComplete && storyBodyText != null)
            {
                storyBodyText.text = StoryPageBodies[_storyPageIndex];
                _storyVisibleChars = StoryPageBodies[_storyPageIndex].Length;
                _storyTypingComplete = true;
                if (storyClickHintText != null) storyClickHintText.text = "";
            }
        }

        public void OnPrimaryStoryButtonClicked()
        {
            if (CurrentState != MatchState.ReadyToStart) return;

            if (_storyPageIndex < StoryPageBodies.Length - 1)
            {
                ShowStoryPage(_storyPageIndex + 1);
            }
            else
            {
                StartGame();
            }
        }

        private void UpdateStartScreenLoadStatus()
        {
            if (startLoadStatusText == null) return;

            if (activeTileset != null)
            {
                float progress = Mathf.Clamp(activeTileset.ComputeLoadProgress(), 0f, 100f);
                if (progress >= 95f)
                {
                    startLoadStatusText.text = "地圖已就緒，隨時可開始！";
                    startLoadStatusText.color = new Color(0.32f, 0.98f, 0.72f, 1f);
                }
                else
                {
                    startLoadStatusText.text = $"東京鐵塔 3D 實景載入中 {Mathf.RoundToInt(progress)}%";
                    startLoadStatusText.color = new Color(0.84f, 0.94f, 1f, 0.95f);
                }
            }
            else
            {
                startLoadStatusText.text = "請等待背景東京鐵塔與街景載入清晰後點擊開始";
                startLoadStatusText.color = new Color(0.86f, 0.92f, 0.98f, 0.95f);
            }

            if (startWeatherStatusText != null && TokyoWeatherService.Instance != null)
            {
                var ws = TokyoWeatherService.Instance;
                startWeatherStatusText.text = ws.CurrentMode == TokyoWeatherService.WeatherMode.Live
                    ? $"氣象：{ws.ConnectionStatusText}"
                    : $"氣象：{ws.GetModeDisplayLabel()}（{ws.TemperatureC:0.1}°C ｜ {ws.WindSpeedMs:0.1} m/s）";
            }
        }

        /// <summary>
        /// Bound to the StartScreen_Panel "開始遊戲" button.
        /// Re-snaps all 8 giants onto loaded Tokyo streets, locks cursor, and begins combat immediately.
        /// </summary>
        public void StartGame()
        {
            if (CurrentState != MatchState.ReadyToStart) return;

            if (startScreenPanel != null) startScreenPanel.SetActive(false);

            // Re-snap all 8 giants cleanly onto the now-streamed real Tokyo ground
            ResnapAllAliveGiants();

            CurrentState = MatchState.Playing;
            MatchElapsedSeconds = 0f;

            GiantEnemy.SetGlobalWarmupFrozen(false);
            if (playerController != null)
            {
                playerController.SetGameplayFrozen(false);
                playerController.ForceLockCursor(true);
            }

            UpdateScoreHud();
        }

        private void ResnapAllAliveGiants()
        {
            for (int i = 0; i < _aliveGiants.Count; i++)
            {
                GiantEnemy g = _aliveGiants[i];
                if (g == null || !g.IsAlive) continue;
                Vector3 snapped = SnapToRealGround(g.transform.position);
                g.SnapFeetImmediate(snapped.y);
            }
        }

        private void ApplyRuntimeFont()
        {
            Font osFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft JhengHei", "Noto Sans TC", "PingFang TC", "Segoe UI", "Arial" },
                24
            );
            if (osFont == null) return;

            if (killsText != null) killsText.font = osFont;
            if (remainingText != null) remainingText.font = osFont;
            if (areaClearText != null) areaClearText.font = osFont;
            if (startTitleText != null) startTitleText.font = osFont;
            if (storyPageIndicatorText != null) storyPageIndicatorText.font = osFont;
            if (storyBodyText != null) storyBodyText.font = osFont;
            if (storyClickHintText != null) storyClickHintText.font = osFont;
            if (startLoadStatusText != null) startLoadStatusText.font = osFont;
            if (startWeatherStatusText != null) startWeatherStatusText.font = osFont;
            if (startButtonLabelText != null) startButtonLabelText.font = osFont;
            if (skipStoryButtonLabelText != null) skipStoryButtonLabelText.font = osFont;
        }

        private void AdoptExistingOrSpawn()
        {
            _aliveGiants.Clear();
            KillCount = 0;

            if (enemiesParent != null)
            {
                GiantEnemy[] existing = enemiesParent.GetComponentsInChildren<GiantEnemy>(false);
                for (int i = 0; i < existing.Length; i++)
                {
                    if (existing[i].gameObject.activeInHierarchy)
                    {
                        RegisterGiant(existing[i]);
                    }
                }
            }

            if (_aliveGiants.Count == 0)
            {
                SpawnWave();
            }
            else
            {
                TotalWaveGiants = _aliveGiants.Count;
                UpdateScoreHud();
            }
        }

        /// <summary>
        /// Instant in-place reset straight back into Playing (preserves already-streamed 3D Tiles & disabled backup giants!).
        /// </summary>
        public void ResetMatch()
        {
            Time.timeScale = 1f;
            GiantEnemy.SetGlobalWarmupFrozen(false);
            GiantEnemy.ResetGlobalCombatTokens();

            if (startScreenPanel != null) startScreenPanel.SetActive(false);

            slashController?.ResetSlashState();
            playerHealth?.ResetHealth();
            FindFirstObjectByType<ODMHud>()?.ClearTransientFeedback();
            if (playerController != null)
            {
                playerController.SetGameplayFrozen(false);
                playerController.ResetToSpawn();
                playerController.ForceLockCursor(true);
            }

            CurrentTowerHP = maxTowerHP;
            MatchElapsedSeconds = 0f;
            CurrentState = MatchState.Playing;

            if (enemiesParent != null)
            {
                for (int i = enemiesParent.childCount - 1; i >= 0; i--)
                {
                    GameObject childGo = enemiesParent.GetChild(i).gameObject;
                    if (childGo.activeSelf)
                    {
                        Destroy(childGo);
                    }
                }
            }

            _aliveGiants.Clear();
            KillCount = 0;
            SpawnWave();
            UpdateScoreHud();
        }

        public void DamageTower(float damage)
        {
            if (!IsMatchActive || damage <= 0f) return;

            CurrentTowerHP = Mathf.Max(0f, CurrentTowerHP - damage);
            if (CurrentTowerHP <= 0f)
            {
                EndMatch(MatchState.DefeatTower);
            }
        }

        private void HandlePlayerDied()
        {
            if (!IsMatchActive) return;
            EndMatch(MatchState.DefeatPlayer);
        }

        private void EndMatch(MatchState endState)
        {
            if (IsMatchEnded) return;
            CurrentState = endState;

            if (endState == MatchState.DefeatPlayer)
            {
                playerController?.SetGameplayFrozen(true);
            }

            UpdateScoreHud();
        }

        private void SpawnWave()
        {
            if (giantPrefab == null)
            {
                Debug.LogWarning("[DraftGameManager] giantPrefab is not assigned.");
                UpdateScoreHud();
                return;
            }

            Vector3 playerRefPos = playerController != null ? playerController.transform.position : new Vector3(0f, 47f, -230f);

            for (int i = 0; i < regularSpawnPositions.Length; i++)
            {
                Vector3 pos = SnapToRealGround(regularSpawnPositions[i]);
                GiantEnemy.TargetBehavior behavior = (regularSpawnBehaviors != null && i < regularSpawnBehaviors.Length)
                    ? regularSpawnBehaviors[i]
                    : GiantEnemy.TargetBehavior.AttackTower;

                Quaternion rot = behavior == GiantEnemy.TargetBehavior.HuntPlayer
                    ? GetFacingPointRotation(pos, playerRefPos)
                    : GetFacingRotation(pos);

                GameObject go = Instantiate(giantPrefab, pos, rot, enemiesParent);
                go.name = $"Giant_{i + 1:00}";

                GiantEnemy giant = go.GetComponent<GiantEnemy>();
                if (giant != null)
                {
                    giant.targetBehavior = behavior;
                    float height = Random.Range(minRegularHeight, maxRegularHeight);
                    float shade = Random.Range(-0.07f, 0.07f);
                    // Subtle rich oxblood/dark-crimson multiplier over Mat_TitanMuscleBody (matches scene look on R reset!)
                    Color skin = new Color(
                        Mathf.Clamp01(0.70f + shade),
                        Mathf.Clamp01(0.36f + shade * 0.45f),
                        Mathf.Clamp01(0.34f + shade * 0.45f),
                        1f);
                    Color muscle = new Color(
                        Mathf.Clamp01(0.62f + shade),
                        Mathf.Clamp01(0.30f + shade * 0.4f),
                        Mathf.Clamp01(0.28f + shade * 0.4f),
                        1f);

                    giant.ConfigureVariant(height, false, skin, muscle);
                    RegisterGiant(giant);
                }
            }

            Vector3 colPos = SnapToRealGround(colossalSpawnPosition);
            // Angle ColossalGiant ~3/4 toward player on start so its massive exposed muscle torso & scanned face face the camera!
            Quaternion colRot = GetFacingPointRotation(colPos, playerRefPos + new Vector3(36f, 0f, 0f));
            GameObject colossalGo = Instantiate(giantPrefab, colPos, colRot, enemiesParent);
            colossalGo.name = "ColossalGiant";

            GiantEnemy colossal = colossalGo.GetComponent<GiantEnemy>();
            if (colossal != null)
            {
                colossal.targetBehavior = GiantEnemy.TargetBehavior.AttackTower;
                Color colSkin = new Color(0.62f, 0.28f, 0.26f, 1f);
                Color colMuscle = new Color(0.54f, 0.22f, 0.20f, 1f);
                colossal.ConfigureVariant(colossalHeight, true, colSkin, colMuscle);
                if (colossalFaceMaterial != null && colossal.scannedFaceRenderer != null)
                {
                    colossal.scannedFaceRenderer.sharedMaterial = colossalFaceMaterial;
                }
                RegisterGiant(colossal);
            }

            TotalWaveGiants = _aliveGiants.Count;
            UpdateScoreHud();
        }

        private Quaternion GetFacingPointRotation(Vector3 spawnPos, Vector3 targetPos)
        {
            Vector3 dir = targetPos - spawnPos;
            dir.y = 0f;
            return dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
        }

        public Vector3 SnapToRealGround(Vector3 candidate)
        {
            Vector3 origin = new Vector3(candidate.x, groundRaycastStartHeight, candidate.z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, groundRaycastMaxDistance, ~0, QueryTriggerInteraction.Ignore);

            float lowestRoadY = float.MaxValue;
            float highestAnyY = float.MinValue;
            bool foundRoad = false;
            bool foundAny = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.gameObject.name == "OSM_CityGround")
                {
                    candidate.y = hits[i].point.y;
                    return candidate;
                }
                if (col.gameObject.name == "SafetyGround_Collider" || col.gameObject.name.StartsWith("Start_Rooftop")) continue;
                if (col.CompareTag("Player") || col.CompareTag("WeakPoint")) continue;
                if (col.GetComponentInParent<GiantEnemy>() != null) continue;

                float hy = hits[i].point.y;
                if (hy >= -18f && hy <= 24f && hy < lowestRoadY)
                {
                    lowestRoadY = hy;
                    foundRoad = true;
                }
                if (hy >= -18f && hy > highestAnyY)
                {
                    highestAnyY = hy;
                    foundAny = true;
                }
            }

            if (foundRoad) candidate.y = lowestRoadY;
            else if (foundAny && highestAnyY <= 35f) candidate.y = highestAnyY;
            else candidate.y = 0f;

            return candidate;
        }

        private Quaternion GetFacingRotation(Vector3 fromPos)
        {
            if (taipei101Target != null)
            {
                Vector3 dir = taipei101Target.position - fromPos;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) return Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
            return Quaternion.identity;
        }

        private void RegisterGiant(GiantEnemy giant)
        {
            if (giant == null) return;
            giant.targetLandmark = taipei101Target;
            giant.OnKilled -= HandleGiantKilled;
            giant.OnKilled += HandleGiantKilled;
            if (!_aliveGiants.Contains(giant)) _aliveGiants.Add(giant);
        }

        private void HandleGiantKilled(GiantEnemy giant)
        {
            _aliveGiants.Remove(giant);
            KillCount++;

            if (playerHealth != null && IsMatchActive)
            {
                playerHealth.Heal(playerHealth.killHealAmount);
            }

            if (_aliveGiants.Count == 0 && IsMatchActive)
            {
                EndMatch(MatchState.Victory);
            }
            else
            {
                UpdateScoreHud();
            }
        }

        private void UpdateScoreHud()
        {
            if (killsText != null) killsText.text = $"擊殺數：{KillCount}";
            if (remainingText != null) remainingText.text = $"剩餘巨人：{_aliveGiants.Count}";

            if (areaClearBanner == null) return;

            bool showResult = IsMatchEnded;
            areaClearBanner.SetActive(showResult);
            if (!showResult || areaClearText == null) return;

            int mins = Mathf.FloorToInt(MatchElapsedSeconds / 60f);
            float secs = MatchElapsedSeconds - mins * 60f;
            string timeStr = $"{mins:00}:{secs:00.0}";
            int towerHpInt = Mathf.RoundToInt(CurrentTowerHP);

            int totalGiants = Mathf.Max(TotalWaveGiants, KillCount + _aliveGiants.Count);

            switch (CurrentState)
            {
                case MatchState.Victory:
                    areaClearText.text =
                        "<color=#38F6FF>區域淨空！</color>\n" +
                        $"<size=22>通關時間：{timeStr}  ｜  擊殺數：{KillCount} / {totalGiants}  ｜  鐵塔耐久：{towerHpInt}</size>\n" +
                        "<size=20><color=#D8F4FF>按 R 重新挑戰</color></size>";
                    break;

                case MatchState.DefeatPlayer:
                    areaClearText.text =
                        "<color=#FF4238>任務失敗：已被巨人擊倒</color>\n" +
                        $"<size=22>存活時間：{timeStr}  ｜  擊殺數：{KillCount} / {totalGiants}</size>\n" +
                        "<size=20><color=#FFD8D4>按 R 重新挑戰</color></size>";
                    break;

                case MatchState.DefeatTower:
                    areaClearText.text =
                        "<color=#FF6832>防衛失敗：東京鐵塔倒塌</color>\n" +
                        $"<size=22>防衛時間：{timeStr}  ｜  擊殺數：{KillCount} / {totalGiants}</size>\n" +
                        "<size=20><color=#FFE2D4>按 R 重新挑戰</color></size>";
                    break;
            }
        }
    }
}
