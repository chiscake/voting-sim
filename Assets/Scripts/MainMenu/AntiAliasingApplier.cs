using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the persisted anti-aliasing mode and applies it to URP and all game cameras.
/// Bootstraps from PlayerPrefs before the first scene loads because <see cref="SettingsManager"/>
/// only exists from the main menu onward (direct scene play in the editor has no manager).
/// </summary>
public static class AntiAliasingApplier
{
    public const string PrefsKey = "AntiAliasingMode";
    public const AntiAliasingMode DefaultMode = AntiAliasingMode.MSAA4x;

    // Layer 10 ("AntiAliasingNeutralizer" in ProjectSettings/TagManager.asset).
    // Only cameras that get post-processing switched on for FXAA/SMAA render with this layer.
    private const int NeutralizerLayer = 10;
    private const int NeutralizerPriority = 1000;

    private static bool _subscribed;
    private static Volume _neutralizerVolume;
    private static VolumeProfile _neutralizerProfile;
    private static AntiAliasingMode _currentMode = DefaultMode;

    public static AntiAliasingMode CurrentMode => _currentMode;

    public static AntiAliasingMode LoadMode()
    {
        int stored = PlayerPrefs.GetInt(PrefsKey, (int)DefaultMode);
        var mode = (AntiAliasingMode)stored;
        return AntiAliasingModeInfo.IsValid(mode) ? mode : DefaultMode;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        _subscribed = false;
        _neutralizerVolume = null;
        _neutralizerProfile = null;
        _currentMode = LoadMode();

        EnsureSubscribed();
        ApplyPipelineSettings(_currentMode);
    }

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void EditorBootstrap()
    {
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
            CleanupRuntimeState();
    }
#endif

    /// <summary>
    /// Hooks and the hidden neutralizer volume must not leak into the edit-mode scene:
    /// statics can survive a play session when domain reload is disabled.
    /// </summary>
    internal static void CleanupRuntimeState()
    {
        if (_subscribed)
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _subscribed = false;
        }

        if (_neutralizerVolume != null)
            Object.DestroyImmediate(_neutralizerVolume.gameObject);
        _neutralizerVolume = null;

        if (_neutralizerProfile != null)
            Object.DestroyImmediate(_neutralizerProfile);
        _neutralizerProfile = null;

        _currentMode = DefaultMode;
    }

    public static void ApplyMode(AntiAliasingMode mode)
    {
        if (!AntiAliasingModeInfo.IsValid(mode))
            mode = DefaultMode;

        _currentMode = mode;
        EnsureSubscribed();
        ApplyPipelineSettings(mode);

        if (UsesPostProcessingForAntiAliasing(mode))
            EnsureNeutralizer();

        ApplyToLoadedCameras(mode);
    }

    private static void EnsureSubscribed()
    {
        if (_subscribed)
            return;

        _subscribed = true;
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (!Application.isPlaying)
            return;

        ApplyPipelineSettings(_currentMode);
        if (UsesPostProcessingForAntiAliasing(_currentMode))
            EnsureNeutralizer();
        ApplyToLoadedCameras(_currentMode);
    }

    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (!Application.isPlaying || !IsTargetCamera(camera))
            return;

        if (UsesPostProcessingForAntiAliasing(_currentMode) && _neutralizerVolume == null)
            EnsureNeutralizer();

        ApplyToCamera(camera, _currentMode);
    }

    private static void ApplyToLoadedCameras(AntiAliasingMode mode)
    {
        Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera camera = cameras[i];
            if (!IsTargetCamera(camera))
                continue;
            ApplyToCamera(camera, mode);
        }
    }

    private static bool IsTargetCamera(Camera camera)
    {
        return camera != null
            && camera.cameraType == CameraType.Game
            && camera.targetTexture == null;
    }

    private static void ApplyToCamera(Camera camera, AntiAliasingMode mode)
    {
        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        AntiAliasingCameraState state = camera.GetComponent<AntiAliasingCameraState>();
        if (state == null)
            state = camera.gameObject.AddComponent<AntiAliasingCameraState>();

        if (!state.Initialized)
        {
            state.OriginalAntialiasing = data.antialiasing;
            state.OriginalAntialiasingQuality = data.antialiasingQuality;
            state.OriginalRenderPostProcessing = data.renderPostProcessing;
            state.OriginalVolumeLayerMask = data.volumeLayerMask;
            state.OriginalAllowMSAA = camera.allowMSAA;
            state.Initialized = true;
        }

        bool fxaa = mode == AntiAliasingMode.FXAA;
        bool smaa = mode == AntiAliasingMode.SMAA;
        bool usesPostAa = fxaa || smaa;
        bool useNeutralizer = usesPostAa && !state.OriginalRenderPostProcessing;

        data.antialiasing = fxaa
            ? AntialiasingMode.FastApproximateAntialiasing
            : smaa
                ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                : AntialiasingMode.None;
        data.antialiasingQuality = smaa ? AntialiasingQuality.High : state.OriginalAntialiasingQuality;

        // URP only runs FXAA and SMAA inside the post-processing path.
        data.renderPostProcessing = state.OriginalRenderPostProcessing || usesPostAa;
        data.volumeLayerMask = useNeutralizer
            ? 1 << NeutralizerLayer
            : state.OriginalVolumeLayerMask;
        camera.allowMSAA = GetMsaaSamples(mode) > 1 || state.OriginalAllowMSAA;
    }

    private static void ApplyPipelineSettings(AntiAliasingMode mode)
    {
        UniversalRenderPipelineAsset asset = GetActivePipelineAsset();
        if (asset == null)
            return;

        int samples = GetMsaaSamples(mode);
        if (asset.msaaSampleCount != samples)
            asset.msaaSampleCount = samples;
        if (QualitySettings.antiAliasing != samples)
            QualitySettings.antiAliasing = samples;
    }

    private static UniversalRenderPipelineAsset GetActivePipelineAsset()
    {
        RenderPipelineAsset asset = QualitySettings.renderPipeline != null
            ? QualitySettings.renderPipeline
            : GraphicsSettings.defaultRenderPipeline;
        return asset as UniversalRenderPipelineAsset;
    }

    public static int GetMsaaSamples(AntiAliasingMode mode)
    {
        switch (mode)
        {
            case AntiAliasingMode.MSAA2x:
                return 2;
            case AntiAliasingMode.MSAA4x:
                return 4;
            case AntiAliasingMode.MSAA8x:
                return 8;
            default:
                return 1;
        }
    }

    private static bool UsesPostProcessingForAntiAliasing(AntiAliasingMode mode)
    {
        return mode == AntiAliasingMode.FXAA || mode == AntiAliasingMode.SMAA;
    }

    /// <summary>
    /// URP applies the quality default volume profile whenever post-processing is enabled.
    /// Cameras that originally had it off only see this neutralizer volume (layer mask above),
    /// whose mirrored components override every effect with its neutral default values.
    /// </summary>
    private static void EnsureNeutralizer()
    {
        if (_neutralizerVolume != null)
            return;

        if (_neutralizerProfile == null)
            _neutralizerProfile = BuildNeutralProfile();

        var go = new GameObject("AA Neutralizer Volume");
        go.layer = NeutralizerLayer;
        go.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;

        var volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = NeutralizerPriority;
        volume.weight = 1f;
        volume.sharedProfile = _neutralizerProfile;
        _neutralizerVolume = volume;
    }

    private static VolumeProfile BuildNeutralProfile()
    {
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "AA Neutralizer (runtime)";
        profile.hideFlags = HideFlags.HideAndDontSave;

        UniversalRenderPipelineAsset asset = GetActivePipelineAsset();
        VolumeProfile source = asset != null ? asset.volumeProfile : null;
        if (source == null)
            return profile;

        for (int i = 0; i < source.components.Count; i++)
        {
            VolumeComponent component = source.components[i];
            if (component == null)
                continue;

            System.Type type = component.GetType();
            if (profile.Has(type))
                continue;

            profile.Add(type, true);
        }
        return profile;
    }
}
