using UnityEngine;

/// <summary>
/// Owns the off-playable-area TV-news studio camera + RenderTexture pipeline and
/// binds the RT to the in-room TV via <see cref="TvScreenPresenter"/>.
/// Mirrors <see cref="PhoneUIController"/> RT ownership (runtime ARGB32, no shared-mat writes).
/// </summary>
[DisallowMultipleComponent]
public class TvStudioController : MonoBehaviour
{
    public const int DesignLongSide = 1920;

    [Header("Wiring")]
    [SerializeField] private Camera studioCamera;
    [SerializeField] private TvScreenPresenter screenPresenter;
    [SerializeField] private Transform studioRoot;

    [Header("Runtime")]
    [SerializeField] private int studioLayer = -1;
    [SerializeField] private float rtAspect = 16f / 9f;

    private RenderTexture _renderTexture;
    private int _rtWidth = 1920;
    private int _rtHeight = 1080;

    public RenderTexture ScreenTexture => _renderTexture;
    public int RtWidth => _rtWidth;
    public int RtHeight => _rtHeight;

    private void Awake()
    {
        EnsurePipeline();
    }

    private void OnDestroy()
    {
        ReleaseRenderTexture();
    }

    /// <summary>
    /// Ensures camera → RT → TV presenter wiring (idempotent).
    /// </summary>
    public void EnsurePipeline()
    {
        ResolveLayer();
        ResolveRtSize();
        EnsureRenderTexture();
        ConfigureStudioCamera();
        ExcludeStudioLayerFromGameplayCameras();
        BindTextureToPresenter();
    }

    /// <summary>
    /// Editor/bootstrap wiring only — does not create the RT (Awake / play mode does).
    /// </summary>
    public void Configure(
        Camera camera,
        TvScreenPresenter presenter,
        Transform root,
        int layer,
        float aspect)
    {
        studioCamera = camera;
        screenPresenter = presenter;
        studioRoot = root;
        studioLayer = layer;
        if (aspect > 0.01f)
            rtAspect = aspect;
    }

    private void ResolveLayer()
    {
        if (studioLayer >= 0)
            return;

        studioLayer = LayerMask.NameToLayer("TvStudio");
        if (studioLayer < 0)
            studioLayer = LayerMask.NameToLayer("PhoneUI");
    }

    private void ResolveRtSize()
    {
        float aspect = rtAspect > 0.01f ? rtAspect : 16f / 9f;
        if (aspect >= 1f)
        {
            _rtWidth = DesignLongSide;
            _rtHeight = Mathf.Max(2, Mathf.RoundToInt(DesignLongSide / aspect));
            if ((_rtHeight & 1) == 1) _rtHeight++;
        }
        else
        {
            _rtHeight = DesignLongSide;
            _rtWidth = Mathf.Max(2, Mathf.RoundToInt(DesignLongSide * aspect));
            if ((_rtWidth & 1) == 1) _rtWidth++;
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
            name = "TvStudio_RT",
            antiAliasing = 1,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false
        };
        _renderTexture.Create();
    }

    private void ConfigureStudioCamera()
    {
        if (studioCamera == null)
            return;

        studioCamera.targetTexture = _renderTexture;
        studioCamera.clearFlags = CameraClearFlags.SolidColor;
        studioCamera.backgroundColor = new Color(0.05f, 0.07f, 0.12f, 1f);
        studioCamera.orthographic = false;
        studioCamera.fieldOfView = 40f;
        studioCamera.nearClipPlane = 0.05f;
        studioCamera.farClipPlane = 40f;
        studioCamera.allowHDR = false;
        studioCamera.allowMSAA = false;
        // Only draw after RT is assigned so this cam never composites into the Game view.
        studioCamera.enabled = _renderTexture != null;

        if (studioLayer >= 0)
            studioCamera.cullingMask = 1 << studioLayer;
    }

    private void ExcludeStudioLayerFromGameplayCameras()
    {
        if (studioLayer < 0)
            return;

        int maskBit = 1 << studioLayer;
        var cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include);
        foreach (var cam in cameras)
        {
            if (cam == null || cam == studioCamera)
                continue;
            // Keep PhoneUICamera (and any other RT cams) from picking up studio geometry.
            cam.cullingMask &= ~maskBit;
        }
    }

    private void BindTextureToPresenter()
    {
        if (screenPresenter == null)
            screenPresenter = FindFirstObjectByType<TvScreenPresenter>();

        screenPresenter?.SetRenderTexture(_renderTexture);
    }

    private void ReleaseRenderTexture()
    {
        if (_renderTexture == null)
            return;

        if (studioCamera != null)
            studioCamera.targetTexture = null;

        _renderTexture.Release();
        Destroy(_renderTexture);
        _renderTexture = null;
    }
}
