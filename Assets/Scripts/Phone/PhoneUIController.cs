using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Owns the off-screen Phone UI camera + RenderTexture pipeline and page switching.
/// RT aspect matches the Screen mesh; Screen Space - Camera + ConstantPixelSize (1 RT pixel = 1 UI unit).
/// </summary>
[DisallowMultipleComponent]
public class PhoneUIController : MonoBehaviour
{
    public const int DesignLongSide = 1920;

    [Header("Wiring")]
    [SerializeField] private GameObject phoneView;
    [SerializeField] private PhoneScreenPresenter screenPresenter;
    [SerializeField] private Canvas phoneCanvas;
    [SerializeField] private Camera phoneUiCamera;
    [SerializeField] private PhoneScreenInputBridge inputBridge;
    [SerializeField] private GameObject worldDimPanel;
    [SerializeField] private GameObject crosshair;
    [SerializeField] private Transform pageHost;
    [SerializeField] private GameObject pausePage;
    [SerializeField] private GameObject browserFeedPage;
    [Tooltip("Optional: found on the phone canvas by PhoneSettingsPageUI when empty.")]
    [SerializeField] private GameObject settingsPage;

    [Header("Runtime")]
    [SerializeField] private int phoneUiLayer = -1;

    private RenderTexture _renderTexture;
    private PhoneScreenId _activeScreen = PhoneScreenId.Pause;
    private bool _isVisible;
    private bool _isHiding;
    private PhoneViewCameraAnchor _slideAnchor;
    private int _rtWidth = 1080;
    private int _rtHeight = 1920;

    private const string PauseWorldDimMaterialResource = "Materials/M_PauseWorldDim";
    private const int PauseWorldDimRenderQueue = 3900;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private GameObject _worldDimQuad;
    private Mesh _worldDimMesh;
    private Material _worldDimMaterial;
    private Camera _gameplayCamera;
    private Color _worldDimBaseColor = new Color(0f, 0f, 0f, 0.45f);

    public bool IsVisible => _isVisible;
    public PhoneScreenId ActiveScreen => _activeScreen;
    public RenderTexture ScreenTexture => _renderTexture;
    public int RtWidth => _rtWidth;
    public int RtHeight => _rtHeight;
    public event Action<bool> VisibilityChanged;

    private void Awake()
    {
        EnsurePipeline();
        ExcludePhoneLayerFromGameplayCameras();
        ParkUiRigOffscreen();
        HideImmediate();
    }

    private PhoneViewCameraAnchor ResolveSlideAnchor()
    {
        if (_slideAnchor == null && phoneView != null)
            _slideAnchor = phoneView.GetComponentInChildren<PhoneViewCameraAnchor>(true);
        return _slideAnchor;
    }

    private void OnDestroy()
    {
        ReleaseWorldDimQuad();
        ReleaseRenderTexture();
    }

    public void Show(PhoneScreenId screenId, bool animateSlide = false, float slideSpeed = 0f)
    {
        EnsurePipeline();
        PhoneViewCameraAnchor anchor = ResolveSlideAnchor();
        _activeScreen = screenId;
        ApplyActivePage();

        _isHiding = false;

        if (phoneView != null)
            phoneView.SetActive(true);
        if (worldDimPanel != null)
            worldDimPanel.SetActive(false);

        SetCrosshairVisible(false);

        if (phoneCanvas != null)
            phoneCanvas.gameObject.SetActive(true);
        if (phoneUiCamera != null)
        {
            phoneUiCamera.gameObject.SetActive(true);
            phoneUiCamera.enabled = true;
        }

        BindTextureToPresenter();
        WireInputBridge();
        inputBridge?.SetBridgeEnabled(true);

        bool canAnimate = animateSlide && slideSpeed > 0.0001f && anchor != null;
        if (canAnimate)
            anchor.AnimateToVisible(true, slideSpeed);
        else
            anchor?.SnapVisible(true);

        SetWorldDimVisible(true, anchor);

        _isVisible = true;
        VisibilityChanged?.Invoke(true);
    }

    public void Hide()
    {
        Hide(false, 0f);
    }

    public void Hide(bool animateSlide, float slideSpeed)
    {
        if (!_isVisible)
        {
            HideImmediate();
            return;
        }

        PhoneViewCameraAnchor anchor = ResolveSlideAnchor();
        bool canAnimate = animateSlide && slideSpeed > 0.0001f && anchor != null;

        if (canAnimate)
        {
            if (_isHiding)
                return;

            // Keep the phone rendered while it slides out; ignore pointer input meanwhile.
            _isHiding = true;
            inputBridge?.SetBridgeEnabled(false);
            anchor.AnimateToVisible(false, slideSpeed);
            return;
        }

        _isHiding = false;
        HideImmediate();
        VisibilityChanged?.Invoke(false);
    }

    private void HideImmediate()
    {
        inputBridge?.SetBridgeEnabled(false);
        _isHiding = false;
        ResolveSlideAnchor()?.SnapVisible(false);

        if (phoneView != null)
            phoneView.SetActive(false);
        if (worldDimPanel != null)
            worldDimPanel.SetActive(false);
        SetWorldDimVisible(false, null);

        SetCrosshairVisible(true);

        if (phoneCanvas != null)
            phoneCanvas.gameObject.SetActive(false);
        if (phoneUiCamera != null)
        {
            phoneUiCamera.enabled = false;
            phoneUiCamera.gameObject.SetActive(false);
        }

        _isVisible = false;
    }

    private void LateUpdate()
    {
        if (_isHiding)
        {
            PhoneViewCameraAnchor anchor = ResolveSlideAnchor();
            if (anchor == null || !anchor.IsAnimating)
            {
                HideImmediate();
                VisibilityChanged?.Invoke(false);
                return;
            }
        }

        // Something in HUD flow can re-enable Crosshair; keep it down while phone is up.
        if (_isVisible || _isHiding)
        {
            SetCrosshairVisible(false);
            UpdateWorldDim(ResolveSlideAnchor());
        }
    }

    private void SetWorldDimVisible(bool visible, PhoneViewCameraAnchor anchor)
    {
        if (worldDimPanel == null)
            return;

        if (!visible)
        {
            if (_worldDimQuad != null)
                _worldDimQuad.SetActive(false);
            return;
        }

        EnsureWorldDimQuad();
        if (_worldDimQuad == null)
            return;

        _worldDimQuad.SetActive(true);
        UpdateWorldDim(anchor);
    }

    private void EnsureWorldDimQuad()
    {
        if (!Application.isPlaying || worldDimPanel == null || _worldDimQuad != null)
            return;

        var panelImage = worldDimPanel.GetComponent<Image>();
        if (panelImage != null && panelImage.color.a > 0.001f)
            _worldDimBaseColor = panelImage.color;

        Material sourceMat = Resources.Load<Material>(PauseWorldDimMaterialResource);
        if (sourceMat != null)
        {
            _worldDimMaterial = new Material(sourceMat) { name = "PauseWorldDim_Runtime" };
        }
        else
        {
            Shader shader = Shader.Find("VotingSim/PauseWorldDim");
            if (shader == null)
                return;
            _worldDimMaterial = new Material(shader) { name = "PauseWorldDim_Runtime" };
        }

        _worldDimMaterial.renderQueue = PauseWorldDimRenderQueue;
        _worldDimMaterial.SetColor(BaseColorId, _worldDimBaseColor);

        _worldDimMesh = new Mesh { name = "PauseWorldDimQuadMesh" };
        _worldDimMesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f)
        };
        _worldDimMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        _worldDimMesh.RecalculateBounds();

        _worldDimQuad = new GameObject("PauseWorldDimQuad");
        _worldDimQuad.layer = 0;
        _worldDimQuad.hideFlags = HideFlags.DontSave;

        var filter = _worldDimQuad.AddComponent<MeshFilter>();
        filter.sharedMesh = _worldDimMesh;

        var renderer = _worldDimQuad.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _worldDimMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        renderer.allowOcclusionWhenDynamic = false;

        _worldDimQuad.SetActive(false);
    }

    private void UpdateWorldDim(PhoneViewCameraAnchor anchor)
    {
        if (_worldDimQuad == null || !_worldDimQuad.activeSelf || _worldDimMaterial == null)
            return;

        Camera cam = ResolveGameplayCamera(anchor);
        if (cam == null)
            return;

        float dist = Mathf.Max(cam.nearClipPlane + 0.05f, 0.1f);
        Transform camTf = cam.transform;
        _worldDimQuad.transform.SetPositionAndRotation(
            camTf.position + camTf.forward * dist,
            camTf.rotation);

        float frustumHeight = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float height = Mathf.Max(0.5f, frustumHeight * 2f);
        float width = Mathf.Max(0.5f, height * Mathf.Max(1f, cam.aspect));
        _worldDimQuad.transform.localScale = new Vector3(width, height, 1f);

        float progress = anchor != null ? Mathf.Clamp01(anchor.SlideProgress) : 1f;
        Color c = _worldDimBaseColor;
        c.a *= progress;
        _worldDimMaterial.SetColor(BaseColorId, c);
    }

    private Camera ResolveGameplayCamera(PhoneViewCameraAnchor anchor)
    {
        if (_gameplayCamera != null && _gameplayCamera.isActiveAndEnabled)
            return _gameplayCamera;

        if (anchor != null && anchor.CameraTransform != null)
            _gameplayCamera = anchor.CameraTransform.GetComponent<Camera>();

        if (_gameplayCamera == null)
            _gameplayCamera = Camera.main;

        return _gameplayCamera;
    }

    private void ReleaseWorldDimQuad()
    {
        if (_worldDimQuad != null)
        {
            Destroy(_worldDimQuad);
            _worldDimQuad = null;
        }
        if (_worldDimMesh != null)
        {
            Destroy(_worldDimMesh);
            _worldDimMesh = null;
        }
        if (_worldDimMaterial != null)
        {
            Destroy(_worldDimMaterial);
            _worldDimMaterial = null;
        }
    }

    /// <summary>
    /// Hides/shows every Crosshair in the loaded scenes (prefab refs are often stale).
    /// </summary>
    public void SetCrosshairVisible(bool visible)
    {
        if (crosshair != null)
            ApplyCrosshairVisibility(crosshair, visible);

        var transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in transforms)
        {
            if (t != null && t.name == "Crosshair")
                ApplyCrosshairVisibility(t.gameObject, visible);
        }
    }

    private static void ApplyCrosshairVisibility(GameObject go, bool visible)
    {
        if (go == null)
            return;

        go.SetActive(visible);

        var image = go.GetComponent<Image>();
        if (image != null)
            image.enabled = visible;

        var canvasRenderer = go.GetComponent<CanvasRenderer>();
        if (canvasRenderer != null && !visible)
            canvasRenderer.SetAlpha(0f);
        else if (canvasRenderer != null && visible)
            canvasRenderer.SetAlpha(1f);
    }

    private void ExcludePhoneLayerFromGameplayCameras()
    {
        if (phoneUiLayer < 0)
            phoneUiLayer = LayerMask.NameToLayer("PhoneUI");
        if (phoneUiLayer < 0)
            return;

        int maskBit = 1 << phoneUiLayer;
        var cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include);
        foreach (var cam in cameras)
        {
            if (cam == null || cam == phoneUiCamera)
                continue;
            cam.cullingMask &= ~maskBit;
        }
    }

    private void ParkUiRigOffscreen()
    {
        Transform rig = null;
        if (phoneUiCamera != null)
            rig = phoneUiCamera.transform.parent;
        if (rig == null && phoneCanvas != null)
            rig = phoneCanvas.transform.parent;
        if (rig == null)
            return;

        rig.localPosition = new Vector3(0f, -50f, 0f);
        rig.localRotation = Quaternion.identity;
        rig.localScale = Vector3.one;
    }

    private void ApplyActivePage()
    {
        if (pausePage != null)
            pausePage.SetActive(_activeScreen == PhoneScreenId.Pause);
        if (browserFeedPage != null)
            browserFeedPage.SetActive(_activeScreen == PhoneScreenId.BrowserFeed);

        if (settingsPage == null && phoneCanvas != null)
        {
            var page = phoneCanvas.GetComponentInChildren<PhoneSettingsPageUI>(true);
            if (page != null)
                settingsPage = page.gameObject;
        }

        if (settingsPage != null)
            settingsPage.SetActive(_activeScreen == PhoneScreenId.Settings);
    }

    private void EnsurePipeline()
    {
        // PhoneScreenInputBridge needs EventSystem.current (Home was missing one after character creation).
        EnsureEventSystem();

        if (screenPresenter == null && phoneView != null)
            screenPresenter = phoneView.GetComponentInChildren<PhoneScreenPresenter>(true);

        ResolveRtSizeFromScreenMesh();
        EnsureRenderTexture();

        if (phoneUiCamera != null)
        {
            phoneUiCamera.targetTexture = _renderTexture;
            phoneUiCamera.clearFlags = CameraClearFlags.SolidColor;
            phoneUiCamera.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
            phoneUiCamera.orthographic = true;
            phoneUiCamera.nearClipPlane = 0.01f;
            phoneUiCamera.farClipPlane = 100f;
            phoneUiCamera.allowHDR = false;
            phoneUiCamera.allowMSAA = false;
            if (phoneUiLayer >= 0)
                phoneUiCamera.cullingMask = 1 << phoneUiLayer;
        }

        if (phoneCanvas != null && phoneUiCamera != null)
        {
            // Identity camera: SS-Camera places the canvas in front, no Y180 / no RT flips.
            phoneUiCamera.transform.localPosition = Vector3.zero;
            phoneUiCamera.transform.localRotation = Quaternion.identity;
            phoneUiCamera.ResetProjectionMatrix();
            phoneUiCamera.orthographic = true;

            phoneCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            phoneCanvas.worldCamera = phoneUiCamera;
            phoneCanvas.planeDistance = 1f;

            var canvasRt = phoneCanvas.GetComponent<RectTransform>();
            if (canvasRt != null)
            {
                canvasRt.localScale = Vector3.one;
                canvasRt.localRotation = Quaternion.identity;
                canvasRt.localPosition = Vector3.zero;
                canvasRt.anchorMin = new Vector2(0.5f, 0.5f);
                canvasRt.anchorMax = new Vector2(0.5f, 0.5f);
                canvasRt.pivot = new Vector2(0.5f, 0.5f);
                canvasRt.sizeDelta = new Vector2(_rtWidth, _rtHeight);
            }

            // 1 RT pixel = 1 canvas unit. Do NOT multiply ortho by CanvasScaler.scaleFactor —
            // that cancelled phoneFeedCanvasScale and left text looking unchanged.
            // Legibility comes from VsUiTheme.phoneFontScale under PhoneUiRoot.
            if (phoneCanvas.GetComponent<PhoneUiRoot>() == null)
                phoneCanvas.gameObject.AddComponent<PhoneUiRoot>();

            var scaler = phoneCanvas.GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.referencePixelsPerUnit = 100f;
                scaler.scaleFactor = 1f;
                phoneUiCamera.orthographicSize = _rtHeight / (2f * scaler.referencePixelsPerUnit);
            }
            else
            {
                phoneUiCamera.orthographicSize = _rtHeight / 200f;
            }

            StripBrokenRoundedMask(phoneCanvas.transform);
        }

        BindTextureToPresenter();
        WireInputBridge();
    }

    private static void StripBrokenRoundedMask(Transform canvasRoot)
    {
        Transform maskTf = null;
        foreach (var t in canvasRoot.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "RoundedMask")
            {
                maskTf = t;
                break;
            }
        }

        if (maskTf == null)
            return;

        var mask = maskTf.GetComponent<Mask>();
        if (mask != null)
            Destroy(mask);

        var rectMask = maskTf.GetComponent<RectMask2D>();
        if (rectMask != null)
            Destroy(rectMask);

        var image = maskTf.GetComponent<Image>();
        if (image != null)
        {
            // Keep Image only if needed as a container; make it fully transparent / non-masking.
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = false;
            image.maskable = false;
        }

        var rt = maskTf as RectTransform;
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }
    }

    private void WireInputBridge()
    {
        if (inputBridge == null || phoneCanvas == null || phoneUiCamera == null)
            return;

        EnsureEventSystem();

        if (screenPresenter == null && phoneView != null)
            screenPresenter = phoneView.GetComponentInChildren<PhoneScreenPresenter>(true);

        Camera gameplayCam = null;
        var cams = GetComponentsInChildren<Camera>(true);
        foreach (var cam in cams)
        {
            if (cam != phoneUiCamera)
            {
                gameplayCam = cam;
                break;
            }
        }

        // Fallback: player camera may not be a child of this object in every scene setup.
        if (gameplayCam == null && Camera.main != null && Camera.main != phoneUiCamera)
            gameplayCam = Camera.main;

        if (gameplayCam != null && screenPresenter != null)
            inputBridge.Configure(gameplayCam, phoneUiCamera, phoneCanvas, screenPresenter);
    }

    /// <summary>
    /// Ensures an EventSystem exists so phone pointer injection can run ExecuteEvents / GraphicRaycaster.
    /// </summary>
    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null)
            return;

        var existing = FindAnyObjectByType<EventSystem>();
        if (existing != null)
            return;

        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        go.AddComponent<InputSystemUIInputModule>();
    }

    private void ResolveRtSizeFromScreenMesh()
    {
        float aspect = 9f / 16f;

        if (screenPresenter == null && phoneView != null)
            screenPresenter = phoneView.GetComponentInChildren<PhoneScreenPresenter>(true);

        if (screenPresenter != null)
        {
            screenPresenter.EnsureDisplayReady();
            Bounds b = screenPresenter.DisplayLocalBounds;
            float width = b.size.x;
            float height = b.size.z > 1e-5f ? b.size.z : b.size.y;
            if (width > 1e-5f && height > 1e-5f)
                aspect = width / height;
        }

        if (aspect <= 1f)
        {
            _rtHeight = DesignLongSide;
            _rtWidth = Mathf.Max(2, Mathf.RoundToInt(DesignLongSide * aspect));
            if ((_rtWidth & 1) == 1) _rtWidth++;
        }
        else
        {
            _rtWidth = DesignLongSide;
            _rtHeight = Mathf.Max(2, Mathf.RoundToInt(DesignLongSide / aspect));
            if ((_rtHeight & 1) == 1) _rtHeight++;
        }
    }

    private void EnsureRenderTexture()
    {
        if (_renderTexture != null &&
            _renderTexture.width == _rtWidth &&
            _renderTexture.height == _rtHeight)
            return;

        ReleaseRenderTexture();

        _renderTexture = new RenderTexture(_rtWidth, _rtHeight, 24, RenderTextureFormat.ARGB32)
        {
            name = "PhoneUI_RT",
            antiAliasing = 1,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false
        };
        _renderTexture.Create();
    }

    private void ReleaseRenderTexture()
    {
        if (_renderTexture == null)
            return;

        if (phoneUiCamera != null)
            phoneUiCamera.targetTexture = null;

        _renderTexture.Release();
        Destroy(_renderTexture);
        _renderTexture = null;
    }

    private void BindTextureToPresenter()
    {
        if (screenPresenter == null && phoneView != null)
            screenPresenter = phoneView.GetComponentInChildren<PhoneScreenPresenter>(true);

        screenPresenter?.SetRenderTexture(_renderTexture);
    }
}
