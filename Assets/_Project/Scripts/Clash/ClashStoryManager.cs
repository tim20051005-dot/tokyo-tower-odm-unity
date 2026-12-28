using System.Collections;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Clash
{
    public class ClashStoryManager : MonoBehaviour
    {
        private enum OpeningStep
        {
            Line1_Friend,
            Line2_PlayerWithChoices,
            Finished
        }

        private OpeningStep _step = OpeningStep.Line1_Friend;
        private float _stepStartTime;
        private bool _midTrashTalkTriggered;
        private ClashTower _redTower;

        // Opening Story UI
        private GameObject _storyPanel;
        private Text _speakerText;
        private Text _bodyText;
        private Text _continueHintText;
        private GameObject _choicePanel;

        // Mid-Battle Flash Taunt UI
        private GameObject _tauntPanel;
        private Text _tauntText;

        private void Start()
        {
            ResolveRedTower();
            BuildStoryUI();
            StartOpeningStory();
        }

        private void Update()
        {
            if (_step == OpeningStep.Line1_Friend)
            {
                if (Time.unscaledTime - _stepStartTime >= 0.18f && WasAdvancePressed())
                {
                    ShowOpeningLine2AndChoices();
                }
                return;
            }

            if (_step == OpeningStep.Finished && !_midTrashTalkTriggered)
            {
                CheckMidBattleTaunt();
            }
        }

        private void StartOpeningStory()
        {
            SetBattlePaused(true);
            _step = OpeningStep.Line1_Friend;
            _stepStartTime = Time.unscaledTime;

            if (_storyPanel != null) _storyPanel.SetActive(true);
            if (_choicePanel != null) _choicePanel.SetActive(false);
            if (_continueHintText != null) _continueHintText.gameObject.SetActive(true);

            if (_speakerText != null)
            {
                _speakerText.text = "朋友（紅方）";
                _speakerText.color = new Color(1f, 0.38f, 0.34f, 1f);
            }
            if (_bodyText != null)
            {
                _bodyText.text = "喂！你怎麼也在這裡？我早就跟公主約好今晚吃飯了，你這個工具人快閃邊去！";
            }
        }

        private void ShowOpeningLine2AndChoices()
        {
            _step = OpeningStep.Line2_PlayerWithChoices;
            _stepStartTime = Time.unscaledTime;

            if (_speakerText != null)
            {
                _speakerText.text = "你（藍方）";
                _speakerText.color = new Color(0.32f, 0.78f, 1f, 1f);
            }
            if (_bodyText != null)
            {
                _bodyText.text = "少在那邊作夢，公主昨天才剛回我限動！既然都要搶，今天就在這座競技場決一死戰！";
            }
            if (_continueHintText != null) _continueHintText.gameObject.SetActive(false);
            if (_choicePanel != null) _choicePanel.SetActive(true);
        }

        private void OnChooseFairDuel()
        {
            FinishOpeningStory(0f, false);
        }

        private void OnChooseFireballBetrayal()
        {
            FinishOpeningStory(2f, true);
        }

        private void FinishOpeningStory(float bonusElixir, bool selectFireball)
        {
            _step = OpeningStep.Finished;

            if (_storyPanel != null) _storyPanel.SetActive(false);
            if (_choicePanel != null) _choicePanel.SetActive(false);

            if (bonusElixir > 0f && ElixirManager.Instance != null)
            {
                ElixirManager.Instance.AddBonusElixir(bonusElixir);
            }

            if (selectFireball && ClashGameManager.Instance != null)
            {
                ClashGameManager.Instance.SelectCard(3); // Fireball
            }

            SetBattlePaused(false);
        }

        private void CheckMidBattleTaunt()
        {
            if (_redTower == null) ResolveRedTower();
            if (_redTower == null || _redTower.IsDestroyed) return;
            if (ClashGameManager.Instance != null && ClashGameManager.Instance.IsGameOver) return;

            if (_redTower.CurrentHp < _redTower.maxHp * 0.5f)
            {
                _midTrashTalkTriggered = true;
                StartCoroutine(FlashTauntRoutine());
            }
        }

        private IEnumerator FlashTauntRoutine()
        {
            if (_tauntPanel == null || _tauntText == null) yield break;

            _tauntText.text = "<b><color=#FF6458>朋友：</color></b>靠北！為了女人你連兄弟都下死手，叫一堆分身圍毆我算什麼英雄好漢！";
            _tauntPanel.SetActive(true);
            yield return new WaitForSeconds(4.0f);
            if (_tauntPanel != null)
            {
                _tauntPanel.SetActive(false);
            }
        }

        private void SetBattlePaused(bool paused)
        {
            if (ElixirManager.Instance != null)
            {
                ElixirManager.Instance.IsPaused = paused;
            }
            if (ClashGameManager.Instance != null)
            {
                ClashGameManager.Instance.IsBattlePaused = paused;
            }
            ClashEnemyAI ai = FindFirstObjectByType<ClashEnemyAI>();
            if (ai != null)
            {
                ai.IsPaused = paused;
            }
        }

        private void ResolveRedTower()
        {
            ClashTower[] towers = FindObjectsByType<ClashTower>(FindObjectsSortMode.None);
            for (int i = 0; i < towers.Length; i++)
            {
                if (towers[i] != null && towers[i].team == ClashTeam.Red)
                {
                    _redTower = towers[i];
                    break;
                }
            }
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

        private void BuildStoryUI()
        {
            Canvas canvas = ClashUIManager.Instance != null ? ClashUIManager.Instance.MainCanvas : FindFirstObjectByType<Canvas>();
            if (canvas == null) return;

            Font font = LoadChineseFont();
            Transform root = canvas.transform;

            // 1. Opening Subtitle Panel (sits cleanly above the bottom card deck)
            _storyPanel = CreatePanel("StorySubtitlePanel", root, new Color(0.04f, 0.05f, 0.08f, 0.88f));
            RectTransform spRect = _storyPanel.GetComponent<RectTransform>();
            spRect.anchorMin = new Vector2(0.16f, 0.24f);
            spRect.anchorMax = new Vector2(0.84f, 0.43f);
            spRect.offsetMin = Vector2.zero;
            spRect.offsetMax = Vector2.zero;

            _speakerText = CreateText("StorySpeaker", _storyPanel.transform, font, 28, FontStyle.Bold, Color.white, TextAnchor.UpperLeft);
            RectTransform skRect = _speakerText.GetComponent<RectTransform>();
            skRect.anchorMin = new Vector2(0f, 0.68f);
            skRect.anchorMax = new Vector2(1f, 1f);
            skRect.offsetMin = new Vector2(28f, 4f);
            skRect.offsetMax = new Vector2(-28f, -12f);

            _bodyText = CreateText("StoryBody", _storyPanel.transform, font, 28, FontStyle.Normal, new Color(0.95f, 0.96f, 0.98f, 1f), TextAnchor.UpperLeft);
            RectTransform bdRect = _bodyText.GetComponent<RectTransform>();
            bdRect.anchorMin = new Vector2(0f, 0.16f);
            bdRect.anchorMax = new Vector2(1f, 0.68f);
            bdRect.offsetMin = new Vector2(28f, 6f);
            bdRect.offsetMax = new Vector2(-28f, -4f);

            _continueHintText = CreateText("StoryContinueHint", _storyPanel.transform, font, 20, FontStyle.Italic, new Color(0.70f, 0.74f, 0.82f, 0.92f), TextAnchor.LowerRight);
            _continueHintText.text = "[Space / 滑鼠左鍵繼續]";
            RectTransform chRect = _continueHintText.GetComponent<RectTransform>();
            chRect.anchorMin = new Vector2(0.5f, 0f);
            chRect.anchorMax = new Vector2(1f, 0.24f);
            chRect.offsetMin = new Vector2(0f, 8f);
            chRect.offsetMax = new Vector2(-24f, -4f);

            // 2. Choice Buttons Panel (above subtitle panel)
            _choicePanel = new GameObject("StoryChoicePanel", typeof(RectTransform), typeof(VerticalLayoutGroup));
            _choicePanel.transform.SetParent(root, false);
            RectTransform cpRect = _choicePanel.GetComponent<RectTransform>();
            cpRect.anchorMin = new Vector2(0.22f, 0.46f);
            cpRect.anchorMax = new Vector2(0.78f, 0.64f);
            cpRect.offsetMin = Vector2.zero;
            cpRect.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = _choicePanel.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.LowerCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            CreateChoiceButton(
                "Btn_ChoiceA", _choicePanel.transform, font,
                "選項 A：公平對決，拆掉對方主塔的人才能告白！",
                new Color(0.16f, 0.36f, 0.62f, 0.94f),
                OnChooseFairDuel
            );
            CreateChoiceButton(
                "Btn_ChoiceB", _choicePanel.transform, font,
                "選項 B：為了公主，兄弟情算什麼！先吃我一記火球！（+2 聖水）",
                new Color(0.68f, 0.22f, 0.14f, 0.94f),
                OnChooseFireballBetrayal
            );
            _choicePanel.SetActive(false);

            // 3. Mid-Battle Flash Taunt Banner (top-center, non-blocking)
            _tauntPanel = CreatePanel("MidBattleTauntPanel", root, new Color(0.06f, 0.05f, 0.08f, 0.84f));
            RectTransform tpRect = _tauntPanel.GetComponent<RectTransform>();
            tpRect.anchorMin = new Vector2(0.18f, 0.83f);
            tpRect.anchorMax = new Vector2(0.82f, 0.915f);
            tpRect.offsetMin = Vector2.zero;
            tpRect.offsetMax = Vector2.zero;
            _tauntPanel.GetComponent<Image>().raycastTarget = false;

            _tauntText = CreateText("TauntText", _tauntPanel.transform, font, 25, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter);
            _tauntText.raycastTarget = false;
            RectTransform ttRect = _tauntText.GetComponent<RectTransform>();
            ttRect.anchorMin = Vector2.zero;
            ttRect.anchorMax = Vector2.one;
            ttRect.offsetMin = new Vector2(20f, 6f);
            ttRect.offsetMax = new Vector2(-20f, -6f);
            _tauntPanel.SetActive(false);
        }

        private void CreateChoiceButton(string name, Transform parent, Font font, string text, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            GameObject btnObj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnObj.transform.SetParent(parent, false);
            btnObj.GetComponent<LayoutElement>().preferredHeight = 62f;

            Image img = btnObj.GetComponent<Image>();
            img.color = bgColor;

            Button btn = btnObj.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            Text lbl = CreateText("Label", btnObj.transform, font, 24, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            lbl.text = text;
            RectTransform lRect = lbl.GetComponent<RectTransform>();
            lRect.anchorMin = Vector2.zero;
            lRect.anchorMax = Vector2.one;
            lRect.offsetMin = new Vector2(16f, 4f);
            lRect.offsetMax = new Vector2(-16f, -4f);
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
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.supportRichText = true;
            return txt;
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
    }
}
