using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Project.Player;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace Project.Narrative
{
    public class DialogueManager : MonoBehaviour
    {
        public static DialogueManager Instance { get; private set; }

        [Header("Player References (Auto-Resolved if Empty)")]
        [SerializeField] private ThirdPersonController playerController;
        [SerializeField] private ThirdPersonCamera playerCamera;

        [Header("UI Root")]
        [SerializeField] private Canvas narrativeCanvas;

        private GameObject _subtitlePanel;
        private Text _speakerText;
        private Text _bodyText;
        private Text _continueHintText;

        private GameObject _choicePanel;
        private readonly List<Button> _choiceButtons = new List<Button>();

        private GameObject _interactPromptPanel;
        private Text _interactPromptText;

        private CanvasGroup _fadeCanvasGroup;
        private Text _endingTitleText;
        private Button _reloadButton;

        private Font _uiFont;

        private DialogueSequence _activeSequence;
        private readonly Queue<DialogueLine> _lineQueue = new Queue<DialogueLine>();
        private DialogueLine _currentLine;
        private bool _isDialogueActive;
        private bool _isWaitingForChoice;
        private bool _isEndingSequence;
        private float _lineShownTime;

        public bool IsDialogueActive => _isDialogueActive || _isEndingSequence;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            ResolvePlayerReferences();
            EnsureEventSystem();
            BuildNarrativeUI();
        }

        private void Update()
        {
            if (!_isDialogueActive || _isWaitingForChoice || _isEndingSequence) return;
            if (Time.unscaledTime - _lineShownTime < 0.18f) return;

            if (WasAdvancePressed())
            {
                AdvanceLine();
            }
        }

        private void ResolvePlayerReferences()
        {
            if (playerController == null)
            {
                playerController = FindFirstObjectByType<ThirdPersonController>();
            }
            if (playerCamera == null)
            {
                playerCamera = FindFirstObjectByType<ThirdPersonCamera>();
            }
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;

            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            esObj.AddComponent<InputSystemUIInputModule>();
#else
            esObj.AddComponent<StandaloneInputModule>();
#endif
        }

        private Font LoadUIFont()
        {
            if (_uiFont != null) return _uiFont;

            try
            {
                _uiFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft JhengHei", "Microsoft YaHei", "PingFang TC", "Noto Sans CJK TC", "Arial" },
                    26
                );
            }
            catch
            {
                _uiFont = null;
            }

            if (_uiFont == null)
            {
                _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return _uiFont;
        }

        private void BuildNarrativeUI()
        {
            Font font = LoadUIFont();

            if (narrativeCanvas == null)
            {
                GameObject existing = GameObject.Find("Canvas_NarrativeUI");
                if (existing != null)
                {
                    narrativeCanvas = existing.GetComponent<Canvas>();
                }
            }

            if (narrativeCanvas == null)
            {
                GameObject canvasObj = new GameObject("Canvas_NarrativeUI");
                narrativeCanvas = canvasObj.AddComponent<Canvas>();
                narrativeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                narrativeCanvas.sortingOrder = 100;

                CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                canvasObj.AddComponent<GraphicRaycaster>();
            }

            Transform root = narrativeCanvas.transform;

            // 1. Subtitle Panel (bottom dark semi-transparent box)
            _subtitlePanel = CreatePanel("SubtitlePanel", root, new Color(0.04f, 0.05f, 0.07f, 0.84f));
            RectTransform subRect = _subtitlePanel.GetComponent<RectTransform>();
            subRect.anchorMin = new Vector2(0.14f, 0.05f);
            subRect.anchorMax = new Vector2(0.86f, 0.25f);
            subRect.offsetMin = Vector2.zero;
            subRect.offsetMax = Vector2.zero;

            _speakerText = CreateText("SpeakerText", _subtitlePanel.transform, font, 28, FontStyle.Bold, new Color(0.85f, 0.35f, 0.32f, 1f), TextAnchor.UpperLeft);
            RectTransform speakerRect = _speakerText.GetComponent<RectTransform>();
            speakerRect.anchorMin = new Vector2(0f, 0.68f);
            speakerRect.anchorMax = new Vector2(1f, 1f);
            speakerRect.offsetMin = new Vector2(32f, 4f);
            speakerRect.offsetMax = new Vector2(-32f, -14f);

            _bodyText = CreateText("BodyText", _subtitlePanel.transform, font, 30, FontStyle.Normal, new Color(0.93f, 0.94f, 0.96f, 1f), TextAnchor.UpperLeft);
            RectTransform bodyRect = _bodyText.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0f, 0.18f);
            bodyRect.anchorMax = new Vector2(1f, 0.68f);
            bodyRect.offsetMin = new Vector2(32f, 8f);
            bodyRect.offsetMax = new Vector2(-32f, -4f);

            _continueHintText = CreateText("ContinueHint", _subtitlePanel.transform, font, 20, FontStyle.Italic, new Color(0.62f, 0.66f, 0.72f, 0.9f), TextAnchor.LowerRight);
            _continueHintText.text = "[Space / 點擊繼續]";
            RectTransform hintRect = _continueHintText.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0.5f, 0f);
            hintRect.anchorMax = new Vector2(1f, 0.22f);
            hintRect.offsetMin = new Vector2(0f, 10f);
            hintRect.offsetMax = new Vector2(-28f, -4f);

            _subtitlePanel.SetActive(false);

            // 2. Choice Panel (above subtitle panel)
            _choicePanel = new GameObject("ChoicePanel", typeof(RectTransform), typeof(VerticalLayoutGroup));
            _choicePanel.transform.SetParent(root, false);
            RectTransform choiceRect = _choicePanel.GetComponent<RectTransform>();
            choiceRect.anchorMin = new Vector2(0.26f, 0.28f);
            choiceRect.anchorMax = new Vector2(0.74f, 0.54f);
            choiceRect.offsetMin = Vector2.zero;
            choiceRect.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = _choicePanel.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.LowerCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            for (int i = 0; i < 3; i++)
            {
                Button btn = CreateChoiceButton($"ChoiceButton_{i}", _choicePanel.transform, font);
                btn.gameObject.SetActive(false);
                _choiceButtons.Add(btn);
            }
            _choicePanel.SetActive(false);

            // 3. Interact Prompt (screen center-lower)
            _interactPromptPanel = CreatePanel("InteractPromptPanel", root, new Color(0.05f, 0.06f, 0.08f, 0.78f));
            RectTransform promptRect = _interactPromptPanel.GetComponent<RectTransform>();
            promptRect.anchorMin = new Vector2(0.40f, 0.44f);
            promptRect.anchorMax = new Vector2(0.60f, 0.50f);
            promptRect.offsetMin = Vector2.zero;
            promptRect.offsetMax = Vector2.zero;

            _interactPromptText = CreateText("InteractPromptText", _interactPromptPanel.transform, font, 26, FontStyle.Bold, new Color(0.95f, 0.95f, 0.95f, 1f), TextAnchor.MiddleCenter);
            _interactPromptText.text = "[E] 互動";
            StretchFull(_interactPromptText.GetComponent<RectTransform>());
            _interactPromptPanel.SetActive(false);

            // 4. Full-Screen Black Fade Overlay + Reload Button
            GameObject fadeObj = CreatePanel("FadeOverlay", root, Color.black);
            StretchFull(fadeObj.GetComponent<RectTransform>());
            _fadeCanvasGroup = fadeObj.AddComponent<CanvasGroup>();
            _fadeCanvasGroup.alpha = 0f;
            _fadeCanvasGroup.blocksRaycasts = false;
            _fadeCanvasGroup.interactable = false;

            _endingTitleText = CreateText("EndingTitleText", fadeObj.transform, font, 38, FontStyle.Bold, new Color(0.92f, 0.92f, 0.94f, 1f), TextAnchor.MiddleCenter);
            RectTransform endRect = _endingTitleText.GetComponent<RectTransform>();
            endRect.anchorMin = new Vector2(0.15f, 0.48f);
            endRect.anchorMax = new Vector2(0.85f, 0.66f);
            endRect.offsetMin = Vector2.zero;
            endRect.offsetMax = Vector2.zero;

            _reloadButton = CreateChoiceButton("Btn_ReloadScene", fadeObj.transform, font);
            RectTransform reloadRect = _reloadButton.GetComponent<RectTransform>();
            reloadRect.anchorMin = new Vector2(0.39f, 0.34f);
            reloadRect.anchorMax = new Vector2(0.61f, 0.41f);
            reloadRect.offsetMin = Vector2.zero;
            reloadRect.offsetMax = Vector2.zero;
            _reloadButton.GetComponentInChildren<Text>().text = "重新開始（Reload Scene）";
            _reloadButton.onClick.AddListener(ReloadCurrentScene);
            _reloadButton.gameObject.SetActive(false);
        }

        public void StartDialogue(DialogueSequence sequence)
        {
            if (sequence == null || sequence.lines == null || sequence.lines.Count == 0) return;
            if (_isEndingSequence) return;

            HideInteractPrompt();
            _activeSequence = sequence;
            _lineQueue.Clear();
            for (int i = 0; i < sequence.lines.Count; i++)
            {
                _lineQueue.Enqueue(sequence.lines[i]);
            }

            _isDialogueActive = true;
            _isWaitingForChoice = false;
            if (sequence.pausePlayer)
            {
                SetPlayerControl(false);
            }

            DisplayNextLine();
        }

        public void ShowSubtitleDirect(string speaker, string text, bool showContinueHint = false)
        {
            _subtitlePanel.SetActive(true);
            _speakerText.text = speaker;
            _bodyText.text = text;
            _continueHintText.gameObject.SetActive(showContinueHint);
        }

        public void HideSubtitleDirect()
        {
            _subtitlePanel.SetActive(false);
        }

        public void ShowInteractPrompt(string promptText = "[E] 互動")
        {
            if (_isDialogueActive || _isEndingSequence) return;
            if (_interactPromptPanel == null) return;
            _interactPromptText.text = promptText;
            _interactPromptPanel.SetActive(true);
        }

        public void HideInteractPrompt()
        {
            if (_interactPromptPanel != null)
            {
                _interactPromptPanel.SetActive(false);
            }
        }

        public void SetPlayerControl(bool enabled)
        {
            ResolvePlayerReferences();
            if (playerController != null)
            {
                playerController.SetInputEnabled(enabled);
            }
            if (playerCamera != null)
            {
                playerCamera.SetInputEnabled(enabled);
            }
        }

        public void FadeToBlackAndShowEnding(string endingText, float fadeDuration = 2.0f)
        {
            StartCoroutine(FadeToBlackRoutine(endingText, fadeDuration));
        }

        private IEnumerator FadeToBlackRoutine(string endingText, float fadeDuration)
        {
            _isEndingSequence = true;
            _isDialogueActive = false;
            _isWaitingForChoice = false;

            HideInteractPrompt();
            _choicePanel.SetActive(false);
            _subtitlePanel.SetActive(false);
            SetPlayerControl(false);

            _endingTitleText.text = endingText;
            _reloadButton.gameObject.SetActive(false);
            _fadeCanvasGroup.blocksRaycasts = true;
            _fadeCanvasGroup.interactable = true;

            float elapsed = 0f;
            float duration = Mathf.Max(0.1f, fadeDuration);
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                _fadeCanvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
                yield return null;
            }
            _fadeCanvasGroup.alpha = 1f;

            yield return new WaitForSecondsRealtime(0.5f);
            _reloadButton.gameObject.SetActive(true);
        }

        private void DisplayNextLine()
        {
            if (_lineQueue.Count == 0)
            {
                EndDialogue(true);
                return;
            }

            _currentLine = _lineQueue.Dequeue();
            _lineShownTime = Time.unscaledTime;

            _subtitlePanel.SetActive(true);
            _speakerText.text = _currentLine.speaker;
            _bodyText.text = _currentLine.text;

            _currentLine.onLineStarted?.Invoke();
            _currentLine.onLineStartedAction?.Invoke();

            bool hasChoices = _currentLine.choices != null && _currentLine.choices.Count > 0;
            _continueHintText.gameObject.SetActive(!hasChoices);

            if (hasChoices)
            {
                ShowChoices(_currentLine.choices);
            }
            else
            {
                _choicePanel.SetActive(false);
                _isWaitingForChoice = false;
            }
        }

        private void AdvanceLine()
        {
            if (_currentLine != null)
            {
                DialogueLine finished = _currentLine;
                _currentLine = null;
                finished.onLineFinished?.Invoke();
                finished.onLineFinishedAction?.Invoke();
            }

            if (_isEndingSequence) return;
            DisplayNextLine();
        }

        private void ShowChoices(List<DialogueChoice> choices)
        {
            _isWaitingForChoice = true;
            _choicePanel.SetActive(true);

            for (int i = 0; i < _choiceButtons.Count; i++)
            {
                Button btn = _choiceButtons[i];
                if (i < choices.Count)
                {
                    DialogueChoice choice = choices[i];
                    btn.gameObject.SetActive(true);
                    btn.GetComponentInChildren<Text>().text = choice.choiceText;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => OnChoiceSelected(choice));
                }
                else
                {
                    btn.gameObject.SetActive(false);
                }
            }
        }

        private void OnChoiceSelected(DialogueChoice choice)
        {
            _choicePanel.SetActive(false);
            _isWaitingForChoice = false;

            if (_currentLine != null)
            {
                DialogueLine finished = _currentLine;
                _currentLine = null;
                finished.onLineFinished?.Invoke();
                finished.onLineFinishedAction?.Invoke();
            }

            choice.onSelected?.Invoke();
            choice.onSelectedAction?.Invoke();

            if (_isEndingSequence) return;

            if (choice.nextLines != null && choice.nextLines.Count > 0)
            {
                for (int i = 0; i < choice.nextLines.Count; i++)
                {
                    _lineQueue.Enqueue(choice.nextLines[i]);
                }
                DisplayNextLine();
            }
            else
            {
                EndDialogue(!choice.keepControlLockedAfterSelect);
            }
        }

        private void EndDialogue(bool restorePlayerControl)
        {
            _isDialogueActive = false;
            _isWaitingForChoice = false;
            _subtitlePanel.SetActive(false);
            _choicePanel.SetActive(false);

            DialogueSequence completed = _activeSequence;
            _activeSequence = null;

            if (restorePlayerControl && !_isEndingSequence)
            {
                SetPlayerControl(true);
            }

            completed?.onSequenceComplete?.Invoke();
            completed?.onSequenceCompleteAction?.Invoke();
        }

        private void ReloadCurrentScene()
        {
            Scene active = SceneManager.GetActiveScene();
            SceneManager.LoadScene(active.buildIndex >= 0 ? active.name : active.path);
        }

        private bool WasAdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            bool space = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            return space || click;
#else
            return Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0);
#endif
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            Image img = obj.GetComponent<Image>();
            img.color = color;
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
            txt.supportRichText = true;
            return txt;
        }

        private Button CreateChoiceButton(string name, Transform parent, Font font)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            obj.transform.SetParent(parent, false);

            LayoutElement le = obj.GetComponent<LayoutElement>();
            le.preferredHeight = 62f;

            Image img = obj.GetComponent<Image>();
            img.color = new Color(0.11f, 0.13f, 0.17f, 0.92f);

            Button btn = obj.GetComponent<Button>();
            ColorBlock colors = btn.colors;
            colors.normalColor = new Color(0.12f, 0.14f, 0.18f, 0.92f);
            colors.highlightedColor = new Color(0.32f, 0.14f, 0.14f, 0.96f);
            colors.pressedColor = new Color(0.48f, 0.16f, 0.16f, 1f);
            colors.selectedColor = colors.highlightedColor;
            btn.colors = colors;

            Text label = CreateText("Label", obj.transform, font, 26, FontStyle.Normal, new Color(0.95f, 0.95f, 0.96f, 1f), TextAnchor.MiddleCenter);
            StretchFull(label.GetComponent<RectTransform>());

            return btn;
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
