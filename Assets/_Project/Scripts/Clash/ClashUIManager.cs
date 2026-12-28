using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace Project.Clash
{
    public class ClashUIManager : MonoBehaviour
    {
        public static ClashUIManager Instance { get; private set; }
        public Canvas MainCanvas { get; private set; }

        private Image _elixirFillBar;
        private Text _elixirText;
        private readonly List<Button> _cardButtons = new List<Button>();
        private readonly List<Image> _cardBackgrounds = new List<Image>();
        private readonly List<Outline> _cardOutlines = new List<Outline>();
        private readonly List<RectTransform> _cardVisualRects = new List<RectTransform>();

        private GameObject _resultPanel;
        private Text _resultTitleText;
        private Text _resultStoryText;

        private Text _arButtonLabel;
        private Image _arButtonBg;
        private Text _arStatusToast;
        private float _arToastExpireTime;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            EnsureEventSystem();
            BuildClashUI();
        }

        private void Update()
        {
            UpdateElixirAndCardStates();
            UpdateARButtonState();
        }

        public void ShowARStatusMessage(string message)
        {
            if (_arStatusToast == null) return;
            bool hasMsg = !string.IsNullOrEmpty(message);
            _arStatusToast.gameObject.SetActive(hasMsg);
            if (hasMsg)
            {
                _arStatusToast.text = message;
                _arToastExpireTime = Time.unscaledTime + 3.5f;
            }
        }

        private void UpdateARButtonState()
        {
            WebcamARController ar = WebcamARController.Instance;
            if (ar != null && _arButtonLabel != null && _arButtonBg != null)
            {
                bool active = ar.IsARModeActive;
                _arButtonLabel.text = active ? "[AR 模式：開] (V)" : "[AR 模式：關] (V)";
                _arButtonBg.color = active ? new Color(0.16f, 0.68f, 0.36f, 0.94f) : new Color(0.14f, 0.16f, 0.22f, 0.90f);
            }

            if (_arStatusToast != null && _arStatusToast.gameObject.activeSelf && Time.unscaledTime >= _arToastExpireTime)
            {
                _arStatusToast.gameObject.SetActive(false);
            }
        }

        public void ShowMatchResult(bool playerWon)
        {
            if (_resultPanel == null) return;
            _resultPanel.SetActive(true);
            _resultTitleText.text = playerWon ? "勝利！" : "戰敗！";
            _resultTitleText.color = playerWon ? new Color(1f, 0.86f, 0.24f, 1f) : new Color(1f, 0.30f, 0.26f, 1f);

            if (_resultStoryText != null)
            {
                _resultStoryText.text = playerWon
                    ? "勝利！你成功把兄弟炸成了布娃娃！但轉頭一看，公主早就嫌你們兩個太幼稚，自己先回家了……"
                    : "戰敗！你輸給了兄弟，只能眼睜睜看著他頂著 3D 掃描臉去跟公主告白。";
            }
        }

        private void UpdateElixirAndCardStates()
        {
            ElixirManager elixir = ElixirManager.Instance;
            ClashGameManager gm = ClashGameManager.Instance;
            if (elixir == null || gm == null) return;

            if (_elixirFillBar != null)
            {
                _elixirFillBar.fillAmount = Mathf.Clamp01(elixir.CurrentElixir / elixir.maxElixir);
            }
            if (_elixirText != null)
            {
                _elixirText.text = $"聖水：{Mathf.FloorToInt(elixir.CurrentElixir)} / {Mathf.RoundToInt(elixir.maxElixir)}";
            }

            for (int i = 0; i < _cardButtons.Count && i < gm.Cards.Length; i++)
            {
                ClashCardInfo card = gm.Cards[i];
                bool affordable = elixir.CanAfford(card.cost);
                bool selected = gm.SelectedCardIndex == i;

                Color baseCol = card.accentColor;
                if (!affordable) baseCol *= 0.42f;
                else if (selected) baseCol = Color.Lerp(baseCol, Color.white, 0.28f);
                baseCol.a = 0.96f;

                _cardBackgrounds[i].color = baseCol;

                if (i < _cardVisualRects.Count && _cardVisualRects[i] != null)
                {
                    Vector3 targetScale = selected ? Vector3.one * 1.08f : Vector3.one;
                    _cardVisualRects[i].localScale = Vector3.Lerp(_cardVisualRects[i].localScale, targetScale, 14f * Time.unscaledDeltaTime);

                    Vector2 targetPos = selected ? new Vector2(0f, 12f) : Vector2.zero;
                    _cardVisualRects[i].anchoredPosition = Vector2.Lerp(_cardVisualRects[i].anchoredPosition, targetPos, 14f * Time.unscaledDeltaTime);
                }

                if (i < _cardOutlines.Count && _cardOutlines[i] != null)
                {
                    _cardOutlines[i].enabled = selected;
                }
            }
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;

            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        private Font LoadChineseFont()
        {
            Font font = null;
            try
            {
                font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft JhengHei", "Microsoft YaHei", "PingFang TC", "Noto Sans CJK TC", "Arial" },
                    26
                );
            }
            catch
            {
                font = null;
            }
            return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void BuildClashUI()
        {
            Font font = LoadChineseFont();

            GameObject canvasObj = new GameObject("Canvas_ClashUI");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            MainCanvas = canvas;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            // Bottom Deck Container (widened cleanly for 8-card full deck)
            GameObject deckPanel = CreatePanel("DeckPanel", canvasObj.transform, new Color(0.06f, 0.08f, 0.12f, 0.88f));
            RectTransform dpRect = deckPanel.GetComponent<RectTransform>();
            dpRect.anchorMin = new Vector2(0.04f, 0.015f);
            dpRect.anchorMax = new Vector2(0.96f, 0.215f);
            dpRect.offsetMin = Vector2.zero;
            dpRect.offsetMax = Vector2.zero;

            // Elixir Bar
            GameObject elixirBg = CreatePanel("ElixirBarBG", deckPanel.transform, new Color(0.14f, 0.12f, 0.18f, 0.95f));
            RectTransform ebRect = elixirBg.GetComponent<RectTransform>();
            ebRect.anchorMin = new Vector2(0.03f, 0.76f);
            ebRect.anchorMax = new Vector2(0.97f, 0.93f);
            ebRect.offsetMin = Vector2.zero;
            ebRect.offsetMax = Vector2.zero;

            GameObject elixirFill = CreatePanel("ElixirBarFill", elixirBg.transform, new Color(0.78f, 0.20f, 0.90f, 1f));
            StretchFull(elixirFill.GetComponent<RectTransform>());
            _elixirFillBar = elixirFill.GetComponent<Image>();
            _elixirFillBar.type = Image.Type.Filled;
            _elixirFillBar.fillMethod = Image.FillMethod.Horizontal;

            _elixirText = CreateText("ElixirText", elixirBg.transform, font, 22, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            StretchFull(_elixirText.GetComponent<RectTransform>());

            // 4 Card Buttons Row
            GameObject cardsRow = new GameObject("CardsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            cardsRow.transform.SetParent(deckPanel.transform, false);
            RectTransform crRect = cardsRow.GetComponent<RectTransform>();
            crRect.anchorMin = new Vector2(0.03f, 0.08f);
            crRect.anchorMax = new Vector2(0.97f, 0.70f);
            crRect.offsetMin = Vector2.zero;
            crRect.offsetMax = Vector2.zero;

            HorizontalLayoutGroup hlg = cardsRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            ClashCardInfo[] cards = ClashGameManager.Instance != null
                ? ClashGameManager.Instance.Cards
                : new ClashCardInfo[]
                {
                    new ClashCardInfo(ClashCardType.Giant, "巨人", 5, new Color(0.82f, 0.52f, 0.20f, 1f)),
                    new ClashCardInfo(ClashCardType.Knight, "騎士", 3, new Color(0.24f, 0.56f, 0.88f, 1f)),
                    new ClashCardInfo(ClashCardType.Swarm, "人海小隊", 3, new Color(0.42f, 0.76f, 0.34f, 1f)),
                    new ClashCardInfo(ClashCardType.Fireball, "火球術", 4, new Color(0.92f, 0.32f, 0.14f, 1f)),
                    new ClashCardInfo(ClashCardType.Archer, "遠程射手", 3, new Color(0.18f, 0.72f, 0.78f, 1f)),
                    new ClashCardInfo(ClashCardType.Charger, "暴走衝鋒手", 4, new Color(0.86f, 0.68f, 0.16f, 1f)),
                    new ClashCardInfo(ClashCardType.RollingLog, "滾木保齡球", 2, new Color(0.58f, 0.36f, 0.16f, 1f)),
                    new ClashCardInfo(ClashCardType.RageZone, "暈船狂暴圈", 2, new Color(0.84f, 0.24f, 0.80f, 1f))
                };

            for (int i = 0; i < cards.Length; i++)
            {
                int cardIndex = i;
                GameObject slotObj = new GameObject($"CardSlot_{cards[i].type}", typeof(RectTransform));
                slotObj.transform.SetParent(cardsRow.transform, false);

                GameObject btnObj = new GameObject($"CardBtn_{cards[i].type}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
                btnObj.transform.SetParent(slotObj.transform, false);
                RectTransform btnRect = btnObj.GetComponent<RectTransform>();
                StretchFull(btnRect);

                Image img = btnObj.GetComponent<Image>();
                img.color = cards[i].accentColor;

                Outline outline = btnObj.GetComponent<Outline>();
                outline.effectColor = new Color(1.0f, 0.92f, 0.35f, 1f);
                outline.effectDistance = new Vector2(4f, -4f);
                outline.enabled = false;

                Button btn = btnObj.GetComponent<Button>();
                btn.onClick.AddListener(() =>
                {
                    if (ClashGameManager.Instance != null)
                    {
                        ClashGameManager.Instance.SelectCard(cardIndex);
                    }
                });

                Text label = CreateText(
                    "Label", btnObj.transform, font, 20, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter
                );
                label.text = $"[{i + 1}] {cards[i].displayName}\n費用：{cards[i].cost}";
                StretchFull(label.GetComponent<RectTransform>());

                _cardButtons.Add(btn);
                _cardBackgrounds.Add(img);
                _cardOutlines.Add(outline);
                _cardVisualRects.Add(btnRect);
            }

            // Top Hint Banner
            GameObject topHint = CreatePanel("TopHint", canvasObj.transform, new Color(0.05f, 0.06f, 0.09f, 0.72f));
            RectTransform thRect = topHint.GetComponent<RectTransform>();
            thRect.anchorMin = new Vector2(0.28f, 0.93f);
            thRect.anchorMax = new Vector2(0.72f, 0.985f);
            thRect.offsetMin = Vector2.zero;
            thRect.offsetMax = Vector2.zero;

            Text hintTxt = CreateText("HintText", topHint.transform, font, 20, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter);
            hintTxt.text = "[1~8] 選牌  |  點擊我方半場召喚兵種  |  法術可全場施放";
            StretchFull(hintTxt.GetComponent<RectTransform>());

            // Top-Right AR Mode Toggle Button
            GameObject arBtnObj = new GameObject("Btn_ToggleAR", typeof(RectTransform), typeof(Image), typeof(Button));
            arBtnObj.transform.SetParent(canvasObj.transform, false);
            RectTransform arRect = arBtnObj.GetComponent<RectTransform>();
            arRect.anchorMin = new Vector2(0.81f, 0.92f);
            arRect.anchorMax = new Vector2(0.985f, 0.985f);
            arRect.offsetMin = Vector2.zero;
            arRect.offsetMax = Vector2.zero;

            _arButtonBg = arBtnObj.GetComponent<Image>();
            _arButtonBg.color = new Color(0.14f, 0.16f, 0.22f, 0.90f);

            Button arBtn = arBtnObj.GetComponent<Button>();
            arBtn.onClick.AddListener(() =>
            {
                if (WebcamARController.Instance != null)
                {
                    WebcamARController.Instance.ToggleARMode();
                }
            });

            _arButtonLabel = CreateText("ARLabel", arBtnObj.transform, font, 22, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            _arButtonLabel.text = "[AR 模式：關] (V)";
            StretchFull(_arButtonLabel.GetComponent<RectTransform>());

            _arStatusToast = CreateText("ARStatusToast", canvasObj.transform, font, 22, FontStyle.Bold, new Color(1f, 0.42f, 0.32f, 1f), TextAnchor.MiddleRight);
            RectTransform toastRect = _arStatusToast.GetComponent<RectTransform>();
            toastRect.anchorMin = new Vector2(0.70f, 0.865f);
            toastRect.anchorMax = new Vector2(0.985f, 0.915f);
            toastRect.offsetMin = Vector2.zero;
            toastRect.offsetMax = Vector2.zero;
            _arStatusToast.gameObject.SetActive(false);

            // Victory / Defeat Result Overlay
            _resultPanel = CreatePanel("ResultOverlay", canvasObj.transform, new Color(0f, 0f, 0f, 0.78f));
            StretchFull(_resultPanel.GetComponent<RectTransform>());

            _resultTitleText = CreateText("ResultTitle", _resultPanel.transform, font, 76, FontStyle.Bold, Color.yellow, TextAnchor.MiddleCenter);
            RectTransform rtRect = _resultTitleText.GetComponent<RectTransform>();
            rtRect.anchorMin = new Vector2(0.2f, 0.60f);
            rtRect.anchorMax = new Vector2(0.8f, 0.78f);
            rtRect.offsetMin = Vector2.zero;
            rtRect.offsetMax = Vector2.zero;

            _resultStoryText = CreateText("ResultStory", _resultPanel.transform, font, 30, FontStyle.Normal, new Color(0.95f, 0.95f, 0.97f, 1f), TextAnchor.MiddleCenter);
            _resultStoryText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _resultStoryText.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform rsRect = _resultStoryText.GetComponent<RectTransform>();
            rsRect.anchorMin = new Vector2(0.16f, 0.45f);
            rsRect.anchorMax = new Vector2(0.84f, 0.60f);
            rsRect.offsetMin = Vector2.zero;
            rsRect.offsetMax = Vector2.zero;

            GameObject reloadBtnObj = new GameObject("Btn_ReloadClash", typeof(RectTransform), typeof(Image), typeof(Button));
            reloadBtnObj.transform.SetParent(_resultPanel.transform, false);
            RectTransform rbRect = reloadBtnObj.GetComponent<RectTransform>();
            rbRect.anchorMin = new Vector2(0.38f, 0.31f);
            rbRect.anchorMax = new Vector2(0.62f, 0.40f);
            rbRect.offsetMin = Vector2.zero;
            rbRect.offsetMax = Vector2.zero;
            reloadBtnObj.GetComponent<Image>().color = new Color(0.18f, 0.56f, 0.88f, 1f);
            Button reloadBtn = reloadBtnObj.GetComponent<Button>();
            reloadBtn.onClick.AddListener(() =>
            {
                Scene active = SceneManager.GetActiveScene();
                SceneManager.LoadScene(active.buildIndex >= 0 ? active.name : active.path);
            });

            Text reloadLbl = CreateText("Label", reloadBtnObj.transform, font, 30, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            reloadLbl.text = "再來一局（Reload Scene）";
            StretchFull(reloadLbl.GetComponent<RectTransform>());

            _resultPanel.SetActive(false);
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<Image>().color = color;
            return obj;
        }

        private Text CreateText(string name, Transform parent, Font font, int size, FontStyle style, Color color, TextAnchor align)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            Text txt = obj.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            return txt;
        }

        private void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
