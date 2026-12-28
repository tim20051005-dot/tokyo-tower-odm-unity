using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Clash
{
    public class ClashGameManager : MonoBehaviour
    {
        public static ClashGameManager Instance { get; private set; }

        public readonly ClashCardInfo[] Cards = new ClashCardInfo[]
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

        public int SelectedCardIndex { get; private set; } = -1;
        public bool IsGameOver { get; private set; }
        public bool IsBattlePaused { get; set; }

        private GameObject _placementMarker;
        private Renderer _markerRenderer;
        private GameObject _logPathMarker;
        private Renderer _logPathRenderer;
        private Camera _mainCam;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            CreatePlacementMarker();
        }

        private void Start()
        {
            _mainCam = Camera.main;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SelectCard(1); // Default select Knight for immediate action
        }

        private void Update()
        {
            if (IsGameOver || IsBattlePaused)
            {
                HideAllMarkers();
                return;
            }

            HandleCardHotkeys();
            UpdatePlacementPreviewAndClick();
        }

        public void SelectCard(int index)
        {
            if (index < 0 || index >= Cards.Length)
            {
                SelectedCardIndex = -1;
                HideAllMarkers();
                return;
            }
            SelectedCardIndex = index;
        }

        public void OnTowerDestroyed(ClashTeam destroyedTeam)
        {
            if (IsGameOver) return;
            IsGameOver = true;

            HideAllMarkers();

            bool playerWon = destroyedTeam == ClashTeam.Red;
            if (ClashSoundEffects.Instance != null)
            {
                ClashSoundEffects.Instance.PlayMatchResult(playerWon);
            }
            if (ClashUIManager.Instance != null)
            {
                ClashUIManager.Instance.ShowMatchResult(playerWon);
            }
        }

        public void ExecuteCardSpawn(ClashTeam team, ClashCardType cardType, Vector3 worldPos)
        {
            if (cardType == ClashCardType.Fireball)
            {
                FireballEffect.Cast(team, worldPos, 4.5f, 180f, 180f);
                return;
            }

            if (cardType == ClashCardType.RollingLog)
            {
                RollingLogEffect.Cast(team, worldPos);
                return;
            }

            if (cardType == ClashCardType.RageZone)
            {
                RageZoneEffect.Cast(team, worldPos, 4.5f, 6.0f);
                return;
            }

            if (team == ClashTeam.Blue && ClashSoundEffects.Instance != null)
            {
                ClashSoundEffects.Instance.PlayCardSpawn();
            }

            if (cardType == ClashCardType.Swarm)
            {
                for (int i = 0; i < 5; i++)
                {
                    float angle = (i / 5f) * Mathf.PI * 2f;
                    Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.15f;
                    Vector3 spawnPos = worldPos + offset;
                    spawnPos.x = Mathf.Clamp(spawnPos.x, -9.0f, 9.0f);
                    spawnPos.z = Mathf.Clamp(spawnPos.z, -14.8f, 14.8f);
                    ClashRagdollFactory.SpawnUnit(team, ClashCardType.Swarm, spawnPos);
                }
                return;
            }

            if (cardType == ClashCardType.Archer)
            {
                Vector3 leftPos = worldPos + Vector3.left * 0.75f;
                Vector3 rightPos = worldPos + Vector3.right * 0.75f;
                leftPos.x = Mathf.Clamp(leftPos.x, -9.0f, 9.0f);
                rightPos.x = Mathf.Clamp(rightPos.x, -9.0f, 9.0f);
                ClashRagdollFactory.SpawnUnit(team, ClashCardType.Archer, leftPos);
                ClashRagdollFactory.SpawnUnit(team, ClashCardType.Archer, rightPos);
                return;
            }

            ClashRagdollFactory.SpawnUnit(team, cardType, worldPos);
        }

        private void UpdatePlacementPreviewAndClick()
        {
            if (SelectedCardIndex < 0 || _mainCam == null)
            {
                HideAllMarkers();
                return;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                HideAllMarkers();
                return;
            }

            Vector2 mousePos = ReadMousePosition();
            Ray ray = _mainCam.ScreenPointToRay(mousePos);
            Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

            if (!groundPlane.Raycast(ray, out float enter))
            {
                HideAllMarkers();
                return;
            }

            Vector3 hitPoint = ray.GetPoint(enter);
            bool insideArena = Mathf.Abs(hitPoint.x) <= 9.6f && Mathf.Abs(hitPoint.z) <= 15.5f;
            if (!insideArena)
            {
                HideAllMarkers();
                return;
            }

            ClashCardInfo card = Cards[SelectedCardIndex];
            bool isSpell = card.type == ClashCardType.Fireball || card.type == ClashCardType.RollingLog || card.type == ClashCardType.RageZone;
            bool validZone = isSpell || hitPoint.z < -1.0f;
            bool affordable = ElixirManager.Instance != null && ElixirManager.Instance.CanAfford(card.cost);

            if (card.type == ClashCardType.RollingLog)
            {
                if (_placementMarker != null) _placementMarker.SetActive(false);
                if (_logPathMarker != null)
                {
                    _logPathMarker.SetActive(true);
                    _logPathMarker.transform.position = new Vector3(hitPoint.x, 0.08f, hitPoint.z + 6.0f);
                    _logPathMarker.transform.localScale = new Vector3(3.8f, 0.05f, 12.0f);
                    if (_logPathRenderer != null)
                    {
                        Color logCol = affordable ? new Color(1.0f, 0.68f, 0.14f, 0.52f) : new Color(0.75f, 0.16f, 0.16f, 0.42f);
                        _logPathRenderer.material.SetColor("_UnlitColor", logCol);
                        _logPathRenderer.material.SetColor("_BaseColor", logCol);
                    }
                }
            }
            else
            {
                if (_logPathMarker != null) _logPathMarker.SetActive(false);
                if (_placementMarker != null)
                {
                    _placementMarker.SetActive(true);
                    _placementMarker.transform.position = new Vector3(hitPoint.x, 0.08f, hitPoint.z);
                    float diameter = (card.type == ClashCardType.Fireball || card.type == ClashCardType.RageZone)
                        ? 9.0f
                        : (card.type == ClashCardType.Swarm ? 2.6f : (card.type == ClashCardType.Archer ? 2.1f : 1.5f));
                    _placementMarker.transform.localScale = new Vector3(diameter, 0.05f, diameter);

                    if (_markerRenderer != null)
                    {
                        Color markerColor;
                        if (card.type == ClashCardType.Fireball)
                        {
                            markerColor = affordable ? new Color(1.0f, 0.22f, 0.12f, 0.52f) : new Color(0.55f, 0.14f, 0.14f, 0.40f);
                        }
                        else if (card.type == ClashCardType.RageZone)
                        {
                            markerColor = affordable ? new Color(0.95f, 0.25f, 0.90f, 0.50f) : new Color(0.55f, 0.14f, 0.45f, 0.38f);
                        }
                        else
                        {
                            markerColor = (validZone && affordable)
                                ? new Color(0.20f, 0.68f, 1.0f, 0.52f)
                                : new Color(0.95f, 0.16f, 0.16f, 0.55f);
                        }
                        _markerRenderer.material.SetColor("_UnlitColor", markerColor);
                        _markerRenderer.material.SetColor("_BaseColor", markerColor);
                    }
                }
            }

            if (WasLeftClickPressed() && validZone && affordable)
            {
                if (ElixirManager.Instance.TrySpend(card.cost))
                {
                    ExecuteCardSpawn(ClashTeam.Blue, card.type, hitPoint);
                }
            }
        }

        private void HideAllMarkers()
        {
            if (_placementMarker != null && _placementMarker.activeSelf) _placementMarker.SetActive(false);
            if (_logPathMarker != null && _logPathMarker.activeSelf) _logPathMarker.SetActive(false);
        }

        private void CreatePlacementMarker()
        {
            _placementMarker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _placementMarker.name = "CardPlacementMarker";
            Destroy(_placementMarker.GetComponent<Collider>());

            Material mat = CreateTransparentMarkerMaterial(new Color(0.20f, 0.68f, 1.0f, 0.52f));
            _markerRenderer = _placementMarker.GetComponent<Renderer>();
            _markerRenderer.material = mat;
            _placementMarker.SetActive(false);

            _logPathMarker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _logPathMarker.name = "LogPathPlacementMarker";
            Destroy(_logPathMarker.GetComponent<Collider>());

            Material logMat = CreateTransparentMarkerMaterial(new Color(1.0f, 0.68f, 0.14f, 0.52f));
            _logPathRenderer = _logPathMarker.GetComponent<Renderer>();
            _logPathRenderer.material = logMat;
            _logPathMarker.SetActive(false);
        }

        private Material CreateTransparentMarkerMaterial(Color initialColor)
        {
            Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");
            Material mat = new Material(unlit);
            mat.SetFloat("_SurfaceType", 1f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetColor("_UnlitColor", initialColor);
            mat.SetColor("_BaseColor", initialColor);
            return mat;
        }

        private void HandleCardHotkeys()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) SelectCard(0);
            else if (kb.digit2Key.wasPressedThisFrame) SelectCard(1);
            else if (kb.digit3Key.wasPressedThisFrame) SelectCard(2);
            else if (kb.digit4Key.wasPressedThisFrame) SelectCard(3);
            else if (kb.digit5Key.wasPressedThisFrame) SelectCard(4);
            else if (kb.digit6Key.wasPressedThisFrame) SelectCard(5);
            else if (kb.digit7Key.wasPressedThisFrame) SelectCard(6);
            else if (kb.digit8Key.wasPressedThisFrame) SelectCard(7);
#else
            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectCard(0);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) SelectCard(1);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) SelectCard(2);
            else if (Input.GetKeyDown(KeyCode.Alpha4)) SelectCard(3);
            else if (Input.GetKeyDown(KeyCode.Alpha5)) SelectCard(4);
            else if (Input.GetKeyDown(KeyCode.Alpha6)) SelectCard(5);
            else if (Input.GetKeyDown(KeyCode.Alpha7)) SelectCard(6);
            else if (Input.GetKeyDown(KeyCode.Alpha8)) SelectCard(7);
#endif
        }

        private Vector2 ReadMousePosition()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }

        private bool WasLeftClickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }
    }
}
