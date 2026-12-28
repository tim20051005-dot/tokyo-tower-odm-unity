using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Clash
{
    public class WebcamARController : MonoBehaviour
    {
        public static WebcamARController Instance { get; private set; }

        [Header("AR Backdrop Settings")]
        [SerializeField] private float backdropDistance = 65f;
        [SerializeField] private float arGrassAlpha = 0.28f;

        public bool IsARModeActive { get; private set; }
        public string LastStatusMessage { get; private set; } = "";

        private Camera _cam;
        private GameObject _backdropQuad;
        private Material _backdropMat;
        private WebCamTexture _webCamTexture;

        private Renderer _grassRenderer;
        private Material _originalGrassMat;
        private Material _arTransparentGrassMat;
        private GameObject[] _outerWalls;
        private GameObject _arHideGroup;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = Camera.main;

            CacheArenaVisuals();
            CreateBackdropQuad();
        }

        private void Update()
        {
            if (WasToggleKeyPressed())
            {
                ToggleARMode();
            }

            if (IsARModeActive && _backdropQuad != null && _cam != null)
            {
                UpdateBackdropScale();
            }
        }

        private void OnDisable()
        {
            StopWebcam();
        }

        private void OnDestroy()
        {
            StopWebcam();
        }

        public bool ToggleARMode()
        {
            return SetARMode(!IsARModeActive);
        }

        public bool SetARMode(bool enable)
        {
            if (enable)
            {
                WebCamDevice[] devices = WebCamTexture.devices;
                if (devices == null || devices.Length == 0)
                {
                    IsARModeActive = false;
                    LastStatusMessage = "未偵測到視訊鏡頭";
                    if (ClashUIManager.Instance != null)
                    {
                        ClashUIManager.Instance.ShowARStatusMessage(LastStatusMessage);
                    }
                    return false;
                }

                if (_webCamTexture == null)
                {
                    _webCamTexture = new WebCamTexture(devices[0].name, 1280, 720, 30);
                }

                _webCamTexture.Play();
                if (_backdropMat != null)
                {
                    _backdropMat.SetTexture("_UnlitColorMap", _webCamTexture);
                    _backdropMat.SetTexture("_BaseColorMap", _webCamTexture);
                }

                if (_backdropQuad != null)
                {
                    _backdropQuad.SetActive(true);
                    UpdateBackdropScale();
                }

                ApplyArenaARVisuals(true);
                IsARModeActive = true;
                LastStatusMessage = "";
                if (ClashUIManager.Instance != null)
                {
                    ClashUIManager.Instance.ShowARStatusMessage("");
                }
                return true;
            }
            else
            {
                StopWebcam();
                if (_backdropQuad != null)
                {
                    _backdropQuad.SetActive(false);
                }
                ApplyArenaARVisuals(false);
                IsARModeActive = false;
                return true;
            }
        }

        private void StopWebcam()
        {
            if (_webCamTexture != null)
            {
                if (_webCamTexture.isPlaying)
                {
                    _webCamTexture.Stop();
                }
                Destroy(_webCamTexture);
                _webCamTexture = null;
            }
        }

        private void CreateBackdropQuad()
        {
            if (_cam == null) return;

            _backdropQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _backdropQuad.name = "AR_BackdropQuad";
            _backdropQuad.transform.SetParent(_cam.transform, false);
            _backdropQuad.transform.localPosition = new Vector3(0f, 0f, backdropDistance);
            _backdropQuad.transform.localRotation = Quaternion.identity;

            // Remove collider so it never interferes with ground clicks
            Collider col = _backdropQuad.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Shader unlit = Shader.Find("HDRP/Unlit");
            if (unlit == null) unlit = Shader.Find("HDRP/Lit");
            _backdropMat = new Material(unlit);
            _backdropMat.SetColor("_UnlitColor", Color.white);
            _backdropMat.SetColor("_BaseColor", Color.white);

            Renderer r = _backdropQuad.GetComponent<Renderer>();
            r.material = _backdropMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            UpdateBackdropScale();
            _backdropQuad.SetActive(false);
        }

        private void UpdateBackdropScale()
        {
            if (_cam == null || _backdropQuad == null) return;

            float frustumHeight = 2f * backdropDistance * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float frustumWidth = frustumHeight * _cam.aspect;
            float ySign = (_webCamTexture != null && _webCamTexture.videoVerticallyMirrored) ? -1f : 1f;

            _backdropQuad.transform.localScale = new Vector3(frustumWidth * 1.03f, frustumHeight * 1.03f * ySign, 1f);
        }

        private void CacheArenaVisuals()
        {
            GameObject grass = GameObject.Find("Arena_GrassFloor");
            if (grass != null)
            {
                _grassRenderer = grass.GetComponent<Renderer>();
                if (_grassRenderer != null)
                {
                    _originalGrassMat = _grassRenderer.sharedMaterial;
                }
            }

            _outerWalls = new GameObject[]
            {
                GameObject.Find("Wall_Left"),
                GameObject.Find("Wall_Right"),
                GameObject.Find("Wall_Top"),
                GameObject.Find("Wall_Bottom")
            };
            _arHideGroup = GameObject.Find("AR_HideInARMode");

            Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");
            _arTransparentGrassMat = new Material(unlit);
            _arTransparentGrassMat.SetFloat("_SurfaceType", 1f);
            _arTransparentGrassMat.SetFloat("_BlendMode", 0f);
            _arTransparentGrassMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _arTransparentGrassMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _arTransparentGrassMat.SetFloat("_ZWrite", 0f);
            _arTransparentGrassMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _arTransparentGrassMat.renderQueue = (int)RenderQueue.Transparent;
            Color arTint = new Color(0.24f, 0.52f, 0.22f, arGrassAlpha);
            _arTransparentGrassMat.SetColor("_UnlitColor", arTint);
            _arTransparentGrassMat.SetColor("_BaseColor", arTint);
        }

        private void ApplyArenaARVisuals(bool arActive)
        {
            if (_grassRenderer != null)
            {
                _grassRenderer.sharedMaterial = arActive ? _arTransparentGrassMat : _originalGrassMat;
            }

            if (_outerWalls != null)
            {
                for (int i = 0; i < _outerWalls.Length; i++)
                {
                    if (_outerWalls[i] != null)
                    {
                        _outerWalls[i].SetActive(!arActive);
                    }
                }
            }

            if (_arHideGroup != null)
            {
                _arHideGroup.SetActive(!arActive);
            }
        }

        private bool WasToggleKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.V);
#endif
        }
    }
}
